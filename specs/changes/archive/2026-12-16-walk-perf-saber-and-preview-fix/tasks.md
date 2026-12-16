# Tasks: Saber Alignment, Preview Reload Fix, Procedural Walk & VR Performance

- [x] Fix saber alignment (`saberGripPitch = 0°`, snug handle centering) & add 0-GC procedural walk leg animation (`EnableWalkAnimation`) + camera-ID caching in `AvatarIKController.cs`.
- [x] Add `EnableWalkAnimation` to `PluginConfig.cs`, `VrcAvatarMainView.bsml`, `VrcAvatarMainViewController.cs`.
- [x] Fix miniature preview disappearing on reload in `AvatarManager.cs` & `VrcAvatarMiniaturePreview.cs` + optimize miniature skinning (`Bone2`, no probes/motion vectors).
- [x] Optimize `VrcAvatarMirror.cs` (512x768, 1x AA, no HDR/MSAA/occlusion, manual 30 Hz render).
- [x] Optimize `AvatarLoader.cs` & `VrcAvatarOptimizer.cs` renderer settings (`updateWhenOffscreen = false` + expanded static `localBounds`, no shadows/probes/motion vectors).
- [x] Optimize `VrcPhysBoneSimulator.cs` (precomputed `effPullRate`, skip `Slerp` at full intensity) & `AvatarLipSyncController.cs` (30 Hz mic sampling + skip silent blendshape writes).
- [x] Optimize `VRCBS_BeatSaberToon.shader` & `VRCBS_BeatSaberToonTransparent.shader` (vertex SH9, conditional bump/emission, `FallBack Off`).
- [x] Add regression tests in `scripts/run-tests.ps1`, run `verify-all.ps1` + `deploy-mod.ps1`, reconcile specs, archive change folder, and commit.
