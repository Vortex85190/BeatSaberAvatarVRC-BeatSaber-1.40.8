using System;
using UnityEngine;
using VRC2BeatSaber.Configuration;
using VRC2BeatSaber.Models;

namespace VRC2BeatSaber.Audio
{
    /// <summary>
    /// VRChat-style real-time Microphone LipSync controller (0 GC per frame).
    /// Uses an in-place Radix-2 FFT (512 or 1024 samples, ~21-32 ms) with spectral envelope smoothing
    /// to locate the true vocal formant peaks F1 (240-980 Hz) and F2 (650-2800 Hz) in the vowel triangle,
    /// plus voiced/unvoiced fricative &amp; bilabial separation for accurate articulation of:
    /// AA, EE, IH, OH, OU, CH, SS, FF, PP, DD, NN (with automatic Jaw-bone fallback).
    /// </summary>
    public class AvatarLipSyncController : MonoBehaviour
    {
        private const int PreferredSampleRate = 16000;
        private const int MaxFftSize = 1024;
        private const float MicSampleInterval = 1f / 45f;

        private SkinnedMeshRenderer _faceRenderer;
        private Transform _jawBone;
        private Quaternion _jawRestLocalRot;

        // Core VRChat visemes
        private int _idxAa = -1;
        private int _idxOh = -1;
        private int _idxOu = -1;
        private int _idxIh = -1;
        private int _idxEe = -1;
        private int _idxCh = -1;
        private int _idxSs = -1;
        private int _idxFf = -1;
        private int _idxPp = -1;
        private int _idxDd = -1;
        private int _idxNn = -1;

        private AudioClip _micClip;
        private string _activeDevice;
        private int _activeSampleRate = 44100;
        private int _fftSize = 1024;
        private bool _micRunning;

        // Zero-GC FFT working buffers
        private readonly float[] _samples = new float[MaxFftSize];
        private readonly float[] _hann = new float[MaxFftSize];
        private readonly float[] _fftRe = new float[MaxFftSize];
        private readonly float[] _fftIm = new float[MaxFftSize];
        private readonly float[] _mag = new float[MaxFftSize / 2];
        private readonly float[] _env = new float[MaxFftSize / 2];

        private float _sampleTimer;
        private float _targetNorm;
        private float _wAa, _wOh, _wOu, _wIh, _wEe, _wCh, _wSs, _wFf, _wPp, _wDd, _wNn;
        private bool _mouthDirty = true;
        private float _curAa, _curOh, _curOu, _curIh, _curEe, _curCh, _curSs, _curFf, _curPp, _curDd, _curNn;
        private float _smoothedLevel;
        private float _prevRms;
        private string _currentVisemeLabel = "—";

        public float CurrentVoiceLevel => _smoothedLevel;
        public string CurrentVisemeLabel => _smoothedLevel > 0.03f ? _currentVisemeLabel : "—";
        public bool HasVisemes => _faceRenderer != null && (_idxAa >= 0 || _idxOh >= 0 || _idxOu >= 0 || _idxIh >= 0 || _idxEe >= 0);
        public string ActiveMicrophoneName => _activeDevice ?? "(Défaut)";

        /// <summary>
        /// Maps raw microphone RMS to a 0..1 syllabic mouth opening level with high-headroom
        /// perceptual boost (pow 0.68) + soft-knee tanh compression.
        /// </summary>
        public static float EvaluateVoiceLevel(float rms, float threshold, float sensitivity)
        {
            float thr = Mathf.Clamp(threshold, 0.0002f, 0.15f);
            float sens = Mathf.Clamp(sensitivity, 0.5f, 40.0f);
            if (rms <= thr) return 0f;

            float linear = (rms - thr) * sens * 22.0f;
            float boosted = Mathf.Pow(Mathf.Max(0f, linear), 0.68f);
            return Mathf.Clamp01((float)Math.Tanh(boosted * 1.15f));
        }

        public void Initialize(VrcBsAvatarManifest manifest)
        {
            _faceRenderer = null;
            _jawBone = null;
            _idxAa = _idxOh = _idxOu = _idxIh = _idxEe = _idxCh = _idxSs = _idxFf = _idxPp = _idxDd = _idxNn = -1;

            if (manifest != null)
            {
                if (!string.IsNullOrEmpty(manifest.bones?.jaw))
                {
                    _jawBone = transform.Find(manifest.bones.jaw);
                    if (_jawBone != null) _jawRestLocalRot = _jawBone.localRotation;
                }

                if (!string.IsNullOrEmpty(manifest.lipSyncRendererPath))
                {
                    var tr = transform.Find(manifest.lipSyncRendererPath);
                    if (tr != null) _faceRenderer = tr.GetComponent<SkinnedMeshRenderer>();
                }

                if (_faceRenderer != null && _faceRenderer.sharedMesh != null && manifest.visemes != null)
                {
                    Mesh m = _faceRenderer.sharedMesh;
                    _idxAa = FindIndex(m, manifest.visemes.aa);
                    _idxOh = FindIndex(m, manifest.visemes.oh);
                    _idxOu = FindIndex(m, manifest.visemes.ou);
                    _idxIh = FindIndex(m, manifest.visemes.ih);
                    _idxEe = FindIndex(m, manifest.visemes.ee);
                    _idxCh = FindIndex(m, manifest.visemes.ch);
                    _idxSs = FindIndex(m, manifest.visemes.ss);
                    DiscoverMissingVisemesOnMesh(m);
                }
            }

            if (!HasVisemes)
            {
                AutoDiscoverVisemes();
            }

            Plugin.Log?.Info($"LipSync visemes: AA={_idxAa} OH={_idxOh} OU={_idxOu} IH={_idxIh} EE={_idxEe} CH={_idxCh} SS={_idxSs} FF={_idxFf} PP={_idxPp} DD={_idxDd}");
            RefreshMicrophone();
        }

        private void DiscoverMissingVisemesOnMesh(Mesh m)
        {
            if (m == null) return;
            if (_idxAa < 0) _idxAa = FindVisemeIndex(m,
                new[] { "vrc.v_aa", "viseme_aa", "fcl_mth_a", "mth_a", "mouth_a", "jaw_open", "jawopen", "mouth_open", "あ" },
                new[] { "aa", "a" });
            if (_idxOh < 0) _idxOh = FindVisemeIndex(m,
                new[] { "vrc.v_oh", "viseme_oh", "fcl_mth_o", "mth_o", "mouth_o", "お" },
                new[] { "oh", "o" });
            if (_idxOu < 0) _idxOu = FindVisemeIndex(m,
                new[] { "vrc.v_ou", "viseme_ou", "fcl_mth_u", "mth_u", "mouth_u", "う" },
                new[] { "ou", "u" });
            if (_idxIh < 0) _idxIh = FindVisemeIndex(m,
                new[] { "vrc.v_ih", "viseme_ih", "fcl_mth_i", "mth_i", "mouth_i", "い" },
                new[] { "ih", "i" });
            if (_idxEe < 0) _idxEe = FindVisemeIndex(m,
                new[] { "vrc.v_e", "vrc.v_ee", "viseme_e", "viseme_ee", "fcl_mth_e", "mth_e", "mouth_e", "え" },
                new[] { "ee", "e" });
            if (_idxCh < 0) _idxCh = FindVisemeIndex(m,
                new[] { "vrc.v_ch", "viseme_ch", "mth_ch", "mouth_ch" },
                new[] { "ch" });
            if (_idxSs < 0) _idxSs = FindVisemeIndex(m,
                new[] { "vrc.v_ss", "viseme_ss", "mth_ss", "mouth_ss" },
                new[] { "ss" });
            if (_idxFf < 0) _idxFf = FindVisemeIndex(m,
                new[] { "vrc.v_ff", "viseme_ff", "mth_ff", "mouth_ff" },
                new[] { "ff" });
            if (_idxPp < 0) _idxPp = FindVisemeIndex(m,
                new[] { "vrc.v_pp", "viseme_pp", "mth_pp", "mouth_pp" },
                new[] { "pp" });
            if (_idxDd < 0) _idxDd = FindVisemeIndex(m,
                new[] { "vrc.v_dd", "viseme_dd", "mth_dd", "mouth_dd" },
                new[] { "dd" });
            if (_idxNn < 0) _idxNn = FindVisemeIndex(m,
                new[] { "vrc.v_nn", "viseme_nn", "mth_nn", "mouth_nn" },
                new[] { "nn" });
        }

        private void AutoDiscoverVisemes()
        {
            SkinnedMeshRenderer best = null;
            int bestHits = 0;

            foreach (var smr in GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (smr.sharedMesh == null || smr.sharedMesh.blendShapeCount == 0) continue;
                int hits = 0;
                int bsCount = smr.sharedMesh.blendShapeCount;
                for (int i = 0; i < bsCount; i++)
                {
                    string n = smr.sharedMesh.GetBlendShapeName(i).ToLowerInvariant();
                    if (n.Contains("vrc.v_") || n.Contains("viseme") || n.Contains("fcl_mth_") ||
                        n.Contains("mth_") || n.Contains("mouth_open") || n.Contains("jaw_open") ||
                        n.Contains("jawopen") || n == "a" || n == "i" || n == "u" || n == "e" || n == "o" ||
                        n == "aa" || n == "ih" || n == "ou" || n == "ee" || n == "oh" ||
                        n.Contains("あ") || n.Contains("い") || n.Contains("う") || n.Contains("え") || n.Contains("お"))
                    {
                        hits++;
                    }
                }
                if (hits > bestHits)
                {
                    bestHits = hits;
                    best = smr;
                }
            }

            if (best == null || best.sharedMesh == null) return;
            _faceRenderer = best;
            DiscoverMissingVisemesOnMesh(best.sharedMesh);
        }

        private void RebuildHannWindow(int size)
        {
            _fftSize = size >= 1024 ? 1024 : 512;
            float denom = Mathf.Max(1, _fftSize - 1);
            for (int i = 0; i < _fftSize; i++)
            {
                _hann[i] = 0.5f * (1f - Mathf.Cos(2f * Mathf.PI * i / denom));
            }
        }

        public void RefreshMicrophone()
        {
            StopMicrophone();

            var cfg = PluginConfig.Instance;
            if (cfg != null && !cfg.EnableLipSync)
                return;

            string[] devices = Microphone.devices;
            if (devices == null || devices.Length == 0)
                return;

            string desired = cfg?.MicrophoneDevice ?? "";
            string chosen = null;
            if (!string.IsNullOrEmpty(desired))
            {
                foreach (var d in devices)
                {
                    if (d.Equals(desired, StringComparison.OrdinalIgnoreCase))
                    {
                        chosen = d;
                        break;
                    }
                }
            }
            if (chosen == null) chosen = devices[0];

            try
            {
                _activeDevice = chosen;
                Microphone.GetDeviceCaps(_activeDevice, out int minFreq, out int maxFreq);
                int freq = PreferredSampleRate;
                if (minFreq == 0 && maxFreq == 0) freq = 44100;
                else
                {
                    if (minFreq > 0 && freq < minFreq) freq = minFreq;
                    if (maxFreq > 0 && freq > maxFreq) freq = maxFreq;
                }
                _micClip = Microphone.Start(_activeDevice, true, 1, freq);
                if (_micClip == null && freq != 44100)
                {
                    freq = 44100;
                    _micClip = Microphone.Start(_activeDevice, true, 1, freq);
                }
                _activeSampleRate = _micClip != null ? _micClip.frequency : freq;
                RebuildHannWindow(_activeSampleRate >= 32000 ? 1024 : 512);
                _micRunning = _micClip != null;
                Plugin.Log?.Info($"LipSync: micro '{_activeDevice}' @ {_activeSampleRate}Hz (FFT={_fftSize}, Visemes={HasVisemes}, Jaw={_jawBone != null})");
            }
            catch (Exception ex)
            {
                Plugin.Log?.Warn($"LipSync: impossible de démarrer le micro '{chosen}' : {ex.Message}");
                _micRunning = false;
            }
        }

        private void StopMicrophone()
        {
            if (_micRunning && !string.IsNullOrEmpty(_activeDevice))
            {
                try
                {
                    if (Microphone.IsRecording(_activeDevice))
                        Microphone.End(_activeDevice);
                }
                catch { /* ignore */ }
            }
            _micRunning = false;
            _micClip = null;
            ResetMouth();
        }

        private void OnDisable() => StopMicrophone();
        private void OnDestroy() => StopMicrophone();

        /// <summary>
        /// Zero-GC in-place iterative Radix-2 Cooley-Tukey FFT.
        /// </summary>
        private static void FftRadix2(float[] re, float[] im, int n)
        {
            // Bit-reversal permutation
            int j = 0;
            for (int i = 0; i < n; i++)
            {
                if (i < j)
                {
                    float tr = re[i]; re[i] = re[j]; re[j] = tr;
                    float ti = im[i]; im[i] = im[j]; im[j] = ti;
                }
                int m = n >> 1;
                while (m >= 1 && j >= m)
                {
                    j -= m;
                    m >>= 1;
                }
                j += m;
            }

            // Butterfly stages
            for (int len = 2; len <= n; len <<= 1)
            {
                float ang = -2f * Mathf.PI / len;
                float wlenRe = Mathf.Cos(ang);
                float wlenIm = Mathf.Sin(ang);
                int half = len >> 1;

                for (int i = 0; i < n; i += len)
                {
                    float wRe = 1f;
                    float wIm = 0f;
                    for (int k = 0; k < half; k++)
                    {
                        int u = i + k;
                        int v = u + half;
                        float vRe = re[v] * wRe - im[v] * wIm;
                        float vIm = re[v] * wIm + im[v] * wRe;

                        re[v] = re[u] - vRe;
                        im[v] = im[u] - vIm;
                        re[u] += vRe;
                        im[u] += vIm;

                        float nextWRe = wRe * wlenRe - wIm * wlenIm;
                        wIm = wRe * wlenIm + wIm * wlenRe;
                        wRe = nextWRe;
                    }
                }
            }
        }

        private static float BandAvg(float[] spec, int halfN, float binHz, float fLow, float fHigh)
        {
            int b0 = Mathf.Clamp(Mathf.RoundToInt(fLow / binHz), 1, halfN - 1);
            int b1 = Mathf.Clamp(Mathf.RoundToInt(fHigh / binHz), b0, halfN - 1);
            float sum = 0f;
            for (int i = b0; i <= b1; i++) sum += spec[i];
            return sum / (b1 - b0 + 1);
        }

        private static float FindPeakFreq(float[] env, int halfN, float binHz, float fLow, float fHigh, out float peakVal)
        {
            int b0 = Mathf.Clamp(Mathf.RoundToInt(fLow / binHz), 1, halfN - 2);
            int b1 = Mathf.Clamp(Mathf.RoundToInt(fHigh / binHz), b0, halfN - 2);
            int best = b0;
            float bestVal = env[b0];
            for (int i = b0 + 1; i <= b1; i++)
            {
                if (env[i] > bestVal)
                {
                    bestVal = env[i];
                    best = i;
                }
            }
            peakVal = bestVal;

            // Parabolic interpolation around peak bin for smooth formant frequency estimate
            float yL = env[best - 1];
            float yC = env[best];
            float yR = env[best + 1];
            float denom = yL - 2f * yC + yR;
            float delta = Mathf.Abs(denom) > 1e-6f ? Mathf.Clamp(0.5f * (yL - yR) / denom, -0.5f, 0.5f) : 0f;
            return (best + delta) * binHz;
        }

        private static float GaussianVowelScore(float f1, float f2, float targetF1, float sigmaF1, float targetF2, float sigmaF2)
        {
            float d1 = (f1 - targetF1) / sigmaF1;
            float d2 = (f2 - targetF2) / sigmaF2;
            return Mathf.Exp(-0.5f * (d1 * d1 + d2 * d2));
        }

        private void ClassifyPhoneme(int n, float sr, float rms)
        {
            // 1. Remove DC offset, apply Hann window (NO harsh pre-emphasis that would drown out O/OU's low F2!)
            float mean = 0f;
            for (int i = 0; i < n; i++) mean += _samples[i];
            mean /= n;

            float prev = _samples[0] - mean;
            int zc = 0;
            for (int i = 0; i < n; i++)
            {
                float x = _samples[i] - mean;
                _fftRe[i] = x * _hann[i];
                _fftIm[i] = 0f;
                if ((x >= 0f && prev < 0f) || (x < 0f && prev >= 0f)) zc++;
                prev = x;
            }

            float zcHz = (zc * sr) / (2f * n);

            // 2. Full Radix-2 FFT (0 GC)
            FftRadix2(_fftRe, _fftIm, n);

            int halfN = n >> 1;
            float binHz = sr / n;
            float invN = 1f / n;
            for (int i = 0; i < halfN; i++)
            {
                float re = _fftRe[i];
                float im = _fftIm[i];
                _mag[i] = Mathf.Sqrt(re * re + im * im) * invN;
            }

            // 3. Smooth spectral envelope (5-bin triangular moving average) to smooth out individual pitch harmonics (F0)
            //    so the true vocal tract formant peaks (F1, F2) stand out cleanly!
            _env[0] = _mag[0];
            _env[1] = (_mag[0] + 2f * _mag[1] + _mag[2]) * 0.25f;
            for (int i = 2; i < halfN - 2; i++)
            {
                _env[i] = (_mag[i - 2] + 2f * _mag[i - 1] + 3f * _mag[i] + 2f * _mag[i + 1] + _mag[i + 2]) * (1f / 9f);
            }
            _env[halfN - 2] = _mag[halfN - 2];
            _env[halfN - 1] = _mag[halfN - 1];

            // 4. Band energies for voicing vs fricatives/sibilants
            float lowVoiced = BandAvg(_env, halfN, binHz, 120f, 950f);
            float midBack   = BandAvg(_env, halfN, binHz, 650f, 1150f);
            float midFront  = BandAvg(_env, halfN, binHz, 1650f, 2700f);
            float chBand    = BandAvg(_env, halfN, binHz, 2300f, 4300f);
            float ssBand    = BandAvg(_env, halfN, binHz, 4500f, 8000f);

            _wAa = _wOh = _wOu = _wIh = _wEe = _wCh = _wSs = _wFf = _wPp = _wDd = _wNn = 0f;

            // 5. Unvoiced sibilants / fricatives ("S", "CH", "F")
            float fricPeak = Mathf.Max(chBand, ssBand);
            bool isUnvoicedFric = (zcHz > 2300f && fricPeak > lowVoiced * 0.28f) || (fricPeak > lowVoiced * 0.65f);
            if (isUnvoicedFric)
            {
                if (ssBand > chBand * 1.15f && zcHz > 3200f)
                {
                    _wSs = 1.0f;
                    _wCh = 0.20f;
                    _currentVisemeLabel = "SS";
                }
                else if (chBand >= ssBand * 0.70f)
                {
                    _wCh = 1.0f;
                    _wSs = 0.20f;
                    _currentVisemeLabel = "CH";
                }
                else
                {
                    _wFf = 0.90f;
                    _wCh = 0.20f;
                    _currentVisemeLabel = "FF";
                }
                return;
            }

            // 6. True local formant peak detection:
            //    - F1 peak in [240 Hz, 980 Hz] (raw un-emphasized envelope -> accurate F1!)
            //    - F2 peak in [max(F1 + 220 Hz, 680 Hz), 2750 Hz] (with gentle +3 dB/oct lift only above 1200 Hz
            //      so high front F2 of EE/IH is visible without EVER overriding back-rounded O/OU!)
            float f1 = FindPeakFreq(_env, halfN, binHz, 240f, 980f, out float f1Peak);

            // Bilabial / nasal hum ("M", "B", "P"): strong low voice < 300 Hz, almost zero energy > 650 Hz
            if (f1Peak < 1e-6f || (midBack < f1Peak * 0.10f && midFront < f1Peak * 0.05f && zcHz < 360f))
            {
                _wPp = 0.85f;
                _wOu = 0.20f;
                _currentVisemeLabel = "PP";
                return;
            }

            // Find true F2 peak cleanly separated from F1
            float f2Start = Mathf.Max(f1 + 220f, 680f);
            int bStart = Mathf.Clamp(Mathf.RoundToInt(f2Start / binHz), 1, halfN - 2);
            int bEnd = Mathf.Clamp(Mathf.RoundToInt(2750f / binHz), bStart, halfN - 2);
            int bestF2Bin = bStart;
            float bestF2Score = -1f;
            for (int i = bStart; i <= bEnd; i++)
            {
                float freq = i * binHz;
                // Gentle compensation (+3 dB/oct above 1000 Hz) so EE/IH at 2200 Hz compete fairly with O/OU at 850 Hz
                float lift = freq > 1000f ? Mathf.Sqrt(freq / 1000f) : 1f;
                float val = _env[i] * lift;
                if (val > bestF2Score)
                {
                    bestF2Score = val;
                    bestF2Bin = i;
                }
            }
            float f2 = bestF2Bin * binHz;

            // 7. Score in the (F1, F2) vowel triangle (calibrated for French & English vowels!)
            //    AA: open central   (F1 ~750, F2 ~1280)
            //    OH: mid-back round (F1 ~500, F2 ~880)  <- forms a clear round "O"!
            //    OU: high-back round(F1 ~320, F2 ~760)  <- tight rounded "OU/U"!
            //    EE: mid-front      (F1 ~470, F2 ~2050)
            //    IH: high-front     (F1 ~310, F2 ~2400)
            float sAa = GaussianVowelScore(f1, f2, 750f, 165f, 1280f, 290f);
            float sOh = GaussianVowelScore(f1, f2, 500f, 130f,  880f, 220f);
            float sOu = GaussianVowelScore(f1, f2, 320f, 110f,  760f, 210f);
            float sEe = GaussianVowelScore(f1, f2, 470f, 145f, 2050f, 360f);
            float sIh = GaussianVowelScore(f1, f2, 310f, 120f, 2400f, 380f);

            // Reinforce O/OU when front energy (1650-2700 Hz) is clearly weaker than back energy (650-1150 Hz)
            if (midBack > midFront * 2.2f && f1 < 640f)
            {
                sOh *= 1.35f;
                sOu *= 1.25f;
                sEe *= 0.45f;
                sIh *= 0.45f;
            }
            // Reinforce EE/IH when front energy dominates
            else if (midFront > midBack * 1.15f && f1 < 620f)
            {
                sEe *= 1.30f;
                sIh *= 1.30f;
                sOh *= 0.50f;
                sOu *= 0.50f;
            }

            // Crisp consonant onset ("T", "D", "N", "L")
            float onsetRatio = _prevRms > 1e-5f ? (rms / _prevRms) : 1f;
            float sDd = (onsetRatio > 2.3f && f2 > 1400f && f2 < 2100f && f1 < 440f) ? 0.65f : 0f;

            float maxS = Mathf.Max(sAa, Mathf.Max(sOh, Mathf.Max(sOu, Mathf.Max(sEe, Mathf.Max(sIh, sDd)))));
            if (maxS < 1e-4f)
            {
                if (f1 > 610f) sAa = 1f;
                else if (f2 > 1550f) { if (f1 < 390f) sIh = 1f; else sEe = 1f; }
                else { if (f1 < 400f) sOu = 1f; else sOh = 1f; }
                maxS = 1f;
            }

            // Winner-take-most sharpening so the dominant vowel forms a clear mouth shape (e.g. a real round O!)
            float invMax = 1f / maxS;
            sAa = Mathf.Pow(sAa * invMax, 2.4f);
            sOh = Mathf.Pow(sOh * invMax, 2.4f);
            sOu = Mathf.Pow(sOu * invMax, 2.4f);
            sEe = Mathf.Pow(sEe * invMax, 2.4f);
            sIh = Mathf.Pow(sIh * invMax, 2.4f);
            sDd = Mathf.Pow(sDd * invMax, 2.4f);

            _wAa = sAa > 0.16f ? sAa : 0f;
            _wOh = sOh > 0.16f ? sOh : 0f;
            _wOu = sOu > 0.16f ? sOu : 0f;
            _wEe = sEe > 0.16f ? sEe : 0f;
            _wIh = sIh > 0.16f ? sIh : 0f;
            _wDd = sDd > 0.16f ? sDd : 0f;

            if (_wAa >= 0.99f) _currentVisemeLabel = "AA";
            else if (_wOh >= 0.99f) _currentVisemeLabel = "OH";
            else if (_wOu >= 0.99f) _currentVisemeLabel = "OU";
            else if (_wEe >= 0.99f) _currentVisemeLabel = "EE";
            else if (_wIh >= 0.99f) _currentVisemeLabel = "IH";
            else _currentVisemeLabel = "DD";
        }

        private void LateUpdate()
        {
            var cfg = PluginConfig.Instance;
            bool disabledForFpfc = cfg != null && cfg.DisableInFpfc && Integration.CameraFixController.IsFpfcModeActive();
            if (disabledForFpfc || (cfg != null && !cfg.EnableLipSync))
            {
                if (_micRunning) StopMicrophone();
                return;
            }

            if (!_micRunning)
            {
                if (_mouthDirty) ResetMouth();
                return;
            }

            float dt = Time.deltaTime;
            _sampleTimer += dt;
            if (_sampleTimer >= MicSampleInterval)
            {
                _sampleTimer = 0f;
                int micPos = !string.IsNullOrEmpty(_activeDevice) ? Microphone.GetPosition(_activeDevice) : -1;
                int n = _fftSize;
                if (micPos > 0 && _micClip != null && _micClip.samples > n && Microphone.IsRecording(_activeDevice))
                {
                    int startPos = micPos - n;
                    if (startPos < 0) startPos += _micClip.samples;

                    if (startPos >= 0 && startPos < _micClip.samples && _micClip.GetData(_samples, startPos))
                    {
                        float sumSq = 0f;
                        for (int i = 0; i < n; i++)
                        {
                            float s = _samples[i];
                            sumSq += s * s;
                        }

                        float rms = Mathf.Sqrt(sumSq / n);
                        float threshold = cfg != null ? cfg.LipSyncThreshold : 0.005f;
                        float sensitivity = cfg != null ? cfg.LipSyncSensitivity : 4.0f;

                        _targetNorm = EvaluateVoiceLevel(rms, threshold, sensitivity);
                        if (_targetNorm > 0.02f)
                        {
                            ClassifyPhoneme(n, _activeSampleRate, rms);
                        }
                        _prevRms = rms;
                    }
                }
            }

            if (_targetNorm <= 0.001f && _smoothedLevel <= 0.002f && !_mouthDirty)
                return;

            float attack = 1f - Mathf.Exp(-38f * dt);
            float release = 1f - Mathf.Exp(-24f * dt);
            _smoothedLevel = Mathf.Lerp(_smoothedLevel, _targetNorm, _targetNorm > _smoothedLevel ? attack : release);

            float lvl = _smoothedLevel;
            float tAa = 0f, tOh = 0f, tOu = 0f, tIh = 0f, tEe = 0f, tCh = 0f, tSs = 0f, tFf = 0f, tPp = 0f, tDd = 0f, tNn = 0f;
            if (lvl > 0.02f)
            {
                tAa = lvl * _wAa;
                tOh = lvl * _wOh;
                tOu = lvl * _wOu;
                tIh = lvl * _wIh;
                tEe = lvl * _wEe;
                tCh = lvl * _wCh;
                tSs = lvl * _wSs;
                tFf = lvl * _wFf;
                tPp = lvl * _wPp;
                tDd = lvl * _wDd;
                tNn = lvl * _wNn;

                if (_idxSs < 0 && _idxCh < 0 && (tSs > 0f || tCh > 0f))
                {
                    float sib = Mathf.Max(tSs, tCh);
                    tIh = Mathf.Max(tIh, sib * 0.55f);
                    tEe = Mathf.Max(tEe, sib * 0.35f);
                }
                if (_idxFf < 0 && tFf > 0f)
                {
                    tIh = Mathf.Max(tIh, tFf * 0.35f);
                }
                if (_idxDd < 0 && tDd > 0f)
                {
                    tEe = Mathf.Max(tEe, tDd * 0.45f);
                }
            }

            float visBlend = 1f - Mathf.Exp(-30f * dt);
            _curAa = Mathf.Lerp(_curAa, tAa, visBlend);
            _curOh = Mathf.Lerp(_curOh, tOh, visBlend);
            _curOu = Mathf.Lerp(_curOu, tOu, visBlend);
            _curIh = Mathf.Lerp(_curIh, tIh, visBlend);
            _curEe = Mathf.Lerp(_curEe, tEe, visBlend);
            _curCh = Mathf.Lerp(_curCh, tCh, visBlend);
            _curSs = Mathf.Lerp(_curSs, tSs, visBlend);
            _curFf = Mathf.Lerp(_curFf, tFf, visBlend);
            _curPp = Mathf.Lerp(_curPp, tPp, visBlend);
            _curDd = Mathf.Lerp(_curDd, tDd, visBlend);
            _curNn = Mathf.Lerp(_curNn, tNn, visBlend);

            float sumActive = _curAa + _curOh + _curOu + _curIh + _curEe + _curCh + _curSs + _curFf + _curPp + _curDd + _curNn + _smoothedLevel;
            if (sumActive < 0.003f)
            {
                ResetMouth();
                return;
            }

            _mouthDirty = true;
            ApplyWeights();
        }

        private void ApplyWeights()
        {
            if (_faceRenderer != null && _faceRenderer.sharedMesh != null)
            {
                int bsCount = _faceRenderer.sharedMesh.blendShapeCount;
                if (_idxAa >= 0 && _idxAa < bsCount) _faceRenderer.SetBlendShapeWeight(_idxAa, _curAa * 100f);
                if (_idxOh >= 0 && _idxOh < bsCount) _faceRenderer.SetBlendShapeWeight(_idxOh, _curOh * 100f);
                if (_idxOu >= 0 && _idxOu < bsCount) _faceRenderer.SetBlendShapeWeight(_idxOu, _curOu * 100f);
                if (_idxIh >= 0 && _idxIh < bsCount) _faceRenderer.SetBlendShapeWeight(_idxIh, _curIh * 100f);
                if (_idxEe >= 0 && _idxEe < bsCount) _faceRenderer.SetBlendShapeWeight(_idxEe, _curEe * 100f);
                if (_idxCh >= 0 && _idxCh < bsCount) _faceRenderer.SetBlendShapeWeight(_idxCh, _curCh * 100f);
                if (_idxSs >= 0 && _idxSs < bsCount) _faceRenderer.SetBlendShapeWeight(_idxSs, _curSs * 100f);
                if (_idxFf >= 0 && _idxFf < bsCount) _faceRenderer.SetBlendShapeWeight(_idxFf, _curFf * 100f);
                if (_idxPp >= 0 && _idxPp < bsCount) _faceRenderer.SetBlendShapeWeight(_idxPp, _curPp * 100f);
                if (_idxDd >= 0 && _idxDd < bsCount) _faceRenderer.SetBlendShapeWeight(_idxDd, _curDd * 100f);
                if (_idxNn >= 0 && _idxNn < bsCount) _faceRenderer.SetBlendShapeWeight(_idxNn, _curNn * 100f);
            }

            if (!HasVisemes && _jawBone != null)
            {
                _jawBone.localRotation = _jawRestLocalRot * Quaternion.Euler(_smoothedLevel * 18f, 0f, 0f);
            }
        }

        private void ResetMouth()
        {
            _curAa = _curOh = _curOu = _curIh = _curEe = _curCh = _curSs = _curFf = _curPp = _curDd = _curNn = 0f;
            _wAa = _wOh = _wOu = _wIh = _wEe = _wCh = _wSs = _wFf = _wPp = _wDd = _wNn = 0f;
            _smoothedLevel = _targetNorm = 0f;
            _currentVisemeLabel = "—";
            ApplyWeights();
            _mouthDirty = false;
        }

        private static int FindIndex(Mesh mesh, string name)
        {
            if (mesh == null || string.IsNullOrEmpty(name)) return -1;
            return mesh.GetBlendShapeIndex(name);
        }

        private static int FindVisemeIndex(Mesh mesh, string[] strongKeys, string[] exactOrSuffixKeys)
        {
            int count = mesh.blendShapeCount;
            foreach (string k in strongKeys)
            {
                for (int i = 0; i < count; i++)
                {
                    string n = mesh.GetBlendShapeName(i).ToLowerInvariant();
                    if (n == k || n.EndsWith("." + k) || n.EndsWith("_" + k) || n.Contains(k))
                        return i;
                }
            }
            foreach (string k in exactOrSuffixKeys)
            {
                for (int i = 0; i < count; i++)
                {
                    string n = mesh.GetBlendShapeName(i).ToLowerInvariant();
                    if (n == k || n.EndsWith("." + k) || n.EndsWith("_" + k) || n.EndsWith(" " + k))
                        return i;
                }
            }
            return -1;
        }
    }
}
