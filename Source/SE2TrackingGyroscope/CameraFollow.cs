using Keen.VRage.Library.Mathematics;

namespace SE2TrackingGyroscope;

// Transport the existing world-space target with the grid. The native reticle
// still owns cockpit-relative rotation, player offsets and the input delta.
internal sealed class CameraFollow
{
    private Quaternion? previousGrid;

    internal static bool Supported(bool observingSeat, int? mode, bool? thirdPersonInside, bool operable) =>
        observingSeat && mode == 0 && thirdPersonInside == false && operable;

    internal void Reset() => previousGrid = null;

    internal Quaternion? Step(Quaternion grid, Quaternion target, bool liveOwner,
        bool supportedView, bool freeLook)
    {
        if (!liveOwner || !supportedView || !Valid(grid) || !Valid(target))
        {
            Reset();
            return null;
        }

        // During free look the camera moves independently. Retain the last
        // reference so the follow direction catches up only after look-around.
        var previous = previousGrid;
        if (!previous.HasValue) previousGrid = grid;
        if (freeLook || previous == null) return null;
        previousGrid = grid;
        if (grid.Equals(previous.Value)) return null;

        var delta = grid * Quaternion.Inverse(previous.Value);
        var moved = Quaternion.Normalize(delta * target);
        return Valid(moved) ? moved : null;
    }

    private static bool Valid(Quaternion q) => q.LengthSquared() is > .999f and < 1.001f;
}
