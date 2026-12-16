# Proposal: Saber Alignment Polish, Preview Reload Fix, Procedural Walk Animation & VR GPU/CPU Optimization

## Motivation
Live VR testing (`uploaded_media_1797435326323.jpg`) revealed four concrete issues:
1. **Saber Handle Alignment**: Adding `+18°` pitch tilted the closed fist away from the red saber handle, leaving a visible gap and angle mismatch in the mirror and 1st-person view.
2. **Miniature T-Pose Disappears on Reload**: Clicking "Recharger la liste" unloaded the AssetBundle (destroying the miniature's meshes) while `VrcAvatarMiniaturePreview.RefreshPreview` early-returned because `_currentAvatarFile` matched the same filename.
3. **Procedural Walking Animation**: When stepping sideways to dodge Beat Saber walls or moving/turning in playspace, legs slid instead of taking natural alternating footsteps.
4. **VR GPU/CPU Lag ("lmg")**: The 3D Menu Mirror rendered the full scene at `1024x1536` 2x MSAA at 90–144 Hz, `SkinnedMeshRenderer.updateWhenOffscreen = true` forced per-frame bounds recomputation across every camera, `Microphone.GetData` locked the audio buffer at 90–144 Hz and dirtied blendshape GPU buffers even while silent, and `VrcBeatSaberToon.shader` evaluated `ShadeSH9` per-pixel with `FallBack "Mobile/Diffuse"`.

## Scope
- **In Scope**:
  1. Remove the `+18°` saber pitch distortion and snug the closed fist directly onto the Beat Saber handle center (`0°` natural alignment).
  2. Fix `AvatarManager.UnloadCurrent` + `VrcAvatarMiniaturePreview.ClearPreview`/`RefreshPreview(forceRebuild)` so reloading always cleanly rebuilds the miniature.
  3. Add 0-GC procedural alternating stepping / walking leg IK (`EnableWalkAnimation`) in `AvatarIKController`.
  4. Apply broad GPU & CPU optimizations across `VrcAvatarMirror`, `AvatarLoader`, `VrcAvatarOptimizer`, `AvatarIKController`, `VrcPhysBoneSimulator`, `AvatarLipSyncController`, and both `VRCBS/BeatSaberToon*` shaders.
- **Out of Scope**:
  - Breaking `.vrcbs` format compatibility (`formatVersion = 1` unchanged).
  - Inter-avatar VRChat interactions (permanently excluded).
