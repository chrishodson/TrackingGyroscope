# Tracking Gyroscope

## Approved scope

These requirements describe planned behaviour. See the [roadmap](TODO.md) for milestones and the [changelog](CHANGELOG.md) for completed work.

The initial single-player prototype uses a vanilla gyroscope explicitly designated by the player as a **Tracking Gyroscope**. Tracking is disabled by default. Designating a block does not arm it. The final objective is a separate buildable block alongside the original. Research registration independently of the playable prototype.

## Orientation and physics

Aim the mounted gyroscope's own local forward axis from its world position toward the target. Grid orientation converts that axis into world space. Neither grid forward nor cockpit orientation determines aim. Preserve roll wherever possible.

Use native rotational physics, available torque and grid inertia. Conventional gyroscopes retain normal behaviour and contribute available torque. Never manipulate grid transforms directly or apply automatic thrust.

## Alignment acceptance check

With cockpit and grid orientation held fixed, compare two mounting
orientations 90 degrees apart. Their initial tracking axes must also
differ by 90 degrees. For each mount tested separately, alignment
should point that block's forward axis from its position toward the
target. Switching cockpits must leave the tracking axis unchanged.

## Ore detection and target selection

- Require an operational ore detector on the same grid. Actively subscribe through the native detector mechanism. Balance each acquired subscription with one release and detach event handlers on cleanup, including failures and grid changes.
- Respect detector power, range and material filters. Never scan voxels directly to bypass detection.
- Acquire the nearest eligible deposit matching the selected ore type. Use hysteresis to prevent rapid switching between similarly distant candidates. Apply that preference only while the current target remains eligible.
- Release automatic control immediately on target loss. Keep the selected ore type independent of any live deposit so the player can select an ore before detection.

## Radial selector and feedback

Prefer the native SE2 radial menu. Use native material definitions and localized names to select ore by type. Include an explicit tracking-off option. Cancelling preserves the previous selection and tracking state. Show clear tracking status, target, distance and direction. Distinguish waiting for a detection from tracking a live target.

## Pilot and grid authority

Manual pilot rotation immediately overrides tracking. Resume only after a neutral interval and successful target validation. Translational input alone does not interrupt tracking. Allow at most one actively controlling Tracking Gyroscope per grid. Other designated gyroscopes remain on standby and issue no competing commands.

## Persistence and failure handling

Support per-block preferences where feasible, stored separately from vanilla saves. Never modify vanilla save data. Restore settings disarmed if identity is uncertain. Failures must safely disable tracking and leave normal game control available.

## Architecture

Follow [Documentation/Feasibility.md](Documentation/Feasibility.md). Its inspection findings still require runtime verification. The decisions here supersede its pending-approval wording.

| Responsibility | Boundary |
|---|---|
| Target providers | Resolve eligible targets by category. Start with ore and support future categories without changing steering. |
| Alignment controller | Calculate rotation from the mounted axis and target without knowledge of ore or UI. |
| Grid coordinator | Enforce single-controller authority, pilot priority and safe release. |
| Game adapters | Isolate SE2 APIs, detector subscriptions, input observations and native rotation hooks. |
| UI | Present selection and status separately from simulation calculations. |

## Details still open

Tune switching thresholds and neutral duration during validation. Separate smoothing beyond native physics, a dedicated forward-axis marker and any additional plugin-specific power requirement remain proposals.

## Design principles

- Feel like a native Space Engineers 2 block.
- Respect existing game physics.
- Avoid instantaneous or artificial grid rotation.
- Maintain compatibility with conventional gyroscopes.
- Provide clear feedback about tracking status.
- Prevent uncontrolled rotation when tracking fails.

## Potential future target categories

These are ideas only and should not be implemented
without further approval.

- GPS coordinates
- Planetary gravity
- Sun
- Velocity vector
- Asteroids
- Friendly grids
- Other player-selected objects
- Heat (heat-seaking)
- Gravity (point down)
