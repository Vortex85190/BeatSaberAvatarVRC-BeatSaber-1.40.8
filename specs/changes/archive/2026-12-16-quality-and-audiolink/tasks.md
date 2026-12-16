# Tasks: Live Quality Selector & Beat Saber AudioLink

- [x] Add `AvatarQuality`, `EnableAudioLink`, `AudioLinkIntensity` to `PluginConfig.cs`.
- [x] Create `BeatSaberMod/VRC2BeatSaber/Audio/AvatarAudioLinkController.cs` (0-GC 4-band FFT + global shader uniforms + legacy `.vrcbs` emissive pulse) and wire in `AvatarLoader.cs`.
- [x] Implement live `ApplyQuality(...)` in `VrcAvatarMirror.cs`, `AvatarIKController.cs`, `VrcPhysBoneSimulator.cs`, and `AvatarManager.cs`.
- [x] Add UI controls (`Qualité Avatar & Miroir`, `AudioLink`, `Intensité AudioLink`) to `VrcAvatarMainView.bsml` & `VrcAvatarMainViewController.cs`.
- [x] Add lightweight Single-Pass VR AudioLink uniforms/effects to `VRCBS_BeatSaberToon.shader` & `VRCBS_BeatSaberToonTransparent.shader` and Poiyomi AudioLink detection in `VrcShaderOptimizer.cs`.
- [x] Add automated regression tests in `scripts/run-tests.ps1`, run `verify-all.ps1` + `deploy-mod.ps1`, reconcile specs, archive, and commit.
