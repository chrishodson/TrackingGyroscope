# Tracking Gyroscope roadmap

Tracking Gyroscope aligns a ship with a selected target in Space Engineers 2. The designated gyroscope’s mounted forward axis sets the aiming direction. The pilot controls thrust and decides when to engage steering.

**Last verified milestone** — v0.0.7 (validated build 0.0.7b). The original plan through v0.1.0 remains in place. The three items below share the highest priority after v0.1.0. Their order does not imply separate release dates.

## Highest priority after v0.1.0

### P1 · Show cockpit-relative orientation in the terminal

Players should be able to select the right gyro without interpreting grid coordinates or rotating the ship.

- [ ] Display the mounting direction in plain English relative to the active cockpit. Use **Forward**, **Backward**, **Left**, **Right**, **Up** or **Down**.
- [ ] Identify the reference cockpit and refresh the label when the pilot changes seats. If the reference is ambiguous or unavailable, say so.
- [ ] Keep raw grid axes and cell coordinates available in diagnostics. The label describes the mount and does not change the steering axis.

**Acceptance test** — On the three-gyro test ship, confirm that the terminal identifies the Up, Forward and Left mounts and agrees with their HUD reticles. Looking around should leave the labels unchanged.

### P1 · Refine the selector wheel

- [ ] Simplify the centre panel. Prioritize the selected target, distance when available, tracking status and an accessible **Tracking Off** control.
- [ ] Move internal identifiers, coordinates and diagnostic counters out of the normal wheel.
- [ ] Make the hovered item, current selection and targets without a live detection easy to distinguish. Keep eligible ores selectable while searching.
- [ ] Design category navigation together with the new target types. Evaluate a parent wheel while keeping ore selection quick.
- [ ] Preserve terminal click selection, cockpit hold-and-release, Escape to cancel and neutral release without changing the selection.

**Acceptance test** — Select Copper in the terminal, switch to Nickel from the cockpit, then cancel a third selection. Both interfaces should still show Nickel. Verify that the controls remain readable at different UI scales and that selecting a target never engages steering by itself.

### P1 · Expand target categories

Keep the target-specific logic separate from alignment and steering. These are candidate categories. Feasibility and implementation order remain open.

| Candidate | First question to resolve |
|---|---|
| GPS coordinates | Which waypoints can the pilot select, and what happens if one is deleted? |
| Planetary gravity | Should the pilot choose between pointing along gravity and against it? |
| Sun | Which game data gives the current direction to the sun? |
| Velocity vector | Which reference frame applies, and when is speed too low for a reliable direction? |
| Asteroids | Should the gyro aim at the centre, a surface point or a player-selected location? |
| Friendly grids | How should the picker handle ownership changes, lost visibility and despawning? |
| Other player-selected objects | Which objects expose a stable, permitted target position? |

- [ ] Support both position targets and direction-only targets. Omit distance for directions without a meaningful range.
- [ ] Verify game API support and access rules for each category before implementing it.
- [ ] Test switching between ore and another category, cancellation, invalid targets and target loss.

**Acceptance test** — A pilot can switch categories, see the current target and return to ore selection. Changing targets clears stale guidance and requires deliberate steering engagement. Losing a valid target releases automatic control.

## Path to v0.1.0

| Version | Status | Scope |
|---|---|---|
| v0.0.1 | Complete | Load the plugin and verify game sessions. |
| v0.0.2 | Complete | Designate a stock gyro and identify its mounted axis. |
| v0.0.3 | Complete | Select ore through the terminal and cockpit wheel. |
| v0.0.4 | Complete | Acquire live deposits and clean up detector subscriptions. |
| v0.0.5 | Complete | Display targeting feedback and verify three mount orientations. |
| v0.0.6 | Complete | Validate rotation commands in dry-run mode, then test independent steering, manual override and disengagement. |
| v0.0.7 | Complete | Refine manual takeover, braking, alignment stability and failure handling. |
| v0.0.8 | Next | Coordinate multiple gyros with one active steering authority per grid. |
| v0.0.9 | Planned | Persist per-block preferences and restore steering disarmed. |
| v0.1.0 | Planned | Validate the complete single-player ore-tracking prototype. |

## Remaining backlog after v0.1.0

### Dedicated buildable block

- [ ] Establish a supported way to register a unique block, preserving the vanilla gyroscope.
- [ ] Add a build-menu entry and icon. Define construction costs, power requirements and torque.
- [ ] Test placement, construction, reload and save compatibility when the plugin is absent.

### Construction and mounting

- [ ] Add a physical forward arrow, a placement indicator and a temporary alignment guide.
- [ ] Evaluate an optional block-relative direction override for ships where remounting is impractical.

### HUD and diagnostics

- [ ] Use a dark translucent background, cyan accents and higher contrast for the Aligned state.
- [ ] Reduce overlap at screen edges and check placement alongside the vanilla HUD.
- [ ] Add an optional debug mode for detailed coordinates, entity IDs, counters and diagnostic logging.
- [ ] Investigate the recurring Harmony blacklist warning at shutdown. No plugin failure was identified through v0.0.7.

### Ore targeting accuracy

- [ ] Compare aiming at a deposit’s bounding-box centre with aiming at occupied ore within irregular deposits.
- [ ] Measure lateral error at different ranges while respecting native detection limits.

### Multiplayer

- [ ] Investigate server-authoritative target selection, steering and synchronization.
- [ ] Validate permissions, ownership changes, competing pilots and disconnect cleanup.

## Maintaining this roadmap

Keep implementation tasks and unresolved defects in [TODO.md](TODO.md), agreed behaviour in [DESIGN.md](DESIGN.md) and completed changes in [CHANGELOG.md](CHANGELOG.md). Mirror the three P1 headings at the top of the post-v0.1.0 section of TODO.md.
