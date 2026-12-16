# Delta Spec: VRC PhysBone Curves, Hinge/Polar Limits & VRC Interaction Removal

## ADDED Requirements

### Unity Exporter (`specs/capabilities/unity-exporter.md`)
- **E1.4 (Strip VRC Contact & Interaction-Only Objects)**: **WHEN** exporting an avatar, **THE SYSTEM SHALL** NEVER extract or simulate VRChat interaction features (`allowGrabbing`, `allowPosing`, `grabMovement`, `maxStretch`, `maxSquish`, `VRCContactSender`, `VRCContactReceiver`), AND **SHALL** remove VRChat contact/interaction-only GameObjects (objects carrying `VRCContactSender`/`VRCContactReceiver` or named `*contact*` with no `Renderer`, no `Animator`, and no Humanoid/PhysBone descendants) from the temporary clone, reporting the count in `stats.removedContactObjects`.
- **E2.4 (Extract VRC PhysBone Curves)**: **WHEN** extracting a `VRCPhysBone` (either live via `SerializedObject` OR from `.unity`/`.prefab` YAML missing scripts), **THE SYSTEM SHALL** extract all 9 VRChat `AnimationCurve`s (`pullCurve`, `springCurve`, `stiffnessCurve`, `gravityCurve`, `gravityFalloffCurve`, `immobileCurve`, `radiusCurve`, `maxAngleXCurve`, `maxAngleZCurve`) as sorted `VrcBsCurveKey` (`time`, `value`) lists (omitting/leaving empty when a curve has 0 keys so bundles stay compact and 100% compatible with `formatVersion = 1`).

### Beat Saber Runtime (`specs/capabilities/beatsaber-runtime.md`)
- **R5.5 (Zero-GC Curve Evaluation)**: **WHEN** `VrcPhysBoneSimulator.Initialize()` builds each chain, **THE SYSTEM SHALL** compute normalized chain depth `t` (`0..1` from root to tip) per bone node and pre-evaluate all 9 VRChat curve multipliers (`1.0` fallback when empty) so `StepSimulation(dt)` performs zero per-frame allocations and zero curve-lookup overhead.
- **R5.6 (True Angle, Hinge & Polar Limits + LimitRotation)**: **WHEN** `limitType > 0`, **THE SYSTEM SHALL** orient the limit reference frame by `limitRotation` and enforce:
  - `limitType == 1 (Angle)`: cone clamp to `effMaxAngleX`.
  - `limitType == 2 (Hinge)`: project bone direction onto the rotated hinge swing plane and clamp swing angle to `±effMaxAngleX`.
  - `limitType == 3 (Polar)`: decompose direction into pitch and yaw angles relative to the rotated rest frame, clamping pitch to `±effMaxAngleX` and yaw to `±effMaxAngleZ`.
- **R5.7 (Simplified vs Advanced Integration)**: **WHEN** `integrationType == 1` (VRC Advanced), **THE SYSTEM SHALL** apply VRC Advanced stiffness/momentum weighting (stronger rest-pose stiffness preservation combined with spring momentum retention) distinct from `integrationType == 0` (Simplified).
- **R5.8 (Strict Non-Interaction Invariant)**: **THE SYSTEM SHALL** never implement PhysBone grabbing, posing, stretching/squishing, or VRChat Contact Senders/Receivers.

## MODIFIED Requirements
- **`specs/ARCHITECTURE.md` & Manifest Contract (`formatVersion = 1`)**: Add `VrcBsCurveKey` (`float time`, `float value`) and the 9 optional curve `List<VrcBsCurveKey>` fields to `VrcBsPhysBoneData` identically in Unity and Beat Saber. Backwards compatible with existing `.vrcbs` bundles.
