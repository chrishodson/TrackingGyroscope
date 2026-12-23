# Tracking Gyroscope changelog

## Unreleased

## 0.0.8 — 2026-12-22

Validated multi-gyroscope coordination on retail Steam SE2 4.1.1.97. All 383 offline checks and all eight feature compatibility checks passed.

- Select the controller explicitly through its terminal when multiple gyros are designated. Show the controller number on standby blocks and disable competing engagement. Decimal remains available for Off.
- Preserve individual targets and restrict the armed HUD to the controller. Protect pending requests against changes of pilot or controller. Disarm on controller removal, grid removal, split or block addition without automatic promotion.
- Retain native torque aggregation and the 0.0.7b solver. Added blocks conservatively invalidate control because no dedicated merge signal was verified. Ordinary construction can therefore require re-engagement.
- The dry run confirmed ambiguity rejection, terminal selection, standby, HUD priority and explicit Off. Live flight aligned Red (Up) with Nickel from 105.61° to 0.07° and Blue (Forward) with Copper from 99.32° to 0.06°. Red released before Blue armed. All 439 observed angular applications matched the queued impulses across those two bounded turn captures. Decimal Off cleared ownership and pending work at the current heading.
- Removing Yellow's designation preserved Blue control. Removing Blue's designation while armed in UI pause disarmed steering without promoting Red. Physical removal of Red with steering Off released the last detector subscription. Physical removal of an armed gyro remains untested because exiting the cockpit disarms steering.
- At unload all four engagements had ended. Camera follow was inactive in all 142 captured Off frames. Six HUD attachments detached with their parents cleared. One detector subscription was released. Session cleanup completed at 23:33:12.389 with no subsequent plugin activity or plugin errors.
- After application loop exit, SE2 reported the known `FirstLogMessageException` for `Blacklisted module detected: 0Harmony.dll (injected by Harmony)`. The game’s report sender exited with code 0. Continue monitoring without suppression.
- Future authorized flight tests default to live mode with steering Off. Reserve dry run for a specific identified risk. The plugin's fallback for missing or invalid settings is unchanged.

## 0.0.7 — 2026-12-22

Validated build 0.0.7b on retail Steam SE2 4.1.1.97. The tag preserves the tested build identifier. Steering starts Off and dry run remains the launch default.

- Copper alignment began at 38.797°. The controller settled at 0.069630° on tick 403 after 250 ms of qualification. The HUD displayed Aligned. Error reached 0.065718° five seconds later and 0.061801° before UI pause. No renewed aiming correction occurred during 874 settled samples. Absolute roll stayed below 0.000003°/s during the hold.
- All 220 observed plugin applications matched the native angular consumer, grid, tick and recorded impulse. The bounded trace began at tick 187. Tick 407 still showed the previous slot with no application sample, followed by an absent slot. The trace does not establish an application on that tick.
- The flight hold never drifted to 0.5°. Offline tests confirmed hold at 0.49°, renewed correction at exactly 0.50° and only one restart during alternating boundary samples at 30, 60 and 120 Hz. Three closed-loop simulations recovered from 0.51° with final errors of 0.0599° to 0.0716°.
- After UI pause and revalidation, Decimal Off cleared the pending command and seeded the solver at the current attitude. The handoff finished by key release. The pilot reported no roll or snap-back. All 43 captured Off frames showed camera follow inactive. The unload path resets follow state and clears seat bindings. This run exited with steering already Off.
- One HUD attachment detached with its parent cleared. One detector subscription was released and session cleanup completed at 16:48:27.981. No later plugin activity or plugin exception was logged.
- After application loop exit, SE2 reported `FirstLogMessageException` for the startup warning `Blacklisted module detected: 0Harmony.dll (injected by Harmony)`. The stack identifies module detection and shutdown reporting. The game's reporter logged a successful send and exited with code 0. Continue monitoring without suppression.

### 0.0.7b — Matched angular impulse application

- In 0.0.7a the first live turn settled at 0.072° but retained roll. Error drifted to 0.305° before Off. The 222 measured applications were consistent with the target consumer blending the inertia response toward the impulse direction. The turn did not reach the 0.5° recovery boundary after settling.
- Route the piloted grid's live target-mode rate solve through SE2's angular impulse consumer. Check scene, server update and live component identity. Cancel outstanding commands on release. Keep the existing torque limits, damping, roll input, camera and heading handoff.
- SE2 4.1.1.97 passed Debug and rebuilt Release compatibility for all eight features. Harmony generated the combined hooks offline. All 358 offline checks passed, including the installed angular consumer with asymmetric inertia and existing roll.

### 0.0.7a — Alignment stability, offline verification

- The 0.0.7 powered trace showed status changes around 0.5°. The per-tick capture ended before the repeated crossings.
- Aim at zero with velocity-dependent braking. Require 250 ms continuously below 0.25° at low swing rate, then hold until 0.5°. Powered cockpit and terminal indicators use the same settled state. Extend the bounded trace to record qualification, hold and renewed correction.
- Both builds passed compatibility against 4.1.1.97. All 341 checks passed. Flight testing identified the residual roll addressed in 0.0.7b.

### 0.0.7 — Automatic rotation refinements, offline verification

- Added angular-mode cockpit sampling and extended coherent mouse detection to six updates. Digital takeover remains immediate. At 60 Hz, sustained 0.0114 yaw triggers on sample two and 0.0036 on sample six.
- Reserve two simulation steps of measured closing travel when braking. Correct drift from 0.5° to below 0.65° after 250 ms outside tolerance. Larger errors resume correction immediately.
- Reject stale pending commands before renewal and reject an empty cockpit selection. Use the current-heading handoff on gyro power loss while control is authorized.
- Debug and Release passed all eight compatibility checks on retail 4.1.1.97. All 324 offline checks passed. The alignment thresholds were subsequently revised in 0.0.7a.

## 0.0.6 — 2026-12-22

Validated automatic rotation on retail Steam SE2 4.1.1.97 with build 0.0.6g. The local tag preserves the tested binary version in source. Steering starts Off. The default configuration and the restored deployment settings both select dry run.

- Dry run left the native solver in control. Right Arrow disengaged immediately. A sustained mouse turn triggered on the fifth qualifying sample. Free-look alone left steering active across 154 held polls with no cockpit writes.
- The powered Right Arrow test began at 19.86° from Copper. Update 2051 accepted 0.015 yaw and disengaged steering on the same tick. The mouse test began at 13.14°. Updates 2623–2627 accumulated five samples in 78 ms. Both tests cleared pending commands on disengagement, seeded the native target at the measured craft attitude and passed the pilot delta to native flight control. The player confirmed both handoffs visually. No snap-back, camera jump or automatic re-engagement was observed.
- A separate explicit engagement held alignment for 151 captured settled ticks, ending at 0.453°. The native target solver stayed out of the controlled path. Decimal Off cleared the command and the handoff completed.
- At world exit steering was Off, with no pending command or handoff. All 16 final Off frames showed camera follow inactive. The session cleanup path resets the follow state. Both HUD attachments detached with their parents cleared. One detector subscription was released. Both sessions ended with no subsequent plugin activity or plugin exception logged.
- At 13:20:08 SE2 surfaced the startup warning through `DiagnosticReporter.ReportIfNeeded` during disposal as `FirstLogMessageException` with `LogWarning`. The message was "Warning: line 276: Blacklisted module detected: 0Harmony.dll (injected by Harmony)". The stack contained no plugin frames. Keep monitoring without suppression.

### 0.0.6g — Cockpit takeover, offline verification

- Detect digital pitch, yaw and roll at the native cockpit write. Keep immediate analog takeover above the existing deadband. Accumulate consistent smaller turns per axis over at most five client updates. Clear history on reversals, drift, gaps and context changes. Preserve the native handoff, explicit re-engagement, camera follow and Decimal Off.
- Offline replay of 0.0.6f samples detected Right Arrow at update 19502 and the gradual mouse sweep at 1865. Free-look windows 8 and 9 stayed neutral. The camera offset tag can remain after the control is released, so the held flag takes precedence.
- Debug and Release passed all eight compatibility checks on 4.1.1.97. All 305 offline checks passed. No deployment or powered test.

### 0.0.6f — Cockpit input diagnostics, offline only

- Subsequent runtime check with steering Off confirmed right yaw at 0.015, mouse yaw up to 0.0114 in the requested comparison, and camera-only movement with no cockpit write. The old 0.02 gate missed both flight inputs.

- Added opt-in bounded action tracing for local cockpit rotation and third-person free-look, paired with the existing takeover decision, client control writes and native reticle results. Steering, 0.02 deadband, manual disengagement and camera follow remain unchanged.
- Compared reticle-mode inputs offline. Full digital yaw produces 0.015. Small analog events can also stay under the per-sample gate. Live signal reliability is pending.
- Debug and Release passed compatibility against 4.1.1.97 for eight features. All 288 offline checks passed. No deployment or game launch.

### 0.0.6e — Third-person camera follow, offline only

- The 0.0.6d trace confirmed Decimal Off cleared the command and the craft held its release heading. The third-person camera caught up only after the stationary native follow target was reset.
- Advance the native reticle target by actual grid rotation during live exclusive control in external third-person mode 0. Preserve the local offset and native smoothing. Skip free-look and give the existing handoff priority. Decimal input, steering gains and solver routing are unchanged.
- Debug and Release compiled without warnings or errors. All 278 offline checks passed including replay of the captured turn. Keen verified all seven features, 129 types and 224 members on 4.1.1.97. The Harmony probe generated the updated reticle hook. No deployment or launch.

### 0.0.6d — Input and camera diagnostics, offline only

- Archived the closed 0.0.6c session log and extracted Turn and Pose traces. Manual and detector releases worked in playtesting. The reported Decimal failure could not be attributed to a specific press. Rendered view lag was visible with matched client and server attitudes.
- Added steering shortcut edge IDs, input and focus context, rejection reasons, command state and handoff correlation. Added bounded manual and powered camera samples on the same client update. No steering, handoff or camera behavior changes intended.
- Debug and Release compiled with zero warnings or errors. All 265 offline checks passed. Keen verified seven features, 128 game types and 220 members against 4.1.1.97. Offline Harmony hook generation passed. No deployment or launch.

### 0.0.6c — Steering release and view diagnostics, offline only

- Manual rotation switches steering Off and retains the selected ore. Neutral input and detector recovery cannot rearm it. Reject a steering shortcut interrupted by manual rotation.
- Seed the native target at current attitude on release and guard against stale delivery. Preserve native damping, gains and tolerance. Added bounded pose diagnostics without camera writes.
- Debug and Release built cleanly. All 258 offline checks passed. Keen verified seven features on 4.1.1.97. Standalone Harmony generation passed for input, reticle, solver and application hooks. No deployment or powered test.

### 0.0.6b — Runtime investigation, validation incomplete

- Archived five session logs. Manual takeover returned control to the native solver with an existing heading mismatch. Detector loss disarmed steering. The reported snap-back and cockpit view behaviour remain unresolved.
- Revised DESIGN.md to require explicit re-engagement after manual rotation, release without heading return and cockpit camera follow. No gameplay changes in this review.

### 0.0.6b — Native target handoff, offline checks

- Moved the choice of solver to the prefix of the grid-level ComputeTorqueTarget. A validated live request uses the native rate solver exclusively, even when settled. A dry run observes and passes through. Unrelated jobs cannot consume the request. Release or override revokes outstanding authorization. Gains, alignment tolerance, native application, pilot target and thrust controls are unchanged.
- Retained bounded tracing and added nativeTargetRan to distinguish original solver execution from rate substitution. The before slot now precedes either computation.
- Both builds completed without warnings or errors. All 227 checks passed, including the recorded IsZero inputs and modeled command buffer sequence at ticks 186–188. Keen's checker accepted all seven features on 4.1.1.97. Offline Harmony generation and prefix/postfix registration passed. Deployment and runtime validation remain pending.

### 0.0.6a — Diagnostic capture

- Added one bounded trace per steering engagement. Record the first tolerance entry and rebound, native target orientation, command disposition, computed impulses, application input and observed velocity change on matched server updates. No changes to gains, thresholds, solver selection or handoff.
- Debug and test builds passed with no warnings or errors. All 204 offline checks passed. Keen's checker accepted all seven features on 4.1.1.97. Harmony generated replacements for both computation and both application jobs offline.
- Captured 120 updates. Entry was tick 174, rebound tick 188. The native near-zero branch matched ticks 186 and 187. An addition queued by the original target solver while the component was absent could survive the subsequent rate solver removal. No application measurement was available on those two ticks. Archived the trace in the ignored project-local log `.local/Powered-0.0.6a-172152.log`.

### 0.0.6 — Automatic rotation, powered test failed

- Added independent, session-only steering via the designated gyro's terminal and Numpad Decimal. The initial mode is **DRY RUN** and starts disarmed. No pilot action in the game changes dry run to live.
- Added a mounted-axis controller with torque and inertia limits, a 10°/s rate cap, progressive braking, manual override and explicit re-engagement after loss. Both native rotation modes use the angular-rate calculation. No thrust or transform writes.
- Debug build and test build completed with zero warnings and errors. All 198 offline checks passed, including three torque-limited simulations. Keen's checker accepted all six features on 4.1.1.97 and confirmed 117 types and 192 members. Harmony generated replacements for UpdateControlData, ComputeTorqueAngular and ComputeTorqueTarget in an isolated offline probe.
- Dry run passed, including zero command at 0.355° while stationary, manual roll override and explicit Off. Powered target mode reached 0.450° from 10.613° and rebounded to 11.279°. Pilot disabled steering at 17:11:24.657. The original one-second samples cannot establish the cause. Archived the powered plugin log locally under `.local/Powered-0.0.6-171005.log` with 25 command samples.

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
