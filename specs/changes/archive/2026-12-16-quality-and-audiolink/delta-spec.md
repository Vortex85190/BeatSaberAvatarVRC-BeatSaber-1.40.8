# Delta Spec: Live Quality Selector & Beat Saber AudioLink

## ADDED Requirements

### Beat Saber Runtime (`specs/capabilities/beatsaber-runtime.md`)
- **R8 (Live In-Game Quality Presets)**: **WHEN** `AvatarQuality` changes (`Basse`, `Moyenne`, `Haute`, `Ultra`), **THE SYSTEM SHALL** update immediately without reloading the avatar:
  - 3D Mirror resolution / MSAA / refresh rate (`Basse`: `512x768 1x 30Hz`, `Moyenne`: `768x1152 2x 30Hz`, `Haute`: `1024x1536 2x 36Hz`, `Ultra`: `1440x2160 4x 45Hz`).
  - Avatar `SkinnedMeshRenderer.quality` (`Bone2` for Basse/Moyenne, `Bone4` for Haute/Ultra) and texture sharpness (`anisoLevel` 1/4/8/16, `mipMapBias` `+0.5 / 0.0 / -0.35 / -0.6`).
  - PhysBones update cadence (`Basse`: 45 Hz, `Moyenne`: 60 Hz, `Haute`/`Ultra`: full native VR Hz).
- **R9 (Beat Saber Map-Reactive AudioLink)**:
  - **WHEN** `EnableAudioLink` is true, **THE SYSTEM SHALL** run a 0-GC 4-band FFT analyzer (`AudioListener.GetSpectrumData`, 64 bins: Bass / LowMid / HighMid / Treble) in `AvatarAudioLinkController` (zero hard dependency on `AudioLink.dll`), publishing global `_VrcBsAudioBands` + `_VrcBsAudioGlobalIntensity` shader uniforms AND modulating `_EmissionStrength`/`_EmissionBloom` on legacy `.vrcbs` emissive materials so outfit neon glow pulses smoothly to Beat Saber map music.

### Unity Exporter (`specs/capabilities/unity-exporter.md`)
- **E4.5 (Poiyomi AudioLink Conversion)**: **WHEN** converting materials carrying Poiyomi AudioLink (`POI_AUDIOLINK`, `_EmissionAL0Enabled`..`_EmissionAL3Enabled`, `_ALDecal*Emission`), **THE SYSTEM SHALL** preserve AudioLink metadata (`_AudioLinkEnabled = 1`, `_AudioLinkBand`, `_AudioLinkStrength`) and fallback `_EmissionMask`/`_EmissionMap1` textures onto `VRCBS/BeatSaberToon` and `VRCBS/BeatSaberToonTransparent`.

### Beat Saber UI (`specs/capabilities/beatsaber-ui-and-interop.md`)
- **U1.5**: Expose `Qualité Avatar & Miroir` (`Basse`/`Moyenne`/`Haute`/`Ultra`), `AudioLink (réactif à la musique)`, and `Intensité AudioLink` (`0.0..2.5`) in Tab 4 (`PhysBones & Visuel`).
