# Tracking Gyroscope tasks

## Approved development roadmap

0.0.1 through 0.0.5 passed runtime validation. Follow [DESIGN.md](DESIGN.md) and the [feasibility report](Documentation/Feasibility.md). A milestone does not grant permission to download, install, write outside the project or launch the game.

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
- [ ] **0.0.6** Implement automatic rotation using the mounted axis and native torque and inertia. Verify roll preservation and absence of thrust commands.
- [ ] **0.0.7** Implement manual override and failure handling. Test immediate release, neutral delay, revalidation, target loss and translation-only input.
- [ ] **0.0.8** Implement multi-gyroscope coordination. Verify one controller per grid, standby behaviour and conventional torque contributions.
- [ ] **0.0.9** Implement persistent per-block preferences where feasible. Verify uncertain identities restore disarmed and vanilla saves remain untouched.
- [ ] **0.1.0** Complete and validate the playable single-player prototype using a designated vanilla gyroscope.

## Future visual improvements

The overall 0.0.5 HUD design was accepted in initial playtesting. Keep the mounted gyroscope's own forward axis as the aiming reference.

- [ ] Mark the physical block's forward direction so players can identify the aiming face before flight.
- [ ] Add temporary construction alignment guides to help orient the block during placement.
- [ ] Refine the dark translucent HUD background and cyan accents for readability across bright and dark scenes.
- [ ] Increase the contrast of the Aligned text.
- [ ] Reduce overlap between off-screen axis and target indicators while preserving their bearings.

## Future debug mode

- [ ] Hide technical diagnostics from the player by default. Provide an opt-in debug mode for raw coordinates, mounted and world vectors, internal IDs and other test-only information. Keep block identification, ore selection, status and actionable errors visible during normal play. Preserve current diagnostics until this work is scheduled.

## Independent buildable block research

- [ ] Investigate registration of a distinct Tracking Gyroscope alongside the original. Verify identity, client/server definitions, build menu, recipe, placement, reload and plugin removal. Keep this separate from 0.1.0.

## Technical checks by milestone

- [ ] In future HUD regression tests, cover additional resolutions and scaling, camera look-around, first and third person, rear cues, native HUD hiding, localized names, target loss and reacquisition, multiple active selections, grid changes and block replacement.

- [ ] For future selector regressions, retest multiple recipients, explicit Off, input isolation, cursor restoration and scaling across display settings.

- [x] Checked the targeting packs and Harmony. Restored six approved packages into the project-local cache.
- [ ] For future detection regressions, test a populated initial snapshot, partial coverage, overlapping detectors, range and filter changes, grid separation, non-owner access and world reload in one process.
- [ ] For 0.0.6–0.0.7, trace both native rotation modes, sleeping grids and pilot input timing. Test the mounting checks in DESIGN.md, opposite targets, near-zero displacement, braking and neutral interval.
- [ ] For 0.0.8, determine how to select the active block and handle removal, splits and merges without conflicting commands.
- [ ] For 0.0.9, verify block identity after reload, replacement and copying. Determine which preferences can safely be restored.
- [ ] For runtime validation, obtain approval for launch and external writes. Use a new disposable world and leave existing saves untouched. Verify disabling the plugin restores vanilla behaviour.
