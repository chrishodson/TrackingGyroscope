# Tracking Gyroscope

## Objective

Create a new type of gyroscope for Space Engineers 2
that automatically orients a grid toward a selected target.

## Confirmed requirements

- Block name: Tracking Gyroscope.
- Provide a distinct buildable block alongside the original gyroscope.
- Automatic rotational alignment toward a selected target.
- The physical mounting orientation of the gyroscope
  determines its tracking direction.
- The gyroscope's local forward axis points toward
  the selected target.
- Tracking direction is independent of cockpit orientation.
- Grid orientation transforms the mounted block into world space.
  Grid forward never replaces the block's own forward axis.
- Radial selector wheel for target selection.
- Initial target category: Ore.
- Ore selection by material type.
- Architecture capable of supporting additional target
  categories in future versions.

## Alignment acceptance check

With cockpit and grid orientation held fixed, compare two mounting
orientations 90 degrees apart. Their initial tracking axes must also
differ by 90 degrees. For each mount tested separately, alignment
should point that block's forward axis from its position toward the
target. Switching cockpits must leave the tracking axis unchanged.

## Proposed behaviour — awaiting final confirmation

- Track the nearest matching ore deposit.
- Require an operational ore detector.
- Respect the ore detector's detection range.
- Apply rotational control only.
- Never automatically apply thrust.
- Preserve roll where possible.
- Smooth acceleration and deceleration.
- Suspend tracking during manual rotation input.
- Stop tracking when the target is lost.
- Require electrical power.
- Display a visible forward-direction indicator.
- Persist individual block settings between sessions.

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
