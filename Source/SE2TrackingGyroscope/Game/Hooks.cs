using System.Runtime.CompilerServices;
using Avalonia.Threading;
using Keen.Game2.Client.UI.TerminalScreen.ControlPanel;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.Movement;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Data;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.DCS.Components;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Multiplayer.SecureIds;
using SE2Core;

namespace SE2TrackingGyroscope.Game;

[FeatureDeclarations]
internal static class Hooks
{
    private static Feature main = null!;
    private static volatile Session? server;
    private static Request? pending;
    private static readonly ConditionalWeakTable<Session, Designations<Entity>> BySession = new();

    // The UI can request an inspection or an explicit state change. Only the
    // corresponding server update may dereference the terminal's secure IDs.
    internal sealed record Request(Session World, EntityId Accessor, EntityId Block,
        bool? Desired, long? ExpectedIdentity);
    internal sealed record Reading(long Identity, bool Designated, string Cell,
        Vector3D Position, Vector3 Forward, Vector3 Mount);

    public static void Declare()
    {
        main = Feature.Define("TrackingGyroscope", f =>
        {
            f.Postfix(typeof(ControlPanelViewModel), "OnEnter", typeof(Hooks), nameof(Enter));
            f.Postfix(typeof(ControlPanelViewModel), "OnExit", typeof(Hooks), nameof(Leave));
            f.Postfix(typeof(ControlPanelViewModel), "OnClose", typeof(Hooks), nameof(Leave));
            f.Postfix(typeof(Session), "Update", typeof(Hooks), nameof(AfterUpdate), args: [typeof(bool)]);
        });
    }

    public static void Tick() => server = main.On && Sessions.Client != null ? Sessions.Server : null;
    internal static Session? Server => main.On ? server : null;
    internal static void Submit(Request? request) => Interlocked.Exchange(ref pending, request);
    private static void Enter(ControlPanelViewModel __instance) =>
        main.Run(() => GyroInspector.Open(__instance));
    private static void Leave(ControlPanelViewModel __instance) =>
        main.Run(() => GyroInspector.Close(__instance));

    private static void AfterUpdate(Session __instance)
    {
        var request = Volatile.Read(ref pending);
        if (request == null || !ReferenceEquals(request.World, __instance) ||
            !ReferenceEquals(Interlocked.CompareExchange(ref pending, null, request), request))
            return;

        var result = main.Run(() => Inspect(request), null);
        Dispatcher.UIThread.Post(() => main.Run(() => GyroInspector.Receive(request, result)));
    }

    private static Reading? Inspect(Request request)
    {
        if (!ReferenceEquals(request.World, Server)) return null;
        var ids = request.World.SessionComponents.Components
            .OfType<SinglePlayerSecureEntityIdsSessionComponent>().FirstOrDefault();
        var entity = ids?.TryGetEntity(request.Block, null);
        var block = entity?.TryGet<CubeBlockComponent>();
        if (entity == null || block == null || entity.TryGet<GyroscopeComponent>() == null) return null;
        var origin = ids?.TryGetEntity(request.Accessor, null)?.TryGet<CubeBlockComponent>();
        if (origin == null || block.Grid == null || !ReferenceEquals(origin.Grid, block.Grid)) return null;

        var local = block.Data.Get<RelativeTransform>();
        var pose = MountedPose.From(local, block.Grid.Data.GetWorldTransform());
        var cell = block.AABB.Min;
        var state = BySession.GetOrCreateValue(request.World);
        var entry = state.Find(entity);
        if (entry == null)
        {
            request.World.OnBeforeEntityRemovedFromScene.Add(entity, state.Remove);
            entry = state.Observe(entity);
            Log.Write($"Gyro #{entry.Id} cell {cell}, position {pose.Position}, mounted {pose.Mount}, world forward {pose.Forward}");
        }
        if (request.Desired is bool desired && state.Set(entity, request.ExpectedIdentity, desired))
            Log.Write($"Gyro #{entry.Id} designation={desired}, world forward {pose.Forward}. Tracking OFF.");
        return new(entry.Id, entry.Designated, $"{cell.X}, {cell.Y}, {cell.Z}", pose.Position, pose.Forward, pose.Mount);
    }
}
