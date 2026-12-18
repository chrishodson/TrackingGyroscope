using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text.Json;
using Keen.VRage.Core;
using Keen.VRage.Library.Mathematics;
using SE2TrackingGyroscope;
using SE2TrackingGyroscope.Game;

// Resolve math types in place, without copying game DLLs to the test folder.
var game = Path.GetFullPath(args.Single());
AssemblyLoadContext.Default.Resolving += (context, name) =>
{
    var path = Path.Combine(game, name.Name + ".dll");
    return File.Exists(path) ? context.LoadFromAssemblyPath(path) : null;
};
CheckPoses();
CheckOrientationTrace();
CheckFeedback();
CheckProjection();
CheckHudLifecycle();
CheckFocus();
CheckLayout();
CheckDetection();
CheckSessionCleanup();
CheckAccess();

static void CheckAccess()
{
    var ok = new AccessFacts
    {
        ClientAttached = true, ServerAttached = true, SessionMapped = true, ServerUpdate = true,
        SceneThread = true, SinglePlayerIds = true, PlayerComponent = true, Controller = true,
        IdentityValid = true, IdentityService = true, Registered = true, LocalMatch = true,
        ClientBound = true, ClientRoundTrip = true, EntityInScene = true, ExpectedComponent = true,
        CubeBlock = true, Grid = true, BlockPermissions = true, GridOwnership = true,
        OwnerValid = true, PermissionService = true, UseConfiguration = true, Relationship = "owner",
        SameGrid = true, Vanilla = true, GridOwner = true, BlockOwner = true
    };
    int calls = 0;
    bool Grant() { calls++; return true; }
    var missing = ok with { BlockPermissions = false };
    Check(missing.Evaluate(Grant) == new AccessResult("Access granted", "IsOwner grid and block")
        && missing.AdvancedUse == null && missing.Describe().Contains("BlockPermissionsComponent=False"),
        "Vanilla owner passes without invoking an inapplicable AdvancedUse");
    Check((missing with { Vanilla = false }).Evaluate(Grant).Status == "Permission information unavailable",
        "Unknown composition never inherits vanilla permissions");
    Check((missing with { BlockOwner = null }).Evaluate(Grant).Status == "Permission information unavailable",
        "Missing ownership evidence stays distinct from denial");
    Check(!(missing with { GridOwner = false, Relationship = "friendly" }).Evaluate(Grant).Granted &&
        !(missing with { BlockOwner = false }).Evaluate(Grant).Granted, "Both native ownership checks required");
    Check(!(missing with { IdentityValid = false }).Evaluate(Grant).Granted &&
        !(missing with { Registered = false }).Evaluate(Grant).Granted, "No owner path for unresolved identity");
    Check(!(missing with { EntityInScene = false }).Evaluate(Grant).Granted &&
        !(missing with { ExpectedComponent = false }).Evaluate(Grant).Granted, "No removed or wrong-type owner access");
    Check(!(missing with { SameGrid = false }).Evaluate(Grant).Granted &&
        !(ok with { SameGrid = false }).Evaluate(Grant).Granted, "Unrelated grid blocked on both paths");
    Check(!(missing with { GridOwnership = false }).Evaluate(Grant).Granted &&
        !(missing with { ServerUpdate = false }).Evaluate(Grant).Granted, "Require ownership and server authority");
    Check((missing with { BlockPermissions = true }).Evaluate(() => false).Status == "Access denied",
        "Explicit denial cannot fall back to owner policy");
    int opened = 0, closed = 0;
    using var leases = new Subscriptions<string, TestLease>();
    void Poll(AccessFacts sample) => leases.ReconcileOwners(sample.Evaluate(Grant).Granted ?
        [(1L, "detector")] : [], _ => { opened++; return new TestLease(() => closed++); });
    Poll(missing);
    var transferred = missing with { GridOwner = false, BlockOwner = false };
    Poll(transferred);
    Poll(transferred);
    Check(opened == 1 && closed == 1 && !leases.Active.Any(), "Ownership transfer releases once");
    Poll(missing);
    leases.Clear();
    Check(opened == 2 && closed == 2, "Restored ownership creates a fresh lease");
    Check((ok with { EntityInScene = false }).Evaluate(Grant).Status == "Entity unavailable", "Removed gyro");
    Check((ok with { SessionMapped = false }).Evaluate(Grant).Status == "Identity unavailable", "Stale session");
    Check((ok with { PlayerComponent = false }).Evaluate(Grant).Status == "Identity unavailable", "Missing client player");
    Check((ok with { ClientBound = false }).Evaluate(Grant).Status == "Identity unavailable", "Missing client binding");
    Check((ok with { ClientRoundTrip = false }).Evaluate(Grant).Status == "Identity unavailable", "Mismatched mapping");
    Check((ok with { LocalMatch = false }).Evaluate(Grant).Status == "Identity unavailable", "Server identity mismatch");
    Check(!(ok with { ServerUpdate = false }).Evaluate(Grant).Granted &&
        !(ok with { SinglePlayerIds = false }).Evaluate(Grant).Granted, "Require server and single-player mapping");
    Check(!(ok with { GridOwnership = false }).Evaluate(Grant).Granted &&
        !(ok with { OwnerValid = false }).Evaluate(Grant).Granted, "No inferred owner");
    Check(!(ok with { PermissionService = false }).Evaluate(Grant).Granted &&
        !(ok with { UseConfiguration = false }).Evaluate(Grant).Granted, "No permission defaults");
    Check((ok with { Error = "controller" }).Evaluate(Grant).Status == "API evaluation failure" && calls == 0,
        "Unavailable data fails closed before native invocation");
    var failed = ok.Evaluate(() => throw new InvalidOperationException("sensitive value"));
    Check(failed.Status == "API evaluation failure" && !failed.Reason.Contains("sensitive value") &&
        ok.AdvancedUse == null, "Native exception kept distinct from denial without logging payload");
    Check(ok.Evaluate(() => false).Status == "Access denied" && ok.AdvancedUse == false, "Explicit native denial");
    Check(ok.Evaluate(Grant).Granted && ok.AdvancedUse == true && calls == 1, "Permissioned block requires positive native evaluation");
}

static void CheckSessionCleanup()
{
    int acquired = 0, released = 0;
    TestLease Acquire(int key) { acquired++; return new(() => released++); }
    using var first = new Subscriptions<int, TestLease>();
    first.ReconcileOwners([(1, 10), (2, 10), (1, 20)], Acquire);
    first.DropOwner(1);
    first.DropOwner(1);
    Check(first.Active.Count() == 1 && released == 1, "Removed gyro releases only unshared detectors");
    first.DropOwner(2);
    Check(!first.Active.Any() && released == 2, "Off on final gyro releases shared detector");
    first.ReconcileOwners([(2, 10)], Acquire);
    first.Remove(10);
    first.DropOwner(2);
    first.Dispose();
    first.ReconcileOwners([(2, 10)], Acquire);
    Check(acquired == 3 && released == 3, "Detector removal before gyro and unload, no reactivation");

    // Reuse the same numeric IDs in new worlds. Old callbacks must remain scoped
    // to the closed table even if fired after the new world has attached.
    Action? delayed = null;
    for (int i = 0; i < 32; i++)
    {
        using var world = new Subscriptions<int, TestLease>();
        world.ReconcileOwners([(1, 10), (1, 10), (2, 20)], Acquire);
        delayed?.Invoke();
        if (world.Active.Count() != 2) throw new Exception("Stale world callback");
        if (i % 2 == 0) world.Remove(10);
        else world.DropOwner(2);
        world.Dispose();
        delayed = () => { world.Remove(10); world.DropOwner(2); world.Dispose(); };
    }
    delayed?.Invoke();
    Check(acquired == 67 && acquired == released, "Repeated world transitions balance all subscriptions");

    using var closing = new Subscriptions<int, TestLease>();
    closing.ReconcileOwners([(1, 10), (1, 20)], key =>
    {
        closing.Dispose();
        return Acquire(key);
    });
    Check(!closing.Active.Any() && acquired == released, "Shutdown during acquisition releases returning lease");
    using var fault = new Subscriptions<int, TestLease>();
    int attempts = 0;
    fault.ReconcileOwners([(1, 10), (1, 20)], key => new TestLease(() =>
    {
        attempts++;
        if (key == 10) throw new InvalidOperationException("simulated cleanup fault");
    }));
    try { fault.Dispose(); }
    catch (AggregateException e) when (e.InnerExceptions.Count == 1) { }
    fault.Dispose();
    Check(attempts == 2 && !fault.Active.Any(), "Release continues after one cleanup fault without duplicate disposal");
}

static void CheckDetection()
{
    Guid iron = OreCatalog.Materials[0], nickel = OreCatalog.Materials[1];
    static Vector3D X(double x) => new(x, 0, 0);
    var origin = new Vector3D(10000000, 25, -12);
    var detector = new OreProvider<int>(iron);
    var box = new Deposit<int>(1, iron, origin + new Vector3D(2, 3, -1), origin + new Vector3D(4, 5, 1));
    detector.Observe(box, origin, 4);
    detector.Observe(box, origin + X(1), 20);
    detector.Observe(box with { Id = 2, Material = nickel }, origin, 20);
    var resolver = new TargetResolver<int>();
    var result = resolver.Resolve(origin, detector);
    Check(result.Matches == 1, "Merge native IDs across detectors and reject other ore");
    Check(result.Target?.Position == origin + new Vector3D(3, 4, 0) && result.Target.Metres == 5,
        "World bounds centre and distance from mounted gyro");
    Check((result.Target!.Direction - new Vector3D(0.6, 0.8, 0)).Length() < 1e-8, "Unit direction");
    var edge = new OreProvider<int>(iron);
    edge.Observe(box, origin, 4);
    Check(edge.Candidates().Count() == 1, "Range intersects bounds despite centre beyond range");
    edge.Observe(new(2, iron, X(100), X(102)), X(0), 100);
    edge.Observe(new(3, iron, X(3), X(1)), X(0), 100);
    Check(edge.Candidates().Count() == 1, "Strict native range limit and invalid bounds");
    OreProvider<int> Frame(params (int Id, double Metres)[] points)
    {
        var p = new OreProvider<int>(iron);
        foreach (var (id, x) in points) p.Observe(new(id, iron, X(x), X(x)), X(0), 1000);
        return p;
    }
    var track = new TargetResolver<int>();
    Check(track.Resolve(X(0), Frame((2, 105), (1, 100))).Target?.Id == 1, "Nearest first");
    Check(track.Resolve(X(0), Frame((1, 100), (2, 96))).Target?.Id == 1, "Keep lock within five percent");
    Check(track.Resolve(X(0), Frame((1, 100), (2, 94))).Target?.Id == 2, "Switch beyond relative margin");
    Check(track.Resolve(X(0), Frame((2, 10), (1, 9))).Target?.Id == 2, "Keep lock inside absolute margin");
    Check(track.Resolve(X(0), Frame((1, 80))).Target?.Id == 1, "Replace lost lock without hysteresis");
    Check(track.Resolve(X(0), Frame()).Lost && !track.Resolve(X(0), Frame()).Lost, "Report loss on transition");
    Check(track.Resolve(X(0), Frame((1, 0))).Target == null, "No undefined direction at centre");
    var immediate = new TargetResolver<int>(0, 0);
    immediate.Resolve(X(0), Frame((1, 10)));
    Check(immediate.Resolve(X(0), Frame((1, 10), (2, 9))).Target?.Id == 2, "Configurable switch thresholds");

    var a = new DetectionFeed<int, Deposit<int>>();
    var b = new DetectionFeed<int, Deposit<int>>();
    a.Known.Add(1, box);
    b.Added(1, box);
    b.Drain();
    for (int i = 0; i < 100; ++i) a.Drain();
    Check(a.Known[1] == box, "Stationary late snapshot survives silent updates");
    a.Removed(1);
    a.Drain();
    Check(a.Known.Count == 0 && b.Known.ContainsKey(1), "Second detector retains shared observation");
    b.Removed(1);
    b.Added(1, box);
    b.Removed(1);
    b.Drain();
    Check(b.Known.Count == 0, "Ordered re-entry and last report removed");

    var registry = new Designations<object>();
    var gyro = new object();
    long id = registry.Observe(gyro).Id;
    registry.Set(gyro, id, true);
    Check(!registry.Requested.Any(), "Designation alone does not request scanning");
    registry.Select(gyro, id, TargetChoice.Highlight(0));
    long revision = registry.Revision;
    registry.Select(gyro, id, TargetChoice.Highlight(1));
    Check(registry.Revision != revision && registry.Requested.Single().Value.Target == nickel,
        "Changed ore wakes detector reconciliation");
    registry.Select(gyro, id, TargetChoice.Off);
    Check(!registry.Requested.Any(), "Tracking Off drops the request");
    registry.Select(gyro, id, TargetChoice.Highlight(0));
    registry.Remove(gyro);
    Check(!registry.Requested.Any(), "Gyro removal drops the request");

    int subscribed = 0, released = 0;
    TestLease Open(int key) { subscribed++; return new TestLease(() => released++); }
    using var leases = new Subscriptions<int, TestLease>();
    leases.Reconcile([1, 1, 2], Open);
    leases.Reconcile([2, 1], Open);
    Check(subscribed == 2 && released == 0, "One subscription per detector across requests");
    leases.Reconcile([2], Open);
    leases.Reconcile([1, 2], Open);
    Check(subscribed == 3 && released == 1, "Power loss and restoration");
    leases.Remove(2);
    leases.Remove(2);
    Check(released == 2, "Detector removal releases once");
    leases.Reconcile([], Open);
    Check(released == subscribed, "Last request off releases all");
    leases.Reconcile([3, 4], Open);
    leases.Dispose();
    leases.Dispose();
    Check(released == subscribed, "Unload cleanup is idempotent");
}

static void CheckLayout()
{
    var hd = WheelLayout.Place(0, 0, 1920, 1080, 960, 540);
    Check(hd == (0.88, 0, 0), "Native 832 wheel reduced by 12 percent");
    var wide = WheelLayout.Place(-320, 0, 2240, 1080, 920, 535);
    Check(wide == (0.88, 40, 5), "Centre inside offset ultrawide viewport");
    foreach (var (width, height) in new[] { (1280, 720), (960, 540), (720, 1280), (3840, 2160) })
    {
        var fit = WheelLayout.Place(0, 0, width, height, 416, 416);
        Check(fit.Scale > 0 && fit.Scale * WheelLayout.Diameter <= Math.Min(width, height) - 23.99 &&
            fit.X + 416 == width / 2 && fit.Y + 416 == height / 2, $"Viewport fit {width}x{height}");
    }
    Check(Math.Pow(WheelLayout.CentreWidth, 2) + Math.Pow(WheelLayout.CentreHeight, 2) < 400 * 400,
        "Centre panel corners fit inside opaque disc");
}

static void CheckFocus()
{
    static WheelScreen Hud(string name) => new(name, false, true, false);
    WheelScreen[] common = [Hud("HUDNotificationsScreen"), Hud("NotificationsScreen"), Hud("AlphaBannerOverlayScreen")];
    WheelScreen[] cockpit = [.. common, Hud("MissionScreen"), Hud("FanfareScreen"), Hud("CockpitHUDScreen"),
        Hud("ToolbarScreen"), Hud("CockpitGyroScreen")];
    var owner = new WheelScreen("TerminalScreen", true, true, false, OwnTerminal: true, Focused: true);
    WheelScreen[] inspector = [.. common, owner];
    static string? Reject(WheelScreen[] screens, bool terminal = false, bool active = true,
        bool typing = false, bool chat = false, bool cursor = false) =>
        WheelScreen.Reject(true, active, typing, chat, terminal, cursor, screens);

    Check(Reject(inspector, terminal: true, cursor: true) == null, "003a designated terminal trace");
    Check(Reject(cockpit) == null, "003a piloting trace");
    Check(Reject(common, true) != null, "Inspector closed during lookup");
    Check(Reject([.. common, owner with { OwnTerminal = false }], true) != null, "Unrelated terminal");
    Check(Reject(inspector) != null, "Cockpit shortcut cannot use terminal ownership");
    foreach (var name in new[] { "PauseScreen", "SettingsScreen", "InventoryScreen", "OtherModal" })
    {
        var modal = new WheelScreen(name, true, false, false);
        Check(Reject([.. cockpit, modal]) != null && Reject([.. inspector, modal], true) != null, name);
    }
    Check(Reject([.. cockpit, Hud("UnknownScreen")]) != null, "Unknown lower-input blocker");
    Check(Reject([.. cockpit, Hud("ToolbarScreen") with { General = true }]) != null, "Interactive HUD");
    Check(Reject([.. cockpit, Hud("MissionScreen") with { AllowsLower = false }]) != null, "Exclusive HUD");
    Check(Reject([.. cockpit, Hud("NotificationsScreen") with { Focused = true }]) != null, "Focused overlay");
    Check(Reject(cockpit, active: false) != null && Reject(inspector, true, active: false) != null, "Inactive game");
    Check(Reject(cockpit, chat: true) != null && Reject(inspector, true, chat: true) != null, "Chat focus");
    Check(Reject([.. cockpit, new("ChatScreen", false, true, true)]) != null, "Open chat screen");
    Check(Reject(cockpit, typing: true) != null && Reject(inspector, true, typing: true) != null, "Typing");
    Check(Reject(cockpit, cursor: true) != null, "Cockpit cursor owned by UI");
}
CheckDesignations();

[MethodImpl(MethodImplOptions.NoInlining)]
static void CheckDesignations()
{
    var state = new Designations<object>();
    var a = new object();
    var b = new object();
    var first = state.Observe(a);
    var second = state.Observe(b);
    Check(first.Id != second.Id && !first.Designated && !second.Designated, "Distinct, initially vanilla");
    Check(state.Set(a, first.Id, true) && first.Designated && !second.Designated, "Designate A alone");
    Check(state.Set(b, second.Id, true) && state.Set(a, first.Id, false) &&
        !first.Designated && second.Designated, "Remove A designation independently");
    state.Remove(b);
    Check(state.Find(b) == null && !state.Set(b, second.Id, true), "Reject removed block");
    var replacement = state.Observe(b);
    Check(!state.Set(b, second.Id, true) && !replacement.Designated, "Reject stale identity after reuse");
    Check(new Designations<object>().Find(a) == null, "New session starts empty");
}
CheckSelector(Path.GetFullPath(Path.Combine(game, "..", "GameData", "Vanilla", "Content")));

static void CheckSelector(string content)
{
    static JsonElement Definition(string path)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(path), new() { AllowTrailingCommas = true });
        return doc.RootElement.GetProperty("$Value").Clone();
    }
    IEnumerable<JsonElement> Read(string folder) =>
        Directory.EnumerateFiles(Path.Combine(content, folder), "*.def", SearchOption.AllDirectories)
            .Select(Definition);

    // Installed composition deltas are evidence about the template, not runtime authorization.
    string Composition(string stem) => File.ReadAllText(Path.Combine(content, stem + "_ServerComposition.def"));
    const string blockPermission = "BlockPermissionsComponent";
    Check(Composition("Templates/Blocks/Breakable/Cockpit").Contains(blockPermission),
        "Control sample declares block permissions");
    Check(new[] { "Templates/BasePrefab", "Templates/BasePowerableBlockBreakable",
        "Templates/Blocks/Breakable/Gyroscopes", "Templates/Blocks/Breakable/OreDetector",
        "Blocks/Gyroscopes/Gyroscopes/50/Gyroscope50", "Blocks/Gyroscopes/Gyroscopes/250/Gyroscope250",
        "Blocks/Gyroscopes/Gyroscopes/750/Gyroscope750", "Blocks/RSS_Scanner/100/OreDetector100",
        "Blocks/RSS_Scanner/500/OreDetector500" }.All(stem => !Composition(stem).Contains(blockPermission)),
        "Retail gyro and detector compositions omit block permissions");
    foreach (var stem in new[] { "Blocks/Gyroscopes/Gyroscopes/50/Gyroscope50",
        "Blocks/Gyroscopes/Gyroscopes/250/Gyroscope250", "Blocks/Gyroscopes/Gyroscopes/750/Gyroscope750",
        "Blocks/RSS_Scanner/100/OreDetector100", "Blocks/RSS_Scanner/500/OreDetector500" })
    {
        var gyro = stem.Contains("Gyroscope");
        var id = Definition(Path.Combine(content, stem + "_ServerComposition.def")).GetProperty("Guid").GetGuid();
        var prefab = Definition(Path.Combine(content, stem + "_Server.def")).GetProperty("_entity").GetProperty("Definition").GetGuid();
        Check(id == prefab && AccessFacts.KnownVanilla(id, gyro) && !AccessFacts.KnownVanilla(id, !gyro),
            $"Server composition matches only its own operation: {Path.GetFileName(stem)}");
    }
    var supported = Definition(Path.Combine(content, "Templates/Blocks/BaseDefinitions/OreDetectorComponentDefinition.def"))
        .GetProperty("DetectableOreMaterials").EnumerateArray().Select(v => v.GetProperty("Value").GetGuid()).ToHashSet();
    Check(supported.Count == 14 && supported.SetEquals(OreCatalog.Materials), "All native detector material IDs");
    var mappings = Read("Environment/System/VoxelMaterialGameDefinitions")
        .Where(v => v.TryGetProperty("VoxelMaterialDefinition", out var m) && m.ValueKind == JsonValueKind.Array).ToList();
    var items = Read("Items/Ores").Where(v => v.TryGetProperty("DisplayName", out _) &&
        v.TryGetProperty("Icon", out _)).ToDictionary(v => v.GetProperty("Guid").GetGuid());
    var blocks = new Designations<object>();
    var a = new object();
    var b = new object();
    var one = blocks.Observe(a);
    var two = blocks.Observe(b);
    Check(!blocks.Select(a, one.Id, TargetChoice.Highlight(0)), "Reject undesignated gyro");
    Check(new WheelGesture(true, 0) { Hover = 2 }.Finish() == null, "No eligible recipient");
    Check(new WheelGesture(true, 2) { Hover = 2 }.Finish() == null, "No implicit selection between two gyros");
    var multi = new WheelGesture(true, 2) { Hover = 4 };
    multi.NextRecipient();
    multi.NextRecipient();
    Check(multi.Recipient == 1 && multi.Finish()?.Material == OreCatalog.Materials[4], "Explicit second gyro");
    blocks.Set(a, one.Id, true);
    blocks.Set(b, two.Id, true);
    string[] names = ["Iron", "Nickel", "Cobalt", "Copper", "Gold", "Silver", "Platinum",
        "Uranium", "Titanium", "Chromium", "Lead", "Magnesium", "Silicon", "Ice"];
    for (int i = 0; i < names.Length; i++)
    {
        var id = OreCatalog.Materials[i];
        var map = mappings.Single(m => m.GetProperty("VoxelMaterialDefinition").EnumerateArray()
            .Any(k => k.GetProperty("Value").GetGuid() == id));
        var item = items[map.GetProperty("YieldType").GetGuid()];
        var label = item.GetProperty("DisplayName").GetString();
        var icon = item.GetProperty("Icon").GetString();
        bool valid = label == "Ore" + names[i] && icon?.StartsWith("{G}") == true && Guid.TryParse(icon[3..], out _);
        foreach (bool hold in new[] { true, false })
        {
            var gesture = new WheelGesture(hold) { Hover = i };
            valid &= blocks.Select(a, one.Id, gesture.Finish()) && one.Target == id;
        }
        Check(valid, $"{label} material, icon, hold and click selection");
    }
    var cancel = new WheelGesture(true) { Hover = 1 };
    Check(!blocks.Select(a, one.Id, cancel.Finish(cancel: true)) && cancel.Finish() == null &&
        one.Target == OreCatalog.Materials[13], "Escape followed by key release preserves Ice");
    Check(!blocks.Select(a, one.Id, new WheelGesture(true).Finish()) &&
        one.Target == OreCatalog.Materials[13], "Release without hover preserves Ice");
    Check(blocks.Select(b, two.Id, TargetChoice.Highlight(0)) && two.Target != one.Target, "Independent ores");
    Check(blocks.Select(a, one.Id, new WheelGesture(false).Finish(off: true)) && one.Target == null &&
        one.Designated && two.Target == OreCatalog.Materials[0], "Explicit Off clears only A");
    blocks.Remove(b);
    var next = blocks.Observe(b);
    blocks.Set(b, next.Id, true);
    Check(next.Target == null && !blocks.Select(b, two.Id, TargetChoice.Highlight(3)), "Replacement rejects old selection");
    blocks.Select(b, next.Id, TargetChoice.Highlight(2));
    blocks.Set(b, next.Id, false);
    Check(next.Target == null, "Undesignation clears selection");
}

[MethodImpl(MethodImplOptions.NoInlining)]
static void CheckPoses()
{
    var quarter = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2);
    var grid = new WorldTransform(new Vector3D(10000000, 25, 0), quarter);
    var straight = MountedPose.From(new RelativeTransform(Vector3.Zero, Quaternion.Identity), grid);
    var sideways = MountedPose.From(new RelativeTransform(Vector3.UnitX, quarter), grid);
    Check((straight.Forward + Vector3.UnitX).Length() < 1e-5 &&
        (sideways.Forward - Vector3.UnitZ).Length() < 1e-5, "Independent world axes on rotated grid");
    Check((sideways.Position - new Vector3D(10000000, 25, -1)).Length() < 1e-5,
        "World position includes rotated mounting offset");
    var tilted = MountedPose.From(new RelativeTransform(Vector3.Zero,
        Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2)), grid);
    Check((tilted.Forward - Vector3.UnitY).Length() < 1e-5, "Noncommuting rotations use block then grid");
}

static void CheckOrientationTrace()
{
    var grid = new WorldTransform(new Vector3D(130400,-11030,-139520),
        Quaternion.CreateFromAxisAngle(Vector3.UnitY, .82f));
    var seat = new RelativeTransform(new Vector3(1,2,3),
        Quaternion.CreateFromAxisAngle(Vector3.UnitX, .63f));
    var basis = CockpitBasis.From(seat, grid);
    var same = (Vector3D)MountedPose.From(seat, grid).Forward;
    Check(basis.Describe(same) == "Forward" && basis.Describe(-same) == "Backward",
        "Rotated seat and gyro share a grid transform");
    var standard = CockpitBasis.From(new RelativeTransform(Vector3.Zero, Quaternion.Identity),
        new WorldTransform(Vector3D.Zero, Quaternion.Identity));
    foreach (var (axis, label) in new (Vector3D, string)[]
        { (new(0,0,-1),"Forward"), (new(0,0,1),"Backward"), (new(0,1,0),"Up"),
          (new(0,-1,0),"Down"), (new(-1,0,0),"Left"), (new(1,0,0),"Right") })
        Check(standard.Describe(axis) == label, $"Cockpit axis {label}");
    Check(basis.Describe(basis.Up) == "Up" && basis.Describe(-basis.Right) == "Left" &&
        basis.Describe(basis.Right + same) == "Oblique" && basis.Describe(default) == "Unavailable",
        "Rotated cockpit accepts angled and missing directions without guessing");
    var trace = new OrientationTrace();
    var state = new OrientationState(1, default, OreCatalog.Materials[0], "Right", false,
        SignalState.Acquired, AlignmentBand.Fine, 1920, 1080);
    Check(trace.Changed(state,0) && !trace.Changed(state,60000), "Steady orientation logs once");
    var edge = state with { Edge=true };
    Check(trace.Changed(edge,61000) && !trace.Changed(state,61001) && trace.Changed(state,61500),
        "Changing clamp state logs with a debounce interval");
    Check(trace.Changed(state with { Gyro=2 },62000) && trace.Changed(state with { Width=1280 },63000),
        "Rebinding a gyro or resizing triggers diagnostics");
}

static void CheckFeedback()
{
    var origin = new Vector3D(130415.3, -11033.43, -139522.41);
    var forward = new Vector3D(0,0,-1);
    var point = origin + forward*96.5;
    var straight = Alignment.Measure(origin, forward*3, point);
    Check(straight is { Degrees: 0, Band: AlignmentBand.Aligned, Metres: 96.5 }, "Aligned non-unit axis");
    Check(Alignment.Measure(origin, new(1,0,0), point) is { Degrees: 90 }, "Right angle");
    Check(Alignment.Measure(origin, -forward, point) is { Degrees: 180 }, "Opposite axis");
    var mount = MountedPose.From(new RelativeTransform(new Vector3(1,2,-3),
        Quaternion.CreateFromAxisAngle(Vector3.UnitX, 0.71f)),
        new WorldTransform(origin, Quaternion.CreateFromAxisAngle(Vector3.UnitY, -1.31f)));
    var axis = (Vector3D)mount.Forward;
    var angled = Alignment.Measure(mount.Position, axis, mount.Position + axis*88);
    Check(angled is { Degrees: < 1e-8 } && Math.Abs(angled.Value.Direction.Length()-1) < 1e-12,
        "Arbitrary mount and grid rotations determine aim");
    Check(Alignment.Measure(new(), forward, new Vector3D(1e-12,0,-1)) is { Degrees: > 0 and < 1e-8 },
        "Near-parallel angle retains precision");
    Check(Alignment.Measure(origin, default, point) == null && Alignment.Measure(origin, forward, origin) == null &&
        Alignment.Measure(origin, forward, null) == null, "Zero and missing target rejected");
    Check(Alignment.Measure(origin, new(double.NaN,0,0), point) == null &&
        Alignment.Measure(origin, forward, new Vector3D(double.PositiveInfinity,0,0)) == null,
        "Nonfinite data rejected");
    foreach (var (degrees, band) in new[] { (10.0001,AlignmentBand.Misaligned), (10,AlignmentBand.Approaching),
        (2.0001,AlignmentBand.Approaching), (2,AlignmentBand.Fine), (.5,AlignmentBand.Fine),
        (.49999,AlignmentBand.Aligned) })
        Check(AlignmentLimits.Default.Classify(degrees) == band, $"Alignment boundary {degrees}");
    Check(new AlignmentLimits(15,4,1).Classify(.7) == AlignmentBand.Aligned, "Configurable tolerance");
    var acquired = TargetFeedback.Resolve(SignalState.Acquired, origin, forward, point);
    Check(acquired.Status == "Aligned" && acquired.Centre == point && acquired.Values.Contains("°"),
        "Acquired feedback carries current alignment and distance");
    foreach (var state in Enum.GetValues<SignalState>())
    {
        if (state == SignalState.Acquired) continue;
        var unavailable = TargetFeedback.Resolve(state, origin, forward, point);
        Check(unavailable.Centre == null && unavailable.Aim == null && unavailable.Values == "",
            $"Clear target and numbers on {state}");
    }
    Check(TargetFeedback.Resolve(SignalState.Acquired, origin, forward, null).State == SignalState.Lost,
        "Missing acquisition never leaves old measurements");
}

static void CheckProjection()
{
    var m = new MatrixD { M11 = 0.75, M22 = 1.2, M34 = -1, M41 = -3, M42 = 1.2 };
    var p = new Vector3D(6,1,-10);
    var native = Vector3D.Transform(p,m);
    var marker = HudProjection.Project(m,p,false,1920,1080);
    Check(marker is { Edge:false } && Math.Abs(marker.Value.X-(1+native.X)*960)<1e-8 &&
        Math.Abs(marker.Value.Y-(1-native.Y)*540)<1e-8, "View projection matches native homogeneous transform");
    Check(HudProjection.Project(m,new(0,0,-1),true,1920,1080) is { X:960,Y:540,Edge:false },
        "Direction ignores camera translation");
    Check(HudProjection.Project(m,p,false,960,540) is { } scaled &&
        Math.Abs(2*scaled.X-marker!.Value.X)<1e-8, "Logical viewport scaling");
    Check(HudProjection.Project(m,new(100,0,-1),true,1920,1080) is { Edge:true, X:> 1800 and < 1920 },
        "Off-screen axis clamped inside viewport");
    Check(HudProjection.Project(m,new(7,1,12),false,1280,720) is { Edge:true, Dx:> 0, Dy:< 0 },
        "Rear deposit preserves right and up without mirroring");
    Check(HudProjection.Project(m,new(0,0,1),true,800,600) is { Edge:true, X:400, Dy:1 },
        "Exactly behind gives deterministic bottom cue");
    Check(HudProjection.Project(m,new(-1,0,0),true,1280,720) is { Edge:true,Dx:< 0 },
        "Camera plane does not divide by zero");
    Check(HudProjection.Project(m,default,true,1280,720) == null &&
        HudProjection.Project(m,p,false,0,0) == null &&
        HudProjection.Project(m,new(double.NaN,0,0),true,1280,720) == null, "Reject invalid projection");
}

static void CheckHudLifecycle()
{
    Check(HudVisibility.Current(true,true,5) && !HudVisibility.Current(false,true,5) &&
        !HudVisibility.Current(true,false,5) && !HudVisibility.Current(true,true,501),
        "Hide feedback on seat exit, unload and stale delivery");
    Check(HudVisibility.Eligible(true,true,true,true) && !HudVisibility.Eligible(false,true,true,true) &&
        !HudVisibility.Eligible(true,false,true,true) && !HudVisibility.Eligible(true,true,false,true) &&
        !HudVisibility.Eligible(true,true,true,false), "HUD requires exact grid, designation, target request and toggle");
    var blocks = new Designations<object>();
    var gyro = new object();
    var entry = blocks.Observe(gyro);
    blocks.Set(gyro,entry.Id,true);
    blocks.Select(gyro,entry.Id,TargetChoice.Highlight(1));
    entry.Report(SignalState.Acquired, new Vector3D(20,2,3));
    Check(blocks.SetHud(gyro,entry.Id,false) && !entry.ShowHud && entry.Centre.HasValue &&
        blocks.Requested.Count() == 1 && entry.Target == OreCatalog.Materials[1], "Hide HUD without stopping detection");
    blocks.Select(gyro,entry.Id,TargetChoice.Highlight(3));
    Check(entry.Centre == null && entry.Signal == SignalState.Searching, "Changing ore clears previous target");
    entry.Report(SignalState.Acquired, new Vector3D(1,2,3));
    blocks.Select(gyro,entry.Id,TargetChoice.Off);
    Check(!entry.ShowHud && entry.Centre == null && !blocks.Requested.Any(), "Off clears feedback independently");
    blocks.Remove(gyro);
    var replacement = blocks.Observe(gyro);
    Check(replacement.ShowHud && replacement.Centre == null && !blocks.SetHud(gyro,entry.Id,false),
        "Replacement rejects stale HUD toggle and starts empty");
}

static void Check(bool condition, string label)
{
    if (!condition) throw new InvalidOperationException(label);
    Console.WriteLine($"PASS  {label}");
}

internal sealed class TestLease(Action release) : IDisposable
{
    public void Dispose() => release();
}
