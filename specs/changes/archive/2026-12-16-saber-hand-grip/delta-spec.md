# Delta Spec: Saber Hand Alignment & Closed Finger Grip

**Affects Capability**: `specs/capabilities/beatsaber-runtime.md`, `specs/capabilities/beatsaber-ui-and-interop.md`

## ADDED Requirements

### R2b. Palm-to-Saber Grip Alignment
- **WHEN** an avatar initializes at `CaptureRestPose`, **THE SYSTEM SHALL** locate finger proximal bones (`index`, `middle`, `little`/`pinky`, `thumb`) under `LeftHand` and `RightHand` to measure the exact finger direction (`+Z` outward saber axis in T-pose), thumb-side up axis (`pinky -> index`), palm normal, and `wristToPalmDistance`.
- **WHEN** `AlignPalmToSaber` is enabled, **THE SYSTEM SHALL** offset the wrist IK target backward along the controller's saber axis by `wristToPalmDistance` (and slightly outward from palm center) so the saber handle passes directly through the closed palm and fingers rather than the wrist joint.

### R2c. Closed Finger Grip Around Sabers
- **WHEN** `CloseHandsOnSabers` is enabled AND VR controllers are tracked, **THE SYSTEM SHALL** curl all 5 fingers (proximal/intermediate/distal phalanges + thumb) inward toward `palmNormal` using rig-agnostic local curl axes (`Quaternion.AngleAxis(angle, curlAxisLocal)`), scaled by `FingerGripStrength`.
- **WHEN** in FPFC / idle hands mode, **THE SYSTEM SHALL** apply a subtle relaxed finger curl (`~0.25`) instead of stiff open fingers or a clenched fist.
- **THE SYSTEM SHALL** expose `AlignPalmToSaber`, `CloseHandsOnSabers`, and `FingerGripStrength` controls in the Beat Saber **Calibration** tab.

## Verification Plan
- [ ] `.\scripts\verify-all.ps1` passes with 0 errors.
- [ ] `.\scripts\deploy-mod.ps1` deploys cleanly to Beat Saber 1.40.8.
- [ ] Reconcile requirements into `specs/capabilities/beatsaber-runtime.md` and `beatsaber-ui-and-interop.md`, and archive change folder.
