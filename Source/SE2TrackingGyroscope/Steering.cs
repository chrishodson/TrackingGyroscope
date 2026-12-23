using Keen.VRage.Library.Mathematics;

namespace SE2TrackingGyroscope;

internal enum ImpulseRoute { Vanilla, Angular, Discard }

// One server update contains one scene tick. A cancelled solve must still be
// recognized until its application job runs, or vanilla would apply it instead.
internal sealed class ImpulseWindow<TScene, TGrid> where TScene : class where TGrid : struct
{
    internal TScene? World { get; private set; }
    internal TGrid Grid { get; private set; }
    internal bool Pending { get; private set; }
    private bool cancelled;

    internal void Begin(TScene world)
    {
        End();
        World = world;
    }

    internal bool CanSolve(TScene? world) => World != null && ReferenceEquals(world, World) && !Pending;

    internal static bool SameStorage<T>(in T current, in T argument) where T : unmanaged =>
        !System.Runtime.CompilerServices.Unsafe.IsNullRef(in current) &&
        System.Runtime.CompilerServices.Unsafe.AreSame(in current, in argument);

    internal void Queue(TGrid grid)
    {
        Grid = grid;
        Pending = true;
    }

    internal void Cancel() => cancelled |= Pending;

    internal ImpulseRoute Consume(bool exactGrid, bool authorized)
    {
        if (!Pending || !exactGrid) return ImpulseRoute.Vanilla;
        Pending = false;
        return authorized && !cancelled ? ImpulseRoute.Angular : ImpulseRoute.Discard;
    }

    internal void End()
    {
        World = null;
        Grid = default;
        Pending = cancelled = false;
    }
}

internal enum PilotDecision { None, Digital, Immediate, Accumulated }

// Samples are native cockpit inputs, never a grid rotation or camera delta.
internal sealed class PilotIntent
{
    internal const int Window = 6;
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

    public PilotDecision Evaluate(long tick, bool consumer, bool digitalLook, bool freeLook,
        bool focused, double p, double y, double left, double right, double deadband, double scale = 1)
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
        p *= scale;
        y *= scale;
        if (SteeringGate.Pilot(p,y,left,right,deadband))
        {
            Reset();
            return PilotDecision.Immediate;
        }
        // Only the native rotation consumer integrates motion. Dispatch may
        // update more than once per tick or repeat a held value without events.
        if (!consumer || !focused || tick == lastTick) return PilotDecision.None;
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
    internal const double EntryDegrees = .25, ExitDegrees = .5, HoldSeconds = .25;
    private const double MaxEntrySwing = .25 * Rad;
    internal double QualifiedSeconds { get; private set; }
    internal double SwingRate { get; private set; }
    internal double CorrectionRate { get; private set; }
    internal void MissedSample()
    {
        if (!settled) QualifiedSeconds = 0;
    }
    internal bool Settled => settled;
    private Vector3D priorAxis;

    public void Reset()
    {
        settled = false;
        QualifiedSeconds = SwingRate = CorrectionRate = 0;
        priorAxis = default;
    }

    internal RotationPlan? Step(Vector3D origin, Vector3D forward, Vector3D up, Vector3D? target,
        Vector3D velocity, double acceleration, double dt)
    {
        var measure = Alignment.Measure(origin, forward, target);
        if (measure is not { } aim || !(dt > 0 && dt <= .1) ||
            !double.IsFinite(velocity.Length()) || !double.IsFinite(acceleration) || acceleration <= 0)
        {
            Reset();
            return null;
        }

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

        double a = Math.Min(MaxAccel, acceleration);
        var spin = f * Vector3D.Dot(velocity, f);
        var swing = velocity - spin;
        SwingRate = swing.Length();
        if (settled && aim.Degrees >= ExitDegrees) settled = false;
        if (!settled)
        {
            double stoppingTravel = SwingRate * (2 * dt + SwingRate / (2 * a));
            bool qualifies = aim.Degrees < EntryDegrees && SwingRate <= MaxEntrySwing &&
                stoppingTravel < (ExitDegrees - aim.Degrees) * Rad;
            QualifiedSeconds = qualifies ? QualifiedSeconds + dt : 0;
            settled = QualifiedSeconds + 1e-9 >= HoldSeconds;
        }
        // Budget two simulation steps of travel toward the target before braking.
        // Roll and motion away from the target do not spend this distance.
        double closing = Math.Max(0, Vector3D.Dot(velocity, axis));
        double remaining = Math.Max(0, aim.Degrees * Rad - 2 * dt * closing);
        CorrectionRate = settled ? 0 : Math.Min(MaxRate, Math.Min(2.2 * remaining,
            Math.Sqrt(1.2 * a * remaining)));
        var delta = axis * CorrectionRate - swing;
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
          or "Target changed" or "Selection changed" or "Gyro removed or tracking off" or "Gyro offline"
          or "Grid expanded";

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
    internal static bool Expired(long now, long issuedAt) => now < issuedAt || now - issuedAt > 150;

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

    internal bool CanRelease(long? only) => Owner.HasValue && (!only.HasValue || Owner == only);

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
