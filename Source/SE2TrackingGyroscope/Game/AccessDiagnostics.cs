using System.Runtime.CompilerServices;
using Keen.Game2.Client.GameSystems.PlayerControl;
using Keen.Game2.Simulation.GameSystems.Identities;
using Keen.Game2.Simulation.GameSystems.Ownership;
using Keen.Game2.Simulation.GameSystems.Permissions;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.Detectors;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.Movement;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.Pilotable;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.DCS.Components;
using Keen.VRage.Library.Definitions;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Library.Utils;
using Keen.VRage.Multiplayer.SecureIds;
using SE2Core;

namespace SE2TrackingGyroscope.Game;

internal static partial class Hooks
{
    // Only value data crosses from the local controller to the server.
    internal sealed record LocalPilot(Session World, IdentityId? Id, bool Player, bool Controller,
        Vector3I? ControlCell, string? Failure, Keen.VRage.DCS.Accessors.DEntity ClientGrid = default);

    private static void ObservePlayer(Session client)
    {
        string stage = "client player";
        try
        {
            var players = client.SessionComponents?.Components.OfType<ClientPlayersSessionComponent>().FirstOrDefault();
            var id = players?.LocalPlayerIdentity;
            stage = "controlled grid";
            var controller = players?.LocalPlayerController;
            CubeBlockComponent? seat = null;
            controller?.TryGetTopControllableWithComponent<CubeBlockComponent>(out seat);
            Vector3I? cell = seat?.Grid == null ? null : seat.AABB.Min;
            if (FeedbackAvailable && cockpit != null && cell.HasValue)
            {
                CaptureCamera(controller);
                SteeringDrive.SampleView(controller, seat!);
            }
            var old = pilotIdentity;
            var grid = seat?.Grid?.Entity.DEntity ?? default;
            if (old == null || old.ClientGrid != grid || old.World != client || !Nullable.Equals(old.Id, id) ||
                old.Player != (players != null) || old.Controller != (controller != null) ||
                !Nullable.Equals(old.ControlCell, cell) || old.Failure != null)
                pilotIdentity = new(client, id, players != null, controller != null, cell, null, grid);
        }
        catch (Exception e)
        {
            string failure = $"{stage} {e.GetType().Name}";
            var old = pilotIdentity;
            if (old?.Failure != failure || old.World != client)
                pilotIdentity = new(client, null, false, false, null, failure);
        }
    }
}

internal sealed partial class OreDetection
{
    private sealed class LastAccess { public string? Message; }
    private readonly ConditionalWeakTable<Entity, LastAccess> lastAccess = new();

    private AccessResult CheckAccess(Entity entity, long? gyro, Hooks.LocalPilot? local,
        out CubeBlockComponent? block, out CubeBlockComponent? pilotSeat, Entity? requestedGrid = null)
    {
        block = null;
        pilotSeat = null;
        var facts = new AccessFacts();
        string stage = "simulation authority";
        AccessResult result;
        try
        {
            facts.ClientAttached = Sessions.Client != null;
            facts.ServerAttached = Sessions.Server != null;
            facts.SessionMapped = local != null && local.World == Sessions.Client && local.World != world;
            facts.ServerUpdate = world == Sessions.Server && world == Hooks.Server && !world.IsUnloading;
            facts.SceneThread = world.Scene.IsCurrentThreadDCS();
            var components = world.SessionComponents.Components;
            facts.SinglePlayerIds = components.OfType<SinglePlayerSecureEntityIdsSessionComponent>().Any();
            facts.PlayerComponent = local?.Player == true;
            facts.Controller = local?.Controller == true;
            facts.Error = local?.Failure;

            stage = "entity resolution";
            facts.EntityInScene = entity.Scene == world.Scene && world.IsEntityInScene(entity);
            if (facts.EntityInScene)
            {
                facts.ExpectedComponent = gyro.HasValue ? entity.TryGet<GyroscopeComponent>() != null :
                    entity.TryGet<OreDetectorBlockServerComponent>() != null;
                block = entity.TryGet<CubeBlockComponent>();
                facts.CubeBlock = block != null;
                facts.BlockPermissions = entity.TryGet<BlockPermissionsComponent>() != null;
                if (!facts.BlockPermissions)
                    facts.Vanilla = AccessFacts.KnownVanilla(entity.GetComposition().Guid, gyro.HasValue);
            }
            var grid = block?.Grid?.Entity;
            facts.Grid = grid != null && grid.Scene == world.Scene && world.IsEntityInScene(grid);
            // A validated gyro anchors the request. Detectors must match that exact grid.
            facts.SameGrid = facts.Grid && (gyro.HasValue || ReferenceEquals(grid, requestedGrid));
            stage = "grid ownership";
            var ownership = facts.Grid ? grid!.TryGet<OwnershipComponent>() : null;
            facts.GridOwnership = ownership != null;
            facts.OwnerValid = ownership?.Owner.IsValid() == true;
            var permissions = components.OfType<PermissionsSessionComponent>().FirstOrDefault();
            facts.PermissionService = permissions != null;
            stage = "AdvancedUse configuration";
            var config = Singleton<DefinitionManager>.Instance.GetConfiguration<PermissionsConfiguration>();
            facts.UseConfiguration = config != null;
            stage = "controlled grid comparison";
            if (local?.ControlCell is { } cell)
            {
                // Correlation only. A seat cell is never proof of access.
                var seats = world.GetEntitiesOfType<SeatComponent>().Where(e =>
                    e.Get<SeatComponent>().Pilot != null && e.TryGet<CockpitComponent>() != null).Take(2).ToArray();
                var occupied = seats.Length == 1 ? seats[0].TryGet<CubeBlockComponent>() : null;
                if (occupied?.Grid != null && occupied.AABB.Min == cell && occupied.Grid.Entity == grid)
                    pilotSeat = occupied;
                facts.ControlledGrid = occupied?.Grid == null || occupied.AABB.Min != cell ? "unconfirmed" :
                    occupied.Grid.Entity == grid ? "same (occupied cockpit)" : "different (occupied cockpit)";
            }
            else if (facts.Controller) facts.ControlledGrid = "no controlled block";

            stage = "identity service";
            var identities = components.OfType<IdentitiesSessionComponent>().FirstOrDefault();
            facts.IdentityService = identities != null;
            var identity = local?.Id ?? default;
            facts.IdentityValid = identity.IsValid();
            if (identities != null && facts.IdentityValid && facts.SessionMapped)
            {
                facts.Registered = identities.IsPlayerIdentity(identity);
                facts.LocalMatch = identities.LocalIdentity.Equals(identity);
                stage = "client binding";
                var binding = identities.TryGetClientFromIdentity(identity);
                facts.ClientBound = binding.HasValue;
                if (binding.HasValue)
                {
                    stage = "GetIdentityFromClient";
                    facts.ClientRoundTrip = identities.GetIdentityFromClient(binding.Value).Equals(identity);
                }
                if (facts.OwnerValid && permissions != null && facts.Registered)
                {
                    stage = "grid relationship";
                    facts.GridOwner = permissions.IsOwner(grid!, identity);
                    facts.Relationship = facts.GridOwner.Value ? "owner" :
                        permissions.IsFriendly(identity, grid!) ? "friendly" : "other";
                    stage = "block IsOwner";
                    facts.BlockOwner = permissions.IsOwner(entity, identity);
                }
            }
            result = facts.Evaluate(() => permissions!.CanUseBlockAction(entity, grid!, identity, config!.AdvancedUse));
        }
        catch (Exception e)
        {
            result = new("API evaluation failure", $"{stage} {e.GetType().Name}");
        }

        var message = $"{result.Status} ({result.Reason}) {facts.Describe()}";
        var last = lastAccess.GetOrCreateValue(entity);
        if (last.Message != message)
        {
            last.Message = message;
            Log.Write($"[Access 005] {(gyro.HasValue ? $"Gyro #{gyro}" : "Detector")} {message}");
        }
        return result;
    }
}
