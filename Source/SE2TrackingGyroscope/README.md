# Tracking Gyroscope 0.0.1

Empty Space Engineers 2 plugin for verifying the SE2Core lifecycle. No tracking, controls, gameplay hooks or key bindings are active.

## Before you run it

This is a prototype plugin, not part of the game. A plugin is code that runs inside Space
Engineers 2 with the same access to your PC as any program you start, and it is not signed or
checked by anyone. Only run it if you trust the person who gave you this zip, and back up any
save you care about first.

## Runtime verification checklist

Initial validation passed on 2026-12-15 with a Harmony module warning. See the [changelog](../../CHANGELOG.md).

Obtain permission before game launch and external log or test-world writes. Use a new disposable single-player world only. Check the real game process log, since the bootstrapper can also report loading.

1. Look for `Plugin loaded. Tracking Gyroscope 0.0.1. No gameplay hooks.`
2. Confirm `Feature "TrackingGyroscope": ON (0 hooks)` and `Engine ready. Tracking Gyroscope initialization pass complete.`
3. Verify client and server session attachment and check for failures. No visible changes are expected.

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
