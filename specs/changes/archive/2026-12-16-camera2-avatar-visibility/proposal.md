# Change Record: Native Camera2 Per-Camera Avatar Visibility (`v1.2.4`)

## Problem
VRC2BeatSaber previously left loaded avatar renderers on Unity's `Default` layer (`0`). Because Camera2's `EverythingElse` option preserves layer `0` in `clearedBaseCullingMask`, disabling `Visible Objects -> Avatar` (`Hidden`) inside Camera2 failed to hide the VRC2BeatSaber avatar. In addition, `FirstPerson` Camera2 cameras configured with `Avatar = ForceVisibleInFP` (such as close-up `Facecam` cameras) could have their head hidden by the `< 0.45m` distance heuristic.

## Solution
- Assign all live avatar GameObjects/renderers to Beat Saber's standard `Avatar` layer (`10`) in `AvatarLoader.OptimizeAvatarRenderersForVR` and `AvatarIKController.CacheRenderersAndMaterials` (leaving `VrcAvatarMiniaturePreview` on Default layer and keeping `VrcAvatarMirror` layer-30 save/restore intact).
- Add `AvatarIKController.EvaluateCameraAvatarMode(cullingMask, isNamedFirstPerson, isNearHead)` reading standard Camera2 / CustomAvatars layer bits (`Avatar = 10`, `ThirdPerson = 3`, `FirstPerson = 6`) with zero hard dependency on `Camera2.dll`:
  - `Hidden` (bit 10 absent) -> `Skip` (automatically culled by Unity).
  - `Visible` on `Positionable` or `ForceVisibleInFP` on `FirstPerson` (bit 10 + bit 3, bit 6 clear) -> `ThirdPerson` (full body + full head, even within `0.45m` of the head).
  - `Visible` on `FirstPerson` (bit 10 + bit 6, bit 3 clear) -> `FirstPerson` (respects `VisibleInFirstPerson` & `HideHeadInFirstPerson`).
  - VR HMD (`Camera.main` / `stereoEnabled`) and Beat Saber built-in `SmoothCamera`: temporarily ORs `1 << 10` during `OnCameraPreCull` if absent and restores `cullingMask` in `OnCameraPostRender`, guaranteeing visibility even without `CustomAvatar.dll`.
- Add automated tests in `scripts/run-tests.ps1`, update specs and multilingual `README.md`, and bump version to `1.2.4`.
