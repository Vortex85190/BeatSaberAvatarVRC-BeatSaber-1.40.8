# Proposal: Live In-Game Avatar/Mirror Quality Selector & Beat Saber Map-Reactive AudioLink

## Motivation
After confirming smooth VR performance, the user requested:
1. **Crisper Visuals + Live Quality Control**: The `512x768 1x` mirror optimization eliminated lag but looked too pixelated; the user wants a live in-game quality selector (`Basse`, `Moyenne`, `Haute`, `Ultra`) to trade crispness vs GPU/CPU cost on demand.
2. **Beat Saber Map-Reactive AudioLink**: The user's `Furality_Ultra` outfit uses Poiyomi `POI_AUDIOLINK` (`_EmissionAL0Enabled`..`_EmissionAL3Enabled` across Upper, Belt, Eyeglasses, Lower, MidScreen, TransparentScreen) and should react dynamically to Beat Saber map music (and menu music), with zero hard dependency on external mods (`AudioLink.dll` supported opportunistically + built-in 4-band FFT spectrum engine).

## Scope
- **In Scope**:
  1. Add `AvatarQuality` (`Basse`, `Moyenne`, `Haute` [default], `Ultra`) controlling live 3D mirror resolution/MSAA/rate, avatar `SkinQuality`, texture anisotropy/mipMapBias, and PhysBone step frequency.
  2. Add `AvatarAudioLinkController` (0-GC 4-band FFT on `AudioListener.GetSpectrumData`) driving global `_VrcBsAudioBands` / `_VrcBsAudioGlobalIntensity` shader uniforms AND backwards-compatible `_EmissionStrength` / `_EmissionBloom` modulation on existing `.vrcbs` bundles.
  3. Add lightweight Single-Pass VR AudioLink support to `VRCBS/BeatSaberToon.shader`, `VRCBS/BeatSaberToonTransparent.shader`, and Poiyomi AudioLink detection in `VrcShaderOptimizer.cs`.
  4. Expose `Qualité Avatar & Miroir`, `AudioLink (réactif à la musique)`, and `Intensité AudioLink` in Tab 4 (`PhysBones & Visuel`).
- **Out of Scope**:
  - Hard compile-time DLL reference to `AudioLink.dll` (forbidden by Constitution #3).
  - Breaking `.vrcbs` `formatVersion = 1`.
