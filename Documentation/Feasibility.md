# Tracking Gyroscope feasibility

[DESIGN.md](../DESIGN.md) governs feature scope. Nearest-deposit selection, pilot override, persistence and other proposed behaviors below are recommendations pending confirmation. The block's own forward axis is confirmed. The proposed controller commands rotation only and never requests thrust.

**Retail Steam SE2 4.1.1.97 · Offline assembly review · 15 December 2026**

**Decision.** Proceed first with a single-player prototype on a designated stock gyroscope. Its own forward axis determines aim. A second independently buildable block remains an open requirement. Treat that and automatic rebinding after reload as separate experiments. Neither is a prerequisite for testing the steering model.

The evidence below comes from the installed assemblies, the local 65-assembly type index, targeted ILSpy 11.3.0.10298 inspection and vanilla definitions. I checked the installed Game2.Simulation.dll file version. Keen's SKILL.md and references/api-cookbook.md guided the investigation. No compilation, runtime patching, world loading or play testing took place. Member names below are inspection anchors. Proposed behavior still needs validation.

## 1. Separate buildable block

The stock Gyroscope250.def is a prefab binding (949dfe65-fd5f-4cd8-97bd-97d7d8911f73). Its ServerComposite points to 467d7f80-fa63-4dfe-8c20-eabd29d0778d and ClientPrefab to 44b6257b-7d9f-41e4-bbfc-0257a52719ca. Vanilla content also includes separate composition, power, model and recipe definitions. Gyroscope250_GyroscopeDefinition.def supplies MaxTorque 44376940 for this variant. Never hard-code that value.

PrefabBindingDefinition exposes those two GUID properties. DefinitionManager supports TryGetDefinition<T>(Guid, out T) and enumeration. DefinitionReloader.ReloadDefinitions(ICollection<DefinitionObjectBuilder>) looks up existing definitions or loader instances and throws if unresolved. This is insufficient evidence for adding a fresh ID to a running game.

**Research gate.** Establish a supported load phase for plugin-owned definitions, unique IDs, client/server binding, build menu inclusion, cost, placement, construction and reload without replacing vanilla entries. Verify behavior with the plugin absent before allowing persistent placement. No safe end-to-end route was established. Do not patch installed content or repurpose the original GUID.

**Fallback.** Provide an explicit per-block “Tracking Gyroscope” designation in plugin UI, default off. Other gyros keep stock behavior and can contribute physical torque. This tests control but does not deliver a second build-menu item. A plugin-only placement shortcut could designate a newly placed stock block if reliable placement attribution is later verified.

## 2. Block position and forward axis

In Game2.Simulation, CubeBlockComponent exposes Grid, BlockOrientation, AABB and Definition. Its own code reads Data.Get<RelativeTransform>(). GyroscopeComponent.Init associates GyroscopeData.ParentGrid with the block's Grid.DEntity. The gyro component is server-only.

The WorldTransform multiplication operator takes **RelativeTransform first, WorldTransform second**. It rotates the child translation by the parent and composes parent orientation times child orientation. Vector3.Forward is (0, 0, −1). Use the owning grid's transform from the same simulation step. The following expressions describe the verified operations, with block denoting CubeBlockComponent and gridWorld the parent WorldTransform.

```csharp
var blockWorld = block.Data.Get<RelativeTransform>() * gridWorld;
var origin = blockWorld.Position;
var forward = WorldTransform.TransformDirection(Vector3.Forward, blockWorld);
```

Position is the block transform origin, not necessarily its visual center. Preserve double precision for positions. Never take cockpit forward or grid forward as aim. The grid transform only converts coordinate frames. Check the visible face against a debug direction marker on sideways, inverted and rear-facing mounts before tuning.

## 3. Native rotation and torque

GridMovementCollectorComponent tracks each gyro's contribution to MaxTorqueData, including zero for disabled contributions. GridGyroscopesComponent runs under WhenSimulated. Its two private static void methods have these parameter lists in this build, in declaration order.

```text
ComputeTorqueAngular(DEntity grid, WorldTransform transform,
  AngularControlData angularData, in RigidBodyData rigidBodyData,
  in RigidBodyMassProperties massData, in MaxTorqueData maxTorqueData,
  EntityData<ActiveGridGyroscopeData> gridGyros, in MovementData movementData)

ComputeTorqueTarget(DEntity grid, in BoundingBoxData boundsData,
  WorldTransform transform, TargetControlData targetData,
  in RigidBodyData rigidBodyData, in RigidBodyMassProperties massData,
  in MaxTorqueData maxTorqueData, EntityData<ActiveGridGyroscopeData> gridGyros,
  in MovementData movementData)
```

- Angular mode requires AngularControlData and excludes TargetControlData. It compares TargetAngularVelocity (Vector3, grid-local) with inverse-transformed body angular velocity. It uses LocalAngularVelocityToAngularImpulseLocal, deceleration settings and a torque budget per 1/60 s. ApplyAngularImpulseAngular applies the result.
- Target mode requires TargetControlData. It computes inverse(grid orientation) × TargetOrientation, uses mass properties and limits torque by both a mass-squared term and available torque times the configured damping multiplier. ApplyAngularImpulseTarget uses the game's blended response. Both paths handle zero authority.
- Proposed integration follows Keen's cookbook. Use narrowly scoped Harmony void prefixes on the actual methods, avoiding generated invocation stubs. Change only the incoming by-value control copy through a ref patch parameter. In angular mode supply the desired world rate converted by WorldTransform.TransformDirectionInv. In target mode supply a normalized desired world **grid** orientation. Preserve all other fields and let the original run. Never write angular velocity, force a transform or add a second torque source.
- This respects the game's aggregate authority, which can include regular gyros. It does not guarantee a tracking-only torque quota. Require a working designated gyro even when other gyros can move the ship. Reject static, parked or ineligible grids.
- ChangeActivationDataTarget calls SetAlwaysActive from stored target state. Editing a temporary argument may leave a sleeping body asleep or a cockpit reticle stale. Verify wake-up, prediction, patch execution and release in both modes. If needed, investigate the upstream control producer. Leave unsupported modes off. Never create a second control mode to bypass these checks.

## 4. Shortest practical alignment

Proposed controller, independent of game types except math. Recompute from the moving block origin every step.

1. Reject invalid or near-zero displacement. Normalize forward f and target minus origin t. Compute c = f × t and a = atan2(length(c), clamp(dot(f,t), −1, 1)).
2. Normally use axis = normalize(c). Near alignment use a deadband with separate enter/exit thresholds. Near 180° project the previous stable axis onto the plane perpendicular to f, falling back to the block's world up or right. Keep its sign stable until clear of the ambiguity.
3. Apply the shortest swing in world space. The desired grid quaternion is swing × currentGridOrientation. Do not impose world up. In angular mode request a bounded rate along the axis, reducing speed near the target and accounting for measured closing rate. Verify sign with a small known offset.
4. No twist around f is commanded. This minimizes instantaneous roll change. Native damping can still brake existing spin, and arbitrary target paths need not restore the initial roll. Yield to pilot roll. Test offset mounts, overshoot under high inertia and an exactly opposite target.

## 5. Operational same-grid detectors

Game2.Simulation's OreDetectorBlockServerComponent.Detector references VRage.Voxels.OreDetectorComponent. PostInit marks it server-authoritative. UpdateEnabled requires both FunctionalBlockComponent.Working and SubscriberCount > 0. Broadcast is handled separately.

- Enumerate actual block storage via CubeGridComponent.CubeBlockStorage and ICubeBlockStorage.GetCubeBlocks(BoundingBoxI, BufferReference<CubeBlockComponent>) with Boundary. Cache membership using Version and recheck owning Grid on each use. Exclude docked neighbors, other mechanical grids and handheld tools. Equal positions or a shared ship group are insufficient.
- Attach OreDetectionAddedSignal and OreDetectionRemovedSignal via their static Subscribe(Entity, ExternalApi) on the detector entity. Both callbacks take (Entity, OreDetectionId, VoxelMaterialDeposit). Keep delegates for Unsubscribe. Signal subscriptions and detector subscriber accounting are separate.
- If acting as a consumer, attach handlers first, then balance one AddSubscriber() with one RemoveSubscriber() per detector while needed. This can activate a working detector. Verify power use and access rights in a disposable world. A passive-only alternative consumes already active detectors and reports no data otherwise. Never force Enabled, range, broadcast or the blacklist.
- UpdateDetections checks squared distance from the detector to deposit bounds against Range squared and sends transitions. The private _deposits dictionary also holds out-of-range entries. No public full snapshot or replay on subscription was established. For late attachment, prefer an engine-thread snapshot of only InRange records via version-guarded binding if safe. Otherwise wait for fresh transitions and expose incomplete coverage. Never scan raw voxels to bypass detector limits.

## 6. Ore identity, position and distance

VoxelMaterialDeposit carries Material (VoxelMaterialDefinition) and Bounds (BoundingBoxD). Material inherits Definition.Guid and exposes Name. OreDetectorLocalHUDComponent.OnOreDetectionAdded resolves the yield type's localized DisplayName. Use stable material IDs, localized labels and an explicit mapping if multiple materials share one yield. SearchedMaterials reflects the detector filter. Offer eligible types even when no matching deposit is currently in range.

Use Bounds.Center as a world-space aim estimate and the length of center minus block origin as displayed aim distance. A cluster center may be empty space. Detector eligibility uses nearest bounds distance from the detector, so center distance can exceed nominal range. Label the distinction. Track records by detector plus detection ID. Retain contributions from other detectors on removal. Prefer the nearest eligible cluster with hysteresis, invalidate on removal, disable, unload or stale source, and release control when no valid target remains. Do not expire stationary hits solely because no new transition arrived.

## 7. Radial ore selector

Game2.Client.UI.Library.Controls.RadialMenu contains RadialMenu, a TemplatedControl reading RadialMenuViewModel from DataContext. Verified constructors and properties include

- RadialMenuData(ImmutableMergeableList<BaseRadialMenuPanel> panels, BaseRadialMenuPanel middlePanel)
- RadialMenuViewModel(RadialMenuData data, Action<BaseRadialMenuPanel?> selectionChanged, Action<BaseRadialMenuPanel?> hoverChanged)
- BaseRadialMenuPanel() with DisplayName, Icon, HoverIcon and IsEnabled. RadialMenu exposes SelectedItem, HoveredItem, InnerRadius and OuterRadius.

OnClosing() sends the selected panel or null to the selection callback. Explicitly distinguish cancel from “off”. Map panel objects to material IDs. Bind to one selected gyro, show its identity, page large lists, and revalidate ownership and selection on commit. Use Keen's PluginKeys for a rebindable hold action. Create controls on the Avalonia UI thread and exchange immutable snapshots with simulation. Test input capture, cursor restoration, templates and gamepad behavior. If native menu hosting fails, use a small Avalonia OverlayLayer wheel with the same selection model. Neither mounting route was play-tested.

## 8. Individual settings and persistence

WorldSessionComponent.SaveContainerId is nullable ContainerId. Entity exposes a runtime DEntity. CubeBlockComponent.AABB, BlockOrientation and Definition can help identify a mount. No durable unique per-block identifier across reload, duplication and grid splitting was verified.

Store versioned plugin-owned JSON under the ignored project-local .local/settings directory when implementation is authorized. Include a profile ID, world scope if available, grid fingerprint, block coordinates, orientation, definition ID, designation, category, material ID and priority. Keep active detections and runtime handles transient. Never alter save data or rename grids. Use atomic replacement and validate schema.

Treat fingerprints as suggestions. Require confirmation on ambiguous matches, replacements, save-as, copies or topology changes. Restore preferences disarmed until the binding is trustworthy. If no reliable world key exists, use explicit profile selection. This preserves preferences without promising automatic identity recovery.

## 9. Pilot override

In Game2.Client, CockpitInputHandlerComponent.UpdateControlData() computes MovementInputs.Pitch and Yaw from analog and digital controls and passes _movementInputs through the observed block's grid. UpdateRotationData(ref AngularReticleLocalData, Optional<UIDebugSettings>) consumes pitch, yaw and RollLeft minus RollRight. ComputeReticlePositioning() handles target mode. The current target orientation or angular velocity alone is not proof of pilot input.

Observe the computed inputs via a guarded postfix on UpdateControlData() and verify timing in both modes. Use a noise deadband for analog axes and accept either roll control. Immediately yield all axes, including when the selector has focus. Resume only after a neutral interval and fresh target validation. Check held keys, mouse deltas, controller drift, seat changes and focus loss. Translation alone should not cancel tracking. Disable assist on missing or ambiguous pilot state. Client-to-simulation mapping and same-tick timing remain runtime gates.

## 10. Multiple gyros and architecture

Use one coordinator per simulation scene and owning grid. Multiple mounted axes may be incompatible. Select one explicitly armed leader, preserve per-block preferences and show standby state on others. Require explicit selection on ties. Disarm on removal or grid merge rather than silently choosing a different aim axis. Revalidate on splits. Never stack commands.

| Module | Responsibility |
|---|---|
| Game adapters | Block discovery, detector events, input, validated scene mapping and two native control hooks |
| Target providers | Resolve a category and selection into candidate IDs, positions and validity. Ore is the first provider |
| Grid coordinator | Decide authority, override, leader and target lock once per step |
| Alignment controller | Convert block pose and target into a swing or desired rate without knowing ore types |
| UI and profiles | Select a block and category, display status and persist preferences outside saves |

Follow Keen's Game/ boundary and SE2Core feature declarations. Guard private members with feature bindings, isolate failures and use no transpilers. Keep game state on the engine thread or valid job context. Publish immutable, step-stamped commands to simulation jobs. Never traverse unrelated entities or touch UI in torque jobs. Verify scene ownership because WhenSimulated is not a server-only guarantee. Do not equate client and server DEntity values. Start with single-player only.

## Validation and permissions

1. Unit-test swing math, coordinate conversion, arbitration and detector lifecycle offline. Verify both control signatures and private fields again after game updates.
2. In a new disposable world, first log hook activity without changing controls. Verify per-grid authority, input timing, detector late attachment, blacklist, power loss, duplicate detections and neighboring grid exclusion.
3. Test light and heavy grids, zero torque, sleeping bodies, opposite mounts, cockpit swaps, manual takeover and release, multiple gyros and UI cancellation. Then test profile rebinding and a separate buildable definition independently.

Research used local tools only. No new dependency was needed. Future builds target net9.0 and Lib.Harmony through Keen's template. Offline targeting packs and NuGet availability remain unverified. Obtain approval before dependency installation, internet access, writes outside the project, or starting or stopping SE2. Use only a new test world with permission for its external writes. No admin access, global registration, installed-content edits or existing save edits are required for the proposed stock-block prototype.

**Local evidence.** The ignored .local/prototype-engineers/api-cache/4.1.1.97/types directory maps type names to assemblies. Targeted inspection files in its sibling decompiled directory are named by type. Key anchors are GridGyroscopesComponent, GridMovementCollectorComponent, WorldTransform, OreDetectorComponent, OreDetectorBlockServerComponent, CockpitInputHandlerComponent, RadialMenuViewModel and DefinitionReloader. Keep this evidence local and excluded from source control.
