# Tracking Gyroscope 0.0.2

Single-player terminal prototype. Open the grid's **Control Panel** and select one vanilla gyroscope. In the property inspector, choose **Designate as Tracking Gyroscope** or **Remove designation**. Wait for the state label before leaving the panel. Tracking stays off. There is no rotation, thrust, pilot input, detector or save integration.

The temporary inspector shows the block's name, session number, minimum occupied grid cell, grid-relative mount direction, world position in metres and world forward unit vector. Three signed X/Y/Z indicators visualize that vector, with zero at the center. It samples the selected block roughly every 400 ms. No cockpit direction is used.

The player must access the terminal through a block on the same grid. Group selections, other grids and non-gyro blocks are excluded. Designations exist only in the current session. A removed and rebuilt block starts undesignated.

## Before you run it

This is a prototype plugin, not part of the game. A plugin is code that runs inside Space
Engineers 2 with the same access to your PC as any program you start, and it is not signed or
checked by anyone. Only run it if you trust the person who gave you this zip, and back up any
save you care about first.

## Runtime verification checklist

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
