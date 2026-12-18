# Tracking Gyroscope

## Approved scope

These requirements describe planned behaviour. See the [roadmap](ROADMAP.md) for milestones and priorities, the [task list](TODO.md) for open work and the [changelog](CHANGELOG.md) for completed work.

The initial single-player prototype uses a vanilla gyroscope explicitly designated by the player as a **Tracking Gyroscope**. Tracking is disabled by default. Designating a block does not arm it. The final objective is a separate buildable block alongside the original. Research registration independently of the playable prototype.

## Orientation and physics

Aim the mounted gyroscope's own local forward axis from its world position toward the target. Grid orientation converts that axis into world space. Neither grid forward nor cockpit orientation determines aim. Preserve roll wherever possible.

Use native rotational physics, available torque and grid inertia. Conventional gyroscopes retain normal behaviour and contribute available torque. Never manipulate grid transforms directly or apply automatic thrust.

## 0.0.5 target feedback

- Provide visual feedback only. No steering, thrust, changes to game permissions, vanilla content or native ore markers.
- While piloting the relevant grid with an ore selected, display a compact native-style panel with localized ore, state, metres and angular error in degrees. Respect HUD visibility where practical, scale to the viewport and keep instruments clear. Keep coordinates, internal IDs and subscription diagnostics in development logs.
- Project the mounted world forward direction as a cyan reticle and only the acquired deposit centre as an amber diamond. Use subtle edge cues for off-screen and rear directions. Show green for alignment. Camera orientation affects projection only.
- Measure the angle between actual mounted forward and normalized target minus gyro position with double precision. Handle degenerate, non-finite and opposite directions. Keep thresholds tunable independently of acquisition and rendering for later control. Above 10° is misaligned, above 2° through 10° approaching alignment, 0.5° through 2° fine alignment, below 0.5° aligned.
- Show searching, target acquired, aligned, no detector, detector offline, target lost and access unavailable. Drop invalid target markers, distances and angles immediately. Provide compact read-only terminal feedback and an independent per-block Show Tracking HUD toggle without changing designation or ore selection.
- Use verified game APIs and separate UI and simulation work. Avoid per-frame searches and allocations. Remove overlays on seat exit, grid change or world unload. Exercise geometry, thresholds, invalid data, projection, visibility and target lifecycle offline and verify placement in game.

Implementation for retail 4.1.1.97

- Read CameraComponent.ViewProjectionMatrix from the client player's CameraSystem.RenderCameraEntity. In the native CockpitHUDScreen content grid, use the logical bounds across all rows and columns. Respect FlightHUDViewModel.HiddenByToggle. Draw a non-interactive overlay using Avalonia. The panel sits above the flight reticle and clear of the bottom resource clusters. Confirm the position in game.
- Use homogeneous w=0 for the cyan axis and w=1 for the amber centre. Preserve the screen-plane bearing behind the camera and use the bottom edge for the ambiguous exactly rearward case. The green ring represents angular agreement at the gyro. A displaced camera can produce visual parallax even while aligned.
- Use the existing server seat and exact grid checks at detector sampling time. Cache the matching seat and gyro only on the server, recheck membership and update the mounted pose between samples. Pass value snapshots to the UI and discard frames older than 500 ms. An invalid acquisition clears the centre and measurements. Compute angular error with atan2 of cross-product magnitude and clamped dot product.
- Show Tracking HUD defaults on per gyro for this session. The last explicit ore selection or HUD enable action among eligible blocks determines the single displayed reading. Hiding it leaves detection running and permits the next most recently selected visible gyro to appear. This display choice never changes another gyro's target or assigns control.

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

### 0.0.4 live detection

Selecting an ore requests session-only detector data for that gyroscope. Tracking Off clears the request. Neither action commands movement. Share detector subscriptions per server session and exact grid, enforce native block permissions for the player, and stop subscribing when no eligible request remains. Treat native detection IDs as deposit identities. Estimate position from world bounds and measure from the mounted gyro. Never expire stationary detections by age. Label incomplete coverage if existing in-range records cannot be read safely. Show temporary status in the inspector and log detailed target coordinates and direction outside the wheel.

Implementation choices for retail 4.1.1.97

- Run on the server after Session.Update. Require single-player secure IDs, matching client and server identities and a verified client binding round trip. The controlled seat cell supports diagnostics only.
- In SE2 4.1.1.97, StreamedControlPanelSessionComponent resolves detail models by client, terminal context and secure entity ID, then checks session membership and model eligibility. SinglePlayerSecureEntityIdsSessionComponent.TryGetEntity with null context can search across contexts. Resolving a designation and accessor on the same grid establishes the selection only.
- GyroscopeComponent initializes torque data on the server. Designation changes plugin state only. For detector automation, EventControllerDetailModelServer checks connected blocks and parameter compatibility. OresDetectedParameter pairs AddSubscriber and RemoveSubscriber. These calls take no identity and supply no authorization decision. Terminal visibility alone never authorizes a subscription.
- Independently validate the designated gyro and each same-grid detector on every sample. Where BlockPermissionsComponent exists, require CanUseBlockAction with AdvancedUse, as in CommonValidators.ValidateUseAdvanced. A denial or exception ends that check with no fallback.
- For the three verified gyro and two detector server compositions without that component, apply an owner-only plugin policy. Use PermissionsSessionComponent.IsOwner, the native predicate used by CommonValidators.ValidateEntityOwnership. Require a valid grid owner and positive results for the grid and the block (closest ownership component on self or parent). Friendly status alone is insufficient. Unknown compositions, missing evidence and API failures remain blocked. Reconcile leases after ownership changes.
- Reconcile every 250 ms and on request changes. Query server ore detector blocks only when required, compare exact grid components and share one lease per accessible working detector whose searched materials include a request. Attach both native signal handlers before AddSubscriber. Release handlers and the subscriber on loss of demand, removal and session disposal.
- Seed from the private detector dictionary only through the separate InitialOreSnapshot compatibility check. Read InRange entries on the server, drain queued transitions and compare counts with Detections. If unavailable or inconsistent, report partial coverage and use observed transitions. Recheck native material eligibility and distance to bounds. No timeout on stationary observations.
- Deduplicate by OreDetectionId. Use world bounds midpoint as an estimate. Skip nonfinite and zero-length directions. Retain a valid lock until another candidate beats it by more than the greater of 2 m and 5% of current distance. Release an ineligible lock immediately at evaluation. These internal thresholds are initial tuning choices.

### Detector cleanup on 4.1.1.97

SE2Core refreshes its session references on the engine tick. Use a session change to retire the previous detector service. Release directly only on a synchronized scene thread. Otherwise the old server's next update or native entity-removal callbacks finish cleanup. Plugin disposal stops new work and uses the same release path. Each detector owns a removal callback that runs while the entity remains valid. The session-components entity is removed after regular roots and its removal closes the remaining service. Native removal collects and clears the callback partition before invoking it. Explicit shutdown detaches still-registered callbacks. The existing Session.Update hook remains the only simulation update hook. No patch on Session.Dispose is needed.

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
