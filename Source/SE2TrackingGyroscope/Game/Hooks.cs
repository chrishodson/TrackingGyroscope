using System.Runtime.CompilerServices;
using Avalonia.Threading;
using Keen.Game2.Client.UI.TerminalScreen;
using Keen.Game2.Client.UI.TerminalScreen.ControlPanel;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.Movement;
using Keen.VRage.Core;
using Keen.VRage.Core.Platform;
using Keen.VRage.UI.Screens;
using Keen.VRage.Core.Game.Data;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.DCS.Components;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Multiplayer.SecureIds;
using SE2Core;
using Keen.Game2.Client.GameSystems.PlayerControl.PlayerInput.InputHandlers;
using Keen.Game2.Client.UI.InGame;
using Keen.VRage.Input;
using Keen.VRage.Library.Utils;

namespace SE2TrackingGyroscope.Game;

[FeatureDeclarations]
internal static partial class Hooks
{
    private static Feature main = null!;
    private static volatile Session? server;
    private static Request? pending;
    private static readonly ConditionalWeakTable<Session, Designations<Entity>> BySession = new();

    // The UI can request an inspection or an explicit state change. Only the
    // corresponding server update may dereference the terminal's secure IDs.
    internal sealed record Request(Session World, EntityId Accessor, EntityId Block,
        bool? Desired, long? ExpectedIdentity, bool? Hud = null, long? ArmEpoch = null);
    internal sealed record Reading(long Identity, bool Designated, string Cell,
        Vector3D Position, Vector3 Forward, Vector3 Mount, Guid? Target, TargetFeedback Feedback,
        bool ShowHud, string Coverage, string Steering, bool Armed, long? StandbyFor);

    public static void Declare()
    {
        main = Feature.Define("TrackingGyroscope", f =>
        {
            f.Postfix(typeof(ControlPanelViewModel), "OnEnter", typeof(Hooks), nameof(Enter));
            f.Postfix(typeof(ControlPanelViewModel), "OnExit", typeof(Hooks), nameof(Leave));
            f.Postfix(typeof(ControlPanelViewModel), "OnClose", typeof(Hooks), nameof(Leave));
            f.Postfix(typeof(Session), "Update", typeof(Hooks), nameof(AfterUpdate), args: [typeof(bool)]);
        });
        selector = Feature.Define("OreSelector", f =>
        {
            f.Prefix(typeof(TerminalScreenViewModel), "OnCloseRequested", typeof(Hooks), nameof(TerminalClose), args: []);
            OreWheel.LowerScreens = f.NeedProperty(typeof(ScreenViewModel), "AllowsInputFromLowerScreens");
            OreWheel.InputBelow = f.NeedProperty(typeof(ScreenViewModel), "AllowsInputBelowUI");
            f.Postfix(typeof(CockpitInputHandlerComponent), "Activate", typeof(Hooks), nameof(Seated));
            f.Postfix(typeof(CockpitInputHandlerComponent), "Deactivate", typeof(Hooks), nameof(Unseated));
        }, main);
        DeclareDetection();
        DeclareFeedback();
        SteeringDrive.Declare(feedback);
        SteeringDrive.DeclareTrace();
        SteeringDrive.DeclarePilotTrace();
    }

    private static bool TerminalClose(TerminalScreenViewModel __instance) =>
        !OreWheel.ConsumeTerminalClose(__instance);

    private static volatile bool stopping;
    internal static void Shutdown()
    {
        stopping = true;
        StopSteering("Shutdown");
        SteeringDrive.LeaveSeat();
        ClearFeedback();
        var previous = server;
        server = null;
        pilotIdentity = null;
        Submit(null);
        wheelQueue.Clear();
        if (input != null) input.OnBeforeProcessInput -= Keys;
        input = null;
        cockpit = null;
        ui = null;
        platform = null;
        DetachDetection(previous);
    }

    private static string? lastWait;
    public static void Tick()
    {
        if (stopping) return;
        var nextServer = main.On && Sessions.Client != null ? Sessions.Server : null;
        if (server != nextServer)
        {
            ClearFeedback();
            StopSteering("Session changed");
            SteeringDrive.LeaveSeat();
            DetachDetection(server);
            pilotIdentity = null;
            Submit(null);
        }
        if (server != nextServer || (!selector.On && input != null))
        {
            if (!wheelQueue.IsEmpty) Trace($"Dropping {wheelQueue.Count} pending requests: session or feature changed");
            wheelQueue.Clear();
            if (server != null) cockpit = null;
            if (input != null) input.OnBeforeProcessInput -= Keys;
            input = null;
            ui = null;
            wasDown = false;
            Dispatcher.UIThread.Post(OreWheel.Cancel);
        }
        server = nextServer;
        selector.Run(() =>
        {
            // The update queue can run during EngineBuilder.BuildOne, before Engine is assigned.
            // Re-evaluate on each 1 Hz tick, including after a session change.
            var engine = SingletonManager.TryGet<VRageCore>(out var core) ? core.Engine : null;
            platform = engine?.Components.OfType<IPlatformWindows>().FirstOrDefault()?.Window;
            ui = platform == null || server == null ? null :
                Sessions.Client?.SessionComponents?.Components.OfType<SessionInGameUISessionComponent>().FirstOrDefault();
            InputDeviceManager? next = null;
            if (ui != null) SingletonManager.TryGet<InputDeviceManager>(out next);
            var waitingFor = engine == null ? "engine" : platform == null ? "window" :
                server == null ? "session" : ui == null ? "UI" : next == null ? "input" : null;
            if (waitingFor != lastWait)
            {
                lastWait = waitingFor;
                Trace(waitingFor == null ? "Selector dependencies ready" : $"Waiting for {waitingFor}");
            }
            if (input == next) return;
            if (input != null) input.OnBeforeProcessInput -= Keys;
            input = next;
            if (input != null)
            {
                input.OnBeforeProcessInput += Keys;
                Trace($"Shortcut subscribed: steering={SteeringLabel}, keyboard={input.Keyboard != null}, gameWindow={platform != null}, ui={ui != null}");
            }
        });
    }
    internal static Session? Server => !stopping && main.On ? server : null;
    internal static void Submit(Request? request) => Interlocked.Exchange(ref pending, request);
    private static void Enter(ControlPanelViewModel __instance) =>
        main.Run(() => GyroInspector.Open(__instance));
    private static void Leave(ControlPanelViewModel __instance) =>
        main.Run(() => GyroInspector.Close(__instance));

    private static void AfterUpdate(Session __instance)
    {
        if (ReferenceEquals(__instance, server)) SteeringDrive.EndTraceTick();
        if (ReferenceEquals(__instance, Sessions.Client)) SteeringDrive.EndPilotTick();
        if (stopping || __instance.IsUnloading)
        {
            EndDetection(__instance);
            return;
        }
        if (!wheelQueue.IsEmpty && ReferenceEquals(__instance, Server))
            selector.Run(() => ProcessWheel(__instance));
        UpdateDetection(__instance);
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
            var world = request.World;
            world.OnBeforeEntityRemovedFromScene.Add(entity, removed =>
            {
                var old = state.Find(removed);
                state.Remove(removed);
                if (old != null) DropGyro(world, old.Id);
            });
            entry = state.Observe(entity);
            Log.Write($"Gyro #{entry.Id} cell {cell}, position {pose.Position}, mounted {pose.Mount}, world forward {pose.Forward}");
        }
        if (request.Desired is bool desired && state.Set(entity, request.ExpectedIdentity, desired))
        {
            if (!desired) DropGyro(request.World, entry.Id);
            Trace($"Designation gyro #{entry.Id}: secure block and accessor resolved, sameGrid=True, AdvancedUse not evaluated by designation");
            Log.Write($"Gyro #{entry.Id} designation={desired}, world forward {pose.Forward}. Tracking OFF.");
        }
        if (request.Hud is bool show && state.SetHud(entity, request.ExpectedIdentity, show))
            Log.Write($"Gyro #{entry.Id} Show Tracking HUD={show}");
        if (request.ArmEpoch is long epoch && request.ExpectedIdentity == entry.Id && entry.Designated)
        {
            try
            {
                if (Detectors.TryGetValue(request.World, out var service))
                    service.EngagePilot(state, pilotIdentity, entry.Id, epoch);
                else SteeringDrive.Reject("Select an acquired ore");
            }
            catch (Exception ex) { SteeringDrive.Fault(ex); }
        }
        var info = TargetFeedback.Resolve(live.On ? entry.Signal : SignalState.Unavailable,
            pose.Position, (Vector3D)pose.Forward, entry.Centre, SteeringDrive.PoweredAlignment(entry.Id));
        var control = SteeringDrive.ControlOn(request.World.Scene, block.Grid.Entity.DEntity);
        var standby = control.Standby(entry.Id, entry.Designated);
        var status = !entry.Designated ? "Steering OFF" : standby ? $"Standby · gyro #{control.Owner} controls" :
            control.Owner == entry.Id ? $"Controller · {SteeringDrive.Status(entry.Id)}" :
            SteeringDrive.Owner == null ? SteeringDrive.Status(entry.Id) : "Steering OFF";
        return new(entry.Id, entry.Designated, $"{cell.X}, {cell.Y}, {cell.Z}", pose.Position,
            pose.Forward, pose.Mount, entry.Target, info, entry.ShowHud, live.On ? entry.Coverage : "",
            status, control.Owner == entry.Id, standby ? control.Owner : null);
    }
}
