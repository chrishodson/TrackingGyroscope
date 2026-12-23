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

### 0.0.6 independent steering

- Steering starts off on every world load. Provide an independent **Enable Steering** terminal toggle and rebindable cockpit shortcut. Numpad 1 is assigned to RotateCameraDownLeft. Use Numpad Decimal by default and preserve Numpad 0 for ore selection. Show the steering state on the tracking HUD. Disarming preserves the ore. Selecting a target never enables steering.
- Default to live mode for authorized flight tests. Start with steering Off and verify the loaded mode before the pilot engages. Use dry run only to address a specific identified risk. It computes commands without applying them. Keep diagnostics optional and rate limited. Include error, correction axis, desired and actual angular velocity, manual override and release reason.
- Align the mounted gyro forward axis to the acquired centre via the shortest practical arc. Preserve roll as far as possible, choose a deterministic perpendicular axis at opposition and damp existing angular motion. Use simulation time, available torque and inertia to accelerate and brake progressively. Limit the command to 10°/s and settle within 0.5° without hunting.
- Only use native gyro physics and working gyro capacity. Never write a transform, body angular velocity or translational control. Never issue thrust. The designated powered gyro owns the request. Conventional gyros may contribute normally. Refuse ambiguous authority and never combine requests.
- Read pilot input before automation. Any digital pitch, yaw or roll press accepted by native cockpit flight control switches steering Off on that tick, including yaw scaled to 0.015. Preserve the native input and seed the current heading before the native reticle update. Analog movements above the configured instantaneous threshold remain immediate. Accumulate smaller consistent cockpit movements over a short window, rejecting jitter and slow drift. Clear accumulated motion on free-look, focus loss, cockpit changes and steering transitions. Camera-only motion must never trigger takeover.
- Keep the selected ore after takeover. Neutral input never rearms steering. Require a new explicit pilot engagement with valid authority and target. Translation alone has no effect. Suspend during selector use or input-exclusive UI. Closing UI cannot rearm disengaged steering.
- Explicit steering Off, manual takeover and detector loss must release control without commanding a return to the pre-engagement heading. Preserve the first manual input, normal native damping and any natural coast. Preserve ore selection through these releases. Tracking Off remains a separate action.
- During powered rotation the normal cockpit view must follow the craft, including with a non-forward gyro mount. Preserve intentional free look and native camera controls. Never force camera or ship transforms.
- Require fresh engagement after loss or invalidation of the target, a material change, Tracking Off, unavailable detection, gyro power loss or removal, seat exit, grid or ownership change, failed access or authority checks, session end or controller error. Discard all pending commands on disengagement. Keep steering state out of saved games.

#### Implementation choices for 4.1.1.97

- The keyboard requires exactly one designated gyro on the occupied grid. The terminal identifies one by its session identity. A second request cannot replace an active controller. When armed, the controller takes HUD priority subject to its visibility toggle.
- Revalidate the seat, owner, detector, material and deposit before issuing a single-use request for the same server scene and grid. Read pitch, yaw and both roll inputs from the cockpit handler. Default deadband is 0.02. Reject engagement while manual rotation is active. Never queue engagement for later neutral input.
- Use the cross product of mounted forward and deposit direction. At opposition reuse the projected prior turn axis or mounted up. Limit acceleration to the smaller of 6°/s² and available torque divided by maximum principal inertia. Preserve existing spin about forward within the overall rate cap. Use the controller's settled state for the powered Aligned indicator.
- Both native jobs integrate at 60 Hz. Angular mode receives a grid-local rate in a by-value argument. From 0.0.6b, choose the solver before target mode queues an impulse. Only a fresh, exclusive live request for the piloted server grid can substitute the native angular solver. Keep that ownership even when settled or the solver removes a near-zero correction. A postfix cannot reliably cancel a deferred addition from the original solver.
- Each validated update authorizes at most one computation. Off, manual rotation, interface suspension, target loss or invalid authority revoke pending work. Hand back to native controls without stale heading demand, deleting shared gyro data or writing body velocities. Dry run never intercepts the native solver or changes the pilot target. Verify handoff, settling and sleeping grids in game.

#### 0.0.6b handoff investigation and proposed correction

Build 0.0.6b still resumed after neutral input. The local archive for session 49852 is under `.local/handoff-006b-20261221-112602`.

- **Ship.** At tick 337 of the manual test, ore error was 0.450° and angular speed was 0.011°/s. The grid turned less than 0.001° by tick 338. Speed reached 25.27°/s at 339 and 137.67°/s at 344. Pilot input was present, so the trace cannot assign that acceleration solely to the stored target.
- **Native target.** At 337 the target already differed from the ship by 23.732°. It moved 0.907° by 338, when vanilla resumed with a 22.873° gap. The original solver ran through 399, ending within 0.002° of the moving target. The plugin leaves that target in place. There is no observed restore at release. Explicit Off was followed by ore error rising from about 0.45° to 10.36°. Detector loss disarmed at tick 75 with a 4.25° gap one tick earlier. Neither release captured the subsequent solver target. Returning to the exact initial heading remains unverified.
- **View.** The forward-mounted axis projected at (1296.92, 607.75) at 11:20:37.717 and (959.98, 539.97) one second later in a 1920×1080 viewport. In target mode, CockpitInputHandlerComponent.ComputeReticlePositioning uses the cockpit-relative target to update first-person RotationData when IncrementRotationData is absent. FirstPersonCameraWithInputComponent.UpdateRelativeTransform consumes that rotation. This could counter-rotate the view. The projection alone cannot separate view rotation from client pose delay.

#### 0.0.6c release implementation, offline verified

Manual takeover disarms steering. Only a UI pause may resume after neutral input and revalidation. After live target control, seed TargetControlData.TargetOrientation once from the local grid attitude before ComputeReticlePositioning, following the native AddTargettingData convention. Let the original computation incorporate pilot input. Opening a terminal can precede detector loss, so start handoff on UI pause and avoid a second reset on subsequent Off. Camera diagnostics are read-only.

The native initializer establishes how to seed attitude. It provides no dedicated release callback or scheduling guarantee. Run the vanilla solver with native damping immediately. On the same server grid, guard its by-value target argument until the refreshed target arrives. Before client processing use current server attitude for zero heading error. During delivery use the latest absolute native client output, never an accumulated delta. End substitution on matching delivery, seat or session teardown, or after 30 server updates. Expiry reports unconfirmed delivery. Verify timing and client pose offset in game.

For validation, correlate client grid and seat pose, input target before and after reticle processing, camera mode, relative rotation and increments, rendered view, server grid pose and solver target across each release. A change in view relative to a correctly moving client seat would implicate camera state. A delayed client grid relative to the server would implicate pose propagation.

#### 0.0.6e third-person follow

The 0.0.6d manual and powered captures both used third-person mode 0, observing the seat with free-look off. Manual pitch and yaw move the cockpit reticle and roll changes its up direction. ComputeReticlePositioning converts the result back to the grid target. CameraSpringUpdate uses TargetOrientation multiplied by RelativeCockpitOrientation to aim toward the point at LastDistance. With an operable target and free-look off, the native spring interpolates 25% toward the requested orientation each update. During the powered turn the cockpit forward direction moved 7.91° while this follow direction stayed effectively fixed.

Use the same client reticle input during verified live target ownership. Rotate the prior native target by the measured world rotation of the craft, current grid attitude times inverse previous grid attitude. This keeps the existing grid-relative offset. No ore direction, commanded rate or elapsed-time estimate drives the camera. Leave smoothing, camera pose, zoom and look offsets to SE2.

Limit writes to the occupied grid and the observed seat in external third-person mode 0. Suspend writes while free-look is active or held. Discard the reference on controller exclusion, loss of authority or release. Check manual input first. The existing release seed and the first pilot delta must remain exclusive on takeover.

TargetOrientation also feeds the native gyro solver and physics activation. Apply the follow update only under the exclusive live rate solver. Verify settling, sleep and release in game. Offline coverage cannot establish runtime scheduling.

### 0.0.7 steering refinements

Use the native cockpit consumer for each rotation mode. Compare angular input in the same sensitivity units as target mode using the cockpit definition. Count each update once. Preserve the immediate digital and large-turn paths. A sixth consecutive sample lets slower coherent turns cross the existing travel threshold. Keep explicit re-engagement and reset accumulated motion when input context changes.

Reserve braking distance for measured closing speed and simulation delay. Reduce swing while retaining axial roll. Revoke stale commands and require fresh validation before leaving a UI pause. Preserve the current-heading handoff when an otherwise authorized gyro loses power.

### 0.0.7a alignment stability

Aim at 0° with velocity-dependent braking. Require 250 ms continuously below 0.25° with low swing speed before settling. Initially limit swing to 0.25°/s and require enough braking authority to stop within the remaining margin to 0.5°. Roll about the mounting axis does not change aim. Once settled, damp swing and resume correction at 0.5°. A fresh qualifying interval is required to settle again. Passive feedback retains the original geometric classification.

### 0.0.7b matched angular application

Pair `ComputeTorqueAngular` with `ApplyAngularImpulseAngular`. In target mode, SE2 otherwise blends the inverse-inertia response toward the impulse direction, which can introduce roll on an asymmetric craft. Preserve existing spin and native damping. Never zero the axial impulse component, since the inertia tensor may require it for a pure swing.

Limit redirection to the server update that produced the authorized live solve. The application job has no grid ID. Match its mass and transform references to the designated grid's current component storage in the solving scene. Leave unrelated jobs and dry runs on their native paths. Discard a matched correction revoked before application. Expire unused authorization at the tick boundary, including when the solver removed the slot.

### 0.0.8 grid coordination

The single-player prototype has one local pilot and one occupied grid eligible to steer. Scope the controller to the server scene, grid, occupied seat and designated block. Recheck the native gyro parent grid, pilot, access, working state and target before issuing a command. The single steering gate retains the controller during UI suspension. Delayed engagement requests expire across pilot or controller changes.

With several designations, use the intended block's terminal to engage. Count designations even when a block has no target. Other designated gyros on that grid remain on standby with independent ore preferences and no steering command. Disable the controller before choosing another. Never promote a standby on loss, removal, replacement or release. While armed, hide the tracking HUD if the controller's HUD is disabled. When disarmed, restore passive HUD focus.

The installed 4.1.1.97 grid movement collector adds enabled gyros to the native grid torque budget and updates it on power changes and removal. Keep that budget independent of designation. Use the existing single rate solver and angular impulse path.

Watch the controlling grid for removal, native split notifications and added blocks. Disarm on a split or removal. No dedicated merge notification was verified. Treat any block addition as potential grid expansion, including ordinary construction, and require explicit re-engagement. Removing a standby alone leaves a valid controller in charge. Verify event ordering and cleanup in flight before declaring runtime support.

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

Tune target switching thresholds during validation. Separate smoothing beyond native physics, a dedicated forward-axis marker and any additional plugin-specific power requirement remain proposals.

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
