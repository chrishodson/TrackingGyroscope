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

### Approved 0.0.3 interaction

- Add **Select Target** to the designated block's terminal inspector. Click a segment to confirm. Also offer a rebindable PluginKeys shortcut in the terminal and cockpit. Hold to open, move to highlight and release to select. Escape or a release without a highlight preserves the prior choice.
- Require one explicit designated recipient. Resolve ambiguity through individual terminal selection. Never silently pick a gyro. Store the selected material GUID per block for the session only. Removal clears it and replacements start empty.
- Use one native SE2 wheel with fourteen equal segments, native icons, localized names, distinct current and hover indicators, and the highlighted name in the centre. Verify Iron, Nickel, Cobalt, Copper, Gold, Silver, Platinum, Uranium, Titanium, Chromium, Lead, Magnesium, Silicon and Ice against installed definitions.
- Tracking Off requires an explicit action distinct from cancellation. Capture cursor input while open, prevent mouse steering and restore normal controls on every exit.
- Separate Avalonia presentation, simulation state and future providers. Implement ore selection only. Tracking remains disabled. No detector queries, invented distances, rotation, thrust, persistent settings or additional categories.

Implementation choices for 4.1.1.97

- PluginKeys uses Numpad 0 (`selectTarget`). The installed ActionControlMapping.def binds Numpad 1–9 and arithmetic keys but leaves Numpad 0 free. Custom bindings may differ.
- In the cockpit retain SE2's input-exclusive Quick Menu, including cursor and flight input ownership. In the terminal overlay a native RadialMenu on the owning terminal grid. Preserve the original block selection and let Escape dismiss only that overlay. Recheck focus and block identity before opening.
- Option B, refined layout. Scale the native 832-unit wheel to 88% or smaller to fit the viewport. Keep 14 native icons and darken the backing. Distinguish current selection and hover. Use separate rows for title, gyro identity, icon, material, Tracking Off and instructions. Suppress duplicate centre content on this wheel only.
- Use the terminal's single selected gyro. For cockpit access require one occupied cockpit. Multiple recipients start with no selection and require explicit cycling by ID and cell. Revalidate the server session, seat, pilot, same-grid membership, designation and identity before applying a cockpit choice.
- Store the voxel material GUID. Resolve the yield item's native icon and localized display name through the same mapping as the detector HUD. Undesignation clears the preference.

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
