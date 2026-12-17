# Delta Spec: Opt-In Full-Body Tracking (FBT)

## Target Capability Specs
- `specs/capabilities/beatsaber-runtime.md` (R2, R3)
- `specs/capabilities/beatsaber-ui-and-interop.md` (U1)

## Added Requirements (EARS)
- **WHEN** `EnableFullBodyTracking` is `false` (default), **THE SYSTEM SHALL** skip all FBT tracker polling and FBT IK math (`0` per-frame allocations, `0` CPU overhead) and run the standard 3-point procedural IK.
- **WHEN** `EnableFullBodyTracking` is `true`, **THE SYSTEM SHALL** discover active non-HMD/non-controller trackers via `UnityEngine.XR.InputDevices` (with `XRNode.HardwareTracker` fallback and zero hard compile-time DLL dependencies), transform them from XR space into Beat Saber's room-adjusted world space using the live head delta (`xrToWorldRot = headRot * Inverse(xrHeadRot)`), and auto-assign roles (`Waist`, `LeftFoot`, `RightFoot`, optional `LeftKnee`, `RightKnee`, `Chest`) by device name hints and standing spatial heuristics while locking persistent tracker IDs.
- **WHEN** FBT trackers are active, **THE SYSTEM SHALL** drive tracked hips (with spine-length safety tether), tracked feet (with floor-level clamping and 3D foot orientation, bypassing procedural walk on tracked feet), optional knees (as IK pole targets), and optional chest (blended upper-torso rotation), while gracefully falling back to 3-point procedural IK for any untracked limb.
- **WHEN** the user triggers **Calibrer T-Pose (4s)** while `EnableFullBodyTracking` is `true`, **THE SYSTEM SHALL** calibrate tracker rotation/position offsets alongside height and arm span in the same 1-button flow (and also auto-align standing offsets on first lock when standing straight).
- **THE SYSTEM SHALL** expose the `Suivi corps entier (Full Body)` toggle in Tab 2 (`Calibration`) and the Quick Access tab (`VrcAvatarTab.bsml`), display active tracker count/roles in `CalibrationLiveText` when enabled, and provide localized labels in all 6 languages (`EN`, `FR`, `JA`, `DE`, `ES`, `KO`).
