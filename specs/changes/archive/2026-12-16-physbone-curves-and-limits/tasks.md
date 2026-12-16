# Tasks: VRC PhysBone Curves, Hinge/Polar Limits & VRC Interaction Removal

- [x] Update `AGENTS.md` and `specs/CONSTITUTION.md` to explicitly ban VRChat interactions (grab/pose/stretch/squish/contacts).
- [x] Add `VrcBsCurveKey` and 9 curve lists to `VrcBsPhysBoneData` in both `UnityPlugin/.../Runtime/VrcBsAvatarManifest.cs` and `BeatSaberMod/.../Models/VrcBsManifest.cs` (+ `removedContactObjects` in `VrcBsOptimizationStats`).
- [x] Update `scripts/verify-all.ps1` parity check to also verify `VrcBsCurveKey`.
- [x] Update `UnityPlugin/.../Editor/VrcYamlPhysBoneExtractor.cs` to extract all 9 `AnimationCurve`s (live `SerializedObject` + YAML `m_Curve`) and skip any grab/pose/contact data.
- [x] Update `UnityPlugin/.../Editor/VrcAvatarOptimizer.cs` & `Vrc2BeatSaberWindow.cs` to strip VRC contact/interaction-only GameObjects and show count in export summary + curves/limits in PhysBones tab.
- [x] Update `BeatSaberMod/.../Physics/VrcPhysBoneSimulator.cs` to pre-evaluate curves per node depth `t`, enforce `Angle`/`Hinge`/`Polar` limits with `limitRotation`, and support `integrationType` (`0 = Simplified`, `1 = Advanced`) with 0-GC in `StepSimulation`.
- [x] Run `scripts/verify-all.ps1` (4/4 PASSED) and deploy with `scripts/deploy-mod.ps1`.
- [x] Reconcile specs (`specs/capabilities/*.md`, `specs/ARCHITECTURE.md`), archive change folder, and commit to Git.
