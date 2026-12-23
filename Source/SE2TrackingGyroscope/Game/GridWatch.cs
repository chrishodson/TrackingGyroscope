using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.DCS.Components;
using SE2Core;
using Changes = Keen.Game2.Simulation.WorldObjects.CubeGrids.CubeGridComponent.BlocksChangedSignal;
using Splits = Keen.Game2.Simulation.WorldObjects.CubeGrids.CubeGridComponent.SplitGridSpawnedSignal;

namespace SE2TrackingGyroscope.Game;

// Subscribe and release on the server thread. Callbacks revoke authority only.
// Removing a listener inside the signal dispatch could invalidate its enumeration.
internal sealed class GridWatch(Session world, Entity grid, long owner) : IDisposable
{
    private bool changes, splits, removal, disposed;

    internal static void Check(Feature f)
    {
        foreach (var signal in new[] { typeof(Changes), typeof(Splits) })
        {
            f.NeedMethod(signal, "Subscribe");
            f.NeedMethod(signal, "Unsubscribe");
        }
        f.NeedField(typeof(CubeGridComponent.BlocksChangedArgs), "AddedBlocks");
    }

    internal void Start()
    {
        world.OnBeforeEntityRemovedFromScene.Add(grid, Removed);
        removal = true;
        Changes.Subscribe(grid, Changed);
        changes = true;
        Splits.Subscribe(grid, Split);
        splits = true;
    }

    private void Removed(Entity sender)
    {
        removal = false; // SE2 already detached this event partition.
        try { Revoke(sender, "Grid removed"); }
        finally { Dispose(); }
    }

    private void Changed(Entity sender, CubeGridComponent.BlocksChangedArgs blocks) =>
        Revoke(sender, GridCoordinator.TopologyChange(false, blocks.AddedBlocks.Count));

    private void Split(Entity sender, Entity child) =>
        Revoke(sender, GridCoordinator.TopologyChange(true, 0));

    private void Revoke(Entity sender, string? reason)
    {
        if (!disposed && reason != null && sender == grid &&
            SteeringDrive.ControlOn(world.Scene, grid.DEntity).Owner == owner)
            SteeringDrive.Stop(reason, owner);
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        try { if (removal) world.OnBeforeEntityRemovedFromScene.Remove(grid, Removed); }
        catch (Exception e) { Log.Write($"Grid removal listener cleanup failed: {e.Message}"); }
        try { if (splits) Splits.Unsubscribe(grid, Split); }
        catch (Exception e) { Log.Write($"Grid split listener cleanup failed: {e.Message}"); }
        try { if (changes) Changes.Unsubscribe(grid, Changed); }
        catch (Exception e) { Log.Write($"Grid change listener cleanup failed: {e.Message}"); }
    }
}
