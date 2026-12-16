using System.Collections.Generic;
using UnityEngine;
using VRC2BeatSaber.Configuration;

namespace VRC2BeatSaber.Audio
{
    /// <summary>
    /// Zero-GC, zero-hard-dependency AudioLink engine for Beat Saber 1.40.8!
    /// Reads live map & menu music via AudioListener + active AudioSource FFT fallback,
    /// supports an instant 128 BPM Menu Demo Test mode so you can verify AudioLink right
    /// in the 3D Mirror, publishes global shader uniforms (_VrcBsAudioBands, _VrcBsAudioGlobalIntensity),
    /// and vividly pulses outfit neon emission + bloom + rim on both new and older .vrcbs bundles.
    /// </summary>
    public class AvatarAudioLinkController : MonoBehaviour
    {
        private const int SpectrumSize = 64;
        private const float SampleInterval = 1f / 60f;
        private const float AudioSourceScanInterval = 2.0f;

        private static readonly int GlobalBandsId = Shader.PropertyToID("_VrcBsAudioBands");
        private static readonly int GlobalIntensityId = Shader.PropertyToID("_VrcBsAudioGlobalIntensity");
        private static readonly int EmissionStrengthId = Shader.PropertyToID("_EmissionStrength");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly int EmissionBloomId = Shader.PropertyToID("_EmissionBloom");
        private static readonly int RimIntensityId = Shader.PropertyToID("_RimIntensity");
        private static readonly int AudioLinkEnabledId = Shader.PropertyToID("_AudioLinkEnabled");

        private struct EmissiveTarget
        {
            public Material material;
            public float baseStrength;
            public Color baseColor;
            public float baseBloom;
            public float baseRim;
            public bool hasEmissionColor;
            public bool hasRim;
            public int bandIndex; // 0=Bass, 1=LowMid, 2=HighMid, 3=Treble
        }

        private readonly float[] _spectrum = new float[SpectrumSize];
        private readonly List<EmissiveTarget> _legacyEmissiveTargets = new List<EmissiveTarget>();

        private AudioSource _cachedMusicSource;
        private float _sourceScanTimer;

        private float _bass, _lowMid, _highMid, _treble;
        private float _peakEnvelope = 0.002f;
        private float _sampleTimer;
        private float _demoPhase;
        private bool _wasDisabled;

        public float Bass => _bass;
        public float LowMid => _lowMid;
        public float HighMid => _highMid;
        public float Treble => _treble;
        public int ReactiveMaterialCount { get; private set; }
        public bool DemoTestActive { get; set; }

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

                    // New shader natively reads _VrcBsAudioBands on GPU
                    if (mat.HasProperty(AudioLinkEnabledId) && mat.GetFloat(AudioLinkEnabledId) > 0.5f)
                    {
                        ReactiveMaterialCount++;
                        continue;
                    }

                    // Backwards-compatible live AudioLink pulse for older .vrcbs bundles:
                    // filter strictly to materials with REAL non-black emission color (neon strips, visor, belt, screens)
                    // OR outfit materials (Ultra_*) so AudioLink is unmistakably visible!
                    bool hasEmStr = mat.HasProperty(EmissionStrengthId);
                    bool hasEmCol = mat.HasProperty(EmissionColorId);
                    Color baseCol = hasEmCol ? mat.GetColor(EmissionColorId) : Color.black;
                    float baseStr = hasEmStr ? mat.GetFloat(EmissionStrengthId) : 0f;
                    bool isRealEmissive = hasEmStr && baseStr > 0.01f && baseCol.maxColorComponent > 0.02f;

                    string lower = (mat.name ?? "").ToLowerInvariant();
                    bool isOutfitMaterial = lower.Contains("ultra") || lower.Contains("belt")
                                            || lower.Contains("glass") || lower.Contains("visor")
                                            || lower.Contains("screen") || lower.Contains("jacket");

                    if (isRealEmissive || (isOutfitMaterial && mat.HasProperty(RimIntensityId)))
                    {
                        float baseBloom = mat.HasProperty(EmissionBloomId) ? mat.GetFloat(EmissionBloomId) : 0.25f;
                        bool hasRim = mat.HasProperty(RimIntensityId);
                        float baseRim = hasRim ? mat.GetFloat(RimIntensityId) : 0.22f;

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
                            baseStrength = isRealEmissive ? baseStr : 0f,
                            baseColor = baseCol,
                            baseBloom = baseBloom,
                            baseRim = baseRim,
                            hasEmissionColor = isRealEmissive && hasEmCol,
                            hasRim = hasRim,
                            bandIndex = band
                        });
                        ReactiveMaterialCount++;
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
            bool enabled = DemoTestActive || cfg == null || cfg.EnableAudioLink;
            float intensity = cfg != null ? Mathf.Clamp(cfg.AudioLinkIntensity, 0f, 2.5f) : 1.0f;
            if (DemoTestActive && intensity < 0.8f) intensity = 1.2f;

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

            float dt = Mathf.Clamp(Time.unscaledDeltaTime, 0.001f, 0.05f);

            if (DemoTestActive)
            {
                // 128 BPM synthetic 4-band beat demo so user can test AudioLink live in the 3D Mirror!
                UpdateDemoBeat(dt);
            }
            else
            {
                _sampleTimer += dt;
                if (_sampleTimer >= SampleInterval)
                {
                    _sampleTimer = 0f;
                    SampleAudioBands(dt);
                }
            }

            // Publish global AudioLink bands to all VRCBS/BeatSaberToon shaders
            Shader.SetGlobalVector(GlobalBandsId, new Vector4(_bass, _lowMid, _highMid, _treble));
            Shader.SetGlobalFloat(GlobalIntensityId, intensity);

            // Vividly modulate outfit emissions + bloom + rim for backwards compatibility on all .vrcbs bundles
            int legacyCount = _legacyEmissiveTargets.Count;
            for (int i = 0; i < legacyCount; i++)
            {
                var target = _legacyEmissiveTargets[i];
                if (target.material == null) continue;

                float bandVal = target.bandIndex == 0 ? _bass
                              : target.bandIndex == 1 ? _lowMid
                              : target.bandIndex == 2 ? _highMid
                              : _treble;

                if (target.baseStrength > 0.01f)
                {
                    float pulse = Mathf.Clamp(0.25f + bandVal * 2.65f * intensity, 0.2f, 4.0f);
                    target.material.SetFloat(EmissionStrengthId, target.baseStrength * pulse);
                    if (target.hasEmissionColor)
                    {
                        float hdrBoost = Mathf.Clamp(0.45f + bandVal * 1.45f * intensity, 0.35f, 2.8f);
                        target.material.SetColor(EmissionColorId, target.baseColor * hdrBoost);
                    }
                    if (target.material.HasProperty(EmissionBloomId))
                    {
                        target.material.SetFloat(EmissionBloomId, Mathf.Clamp01(target.baseBloom + bandVal * 0.55f * intensity));
                    }
                }

                if (target.hasRim)
                {
                    target.material.SetFloat(RimIntensityId, Mathf.Clamp(target.baseRim + bandVal * 0.75f * intensity, 0f, 1.4f));
                }
            }
        }

        private void UpdateDemoBeat(float dt)
        {
            // 128 BPM = 2.1333 beats/sec
            _demoPhase += dt * (128f / 60f);
            if (_demoPhase > 1000f) _demoPhase -= 1000f;

            float beatFrac = _demoPhase - Mathf.Floor(_demoPhase);
            float halfBeatFrac = (_demoPhase * 2f) - Mathf.Floor(_demoPhase * 2f);
            float offBeatFrac = (_demoPhase + 0.5f) - Mathf.Floor(_demoPhase + 0.5f);

            _bass = Mathf.Pow(1f - beatFrac, 2.8f);                                       // Strong kick on every beat
            _lowMid = Mathf.Pow(1f - offBeatFrac, 2.2f) * 0.90f;                          // Snare/clap on off-beats
            _highMid = 0.25f + 0.75f * (0.5f + 0.5f * Mathf.Sin(_demoPhase * Mathf.PI));  // Melodic wave
            _treble = Mathf.Pow(1f - halfBeatFrac, 3.2f) * 0.85f;                         // Crisp hi-hats
        }

        private void SampleAudioBands(float dt)
        {
            // 1. Primary: global Unity AudioListener FFT (captures Beat Saber gameplay + menu music)
            AudioListener.GetSpectrumData(_spectrum, 0, FFTWindow.Hanning);
            EvaluateFourBands(_spectrum, out float rawBass, out float rawLowMid, out float rawHighMid, out float rawTreble);
            float frameMax = Mathf.Max(Mathf.Max(rawBass, rawLowMid), Mathf.Max(rawHighMid, rawTreble));

            // 2. Fallback: if AudioListener returned silence, sample the active playing AudioSource directly
            //    (handles Beat Saber menu SongPreviewPlayer & AudioTimeSyncController routing!)
            if (frameMax < 0.00008f)
            {
                _sourceScanTimer += dt;
                if (_cachedMusicSource == null || !_cachedMusicSource.isPlaying)
                {
                    if (_sourceScanTimer >= AudioSourceScanInterval)
                    {
                        _sourceScanTimer = 0f;
                        _cachedMusicSource = FindBestPlayingMusicSource();
                    }
                }

                if (_cachedMusicSource != null && _cachedMusicSource.isPlaying)
                {
                    _cachedMusicSource.GetSpectrumData(_spectrum, 0, FFTWindow.Hanning);
                    EvaluateFourBands(_spectrum, out rawBass, out rawLowMid, out rawHighMid, out rawTreble);
                    frameMax = Mathf.Max(Mathf.Max(rawBass, rawLowMid), Mathf.Max(rawHighMid, rawTreble));
                }
            }

            // Sensitive auto-gain floor (0.0012 instead of 0.025!) + sqrt perceptual compression
            // so both quiet menu previews and loud Beat Saber maps pulse cleanly across [0..1]!
            float envSpeed = frameMax > _peakEnvelope ? 8.0f : 0.8f;
            _peakEnvelope = Mathf.Lerp(_peakEnvelope, Mathf.Max(0.0012f, frameMax), 1f - Mathf.Exp(-envSpeed * dt));
            float invPeak = 1f / Mathf.Max(0.0012f, _peakEnvelope);

            float targetBass = frameMax > 0.00005f ? Mathf.Sqrt(Mathf.Clamp01(rawBass * invPeak)) : 0f;
            float targetLowMid = frameMax > 0.00005f ? Mathf.Sqrt(Mathf.Clamp01(rawLowMid * invPeak)) : 0f;
            float targetHighMid = frameMax > 0.00005f ? Mathf.Sqrt(Mathf.Clamp01(rawHighMid * invPeak)) : 0f;
            float targetTreble = frameMax > 0.00005f ? Mathf.Sqrt(Mathf.Clamp01(rawTreble * invPeak)) : 0f;

            float attack = 1f - Mathf.Exp(-30f * dt);
            float release = 1f - Mathf.Exp(-11f * dt);

            _bass = Mathf.Lerp(_bass, targetBass, targetBass > _bass ? attack : release);
            _lowMid = Mathf.Lerp(_lowMid, targetLowMid, targetLowMid > _lowMid ? attack : release);
            _highMid = Mathf.Lerp(_highMid, targetHighMid, targetHighMid > _highMid ? attack : release);
            _treble = Mathf.Lerp(_treble, targetTreble, targetTreble > _treble ? attack : release);
        }

        private static AudioSource FindBestPlayingMusicSource()
        {
            AudioSource best = null;
            float bestScore = 0f;
            var sources = UnityEngine.Object.FindObjectsOfType<AudioSource>();
            for (int i = 0; i < sources.Length; i++)
            {
                var src = sources[i];
                if (src == null || !src.isPlaying || src.clip == null || src.mute || src.volume <= 0.01f)
                    continue;
                // Prefer longer music clips (maps & menu song previews) over short UI click SFX!
                float score = src.clip.length * src.volume;
                if (score > bestScore)
                {
                    bestScore = score;
                    best = src;
                }
            }
            return best;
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
                if (target.baseStrength > 0.01f)
                {
                    target.material.SetFloat(EmissionStrengthId, target.baseStrength);
                    if (target.hasEmissionColor)
                        target.material.SetColor(EmissionColorId, target.baseColor);
                    if (target.material.HasProperty(EmissionBloomId))
                        target.material.SetFloat(EmissionBloomId, target.baseBloom);
                }
                if (target.hasRim)
                    target.material.SetFloat(RimIntensityId, target.baseRim);
            }
        }
    }
}
