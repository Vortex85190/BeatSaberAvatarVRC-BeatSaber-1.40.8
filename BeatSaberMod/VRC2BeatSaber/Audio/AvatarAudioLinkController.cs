using System.Collections.Generic;
using UnityEngine;
using VRC2BeatSaber.Configuration;

namespace VRC2BeatSaber.Audio
{
    /// <summary>
    /// Zero-GC, zero-hard-dependency AudioLink engine for Beat Saber 1.40.8!
    /// Analyzes live map & menu music via 64-bin FFT (Bass / LowMid / HighMid / Treble),
    /// publishes global shader uniforms (_VrcBsAudioBands, _VrcBsAudioGlobalIntensity) for
    /// VRCBS/BeatSaberToon materials, AND pulses emissive neon materials on already-exported
    /// .vrcbs bundles so outfits like Furality_Ultra react immediately to Beat Saber music.
    /// </summary>
    public class AvatarAudioLinkController : MonoBehaviour
    {
        private const int SpectrumSize = 64;
        private const float SampleInterval = 1f / 60f; // 60 Hz FFT sampling (smooth + low CPU)

        private static readonly int GlobalBandsId = Shader.PropertyToID("_VrcBsAudioBands");
        private static readonly int GlobalIntensityId = Shader.PropertyToID("_VrcBsAudioGlobalIntensity");
        private static readonly int EmissionStrengthId = Shader.PropertyToID("_EmissionStrength");
        private static readonly int EmissionBloomId = Shader.PropertyToID("_EmissionBloom");
        private static readonly int AudioLinkEnabledId = Shader.PropertyToID("_AudioLinkEnabled");

        private struct EmissiveTarget
        {
            public Material material;
            public float baseStrength;
            public float baseBloom;
            public int bandIndex; // 0=Bass, 1=LowMid, 2=HighMid, 3=Treble
        }

        private readonly float[] _spectrum = new float[SpectrumSize];
        private readonly List<EmissiveTarget> _legacyEmissiveTargets = new List<EmissiveTarget>();

        private float _bass, _lowMid, _highMid, _treble;
        private float _peakEnvelope = 0.08f;
        private float _sampleTimer;
        private bool _wasDisabled;

        public float Bass => _bass;
        public float LowMid => _lowMid;
        public float HighMid => _highMid;
        public float Treble => _treble;
        public int ReactiveMaterialCount { get; private set; }

        public void Initialize()
        {
            _legacyEmissiveTargets.Clear();
            ReactiveMaterialCount = 0;

            var seen = new HashSet<Material>();
            int bandCycle = 0;

            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                if (r == null) continue;
                foreach (var mat in r.materials)
                {
                    if (mat == null || !seen.Add(mat)) continue;

                    // New shader natively reads _VrcBsAudioBands / _AudioTexture on GPU (0 CPU cost!)
                    if (mat.HasProperty(AudioLinkEnabledId))
                    {
                        if (mat.GetFloat(AudioLinkEnabledId) > 0.5f)
                            ReactiveMaterialCount++;
                        continue;
                    }

                    // Backwards-compatible live AudioLink pulse for older .vrcbs bundles:
                    // any material with active emission (neon strips, visor, gloves, belt, screens) pulses cleanly!
                    if (mat.HasProperty(EmissionStrengthId))
                    {
                        float baseStr = mat.GetFloat(EmissionStrengthId);
                        if (baseStr > 0.01f)
                        {
                            float baseBloom = mat.HasProperty(EmissionBloomId) ? mat.GetFloat(EmissionBloomId) : 0.25f;
                            string lower = (mat.name ?? "").ToLowerInvariant();
                            int band = 0;
                            if (lower.Contains("glass") || lower.Contains("visor") || lower.Contains("screen"))
                                band = 2; // HighMid / Vocals
                            else if (lower.Contains("belt") || lower.Contains("lower") || lower.Contains("shoe"))
                                band = 0; // Bass / Kicks
                            else if (lower.Contains("upper") || lower.Contains("jacket"))
                                band = 1; // LowMid / Synth
                            else
                                band = (bandCycle++) & 3;

                            _legacyEmissiveTargets.Add(new EmissiveTarget
                            {
                                material = mat,
                                baseStrength = baseStr,
                                baseBloom = baseBloom,
                                bandIndex = band
                            });
                            ReactiveMaterialCount++;
                        }
                    }
                }
            }
        }

        private void OnDisable()
        {
            RestoreDefaults();
        }

        private void OnDestroy()
        {
            RestoreDefaults();
        }

        private void LateUpdate()
        {
            var cfg = PluginConfig.Instance;
            bool enabled = cfg == null || cfg.EnableAudioLink;
            float intensity = cfg != null ? Mathf.Clamp(cfg.AudioLinkIntensity, 0f, 2.5f) : 1.0f;

            if (!enabled || intensity <= 0.001f)
            {
                if (!_wasDisabled)
                {
                    RestoreDefaults();
                    _wasDisabled = true;
                }
                return;
            }
            _wasDisabled = false;

            float dt = Mathf.Clamp(Time.deltaTime, 0.001f, 0.05f);
            _sampleTimer += dt;
            if (_sampleTimer >= SampleInterval)
            {
                _sampleTimer = 0f;
                SampleAudioBands(dt);
            }

            // Publish global AudioLink bands to all VRCBS/BeatSaberToon shaders (0 per-material CPU overhead!)
            Shader.SetGlobalVector(GlobalBandsId, new Vector4(_bass, _lowMid, _highMid, _treble));
            Shader.SetGlobalFloat(GlobalIntensityId, intensity);

            // Backwards-compatible emissive modulation for older .vrcbs bundles
            int legacyCount = _legacyEmissiveTargets.Count;
            for (int i = 0; i < legacyCount; i++)
            {
                var target = _legacyEmissiveTargets[i];
                if (target.material == null) continue;

                float bandVal = target.bandIndex == 0 ? _bass
                              : target.bandIndex == 1 ? _lowMid
                              : target.bandIndex == 2 ? _highMid
                              : _treble;

                float pulse = Mathf.Clamp(0.55f + bandVal * 1.85f * intensity, 0.35f, 3.5f);
                target.material.SetFloat(EmissionStrengthId, target.baseStrength * pulse);
                if (target.material.HasProperty(EmissionBloomId))
                {
                    target.material.SetFloat(EmissionBloomId, Mathf.Clamp01(target.baseBloom + bandVal * 0.40f * intensity));
                }
            }
        }

        private void SampleAudioBands(float dt)
        {
            AudioListener.GetSpectrumData(_spectrum, 0, FFTWindow.BlackmanHarris);

            EvaluateFourBands(_spectrum, out float rawBass, out float rawLowMid, out float rawHighMid, out float rawTreble);

            float frameMax = Mathf.Max(Mathf.Max(rawBass, rawLowMid), Mathf.Max(rawHighMid, rawTreble));
            // Smooth automatic gain control so quiet intros and loud drops both look punchy!
            float envSpeed = frameMax > _peakEnvelope ? 6.0f : 0.65f;
            _peakEnvelope = Mathf.Lerp(_peakEnvelope, Mathf.Max(0.025f, frameMax), 1f - Mathf.Exp(-envSpeed * dt));
            float invPeak = 1f / Mathf.Max(0.025f, _peakEnvelope);

            float targetBass = Mathf.Clamp01(rawBass * invPeak);
            float targetLowMid = Mathf.Clamp01(rawLowMid * invPeak);
            float targetHighMid = Mathf.Clamp01(rawHighMid * invPeak);
            float targetTreble = Mathf.Clamp01(rawTreble * invPeak);

            float attack = 1f - Mathf.Exp(-28f * dt);
            float release = 1f - Mathf.Exp(-10f * dt);

            _bass = Mathf.Lerp(_bass, targetBass, targetBass > _bass ? attack : release);
            _lowMid = Mathf.Lerp(_lowMid, targetLowMid, targetLowMid > _lowMid ? attack : release);
            _highMid = Mathf.Lerp(_highMid, targetHighMid, targetHighMid > _highMid ? attack : release);
            _treble = Mathf.Lerp(_treble, targetTreble, targetTreble > _treble ? attack : release);
        }

        /// <summary>
        /// Splits a 64-bin FFT spectrum into the 4 VRChat AudioLink frequency bands
        /// (Bass, LowMid, HighMid, Treble) with perceptual treble weighting.
        /// </summary>
        private static void EvaluateFourBands(
            float[] spectrum,
            out float bass,
            out float lowMid,
            out float highMid,
            out float treble)
        {
            bass = lowMid = highMid = treble = 0f;
            if (spectrum == null || spectrum.Length < 32) return;

            int len = spectrum.Length;
            float s0 = 0f, s1 = 0f, s2 = 0f, s3 = 0f;

            // Band 0: Bass (bins 1..3)
            for (int i = 1; i <= 3 && i < len; i++) s0 += spectrum[i];
            bass = (s0 / 3f) * 1.0f;

            // Band 1: LowMid (bins 4..9)
            for (int i = 4; i <= 9 && i < len; i++) s1 += spectrum[i];
            lowMid = (s1 / 6f) * 1.45f;

            // Band 2: HighMid (bins 10..21)
            for (int i = 10; i <= 21 && i < len; i++) s2 += spectrum[i];
            highMid = (s2 / 12f) * 2.2f;

            // Band 3: Treble (bins 22..47)
            int tCount = 0;
            for (int i = 22; i < 48 && i < len; i++) { s3 += spectrum[i]; tCount++; }
            treble = tCount > 0 ? (s3 / tCount) * 3.4f : 0f;
        }

        private void RestoreDefaults()
        {
            _bass = _lowMid = _highMid = _treble = 0f;
            Shader.SetGlobalVector(GlobalBandsId, Vector4.zero);
            Shader.SetGlobalFloat(GlobalIntensityId, 0f);

            for (int i = 0; i < _legacyEmissiveTargets.Count; i++)
            {
                var target = _legacyEmissiveTargets[i];
                if (target.material == null) continue;
                target.material.SetFloat(EmissionStrengthId, target.baseStrength);
                if (target.material.HasProperty(EmissionBloomId))
                    target.material.SetFloat(EmissionBloomId, target.baseBloom);
            }
        }
    }
}
