# Delta Spec: Saber Alignment, Preview Reload Fix, Procedural Walk & VR Performance

## ADDED Requirements

### Beat Saber Runtime (`specs/capabilities/beatsaber-runtime.md`)
- **R2.7 (Procedural Walking / Stepping Leg Animation)**: **WHEN** `EnableWalkAnimation` is true and the player moves horizontally or turns in place such that a planted foot lags beyond `0.16m * scale` (or `> 26°` yaw), **THE SYSTEM SHALL** trigger a 0-GC alternating parabolic footstep (one foot at a time, knee lift `~0.095m * scale`, velocity-lead placement, subtle foot swing pitch & hip bob) with a teleport snap guard (`> 1.2m`).
- **R7 (VR GPU & CPU Performance Budgets)**:
  - **THE SYSTEM SHALL** configure all loaded avatar `SkinnedMeshRenderer`s with `shadowCastingMode = Off`, `receiveShadows = false`, `lightProbeUsage = Off`, `reflectionProbeUsage = Off`, `motionVectorGenerationMode = ForceNoMotion`, and `updateWhenOffscreen = false` paired with expanded static `localBounds` (`2.6m` cube) to prevent offscreen culling pops without per-frame bounds recomputation.
  - **THE SYSTEM SHALL** cache camera classification by `Camera.GetInstanceID()` and use squared distances (`sqrMagnitude`) in `OnCameraPreCull`, and cache `_renderersVisible` to avoid redundant per-frame renderer loops.
  - **THE SYSTEM SHALL** throttle `AvatarLipSyncController` microphone buffer reads (`Microphone.GetData`) to 30 Hz and skip `SetBlendShapeWeight` writes when silent (`_mouthDirty` guard).
  - **THE SYSTEM SHALL** precompute per-node PhysBone pull rates at `Initialize()` (eliminating per-bone `Mathf.Pow` in `StepSimulation`) and bypass `Vector3.Slerp` when `intensity >= 0.999f`.

### Beat Saber UI & Visuals (`specs/capabilities/beatsaber-ui-and-interop.md`)
- **U2.3 (Throttled Low-GPU 3D Mirror)**: **THE SYSTEM SHALL** render `VrcAvatarMirror` at `512x768` (`antiAliasing = 1`, `allowHDR = false`, `allowMSAA = false`, `useOcclusionCulling = false`, `farClipPlane = 8f`) via manual throttled `_mirrorCam.Render()` at 30 Hz.
- **U3.2 (Reload-Safe Miniature Preview)**: **WHEN** unloading or reloading an avatar (`ReloadCurrentAvatar` / `SelectAvatar`), **THE SYSTEM SHALL** clear `VrcAvatarMiniaturePreview` BEFORE `AssetBundle.Unload(true)` and force-rebuild the miniature from the newly loaded bundle so it never disappears on reload.

### Unity Exporter (`specs/capabilities/unity-exporter.md`)
- **E4.4 (Lightweight VR Shader Pass)**: **THE SYSTEM SHALL** evaluate `ShadeSH9` in the vertex shader, branch-skip unused `_BumpMap` / `_EmissionMap` texture reads, and set `FallBack Off` on `VRCBS/BeatSaberToon` and `VRCBS/BeatSaberToonTransparent` so Unity never synthesizes hidden ShadowCaster passes.

## MODIFIED Requirements
- **R2.4 (Saber Handle Alignment)**: Remove the `+18°` pitch tilt when `AlignPalmToSaber` is true so the closed fist runs parallel (`0°`) to the saber handle and sits snugly centered (`1.4cm` palm-hollow shift, `~82%` palm-center Z offset) directly around the red/blue Beat Saber handle.
