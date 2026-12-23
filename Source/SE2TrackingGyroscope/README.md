# Tracking Gyroscope 0.0.8

## Choosing a controller

With multiple designated gyros on the piloted grid, open the intended gyro's terminal, select an acquired ore and click **Enable Steering**. Close the terminal to leave UI pause. Other designated gyros show **Standby** and identify the controller. They keep independent ore and HUD settings. Their steering buttons stay disabled while another gyro controls the grid.

Tap **Numpad Decimal** to disengage, or switch steering off on the controller. Then explicitly enable the next gyro. Decimal can engage only when exactly one gyro is designated, even if only one of several has acquired a target. Hiding the controller HUD hides the tracking display until steering is Off or that HUD is enabled again.

Removing the controller never activates a replacement. Splitting the grid or adding blocks can disengage steering. This precaution covers potential merges as well as ordinary construction. Recheck the grid and explicitly engage again if appropriate.

## Cockpit input comparison

For a future approved diagnostic launch, use local `steering.json` with `{"DryRun":true,"Diagnostics":true,"PilotDiagnostics":true,"Deadband":0.02}`. PilotDiagnostics defaults to false. Check for `Pilot input capture requested=True` and PilotInputTrace ON. Keep steering Off. In the same seated third-person view, pause at least one second between attempts. Compare the first nonzero event and the later reticle poll for each attempt. Use the bound actions if remapped.

| Attempt | Expected dispatch and native client evidence | Expected decision at reticle defaults |
| --- | --- | --- |
| Tap then hold digital yaw in separate attempts, free-look off | Left or Right with signed magnitude 1, control write and yaw magnitude 0.015. Check whether the tap ends before the reticle poll. | Digital on the first accepted write, even below 0.02. |
| Small deliberate horizontal mouse sweep, free-look off | Analog dispatch followed by cockpit write. At default sensitivity, 19 counts yield 0.0114 yaw. | Accumulated on the second consecutive 0.0114 sample. A single 34-count sample yields 0.0204 and triggers Immediate. |
| Repeat the sweep with free-look held and no flight input | Expect freeLookDelta, no corresponding cockpit write and neutral processed axes at the next poll. Check both tag and held state. | Camera movement alone should never trigger takeover. |

The cockpit write exposes separate digital look and roll fields. Detection runs independently of optional tracing. The analog instantaneous threshold defaults to 0.02. For smaller turns, either pitch or yaw must reach 0.020 total travel in two to six consecutive client updates. The angular controller scales its input into target-mode units for this decision using the native coefficients. Reversals and values below 0.002 clear that axis. Held values count once per update. At 60 Hz, the second sample arrives about 17 ms after the first and the sixth about 83 ms after the first. Very slow deliberate turns may be filtered, and sufficiently strong coherent drift can resemble deliberate motion.

Free-look, focus loss, seat changes, missing updates and steering transitions reset accumulated travel. The held flag takes precedence over a lingering camera offset. After takeover the existing current-heading handoff passes native pilot input through once. Re-engagement must be explicit.

Each [Pilot n] window begins on nonzero rotation or third-person free-look dispatch. Limits per seat are nine attempts, each ending after 15 quiet client updates, 120 updates, 384 rows or seat exit. Rows retain callback order within a client update. Raw PYR means signed pitch, yaw and roll at native action dispatch before sensitivity, with release recorded as zero. Control names identify the mapping, not a physical device ID. A control row pairs the raw event with processed axes and the actual override decision inside that callback. A poll can reuse held values without a new raw event. Blank fields are unavailable.

clientWrite reports completion of the native cockpit control write. gridRotation is the client grid's control vector in grid axes. reticleResult records native execution and the resulting client target. Correlate separate pose and solver logs by pose and monotonic ms. Client update numbers are local counters. Client writes alone cannot prove server acceptance or craft motion.

## Third-person follow

In external third-person mode 0, live steering advances the native follow target with measured grid rotation. The game still smooths the view. Check `followApplied` in the bounded view trace against the client grid and target quaternions. Expect no corrections during free-look, first-person, dry run or manual takeover. Stationary frames and the initial reference sample may also report false.

## Shortcut and camera diagnostics

With diagnostics enabled, follow one `[SteerKey n]` ID from the configured steering key's press through the decision, UI checks where applicable, server validation and state transitions. Release uses the same ID and may precede asynchronous validation. An Off press bypasses the engagement focus gate as before. Its result includes command and handoff flags and the matching pose number. A key edge means a state change at SE2's OnBeforeProcessInput poll. A tap entirely between polls cannot be confirmed. No typed text or unrelated keys are recorded by this trace.

For a future authorized comparison, start with a short manual turn while steering is Off. Release the controls for at least 16 client updates before the next turn. Keep the seat, camera mode and free-look state unchanged. Compare `[View n]` runs labelled manual and live. Dry run is labelled separately. Up to six manual windows per seat and one window per active engagement keep the first 72 and last 48 samples, with up to 16 updates after release. Logs export asynchronously.

Each frame number counts eligible client updates. Compare controller, composition, mode index, inside (third-person camera forced inside), observingSeat and both free-look flags before comparing turns. Each sample reads gridQ, seatQ, renderQ and the projection direction together. targetQ is the native target. followQ and followPoint reconstruct the native target-based aim before smoothing. They do not prove that branch ran. Check operable and free-look first. Blank values mean unavailable. Use monotonic ms to compare with the separate server traces.

## Temporary steering trace

For a powered target-mode turn, check `consumer=angular` on matched application rows. Compare the axial component of actual and desired angular velocity with the observed change during braking. A cancelled solve must not apply. A missing application sample (`?`) can occur after a zero solve. Do not infer zero torque from missing data.

With diagnostics enabled, look for `[Turn n]` in the plugin log. The trace retains 180 updates before the first error below 0.25°, up to 1,200 updates for qualification and hold, and 180 updates after the first renewed correction at 0.5°. Release closes the window early. Each engagement exports at most 1,561 rows. Compare `qualifiedMs`, `swingDegPerSec`, `settled` and `correctionGoalDegPerSec` with the resulting rate command and observed angular velocity. The powered indicator turns green after 250 ms below 0.25° with swing at most 0.25°/s and sufficient braking margin. It clears at 0.5°.

Read each row using its tick and monotonic millisecond stamp. Log line timestamps reflect deferred export. World angular velocities are in rad/s. The target path records grid orientation, the solver's native target argument and the stored target before and after computation. Angular mode has no native target quaternion.

In target mode expect nativeTargetRan=False with a consumed exclusive rate request even at zero correction. Expect True during dry run and any captured fallback to vanilla. Release ends the turn trace.

The separate [Pose n] capture keeps up to 12 early samples and 60 recent server updates, including up to 16 updates starting at release. Compare shipQ, receivedQ and solverQ against client gridQ, seatQ, priorQ, seedQ and outputQ. Look for a single current-attitude seed and any pilot delta in outputQ. A pending handoff expires after 30 server updates with a warning if native delivery is unconfirmed.

Use serverMs, clientMs and renderMs for timing. Zero timestamps and empty values mean unobserved. rotationDeg and incrementDeg are native first-person state. Presence alone cannot establish the active view. viewProjectionW is the spatial part of the render matrix's clip-W column for comparing perspective view direction with the client seat.

Computed impulses are grid-local. `applyInput` is the slot at the matched native application job. `appliedDeltaOmega` measures the world angular velocity change across that job. The final effective impulse is not separately exposed. A missing slot is marked `absent`. A question mark means the value could not be observed, including when no matching application ran. Neither means a measured zero. A consumed command indicates that the rate argument was set or the solver returned. Check the application columns independently.

Single-player terminal prototype. Open the grid's **Control Panel** and select one vanilla gyroscope. In the property inspector, choose **Designate as Tracking Gyroscope** or **Remove designation**. Wait for the state label before leaving the panel. Selecting an ore requests detection only. Steering starts off every session.

## Steering preflight

For authorized flight tests, default to **LIVE**. Use **DRY RUN** only when a specific risk justifies a non-powered check. Confirm the loaded version, mode and steering Off in the startup log before engagement. Allow room to turn.

1. Sit in the cockpit of an unparked, dynamic grid you own. Use a working gyro and same-grid detector. Select an ore with **Numpad 0** and wait for a valid target.
2. With one designated gyro, tap **Numpad Decimal**. With several, open that gyro's terminal from the cockpit and click **Enable Steering**. Close the terminal to leave UI pause. Only one gyro can steer. Its HUD has priority if enabled.
3. Confirm **Steering LIVE · Active** for powered tests. Closing the terminal while armed can start rotation. Compare the mounted direction with the target and inspect `[Steer]` logs for the native mode, error in degrees, world correction axis and actual and desired rates in rad/s. The command cap is approximately 0.17453 rad/s.
4. Pitch, yaw or roll to disengage. Steering must stay Off with the ore selected after input goes neutral. Translation alone should have no effect. Opening the wheel suspends steering.
5. Only while steering is active, tap the steering key or turn off **Enable Steering** to disarm without clearing the ore. Target loss or replacement, changing ore, Tracking Off, power or access loss, and leaving the seat require explicit re-engagement.

The plugin reads the local `steering.json` beside the deployed DLL at startup. Set `DryRun` to `false` before an authorized live launch. Missing or invalid configuration still falls back to dry run. Deadband accepts 0 through 0.1. Diagnostics controls periodic command samples. Both modes require explicit engagement in game.

The inspector shows the block's name, session number, grid cell and mount direction. Three signed X/Y/Z indicators visualize its world forward vector. It samples roughly every 400 ms. The log retains detailed coordinates and forward vectors.

The player must access the terminal through a block on the same grid. Group selections, other grids and non-gyro blocks are excluded. Designations exist only in the current session. A removed and rebuilt block starts undesignated.

## Select an ore

**Terminal.** Select one designated gyroscope and click **Select Target** beneath its designation button. Click an ore to confirm or press Escape to return to the same block without changing the selection. The button shows the current session preference.

**Keyboard.** Hold **Numpad 0** in the Control Panel or cockpit. Highlight an ore and release the key. Cockpit access requires one occupied cockpit and at least one designated gyro on its grid. For multiple gyros, keep holding and click **Choose / next gyro** and then the gyro identification row until the intended number and cell appear. No recipient is assumed.

The centre shows the highlighted name and current preference. Cyan marks the hover and white marks the current ore. Press Escape to cancel. Releasing the shortcut without a highlight also preserves the previous choice. Click **Tracking Off** to clear the ore while retaining designation. Undesignating clears the selection. Selecting an ore never enables steering.

## Cockpit target feedback

Select an ore and pilot the same grid. **Show Tracking HUD** in the designated gyro's terminal toggles its display independently of detection. The toggle defaults on for a new block. While disarmed, if several gyros are eligible, the last one you selected an ore for or enabled the HUD on takes display priority. Tracking Off clears the request.

The cyan circle shows the mounted forward direction. The amber diamond marks the estimated centre of the acquired deposit. Edge arrows indicate directions outside the camera view. A cue at the bottom can mean directly behind you. Turn the camera to check the bearing. Native ore markers are unchanged.

Distance and angle are measured at the gyro. The green ring means the error is below 0.5°. Fine alignment covers 0.5° through 2°, approaching alignment covers above 2° through 10°, and larger errors are misaligned. The camera may be offset from the gyro, so the two symbols can appear apart even when aligned. The steering line reports activity independently of alignment.

## Temporary orientation diagnostics

Look for `[HUD 005a]` in the plugin log. The world axes use the occupied cockpit block. The three dot products are forward, up and right in that order. Negative values indicate backward, down or left. The cyan reticle follows the gyro independently of these labels.

Each rendered snapshot reports its centre in local logical units and, where available, pixels relative to the game window's top left. Edge-clamped coordinates describe the actual edge cue. Turning the camera can move the cue without changing the physical alignment. Continuous motion does not trigger a log every frame. Switch Show Tracking HUD off, wait for detachment, then turn it back on and return to the cockpit for a fresh sample.

## Live detection diagnostics

Select an ore on a designated gyro with a working, accessible detector on the same grid. Selection can activate a native detector subscriber. No detector settings are changed. **Tracking Off** clears this gyro's demand. Other gyros or native consumers can keep a detector active.

The inspector shows ore, status, working detector count, unique matches and estimated distance in metres when available. **No Detector** means none accessible on that grid. **Detector Offline** means none operational. **Searching** includes ores excluded by detector filters. **Target Lost** indicates a previously valid deposit is no longer eligible. **Partial coverage** means the plugin could not confirm all detections already in range.

Check the plugin log for the material GUID, estimated centre and normalized world direction on target changes and approximately every five seconds while acquired. The wheel remains a selector. Build 0.0.4c passed runtime validation for milestone v0.0.4 on SE2 4.1.1.97. Confirm TargetFeedback and LiveOreDetection are ON before testing. Zero new hooks for this feature is expected. It uses the existing session update and native removal callbacks. An unavailable InitialOreSnapshot means coverage may be partial.

Look for `[Access 005]` after selecting an ore. The first reason identifies the blocking check. Flags report confirmed prerequisites and may stay false when an earlier step prevents evaluation. Only **Access granted** permits detection. **Access denied** includes native AdvancedUse returning false, a failed exact owner check or an unrelated grid. Check the reason. For recognized vanilla server blocks without block permissions, expect both gridOwner and blockOwner to be true and AdvancedUse to be unevaluated. **Identity unavailable**, **Entity unavailable**, **Permission information unavailable** and **API evaluation failure** each stop access without interpreting missing information as a native denial. Reports repeat only on changes. A blocked gyroscope prevents detector discovery.

## Keys

**Numpad 0** opens the wheel while held. **Numpad Decimal** toggles steering. Numpad 1 is reserved for a native camera binding. To rebind, place a `keys.json` beside the deployed DLL before startup, for example `{"selectTarget":"Keyboard::Numpad0","enableSteering":"Keyboard::NumpadDecimal"}`. Check personal bindings first.

## Before you run it

This is a prototype plugin, not part of the game. A plugin is code that runs inside Space
Engineers 2 with the same access to your PC as any program you start, and it is not signed or
checked by anyone. Only run it if you trust the person who gave you this zip, and back up any
save you care about first.

## 0.0.3 wheel regression checklist

1. Check version 0.0.8, all eight features ON, both sessions and no new plugin errors.
2. Without a detector, verify 14 equal slices, native icons and localized names for Iron, Nickel, Cobalt, Copper, Gold, Silver, Platinum, Uranium, Titanium, Chromium, Lead, Magnesium, Silicon and Ice. Confirm hover and current markers.
3. Try both input modes. Test Escape, empty release, explicit Off and focus loss. Confirm cancellation preserves the prior choice and cursor mode returns to normal.
4. Designate two gyros. Check cockpit access requires choosing one. Change one preference and verify the other is unaffected. Replace a block and confirm the replacement starts empty.
5. While seated, move the mouse around the open wheel. Check for unintended steering and verify normal controls immediately after closing. With no detector, no deposit distance should appear.

## 0.0.2 regression checklist

0.0.2 passed in-game validation on 2026-12-16. Monitor the existing warning `Blacklisted module detected: 0Harmony.dll (injected by Harmony)` and the `BlacklistedPlugin` tag without suppressing either.

Obtain permission before game launch and external log or test-world writes. Use a new disposable single-player world only. Check the real game process log, since the bootstrapper can also report loading.

1. Check for version 0.0.2, `Feature "TrackingGyroscope": ON (4 hooks)`, and client and server session attachment.
2. On a stationary grid mount two gyros 90 degrees apart. Select each individually. Verify different identities, positions and perpendicular forward vectors. Compare with the actual block faces. Switching cockpits should leave the mount axes unchanged.
3. Designate A, confirm B remains vanilla, designate B, then remove A's designation. Close and reopen the terminal. B alone should remain designated. Check group and non-gyro selections show no toggle.
4. Remove B and rebuild it in the same place. Check the replacement has a new identity and no designation. Check normal terminal controls still work.
5. Compare manual pitch, yaw, roll, translation and coasting before and after designation. No automatic commands should occur. Reloading a test session should clear all designations.
6. If the control is missing, check for `Control Panel gyroscope inspector attached.` or a missing property list diagnostic. The native inspector layout and server event timing require live verification.

## Known limits

- Prototype: single player only unless stated otherwise.
- Built against Space Engineers 2 4.1.1.97 (Steam). A game update can break it.

## Logs

- Plugin: `%APPDATA%\SpaceEngineers2\TrackingGyroscope\`
- Game: `%APPDATA%\SpaceEngineers2\Temp\Logs\` (search for "Plugin NOT loaded" if nothing happens)

## Third-party

Uses [Harmony](https://github.com/pardeike/Harmony) (`0Harmony.dll`), MIT licence - see
`0Harmony-LICENSE.txt`.

## Build from source

See the [offline build record](../../Documentation/Build-0.0.1.md). The template's run-game.ps1 launches SE2 by default. Use both -NoBuild and -NoLaunch when staging an existing Debug build.

For offline tests use the same isolated PowerShell environment from the project root. Build `Source\OfflineChecks` with the local feed and pass the resolved Game2 folder as the only argument to `dotnet Source\OfflineChecks\bin\Debug\net9.0\OfflineChecks.dll`. The checks use the plugin's actual pose and designation sources. They do not start the game or simulate the terminal.
