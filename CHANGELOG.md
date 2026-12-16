# Tracking Gyroscope changelog

## Unreleased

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
