using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using Avalonia.Threading;
using Keen.Game2.Client.GameSystems.PlayerControl.PlayerInput.InputHandlers;
using Keen.Game2.Client.UI.InGame;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.Movement;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.Pilotable;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.Core.Input;
using Keen.VRage.Core.Platform;
using Keen.VRage.DCS.Components;
using Keen.VRage.Input;
using Keen.VRage.Multiplayer.SecureIds;
using SE2Core;

namespace SE2TrackingGyroscope.Game;

internal static partial class Hooks
{
    private static Feature selector = null!;
    private static volatile SessionInGameUISessionComponent? ui;
    private static InputDeviceManager? input;
    private static volatile CockpitInputHandlerComponent? cockpit;
    private static bool wasDown;
    private static volatile IPlatformWindow? platform;
    internal static IPlatformWindow? GameWindow => platform;
    internal static void Trace(string message) => Log.Write($"[Wheel 005] {message}");

    private static class Binding
    {
        internal static readonly DigitalInput Steer = PluginKeys.Get("enableSteering", "Keyboard::NumpadDecimal");
        internal static readonly DigitalInput Select = PluginKeys.Get("selectTarget", "Keyboard::Numpad0");
        internal static readonly string SteeringLabel = PluginKeys.Label("enableSteering", "Keyboard::NumpadDecimal");
    }

    internal sealed record Access(Session World, Request? Terminal, long? Block, object? Seat, bool Hold);
    internal sealed record Recipient(long Id, string Cell, Guid? Target);
    private sealed record Work(Access Access, long? Id, TargetChoice? Choice, long Started);
    private static readonly ConcurrentQueue<Work> wheelQueue = new();
    // Native exclusive screens may suspend the client input handler. Bind the
    // request to the actual seat and pilot on the server before showing it.
    private sealed record SeatBinding(Entity Seat, Entity Pilot);
    private static readonly ConditionalWeakTable<Access, SeatBinding> Occupancy = new();
    internal static bool Available => selector.On && ui != null && Server != null;

    private static void Seated(CockpitInputHandlerComponent __instance)
    {
        cockpit = __instance;
        SteeringDrive.Seated(__instance);
    }
    private static void Unseated(CockpitInputHandlerComponent __instance)
    {
        if (ReferenceEquals(cockpit, __instance)) { cockpit = null; SteeringDrive.LeaveSeat(); SteeringDrive.Focus(false); ClearFeedback(); }
    }

    private static void Keys(InputDeviceManager devices)
    {
        if (stopping || !selector.On) return;
        try { ReadShortcut(devices); }
        catch (Exception ex)
        {
            StopSteering("Input error");
            devices.OnBeforeProcessInput -= Keys;
            Trace($"Shortcut monitoring stopped after input error: {ex}");
            Dispatcher.UIThread.Post(() => OreWheel.Cancel("input error"));
        }
    }

    private static void ReadShortcut(InputDeviceManager devices)
    {
        // Read only the configured shortcuts. Native CancelRadialMenu owns Escape.
        var keyboard = devices.Keyboard;
        bool steering = keyboard?.GetDigitalState(Binding.Steer) == true;
        bool edge = steeringEdges.Observe(steering);
        long id = steeringEdges.Current;
        if (edge) SteeringDrive.Edge(id, steering, keyboard != null);
        ReadSteeringKey(steering, id, edge);
        bool down = keyboard?.GetDigitalState(Binding.Select) == true;
        if (down == wasDown) return;
        wasDown = down;
        Dispatch("shortcut", () =>
        {
            OreWheel.LogFocus();
            if (keyboard == null) { OreWheel.Cancel("keyboard disconnected"); return; }
            if (!down) { OreWheel.Release(); return; }
            if (GyroInspector.TryShortcut()) return;
            if (cockpit != null && Server is { } world) Begin(new(world, null, null, cockpit, true));
            else Trace($"Rejected: no terminal selection or active cockpit, cockpit={cockpit != null}, server={Server != null}");
        });
    }

    private static void Dispatch(string stage, Action action)
    {
        Trace($"UI dispatch requested: {stage}");
        Dispatcher.UIThread.Post(() =>
        {
            Trace($"UI dispatch executed: {stage}, uiThread={Dispatcher.UIThread.CheckAccess()}, selector={selector.On}");
            if (!selector.On) { Trace("Rejected: selector disabled"); return; }
            selector.Run(action);
        });
    }

    internal static void Begin(Access access)
    {
        Trace($"Begin: terminal={access.Terminal != null}, gyro={access.Block}, hold={access.Hold}, feature={selector.On}, ui={ui != null}, server={Server != null}");
        if (!Available) { Trace("Rejected: selector, UI or server unavailable"); return; }
        if (!OreWheel.Reserve(access)) return;
        SteeringDrive.Focus(false);
        Trace("Eligible: queued server designation lookup");
        wheelQueue.Enqueue(new(access, null, null, Environment.TickCount64));
    }

    internal static void Commit(Access access, long id, TargetChoice choice) =>
        wheelQueue.Enqueue(new(access, id, choice, Environment.TickCount64));

    // Server thread. Re-resolve the exact same recipient on commit. A client
    // entity handle is never compared to a server entity handle.
    private static void ProcessWheel(Session world)
    {
        if (!wheelQueue.TryDequeue(out var work)) return;
        var access = work.Access;
        var age = Environment.TickCount64 - work.Started;
        Trace($"Server lookup: ageMs={age}, sameWorld={world == access.World}, commit={work.Choice != null}");
        if (world != access.World || age > 3000) { Trace("Rejected: stale session or request timeout"); return; }
        var state = BySession.GetOrCreateValue(world);
        var blocks = new List<Recipient>();
        int candidates = 0, designated = 0;
        foreach (var entity in Candidates(world, access, work.Choice != null))
        {
            candidates++;
            var entry = state.Find(entity);
            if (entry is not { Designated: true }) continue;
            designated++;
            if (access.Block != null && entry.Id != access.Block) continue;
            if (work.Choice != null)
            {
                if (work.Id != entry.Id) continue;
                var previous = entry.Target;
                if (state.Select(entity, entry.Id, work.Choice))
                {
                    if (previous != entry.Target) SteeringDrive.Stop("Selection changed", entry.Id);
                    if (entry.Target == null) DropGyro(world, entry.Id);
                    Log.Write($"Gyro #{entry.Id} target={entry.Target?.ToString() ?? "Off"}. {SteeringDrive.Status(entry.Id)}.");
                }
                else Trace($"Rejected: selection invalid for gyro #{entry.Id}");
                return;
            }
            var cell = entity.Get<CubeBlockComponent>().AABB.Min;
            blocks.Add(new(entry.Id, $"{cell.X}, {cell.Y}, {cell.Z}", entry.Target));
        }
        Trace($"Lookup result: sameGrid={candidates}, designated={designated}, eligible={blocks.Count}, requested={access.Block ?? work.Id}");
        if (work.Choice != null)
        {
            Log.Write("Target change rejected: recipient no longer eligible.");
            return;
        }
        var snapshot = blocks.OrderBy(b => b.Id).ToArray();
        Dispatch("open menu", () =>
        {
            if (ui != null && world == Server) OreWheel.Show(access, snapshot, ui);
            else Trace($"Rejected: ui={ui != null}, sameWorld={world == Server}");
        });
    }

    private static IEnumerable<Entity> Candidates(Session world, Access access, bool committing)
    {
        if (access.Terminal is { } request)
        {
            var ids = world.SessionComponents.Components.OfType<SinglePlayerSecureEntityIdsSessionComponent>().FirstOrDefault();
            var gyro = ids?.TryGetEntity(request.Block, null);
            var origin = ids?.TryGetEntity(request.Accessor, null)?.TryGet<CubeBlockComponent>();
            Trace($"Terminal resolve: ids={ids != null}, entity={gyro != null}, gyro={gyro?.TryGet<GyroscopeComponent>() != null}, originGrid={origin?.Grid != null}");
            if (origin?.Grid != null && gyro?.TryGet<GyroscopeComponent>() != null &&
                ReferenceEquals(gyro.TryGet<CubeBlockComponent>()?.Grid, origin.Grid))
                yield return gyro;
            yield break;
        }

        if (access.Seat == null || (!committing && !ReferenceEquals(access.Seat, cockpit)))
        { Trace("Rejected: active cockpit changed"); yield break; }
        // In single player, refuse ambiguity even between occupied cockpits.
        var seats = world.GetEntitiesOfType<SeatComponent>().Where(e =>
            e.TryGet<CockpitComponent>() != null && e.Get<SeatComponent>().Pilot != null).Take(2).ToArray();
        if (seats.Length != 1 || seats[0].TryGet<CubeBlockComponent>()?.Grid is not { } grid ||
            seats[0].Get<SeatComponent>().Pilot is not { } pilot)
        { Trace($"Rejected: occupied cockpit count={seats.Length} or missing pilot/grid"); yield break; }
        if (committing)
        {
            if (!Occupancy.TryGetValue(access, out var original) ||
                !ReferenceEquals(original.Seat, seats[0]) || !ReferenceEquals(original.Pilot, pilot))
            { Trace("Rejected: cockpit or pilot changed"); yield break; }
        }
        else Occupancy.Add(access, new(seats[0], pilot));
        foreach (var gyro in world.GetEntitiesOfType<GyroscopeComponent>())
            if (ReferenceEquals(gyro.TryGet<CubeBlockComponent>()?.Grid, grid)) yield return gyro;
    }
}
