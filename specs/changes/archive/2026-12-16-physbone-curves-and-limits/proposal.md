# Proposal: VRC PhysBone Curves, True Hinge/Polar Limits & Strict VRC Interaction Exclusion

## Motivation
The user's core mission is to bring a VRChat-optimized furry avatar into Beat Saber 1.40.8 with **faithful full-body VRChat physics** (tail, ears, fluff, hair, clothing) while keeping scope strictly focused on Beat Saber — **explicitly removing/excluding all VRChat interaction features** (grabbing/posing the tail or ears, stretch/squish grabbing, `VRCContactSender`/`VRCContactReceiver`, and contact-only GameObjects).

Inspecting the user's real avatar (`Skylar Avatar.unity`, 60 `VRCPhysBone` components) reveals two major physics fidelity gaps:
1. **312 non-empty VRChat `AnimationCurve`s** (`pullCurve`, `springCurve`, `stiffnessCurve`, `gravityCurve`, `gravityFalloffCurve`, `immobileCurve`, `radiusCurve`, `maxAngleXCurve`, `maxAngleZCurve`) are currently ignored, flattening per-segment softness/stiffness along long chains like the 9-segment tail and ears.
2. **12 `Polar` (`limitType == 3`) limits** (and `Hinge` `limitType == 2` + `limitRotation` offsets + `integrationType == 1` Advanced) are currently approximated by a single symmetric cone (`maxAngleX`), losing directional limits on ears, cheeks, and tail.
3. Leftover VRChat **contact/interaction-only GameObjects** (e.g., `Contact_AudioScreen`, `Screen_Contact`, `Eyeglases_Contact`, `ContactPoint`, `Contact_MainScreen`) remain in the cloned hierarchy after missing-script removal.

## Scope
- **In Scope**:
  1. Explicitly forbid VRChat interactions (PhysBone grab/pose/stretch/squish, `VRCContactSender`/`VRCContactReceiver`) in `AGENTS.md`, `specs/CONSTITUTION.md`, and capability specs.
  2. Actively strip VRC contact/interaction-only GameObjects during Unity export (`VrcAvatarOptimizer.cs`) and record `removedContactObjects` in export stats.
  3. Extract & serialize all 9 VRC PhysBone `AnimationCurve`s (both live `SerializedObject` AND `.unity`/`.prefab` YAML) into `vrcbs_manifest.json` (`formatVersion = 1`, 100% backwards-compatible: empty lists default to multiplier `1.0`).
  4. Pre-evaluate per-node curve multipliers at `VrcPhysBoneSimulator.Initialize()` (0-GC in `LateUpdate`), implement `limitRotation` + true `Angle` (Cone), `Hinge`, and `Polar` limits, and differentiate `integrationType` (`0 = Simplified`, `1 = Advanced`).
  5. Keep `VrcBsAvatarManifest` schema 100% synchronized between Unity and Beat Saber, verified by `scripts/verify-all.ps1`.
- **Out of Scope**:
  - Any PhysBone grabbing, posing, stretch/squish, or VRC Contact Sender/Receiver simulation (permanently banned).
  - Breaking changes to `formatVersion` or existing `.vrcbs` bundles.
