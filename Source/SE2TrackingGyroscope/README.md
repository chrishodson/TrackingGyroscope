# Tracking Gyroscope 0.0.5a

Single-player terminal prototype. Open the grid's **Control Panel** and select one vanilla gyroscope. In the property inspector, choose **Designate as Tracking Gyroscope** or **Remove designation**. Wait for the state label before leaving the panel. Tracking stays off. Ore selection requests live detection only. There is no automatic movement or save integration.

The inspector shows the block's name, session number, grid cell and mount direction. Three signed X/Y/Z indicators visualize its world forward vector. It samples roughly every 400 ms. The log retains detailed coordinates and forward vectors.

The player must access the terminal through a block on the same grid. Group selections, other grids and non-gyro blocks are excluded. Designations exist only in the current session. A removed and rebuilt block starts undesignated.

## Select an ore

**Terminal.** Select one designated gyroscope and click **Select Target** beneath its designation button. Click an ore to confirm or press Escape to return to the same block without changing the selection. The button shows the current session preference.

**Keyboard.** Hold **Numpad 0** in the Control Panel or cockpit. Highlight an ore and release the key. Cockpit access requires one occupied cockpit and at least one designated gyro on its grid. For multiple gyros, keep holding and click **Choose / next gyro** and then the gyro identification row until the intended number and cell appear. No recipient is assumed.

The centre shows the highlighted name and current preference. Cyan marks the hover and white marks the current ore. Press Escape to cancel. Releasing the shortcut without a highlight also preserves the previous choice. Click **Tracking Off** to clear the ore while retaining designation. Undesignating clears the selection. Selecting an ore never enables steering.

## Cockpit target feedback

Select an ore and pilot the same grid. **Show Tracking HUD** in the designated gyro's terminal toggles its display independently of detection. The toggle defaults on for a new block. If several gyros are eligible, the last one you selected an ore for or enabled the HUD on takes display priority. Tracking Off clears the request.

The cyan circle shows the mounted forward direction. The amber diamond marks the estimated centre of the acquired deposit. Edge arrows indicate directions outside the camera view. A cue at the bottom can mean directly behind you. Turn the camera to check the bearing. Native ore markers are unchanged.

Distance and angle are measured at the gyro. The green ring means the error is below 0.5°. Fine alignment covers 0.5° through 2°, approaching alignment covers above 2° through 10°, and larger errors are misaligned. The camera may be offset from the gyro, so the two symbols can appear apart even when aligned. No steering is applied.

## Temporary orientation diagnostics

Look for `[HUD 005a]` in the plugin log. The world axes use the occupied cockpit block. The three dot products are forward, up and right in that order. Negative values indicate backward, down or left. The cyan reticle follows the gyro independently of these labels.

Each rendered snapshot reports its centre in local logical units and, where available, pixels relative to the game window's top left. Edge-clamped coordinates describe the actual edge cue. Turning the camera can move the cue without changing the physical alignment. Continuous motion does not trigger a log every frame. Switch Show Tracking HUD off, wait for detachment, then turn it back on and return to the cockpit for a fresh sample.

## Live detection diagnostics

Select an ore on a designated gyro with a working, accessible detector on the same grid. Selection can activate a native detector subscriber. No detector settings are changed. **Tracking Off** clears this gyro's demand. Other gyros or native consumers can keep a detector active.

The inspector shows ore, status, working detector count, unique matches and estimated distance in metres when available. **No Detector** means none accessible on that grid. **Detector Offline** means none operational. **Searching** includes ores excluded by detector filters. **Target Lost** indicates a previously valid deposit is no longer eligible. **Partial coverage** means the plugin could not confirm all detections already in range.

Check the plugin log for the material GUID, estimated centre and normalized world direction on target changes and approximately every five seconds while acquired. The wheel remains a selector. Build 0.0.4c passed runtime validation for milestone v0.0.4 on SE2 4.1.1.97. Confirm TargetFeedback and LiveOreDetection are ON before testing. Zero new hooks for this feature is expected. It uses the existing session update and native removal callbacks. An unavailable InitialOreSnapshot means coverage may be partial.

Look for `[Access 005]` after selecting an ore. The first reason identifies the blocking check. Flags report confirmed prerequisites and may stay false when an earlier step prevents evaluation. Only **Access granted** permits detection. **Access denied** includes native AdvancedUse returning false, a failed exact owner check or an unrelated grid. Check the reason. For recognized vanilla server blocks without block permissions, expect both gridOwner and blockOwner to be true and AdvancedUse to be unevaluated. **Identity unavailable**, **Entity unavailable**, **Permission information unavailable** and **API evaluation failure** each stop access without interpreting missing information as a native denial. Reports repeat only on changes. A blocked gyroscope prevents detector discovery.

## Keys

**Numpad 0** opens the wheel while held. To rebind, place a `keys.json` beside the deployed DLL before startup, for example `{"selectTarget":"Keyboard::O"}`. Check personal bindings first.

## Before you run it

This is a prototype plugin, not part of the game. A plugin is code that runs inside Space
Engineers 2 with the same access to your PC as any program you start, and it is not signed or
checked by anyone. Only run it if you trust the person who gave you this zip, and back up any
save you care about first.

## 0.0.3 wheel regression checklist

1. Check version 0.0.3, TrackingGyroscope ON (4 hooks), OreSelector ON (2 hooks), both sessions and no new plugin errors.
2. Without a detector, verify 14 equal slices, native icons and localized names for Iron, Nickel, Cobalt, Copper, Gold, Silver, Platinum, Uranium, Titanium, Chromium, Lead, Magnesium, Silicon and Ice. Confirm hover and current markers.
3. Try both input modes. Test Escape, empty release, explicit Off and focus loss. Confirm cancellation preserves the prior choice and cursor mode returns to normal.
4. Designate two gyros. Check cockpit access requires choosing one. Change one preference and verify the other is unaffected. Replace a block and confirm the replacement starts empty.
5. While seated, move the mouse around the open wheel. Check for unintended steering and verify normal controls immediately after closing. No detection results or distances should appear.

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
