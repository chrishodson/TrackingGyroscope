namespace SE2TrackingGyroscope;

// Diagnostic facts only. Never place player, client or owner identifiers here.
internal sealed record AccessFacts
{
    // Server composition IDs from the retail prefabs, checked against GameData offline.
    private static readonly HashSet<Guid> Gyros = [
        new("bdc9716f-8b96-4c72-b2a1-6bbf8a651e90"), new("467d7f80-fa63-4dfe-8c20-eabd29d0778d"),
        new("456ecfc8-3c12-4ec6-95ec-1b90ca063a14")];
    private static readonly HashSet<Guid> Detectors = [
        new("847c8009-cfc8-4c2f-996a-bf7e53796501"), new("e64b9a49-e723-4ffc-8c53-ef7a43dc075f")];
    internal static bool KnownVanilla(Guid composition, bool gyro) =>
        (gyro ? Gyros : Detectors).Contains(composition);

    internal bool SameGrid, Vanilla;
    internal bool? GridOwner, BlockOwner;
    internal bool ClientAttached, ServerAttached, SessionMapped, ServerUpdate, SceneThread, SinglePlayerIds;
    internal bool PlayerComponent, Controller, IdentityValid, IdentityService, Registered, LocalMatch, ClientBound, ClientRoundTrip;
    internal bool EntityInScene, ExpectedComponent, CubeBlock, Grid, BlockPermissions, GridOwnership, OwnerValid;
    internal bool PermissionService, UseConfiguration;
    internal string ControlledGrid = "unavailable", Relationship = "unknown";
    internal string? Error;
    internal bool? AdvancedUse;

    internal AccessResult Evaluate(Func<bool> nativeCheck)
    {
        AdvancedUse = null;
        if (Error != null) return new("API evaluation failure", Error);
        if (!EntityInScene || !ExpectedComponent || !CubeBlock || !Grid)
            return new("Entity unavailable", !EntityInScene ? "scene" : !ExpectedComponent ? "block type" :
                !CubeBlock ? "CubeBlockComponent" : "grid");
        if (!ClientAttached || !ServerAttached || !SessionMapped)
            return new("Identity unavailable", "session mapping");
        if (!ServerUpdate || !SceneThread || !SinglePlayerIds)
            return new("Permission information unavailable", "simulation authority");
        if (!PlayerComponent || !IdentityValid || !IdentityService || !Registered || !LocalMatch ||
            !ClientBound || !ClientRoundTrip)
            return new("Identity unavailable", !PlayerComponent ? "local player" : !IdentityValid ? "identity" :
                !IdentityService ? "identity service" : !Registered ? "player registration" :
                !LocalMatch ? "server local mismatch" : !ClientBound ? "client binding" : "client mapping");
        if (!SameGrid) return new("Access denied", "outside requested grid");
        if (!GridOwnership || !OwnerValid || !PermissionService || !UseConfiguration)
            return new("Permission information unavailable", !GridOwnership ? "grid OwnershipComponent" : !OwnerValid ? "grid owner" :
                !PermissionService ? "permission service" : "AdvancedUse configuration");
        if (!BlockPermissions)
        {
            // Server automation has no player-facing permission RPC. Require exact
            // ownership of both the grid and the block through its native hierarchy.
            if (!Vanilla) return new("Permission information unavailable", "unknown block without BlockPermissionsComponent");
            if (!GridOwner.HasValue || !BlockOwner.HasValue)
                return new("Permission information unavailable", "IsOwner unavailable");
            return GridOwner.Value && BlockOwner.Value
                ? new("Access granted", "IsOwner grid and block")
                : new("Access denied", "owner-only policy: IsOwner false");
        }
        try
        {
            AdvancedUse = nativeCheck();
            return new(AdvancedUse.Value ? "Access granted" : "Access denied", "AdvancedUse");
        }
        catch (Exception e) { return new("API evaluation failure", $"AdvancedUse {e.GetType().Name}"); }
    }

    internal string Describe() =>
        $"client={ClientAttached} server={ServerAttached} mapped={SessionMapped} serverUpdate={ServerUpdate} " +
        $"sceneThread={SceneThread} secureIds={SinglePlayerIds} playerComponent={PlayerComponent} " +
        $"controller={Controller} controlledGrid={ControlledGrid} validIdentity={IdentityValid} " +
        $"identityService={IdentityService} registered={Registered} localMatch={LocalMatch} " +
        $"clientBound={ClientBound} clientRoundTrip={ClientRoundTrip} inScene={EntityInScene} " +
        $"expectedComponent={ExpectedComponent} cubeBlock={CubeBlock} grid={Grid} " +
        $"BlockPermissionsComponent={BlockPermissions} gridOwnership={GridOwnership} ownerValid={OwnerValid} " +
        $"relationship={Relationship} permissionService={PermissionService} config={UseConfiguration} " +
        $"sameGrid={SameGrid} vanilla={Vanilla} gridOwner={GridOwner?.ToString() ?? "unknown"} " +
        $"blockOwner={BlockOwner?.ToString() ?? "unknown"} AdvancedUse={AdvancedUse?.ToString() ?? "not evaluated"}";
}

internal readonly record struct AccessResult(string Status, string Reason)
{
    internal bool Granted => Status == "Access granted";
}
