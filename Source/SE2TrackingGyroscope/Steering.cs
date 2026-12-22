using Keen.VRage.Library.Mathematics;

namespace SE2TrackingGyroscope;

internal enum PilotDecision { None, Digital, Immediate, Accumulated }

// Samples are native cockpit inputs, never a grid rotation or camera delta.
internal sealed class PilotIntent
{
    internal const int Window = 5;
    private const double NoiseFloor = .002, MinimumTravel = .020;
    private readonly Axis pitch = new(), yaw = new();
    private long lastTick = -1;

    // The camera can retain an offset after releasing the free-look control.
    internal static bool Looking(bool tag, bool? held) => held ?? tag;

    private sealed class Axis
    {
        private readonly double[] values = new double[Window];
        private int count, next;
        private double sum;

        public void Clear()
        {
            count = next = 0;
            sum = 0;
        }

        public bool Push(double value)
        {
            if (Math.Abs(value) < NoiseFloor)
            {
                Clear();
                return false;
            }
            if (sum * value < 0) Clear();
            if (count == Window) sum -= values[next];
            else count++;
            values[next] = value;
            next = (next + 1) % Window;
            sum += value;
            return count >= 2 && Math.Abs(sum) >= MinimumTravel;
        }
    }

    public void Reset()
    {
        pitch.Clear();
        yaw.Clear();
        lastTick = -1;
    }

    public PilotDecision Evaluate(long tick, bool reticle, bool digitalLook, bool freeLook,
        bool focused, double p, double y, double left, double right, double deadband)
    {
        // Roll buttons retain their native values. Pitch/yaw have separate
        // directional fields because their combined output may cancel or scale.
        if (digitalLook || left != 0 || right != 0)
        {
            Reset();
            return PilotDecision.Digital;
        }
        if (freeLook || !focused) Reset();
        if (freeLook) return PilotDecision.None;
        if (SteeringGate.Pilot(p,y,left,right,deadband))
        {
            Reset();
            return PilotDecision.Immediate;
        }
        // Only the native reticle consumer integrates motion. Dispatch may
        // update more than once per tick or repeat a held value without events.
        if (!reticle || !focused || tick == lastTick) return PilotDecision.None;
        if (tick != lastTick + 1) Reset();
        lastTick = tick;
        bool pitchMoved = pitch.Push(p);
        bool yawMoved = yaw.Push(y);
        return pitchMoved || yawMoved ? PilotDecision.Accumulated : PilotDecision.None;
    }
}

internal readonly record struct RotationPlan(Vector3D Axis, Vector3D Desired, double Error, bool Settled);

// World-space rates in rad/s. No dependency on UI, ore, or physical entity handles.
internal sealed class RateController
{
    internal const double Rad = Math.PI / 180;
    internal const double MaxRate = 10 * Rad;
    internal const double MaxAccel = 6 * Rad;
    private bool settled;
    internal bool Settled => settled;
    private Vector3D priorAxis;

    public void Reset() { settled = false; priorAxis = default; }

    internal RotationPlan? Step(Vector3D origin, Vector3D forward, Vector3D up, Vector3D? target,
        Vector3D velocity, double acceleration, double dt)
    {
        var measure = Alignment.Measure(origin, forward, target);
        if (measure is not { } aim || !(dt > 0 && dt <= .1) ||
            !double.IsFinite(velocity.Length()) || !double.IsFinite(acceleration) || acceleration <= 0)
            return null;

        var f = forward / forward.Length();
        var axis = Vector3D.Cross(f, aim.Direction);
        double sine = axis.Length();
        if (sine > 1e-6)
            axis /= sine;
        else if (aim.Degrees > 90)
        {
            // Project a stable axis into the plane normal to the mounted forward.
            axis = priorAxis - f * Vector3D.Dot(priorAxis, f);
            if (axis.Length() < .1) axis = up - f * Vector3D.Dot(up, f);
            if (!double.IsFinite(axis.Length()) || axis.Length() < 1e-8) return null;
            axis /= axis.Length();
        }
        else axis = default;
        if (aim.Degrees > 1) priorAxis = axis;

        settled = aim.Degrees < AlignmentLimits.Default.Aligned || (settled && aim.Degrees < .65);
        double a = Math.Min(MaxAccel, acceleration);
        double remaining = Math.Max(0, (aim.Degrees - .20) * Rad);
        // Reserve stopping distance for the native torque controller and one tick of delay.
        double speed = settled ? 0 : Math.Min(MaxRate, Math.Min(2.2 * remaining,
            Math.Max(0, Math.Sqrt(1.2 * a * remaining) - a * dt)));
        var spin = f * Vector3D.Dot(velocity, f);
        var swing = velocity - spin;
        var delta = axis * speed - swing;
        double step = a * dt;
        if (delta.Length() > step) delta *= step / delta.Length();
        var command = velocity + delta;
        if (command.Length() > MaxRate) command *= MaxRate / command.Length();
        if (!double.IsFinite(command.Length())) return null;
        return new(axis, command, aim.Degrees, settled);
    }
}

internal enum DrivePhase { Off, Waiting, Interface, Active }
internal enum TorqueRoute { Vanilla, Observe, Rate }

// A short bridge between client reticle processing and server target delivery.
// Never accumulate or replay input. The native reticle supplies an absolute attitude.
internal sealed class AttitudeHandoff
{
    private Quaternion? native;
    private bool seeded;
    public bool Pending { get; private set; }
    public bool NeedsSeed => Pending && !seeded;

    public void Begin(bool owned, bool dryRun, string reason)
    {
        Pending = owned && !dryRun && Allows(reason);
        native = null;
        seeded = false;
    }

    public static bool Allows(string reason) =>
        reason is "Pilot disabled" or "Manual takeover" or "UI pause"
            or "Detector or target lost" or "No valid target" or "No selected target"
            or "Target changed" or "Selection changed" or "Gyro removed or tracking off";

    public Quaternion Seed(Quaternion current)
    {
        if (!NeedsSeed) throw new InvalidOperationException("Unexpected reticle seed");
        seeded = true;
        return current;
    }

    public void ObservePilot(Quaternion output)
    {
        if (Pending && seeded) native = output;
    }

    public Quaternion Resolve(Quaternion current, Quaternion received)
    {
        if (!Pending) return received;
        // A server step can precede the first client reticle update. Zero the
        // heading error for that solve while retaining native rate damping.
        if (native is not { } latest) return current;
        if (SameRotation(received, latest))
        {
            Pending = false;
            return received;
        }
        return latest;
    }

    private static bool SameRotation(Quaternion a, Quaternion b)
    {
        // Compare components directly to avoid rounding a small pilot delta away.
        float sign = a.X*b.X + a.Y*b.Y + a.Z*b.Z + a.W*b.W < 0 ? -1 : 1;
        return Math.Abs(a.X-sign*b.X) < 1e-5f && Math.Abs(a.Y-sign*b.Y) < 1e-5f &&
            Math.Abs(a.Z-sign*b.Z) < 1e-5f && Math.Abs(a.W-sign*b.W) < 1e-5f;
    }
}

internal static class SteeringSafety
{
    internal static bool Working(bool disabled, bool? functional, double torque) =>
        !disabled && functional != false && double.IsFinite(torque) && torque > 0;

    internal static bool Acquired(bool designated, Guid? ore, SignalState state, Vector3D? centre) =>
        designated && ore.HasValue && state == SignalState.Acquired &&
        centre is { } point && double.IsFinite(point.Length());

    internal static bool Apply(bool dryRun, DrivePhase phase, bool authorized) =>
        !dryRun && phase == DrivePhase.Active && authorized;
}

// Single-player pilot. Any positive control permission is for one simulation step only.
internal sealed class SteeringGate
{
    internal const double NeutralSeconds = .5;
    private double neutral;
    private bool needsValidation;
    public long? Owner { get; private set; }
    internal bool Pending { get; private set; }
    public DrivePhase Phase { get; private set; }
    public string Reason { get; private set; } = "Off";

    internal static bool Pilot(double pitch, double yaw, double left, double right, double deadband) =>
        !double.IsFinite(pitch+yaw+left+right) || Math.Abs(pitch) > deadband ||
        Math.Abs(yaw) > deadband || Math.Abs(left) > deadband || Math.Abs(right) > deadband;

    public bool Arm(long? id, bool eligible)
    {
        if (Owner != null || id == null || !eligible) return false;
        Owner = id;
        Hold(DrivePhase.Waiting);
        return true;
    }

    public void Hold(DrivePhase phase)
    {
        Pending = false;
        if (Owner == null) return;
        Phase = phase;
        neutral = 0;
        needsValidation = true;
    }

    public void Stop(string reason)
    {
        Pending = false;
        Owner = null;
        Phase = DrivePhase.Off;
        Reason = reason;
        neutral = 0;
        needsValidation = true;
    }

    public bool Tick(string? failure, bool manual, bool blocked, bool revalidated, double dt)
    {
        Pending = false;
        if (Owner == null) return false;
        if (failure != null || !(dt > 0 && dt <= .1))
        {
            Stop(failure ?? "Invalid step");
            return false;
        }
        if (manual) { Stop("Manual takeover"); return false; }
        if (blocked)
        {
            Hold(DrivePhase.Interface);
            return false;
        }
        neutral += dt;
        if (neutral + 1e-10 < NeutralSeconds || (needsValidation && !revalidated))
        {
            Phase = DrivePhase.Waiting;
            return false;
        }
        needsValidation = false;
        Phase = DrivePhase.Active;
        Pending = true;
        return true;
    }

    // An unrelated job cannot spend this grid's authorization. Consume before
    // entering the solver, which may itself pass through our angular prefix.
    internal TorqueRoute Consume(bool sameGrid, bool sameScene, bool dryRun, bool authorized)
    {
        if (!Pending || !sameGrid || !sameScene) return TorqueRoute.Vanilla;
        Pending = false;
        if (!authorized || Owner == null || Phase != DrivePhase.Active) return TorqueRoute.Vanilla;
        return dryRun ? TorqueRoute.Observe : TorqueRoute.Rate;
    }
}
