using Keen.VRage.Core;
using Keen.VRage.Library.Mathematics;

namespace SE2TrackingGyroscope.Game;

internal readonly record struct MountedPose(Vector3D Position, Vector3 Forward, Vector3 Mount)
{
    public static MountedPose From(RelativeTransform block, WorldTransform grid)
    {
        var world = block * grid;
        return new(world.Position, WorldTransform.TransformDirection(Vector3.Forward, world),
            RelativeTransform.TransformDirection(Vector3.Forward, block));
    }
}
