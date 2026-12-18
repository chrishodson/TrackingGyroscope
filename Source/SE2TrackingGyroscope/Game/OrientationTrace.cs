using Keen.VRage.Core;
using Keen.VRage.Library.Mathematics;

namespace SE2TrackingGyroscope.Game;

// Temporary 0.0.5a diagnostics only. Never use these axes to drive aim.
internal readonly record struct CockpitBasis(Vector3D Forward, Vector3D Up, Vector3D Right)
{
    public static CockpitBasis From(RelativeTransform seat, WorldTransform grid)
    {
        var world = seat * grid;
        return new((Vector3D)WorldTransform.TransformDirection(Vector3.Forward, world),
            (Vector3D)WorldTransform.TransformDirection(Vector3.Up, world),
            (Vector3D)WorldTransform.TransformDirection(Vector3.Right, world));
    }

    public Vector3D Components(Vector3D gyro) => new(Vector3D.Dot(gyro, Forward),
        Vector3D.Dot(gyro, Up), Vector3D.Dot(gyro, Right));

    public string Describe(Vector3D gyro)
    {
        var c = Components(gyro);
        double length = c.Length();
        if (!double.IsFinite(length) || length < 1e-9) return "Unavailable";
        c /= length;
        // Allow round-off on orthogonal mounts without rounding angled blocks to a face.
        const double face = 0.999999;
        if (Math.Abs(c.X) >= face) return c.X > 0 ? "Forward" : "Backward";
        if (Math.Abs(c.Y) >= face) return c.Y > 0 ? "Up" : "Down";
        if (Math.Abs(c.Z) >= face) return c.Z > 0 ? "Right" : "Left";
        return "Oblique";
    }
}

// Continuous pose and pixel changes deliberately do not trigger logging.
internal readonly record struct OrientationState(long Gyro, Vector3I Seat, Guid Material,
    string Relative, bool? Edge, SignalState Signal, AlignmentBand? Band, double Width, double Height);

internal sealed class OrientationTrace
{
    private OrientationState? last;
    private long next;

    public bool Changed(in OrientationState state, long now)
    {
        if (last == state || now < next) return false;
        last = state;
        next = now + 500;
        return true;
    }
}
