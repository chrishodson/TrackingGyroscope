using Keen.VRage.Library.Mathematics;

namespace SE2TrackingGyroscope;

internal enum SignalState { Searching, Acquired, Lost, NoDetector, Offline, Unavailable }

internal readonly record struct TargetFeedback(SignalState State, Vector3D? Centre, Alignment? Aim)
{
    public static TargetFeedback Resolve(SignalState state, Vector3D position, Vector3D forward, Vector3D? centre,
        bool? poweredAlignment = null)
    {
        if (state != SignalState.Acquired) return new(state, null, null);
        if (Alignment.Measure(position, forward, centre) is not { } result)
            return new(SignalState.Lost, null, null);
        if (poweredAlignment == true) result = result with { Band = AlignmentBand.Aligned };
        else if (poweredAlignment == false && result.Band == AlignmentBand.Aligned)
            result = result with { Band = AlignmentBand.Fine };
        return new(state, centre, result);
    }

    public string Status => State switch
    {
        SignalState.NoDetector => "No detector",
        SignalState.Offline => "Detector offline",
        SignalState.Unavailable => "Access unavailable",
        SignalState.Lost => "Target lost",
        SignalState.Acquired => Aim?.Band switch
        {
            AlignmentBand.Aligned => "Aligned",
            AlignmentBand.Fine => "Target acquired · Fine alignment",
            AlignmentBand.Approaching => "Target acquired · Approaching alignment",
            _ => "Target acquired · Misaligned"
        },
        _ => "Searching"
    };

    public string Values => Aim is { } a ? $"{a.Metres:N1} m   ·   {a.Degrees:F2}°" : "";
}

internal readonly record struct Cue(double X, double Y, bool Edge, double Dx, double Dy);

// SE2 uses a row-vector perspective matrix. A direction at infinity has w=0
// before projection. A world position uses w=1 and includes camera translation.
internal static class HudProjection
{
    public static Cue? Project(in MatrixD m, Vector3D p, bool direction, double width, double height)
    {
        double x = p.X*m.M11 + p.Y*m.M21 + p.Z*m.M31 + (direction ? 0 : m.M41);
        double y = -(p.X*m.M12 + p.Y*m.M22 + p.Z*m.M32 + (direction ? 0 : m.M42));
        double w = p.X*m.M14 + p.Y*m.M24 + p.Z*m.M34 + (direction ? 0 : m.M44);
        if (!double.IsFinite(x+y+w+width+height) || width < 80 || height < 80 ||
            Math.Max(Math.Max(Math.Abs(x), Math.Abs(y)), Math.Abs(w)) < 1e-10) return null;
        double cx = width * .5, cy = height * .5;
        double inset = Math.Clamp(Math.Min(width, height) * .045, 24, 54);
        x *= cx;
        y *= cy;
        double extent = Math.Max(Math.Abs(x) / (cx-inset), Math.Abs(y) / (cy-inset));
        if (w > 0 && extent <= w) return new(cx+x/w, cy+y/w, false, 0, 0);
        // Never divide by negative w. Directly behind has no unique turn direction.
        if (extent < 1e-8 * Math.Abs(w)) { x = 0; y = 1; extent = 1 / (cy-inset); }
        double norm = Math.Sqrt(x*x+y*y);
        if (!double.IsFinite(norm) || norm <= 0 || extent <= 0) return null;
        return new(cx+x/extent, cy+y/extent, true, x/norm, y/norm);
    }
}

internal static class HudVisibility
{
    internal static bool Eligible(bool sameGrid, bool designated, bool requested, bool enabled) =>
        sameGrid && designated && requested && enabled;
    internal static bool Current(bool seated, bool session, long ageMs) =>
        seated && session && ageMs is >= 0 and <= 500;
}
