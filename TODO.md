# Tracking Gyroscope tasks

Follow [ROADMAP.md](ROADMAP.md) for milestone order and priorities. This checklist tracks implementation, validation and unresolved issues.

## Verified milestones

0.0.1 through 0.0.8 passed runtime validation. Follow [DESIGN.md](DESIGN.md) and the [feasibility report](Documentation/Feasibility.md). A milestone does not grant permission to download, install, write outside the project or launch the game.

- [x] **0.0.1** Compile and load an empty plugin. Verify loading in the log.
  - [x] Scaffold, compile, deploy locally and pass Keen's offline compatibility checks against 4.1.1.97.
  - [x] Verified game loading and both session attachments on 2026-12-15. See the [changelog](CHANGELOG.md) for the Harmony warning.
- [x] **0.0.2** Identify and explicitly designate a vanilla gyroscope. Verify tracking starts disabled.
  - [x] Implement terminal selection, session-only designation and mounted pose indicators. Compile and verify offline.
  - [x] Verified two mounts, independent toggles, removal, replacement and manual flight on 2026-12-16.
  - [ ] Continue monitoring the existing Harmony blacklist warning on future launches.
- [x] **0.0.3** Implement the radial ore selector wheel. Test localized materials, selection without detections, explicit off and cancellation.
  - [x] Verify all 14 detector material GUIDs, yield item localization keys and icon references against installed definitions.
  - [x] Build both features and test selection, cancellation, explicit Off, recipient isolation, removal and replacement offline.
  - [x] Reproduce both 0.0.3a HUD rejections offline and check protections for text, chat, modal screens, other terminals and inactive windows.
  - [x] 0.0.3b startup and passive HUD checks passed this launch. Cockpit Numpad 0 displayed 14 native icons and committed a selection to Gyro #1.
  - [x] Build 0.0.3c terminal overlay and refined layout. Verify viewport calculations and compatibility offline.
  - [x] Manual playtest passed on 0.0.3c. Both selectors worked and the refined visual design was accepted for development. Logs confirmed terminal and cockpit choices, Escape cancellation, focus restoration and centered layout at 1920 × 1080.
  - [x] Reviewed shutdown. The known Harmony warning recurred through SE2's diagnostic reporter. No plugin exception was logged.
- [x] **0.0.4** Integrate live same-grid ore detector data. Validated on 0.0.4c with retail SE2 4.1.1.97.
  - [x] Implement native leases, initial in-range snapshot with degraded mode, status feedback, duplicate handling and target resolution. Compile and run offline checks.
  - [x] Reproduce the 0.0.4 Harmony generation failure offline. Replace the Dispose prefix with native removal callbacks and SE2Core session changes. Test shared demand, repeated teardown and late callbacks offline.
  - [x] Confirm 0.0.4a loads with LiveOreDetection and InitialOreSnapshot enabled.
  - [x] Confirm 0.0.4b Copper selection stopped at the missing gyro BlockPermissionsComponent before any detector check.
  - [x] Verified gyro and detector ownership, Copper and Nickel acquisition, switching, distances and normalized directions.
  - [x] Verified Tracking Off with native markers still visible, power cycling, detector and gyro replacement, and world unload with an active target.
  - [x] Six subscriptions and six releases. No plugin exceptions or stale activity logged after cleanup. Reviewed the known Harmony warning at shutdown.
  - [x] Offline checks covered access failures, target selection, duplicate detections, hysteresis and repeated session transitions.
- [x] **0.0.5** Display tracking status, target, distance and direction.
  - [x] Implement the read-only terminal feedback, independent HUD toggle, cockpit overlay and reusable angle and projection math. Pass offline regression and compatibility checks.
  - [x] Initial 0.0.5 playtest confirmed TargetFeedback loaded and the HUD attached. The player saw Copper, an error change from 89.45° to 0.36° and the Aligned indicator. Hiding the HUD kept Nickel detection active.
  - [x] Build 0.0.5a with temporary orientation, render-coordinate and HUD lifecycle diagnostics. Test all six cockpit directions and change-only logging offline.
  - [x] Confirmed all three mounts at 1920 × 1080. Up and Left were edge-clamped, Forward was centred. The rendered cues matched the calculated positions.
  - [x] Verified world unload with Copper active, five matched HUD attachments and detachments, and five matched detector subscriptions and releases. Shutdown repeated the known Harmony warning with no plugin exception.

- [x] **0.0.6 — Automatic rotation** validated on 0.0.6g, 2026-12-22.
  - [x] Trace both torque jobs and pilot input in 4.1.1.97. Implement the independent toggle, dry-run default, mounted-axis controller and essential override. Run offline checks.
  - [x] First dry run passed in target mode. Confirmed six features, 10°/s cap, correct correction direction, no automatic motion, roll override, neutral recovery and Off.
  - [x] Archive failed powered run and verify the bounded 0.0.6a diagnostic build offline.
  - [x] Inspect the 0.0.6a trace and reproduce the deferred native target addition in an offline model. Implement exclusive target-mode routing in 0.0.6b and check both solver bindings offline.
  - [x] Verified native target execution in dry run and exclusive target control during powered alignment, including 151 settled ticks without rebound.
  - [x] Implement manual disengagement, native current-attitude handoff and bounded pose diagnostics in 0.0.6c. Replay the 22.87° mismatch offline for Off, manual takeover and detector loss.
  - [x] Archive both 0.0.6c traces and verify 0.0.6d shortcut and camera diagnostics offline.
  - [x] Correlate 0.0.6d Decimal Off with command release and native pose. The first press to disengage succeeded. The specific 0.0.6c report remains unattributed. Compare manual and powered turns in third-person mode 0 and confirm the retained follow target.
  - [x] Implement 0.0.6e measured-rotation follow and replay the captured turn offline.
  - [x] Build 0.0.6f bounded pilot diagnostics and compare default yaw scaling offline.
  - [x] Confirm 0.0.6f digital yaw, mouse input and camera-only free-look with steering Off. Replay the comparison offline against 0.0.6g.
  - [x] Passed 305 offline checks and both compatibility builds. Verified dry-run input and camera-only free-look. Powered yaw takeover passed on the input tick and on the fifth mouse sample. Both preserved the pilot delta and remained Off until explicit engagement. Third-person follow and current-heading release passed visual review.
  - [x] Verified Decimal Off, camera follow inactive, two balanced HUD attachments, one balanced detector subscription, session cleanup and shutdown. Dry run remains the launch default.

- [x] **0.0.7 — Steering refinements** validated on 0.0.7b, 2026-12-22.
  - [x] Verify 0.0.7a zero-angle aiming, timed low-rate entry, hysteresis, drift recovery, powered feedback and trace bounds offline.
  - [x] Verify 0.0.7b angular solver and consumer pairing offline, including asymmetric inertia, retained roll, grid identity, cancellation and tick expiry.
  - [x] Pass 358 offline checks. Verify renewed correction at exactly 0.5° and closed-loop reacquisition from 0.51°. The flight hold stayed below 0.07° and did not exercise drift recovery.
  - [x] Confirm 220 matched applications, stable Aligned feedback, negligible hold roll, Decimal Off, current-heading release, inactive camera follow, balanced HUD and detector cleanup, and shutdown review.
  - [x] Build both configurations, verify native hook generation and pass 324 offline checks. Cover slow yaw, angular input scaling, drift rejection, predictive braking, tolerance excursions at 30/60/120 Hz, stale command timing and gyro power-loss handoff.

- [x] **0.0.8 — Multi-gyroscope coordination** validated 2026-12-22.
  - [x] Pass 383 offline checks. Verify the native grid torque collector and grid signal signatures on 4.1.1.97.
  - [x] Verify selection and standby controls, ambiguity rejection, HUD priority and hiding, Red to Blue powered handoff, mounted-axis alignment and Decimal Off.
  - [x] Remove standby and controller designations while seated. Confirm no promotion. Physically remove Red with steering Off. Verify detector release, HUD detachment, camera inactivity, session cleanup and shutdown.

## Follow-up flight regression checks

Default to live mode with steering Off for authorized flight tests. Only schedule a dry run when a specific risk justifies it.

- [ ] Test physical removal of an armed controller if a safe seated method becomes available. Leaving the seat disarms first. Removing a designation exercises shared cleanup but does not establish the physical removal event order.
- [ ] Verify stale requests, actual split and merge events, listener cleanup and conventional gyro contributions in game. Compare logged grid torque with a conventional gyro enabled and disabled under otherwise identical conditions.

  - [ ] After approval, verify live drift recovery at 0.5°, Aligned feedback on reacquisition and manual roll takeover. Retain both rotation modes, digital takeover, small turns, translation alone, target loss, UI pause and explicit re-engagement in the test plan.
  - [ ] Retain broader regression coverage for angular mode, three mounts, display status, explicit controller selection, ore selection without engagement, pitch and roll takeover, low-level drift, braking, sleeping grids, roll preservation and absence of thrust.
  - [ ] Retain camera checks for offset, zoom, free-look transitions and first-person exclusion. Cover UI suspension, target changes, detector and gyro power, access loss, removal, seat exit and unload under active control.

## Path to v0.1.0

- [ ] **0.0.9** Persist per-block preferences where feasible. Restore steering disarmed. Verify uncertain identities stay disarmed and vanilla saves remain untouched.
  - [ ] Designate a gyro, exit the game, then relaunch and reload the same world. Verify that the same gyro retains its designation when its block identity can be reliably confirmed. Steering must start **Off** and require explicit engagement.
- [ ] **0.1.0** Complete and validate the playable single-player ore-tracking prototype using a designated vanilla gyroscope.

## After v0.1.0

The three P1 items share the highest priority. Their order does not set a release sequence.

### P1 · Show cockpit-relative orientation in the terminal

- [ ] Name the active reference cockpit and display Forward, Backward, Left, Right, Up or Down. Refresh on seat changes and flag a missing or ambiguous reference.
- [ ] Keep grid axes and cells in diagnostics. Leave the mounted aiming axis unchanged.
- [ ] Compare the Up, Forward and Left labels with the three test-ship reticles. Verify camera look-around leaves the labels unchanged.

### P1 · Refine the selector wheel

- [ ] Simplify the centre around the target, meaningful distance, tracking status and Tracking Off. Move internal identifiers, coordinates and counters to diagnostics.
- [ ] Distinguish hover, selection and missing detections. Keep eligible ores selectable while searching. Evaluate a parent wheel alongside category navigation.
- [ ] Select Copper by terminal click, switch to Nickel by cockpit hold-and-release, then test Escape and neutral release. Verify both interfaces retain Nickel, remain legible across UI scales and leave steering disarmed.

### P1 · Expand target categories

- [ ] Assess GPS coordinates, planetary gravity, the sun, velocity, asteroids, friendly grids and other player-selected objects against the [roadmap's feasibility questions](ROADMAP.md). Verify APIs and access rules before proposing an implementation order. Obtain approval for each new category.
- [ ] Separate target providers from alignment and steering. Support positions and directions, omitting distance for directions without meaningful range.
- [ ] Switch from ore to another category and back. Verify current target feedback, cancellation, invalid targets and loss. Clear stale guidance on changes, require deliberate steering engagement and release control on target loss.

### Dedicated buildable block

- [ ] Investigate registration of a distinct Tracking Gyroscope alongside the original. Verify identity, client/server definitions, build menu, recipe, placement, reload and plugin removal. Keep this separate from 0.1.0.
- [ ] Define the icon, construction costs, power requirements and torque. Test construction and save compatibility without the plugin.

### Construction and mounting

- [ ] Mark the physical block's forward direction so players can identify the aiming face before flight.
- [ ] Add temporary construction alignment guides to help orient the block during placement.
- [ ] Add a placement indicator. Evaluate an optional block-relative direction override for difficult mounts. Keep the mounted forward axis as the approved behaviour unless a change is agreed.

### HUD and diagnostics

- [ ] Clarify the steering toggle. Show the next action as **Enable Steering** or **Disable Steering** and label the current state separately. Make it clear that UI pause retains the armed controller and closing the terminal while seated can resume rotation. Distinguish this from leaving the pilot seat.

The overall 0.0.5 HUD design was accepted in initial playtesting. Keep the mounted gyroscope's own forward axis as the aiming reference.

- [ ] Refine the dark translucent HUD background and cyan accents for readability across bright and dark scenes.
- [ ] Increase the contrast of the Aligned text.
- [ ] Reduce overlap between off-screen axis and target indicators while preserving their bearings.
- [ ] Hide technical diagnostics from the player by default. Provide an opt-in debug mode for raw coordinates, mounted and world vectors, internal IDs and other test-only information. Keep block identification, ore selection, status and actionable errors visible during normal play. Preserve current diagnostics until this work is scheduled.
- [ ] Check placement alongside native instruments and include counters and detailed logging in debug mode.
- [ ] Investigate the recurring Harmony blacklist warning at shutdown. No plugin failure was identified through v0.0.8. Continue monitoring without suppression.

### Ore targeting accuracy

- [ ] Compare bounding-box centres with occupied ore in irregular deposits. Measure lateral error at different ranges using only permitted native detections.

### Multiplayer

- [ ] Investigate server-authoritative target selection, steering and synchronization. Validate access, ownership changes, competing pilots and disconnect cleanup.

## Technical checks by milestone

- [ ] In future HUD regression tests, cover additional resolutions and scaling, camera look-around, first and third person, rear cues, native HUD hiding, localized names, target loss and reacquisition, multiple active selections, grid changes and block replacement.

- [ ] For future selector regressions, retest multiple recipients, explicit Off, input isolation, cursor restoration and scaling across display settings.

- [x] Checked the targeting packs and Harmony. Restored six approved packages into the project-local cache.
- [ ] For future detection regressions, test a populated initial snapshot, partial coverage, overlapping detectors, range and filter changes, grid separation, non-owner access and world reload in one process.
- [ ] For 0.0.6–0.0.7, trace both native rotation modes, sleeping grids and pilot input timing. Test the mounting checks in DESIGN.md, opposite targets, near-zero displacement, braking and continued disengagement after input returns to neutral.
- [x] For 0.0.8, use terminal selection and disarm on controller removal, split or block addition. Keep live validation open above.
- [ ] For 0.0.9, verify block identity after reload, replacement and copying. Determine which preferences can safely be restored.
- [ ] For runtime validation, obtain approval for launch and external writes. Use a new disposable world and leave existing saves untouched. Verify disabling the plugin restores vanilla behaviour.
