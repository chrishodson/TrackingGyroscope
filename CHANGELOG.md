# Tracking Gyroscope changelog

## Unreleased

## 0.0.5 — 2026-12-18

- Passed manual target feedback validation on retail Steam SE2 4.1.1.97. Tag v0.0.5 retains the tested 0.0.5a version and diagnostics. Flight remains manual.
- Verified three cockpit-relative mounts against Copper at 1920 × 1080. Gyro #1 pointed Up with the reticle clamped at (960, 48.6). Gyro #2 pointed Forward at (960, 540) and showed Aligned below 0.5°. Gyro #3 pointed Left at (48.6, 540). The calculated screen positions agreed with the rendered cue logs to the logged precision.
- All five HUD attachments had matching detachments with the parent cleared. The final detachment occurred at 13:03:15.172. Gyro #3 still had Copper acquired before world unload. The fifth and final detector release occurred at 13:03:19.739, followed by session cleanup at 13:03:19.778. No stale activity or plugin exceptions appeared after cleanup.
- At 13:05:31, after exiting the application loop, DiagnosticReporter.ReportIfNeeded surfaced the existing startup warning as FirstLogMessageException during VRageCore.Dispose. SE2 tagged it LogWarning and started the crash report sender. The message was "Warning: line 276: Blacklisted module detected: 0Harmony.dll (injected by Harmony)". The stack contained no plugin code. Continue monitoring without suppression.

### 0.0.5a — temporary cockpit diagnostics

- The 0.0.5 playtest confirmed Copper feedback, an error change from 89.45° to 0.36°, the aligned indicator and independent HUD hiding. The original logs lacked synchronized cockpit axes, rendered reticle positions and detachment confirmation.
- Record the occupied cockpit and gyro axes using the same grid transform, classify the mount by dot products and log the actual cyan cue at render time. Include logical coordinates, viewport pixels when available, clamping, viewport size and HUD attachment changes. No change to aiming, HUD appearance or flight.
- Both Debug builds passed without warnings or errors. All 167 checks and five features passed offline for 4.1.1.97.

### 0.0.5 — target feedback (offline validation)

- Added a native cockpit HUD overlay, projected cyan mounted axis, amber acquired deposit and green alignment ring. Added edge cues for off-screen and rear directions. The terminal shows alignment, distance, status and a separate Show Tracking HUD toggle.
- Separated double-precision alignment and projection from detector acquisition. No automatic rotation, thrust, vanilla marker edits or changes to authorization. The HUD consumes the existing acquisition state without adding detector subscriptions.
- Clean Debug build against retail SE2 4.1.1.97. All 156 offline checks passed. Keen's compatibility rebuild passed all five features. Direct inspection checked 99 types and 165 members with zero changes.

## 0.0.4 — 2026-12-18

- Validated live ore detection on retail Steam SE2 4.1.1.97. The v0.0.4 tag preserves the tested 0.0.4c build settings and diagnostics. Steering and thrust remain disabled.
- All four features loaded. Native ownership checks passed separately for the gyro and one operational same-grid detector. The first complete snapshot was empty. Live signals acquired Copper after 238 ms. Switching to Nickel and back worked. One match per ore, estimated distances 96.57 m and 90.78 m respectively. Both unit directions and distances agreed with the logged positions.
- Tracking Off released the plugin subscription while native markers remained visible. Power loss cleared the target. Power restoration and detector replacement each allowed reacquisition. Removing Gyro #1 released the subscription. Gyro #3 appeared in the same cell with tracking off and acquired Copper after designation and selection.
- Unloading with Copper active released the last subscription at 10:56:06.250. Session cleanup completed at 10:56:06.292. Six subscriptions and six releases, no subsequent detector callbacks logged and no plugin exceptions. The renderer logged unrelated ControlSeat material errors.
- At 10:56:58, DiagnosticReporter.ReportIfNeeded during VRageCore.Dispose surfaced the startup warning as FirstLogMessageException. SE2 tagged it LogWarning and started its crash report sender. The message was "Warning: line 264: Blacklisted module detected: 0Harmony.dll (injected by Harmony)". No plugin frame appeared in that stack. Continue monitoring without suppression.

### 0.0.4c — native ownership checks

- Check the gyro and each same-grid detector independently. Use native IsOwner on the grid and block for verified retail compositions without block permissions. Preserve mandatory AdvancedUse where supported. No vanilla settings changed.
- Clean Debug build and 121 offline checks passed, including ownership transfer and the five installed server prefab mappings. All four features compatible on 4.1.1.97. Runtime validation passed.

### 0.0.4b — access diagnostics

- Added change-only access reports for player and session mapping, simulation authority, controlled grid, entity state, grid ownership, permission components and native AdvancedUse. Require a matching server client-to-identity round trip. Keep account identifiers out of diagnostics.
- Verified the installed vanilla gyro and detector definitions omit BlockPermissionsComponent. Missing permission information blocks automation even for an owner. Copper confirmed the missing component on Gyro #1 at runtime. AdvancedUse was never evaluated and detector discovery was not reached.
- Debug build clean, 106 offline checks passed, all four features compatible with SE2 4.1.1.97.

### 0.0.4a — detector lifetime correction

- Removed the Session.Dispose prefix. Use the existing server Session.Update hook, SE2Core attachment changes, native OnBeforeEntityRemovedFromScene for each detector and the session-components entity, and the plugin's IDisposable shutdown path. Track which gyros require each detector. Closing a lease or session twice is harmless. Optional snapshot failures retain the live signal path with partial coverage.
- Clean Debug build, 90 offline checks including 32 repeated world transitions, four features compatible in Keen's rebuild, 90 types and 135 members unchanged on 4.1.1.97. Offline Harmony generation succeeded for the retained Session.Update postfix and SE2Core finalizer.
- All four features initialized in game. Copper and Nickel selection each returned "Gyro #1 access unavailable" before detector discovery. Neither selection established live detection.

### Initial 0.0.4 build — live ore detection

- Connected both selectors to session-only detection for designated gyros. Tracking Off removes the request. Automatic steering and thrust remain absent.
- Added shared server detector subscriptions, transition queues, a guarded in-range snapshot and partial coverage reporting. Revalidate permissions, exact grid membership, working state, material filters and bounds range. Dispose leases on removal, unload or loss of demand.
- Resolve unique deposit IDs from the mounted gyro, with a configurable switching margin. The inspector shows status, operational count, match count and distance. Logs include the estimated world centre and unit direction.
- Debug build clean. All 84 offline checks passed. Keen's checker validated four features and the compatibility rebuild against retail 4.1.1.97, with 90 types and 133 members checked and zero changed. Runtime activation subsequently failed. LiveOreDetection logged "InvalidOperationException: Incorrect code generation for exception block." InitialOreSnapshot was disabled only by dependency. No detector subscriptions occurred.
- SE2Core retained only the exception type and message. An isolated offline generation test with Harmony 2.3.6 and the deployed prefix reproduced the failure before guard installation. Session.Dispose contains a filtered catch nested inside a try/finally. Harmony's filter branch emits the filter start without a corresponding catch-handler marker. The reproduced stack runs from MethodPatcher.CreateReplacement through MonoMod's dynamic method emitter to RuntimeILGenerator.EndExceptionBlock. No game exception handlers were altered.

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
