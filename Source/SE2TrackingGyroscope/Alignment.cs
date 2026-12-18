using Keen.VRage.Library.Mathematics;

namespace SE2TrackingGyroscope;

internal enum AlignmentBand { Misaligned, Approaching, Fine, Aligned }

internal readonly record struct AlignmentLimits(double Coarse, double Fine, double Aligned)
{
    public static readonly AlignmentLimits Default = new(10, 2, .5);
    public AlignmentBand Classify(double degrees) =>
        degrees > Coarse ? AlignmentBand.Misaligned : degrees > Fine ? AlignmentBand.Approaching :
        degrees >= Aligned ? AlignmentBand.Fine : AlignmentBand.Aligned;
}

// No camera dependency. The cross product is intentionally not a unit rotation axis
// at either pole. A future controller must choose its own antiparallel turn axis.
internal readonly record struct Alignment(Vector3D Direction, double Metres, double Degrees, AlignmentBand Band)
{
    public static Alignment? Measure(Vector3D origin, Vector3D forward, Vector3D? target,
        AlignmentLimits? limits = null)
    {
        if (target is not { } point) return null;
        var delta = point - origin;
        double length = forward.Length(), distance = delta.Length();
        if (!double.IsFinite(length) || length < 1e-9 ||
            !double.IsFinite(distance) || distance < 1e-6) return null;
        var f = forward / length;
        var t = delta / distance;
        var cross = Vector3D.Cross(f, t);
        var dot = Math.Clamp(Vector3D.Dot(f, t), -1d, 1d);
        double degrees = Math.Atan2(cross.Length(), dot) * (180d / Math.PI);
        return new(t, distance, degrees, (limits ?? AlignmentLimits.Default).Classify(degrees));
    }
}
