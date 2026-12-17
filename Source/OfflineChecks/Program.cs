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
CheckFocus();
CheckLayout();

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

static void Check(bool condition, string label)
{
    if (!condition) throw new InvalidOperationException(label);
    Console.WriteLine($"PASS  {label}");
}
