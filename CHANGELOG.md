# Tracking Gyroscope changelog

## Unreleased

## 0.0.3 — 2026-12-16

- Passed manual validation on Steam SE2 4.1.1.97 with the 0.0.3c build. The v0.0.3 tag retains that tested version string and diagnostics. The refined layout was accepted for development. Player-facing debug mode remains future work.
- Both features initialized and both sessions attached. The terminal saved Iron on Gyro #1. The cockpit shortcut saved Gold and Uranium. Terminal Escape preserved the selection and restored focus twice. Both entry points reported 14 slices centered at (960, 540) in a 1920 × 1080 viewport at 88% scale. Tracking stayed off.
- No plugin exceptions appeared. At 23:28:08, after exiting the application loop, SE2's DiagnosticReporter.ReportIfNeeded repeated the startup warning as FirstLogMessageException during VRageCore.Dispose. The message was "Warning: line 276: Blacklisted module detected: 0Harmony.dll (injected by Harmony)". The stack contained no selector code. Keep monitoring without suppression. The render log separately reported missing materials on game models during loading.

### 0.0.3c — refined selector layout

- The terminal now hosts the native radial control and view model inside its own root grid. The overlay spans all rows and columns, above the terminal's existing content. It leaves the selected block in place and consumes close requests only for the owning terminal while open. The cockpit still uses SE2's Quick Menu.
- Added viewport-relative positioning, a maximum scale of 88%, smaller native icons, a dark disc, six centre rows, separate current and hover indicators and diagnostics for rendered position, clipping and pointer ownership. No asset changes.
- Debug build clean. All 59 offline checks passed, including seven layout checks. Keen's checker passed both features and the compatibility rebuild on 4.1.1.97, with zero changes to 72 types and 96 members.

### 0.0.3b — selector focus and startup

- Runtime partial success. The engine wait resolved, both sessions attached and cockpit selections committed. Terminal focus passed and 14 slices attached, but the player saw no wheel. No hover occurred before terminal selection reset after 7.2 seconds. ScreenManager can suspend Top screens during terminal exclusivity. The trace cannot establish actual occlusion or pointer ownership.
- At 17:14:12 during shutdown, DiagnosticReporter.ReportIfNeeded raised FirstLogMessageException for "Warning: line 276: Blacklisted module detected: 0Harmony.dll (injected by Harmony)". No selector frame in this stack. Continue monitoring without suppression.

- Both 0.0.3a requests reached reservation and failed with "unrelated input-exclusive screen". The terminal trace included HUDNotificationsScreen, NotificationsScreen and AlphaBannerOverlayScreen. Piloting added MissionScreen, FanfareScreen, CockpitHUDScreen, ToolbarScreen and CockpitGyroScreen.
- SE2 ScreenManager distinguishes general UI input and lower screen contexts from blocking gameplay input. All eight HUD models, including ToolbarHostScreenViewModel, disable general UI input. Only exempt those passive views when unfocused and allowing lower screens. Recheck inspector ownership at reservation and opening. Keep the native top-layer Quick Menu used by VoxelHand and retain event diagnostics.
- At 16:45:12.586 the 0.0.3a Tick callback failed at Hooks.cs line 71 via Feature.Run line 137, before session attachment at 16:45:28.230. The core already accepted queued work. EngineBuilder assigns Engine only after BuildOne returns. The unguarded Engine.Components access was the startup null dereference. Check readiness every second and subscribe when window, sessions, UI and input are available. Log readiness transitions only.
- Debug build clean, 52 offline checks passed. Both features passed Keen's compatibility rebuild against 4.1.1.97. The Debug checker verified 69 types and 85 members with zero changes.

### 0.0.3a — selector diagnostics

- In 0.0.3 the inspector worked but neither opening path produced a menu. The original log contained no opening event or exception.
- The SE2 Avalonia adapter focuses its input root without invoking the window activation callback. Use the game platform window's active flag and report both values. Guard text entry, chat, competing screens and cockpit cursor use. Keep native Quick Menu cancellation and input ownership.
- Added temporary event-based traces for the terminal, configured shortcut, eligibility, server lookup, UI dispatch, construction, attachment and dismissal. No text content or unrelated key presses are recorded.
- Both builds and all 34 offline checks passed. Keen's checker verified both features and reported no changes across 68 types and 83 members. Diagnostic deployment matched the built DLL.

### 0.0.3 — radial ore selection

- Added Select Target and a rebindable Numpad 0 shortcut in the terminal and cockpit. The native Quick Menu hosts 14 ore segments. Multiple cockpit recipients require explicit choice.
- Added session-only preferences, cancellation and explicit Tracking Off. No live detector, steering, thrust or persistence.
- Debug compilation, 34 offline checks and Keen's compatibility rebuild passed for 4.1.1.97. Both features passed with 63 game types and 79 members checked, zero changed.

## 0.0.2 — 2026-12-16

**Passed** identification and designation in the disposable single-player world.

- Added a single-selection Control Panel inspector with a reversible session-only designation, block identity, position and mounted forward direction. The three signed indicators are visible only in the inspector.
- Resolve the selected gyro and terminal access block in the same single-player session and require the same owning grid. Drop the designation on entity removal. No tracking, movement or detector logic.
- Debug compilation and Keen's offline rebuild passed for 4.1.1.97. Nine offline pose and state checks passed.
- All four hooks loaded. Runtime checks found no changes across 41 types and 48 members. The inspector distinguished two mounts 90 degrees apart. Gyro #3 replaced #2 at cell (-6, -8, -11) with a new identity. The player confirmed successful removal, replacement and normal manual flight.
- Tracking stayed off. No plugin exceptions, stale-reference diagnostics or unexpected designation transitions appeared in the reviewed logs.
- Monitor the 0.0.1 warning `Blacklisted module detected: 0Harmony.dll (injected by Harmony)` and `BlacklistedPlugin` tag. No suppression or workaround.

## 0.0.1 — 2026-12-15

**Passed** the empty-plugin milestone in a disposable single-player world.

- Scaffolded SE2TrackingGyroscope with Keen's unchanged SE2Core. Added Tracking Gyroscope version metadata and explicit initialization logging. No gameplay hooks are registered.
- Built and staged the Debug DLL for Steam SE2 4.1.1.97. Keen's offline checker passed the built DLL and a clean compatibility rebuild. See the [build record](Documentation/Build-0.0.1.md).
- Steam SE2 4.1.1.97 loaded the empty plugin in the game process (PID 42640) at 16:53:50 EST. SE2Core verified 17 types and 15 members with zero changes. The feature registered with zero hooks. Client and server sessions attached at 16:54:23 in a disposable world.
- SE2 flagged 0Harmony.dll and tagged the process BlacklistedPlugin. Initialization and session attachment succeeded. No plugin exceptions were observed. Gameplay hooks remain untested.

### Development environment and documentation

- Prepared the project-local PrototypeEngineers tools and offline API index for retail Steam SE2 4.1.1.97.
- Recorded assembly findings and unresolved integration questions in the [feasibility report](Documentation/Feasibility.md).
- Extended [project instructions](AGENTS.md) with a session checklist and clarified the mounted-axis requirement in [DESIGN.md](DESIGN.md).
- Added a [task list](TODO.md) separating research, design decisions and future validation.

### Design decisions

- Approved explicit vanilla gyroscope designation for the single-player prototype, with tracking disabled by default. Separate buildable block registration remains an independent research effort.
- Confirmed mounted-axis rotation, native ore detection, radial selection, pilot priority, single-controller coordination, safe failure handling and per-block preference requirements in [DESIGN.md](DESIGN.md).
- Recorded the 0.0.1–0.1.0 roadmap in [TODO.md](TODO.md).

### Verification

Static assembly inspection and API index searches completed. The empty plugin compiled. No gameplay feature has been implemented or play-tested.
