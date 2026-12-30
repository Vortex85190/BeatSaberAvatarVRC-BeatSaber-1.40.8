using System;
using UnityEngine;
using VRC2BeatSaber.Configuration;
using VRC2BeatSaber.Models;

namespace VRC2BeatSaber.Audio
{
    /// <summary>
    /// VRChat-style real-time Microphone LipSync controller (0 GC per frame).
    /// Uses DC removal + vocal pre-emphasis + Hann-windowed fine Goertzel formant spectrum
    /// to estimate F1 (250-950 Hz) and F2 (650-2800 Hz) peaks in the vowel triangle,
    /// plus voiced/unvoiced fricative &amp; bilabial separation for accurate articulation of:
    /// AA, EE, IH, OH, OU, CH, SS, FF, PP, DD, NN (with automatic Jaw-bone fallback).
    /// </summary>
    public class AvatarLipSyncController : MonoBehaviour
    {
        private const int PreferredSampleRate = 16000;
        private const int MaxAnalysisWindow = 1024;
        private const float MicSampleInterval = 1f / 45f; // 45 Hz for crisp syllabic articulation

        // Fine Goertzel frequency grids for F1, F2, and fricative/sibilant bands (Hz)
        private static readonly float[] F1Freqs = { 250f, 320f, 400f, 490f, 590f, 700f, 820f, 950f };
        private static readonly float[] F2Freqs = { 700f, 860f, 1050f, 1280f, 1550f, 1850f, 2200f, 2600f };
        private static readonly float[] ChFreqs = { 2400f, 3100f, 3900f };
        private static readonly float[] SsFreqs = { 4800f, 6000f, 7400f };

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
        private int _analysisWindow = 1024;
        private bool _micRunning;

        private readonly float[] _samples = new float[MaxAnalysisWindow];
        private readonly float[] _rawWin = new float[MaxAnalysisWindow];
        private readonly float[] _emphWin = new float[MaxAnalysisWindow];
        private readonly float[] _hann = new float[MaxAnalysisWindow];
        private readonly float[] _f1Mags = new float[8];
        private readonly float[] _f2Mags = new float[8];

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
        /// Maps raw microphone RMS to a 0..1 syllabic mouth opening level with soft-knee tanh compression
        /// so normal speech modulates naturally instead of pinning at 100% open.
        /// </summary>
        public static float EvaluateVoiceLevel(float rms, float threshold, float sensitivity)
        {
            float thr = Mathf.Clamp(threshold, 0.0002f, 0.15f);
            float sens = Mathf.Clamp(sensitivity, 0.5f, 40.0f);
            if (rms <= thr) return 0f;

            // High-headroom perceptual boost (pow 0.68) + soft-knee tanh:
            // very responsive even on quiet/distant mics while still articulating syllables naturally.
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

                // 1. Try manifest-mapped LipSync renderer first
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
                    // Also discover extra VRChat visemes (ff, pp, dd, nn) & any missing core vowels on the same mesh!
                    DiscoverMissingVisemesOnMesh(m);
                }
            }

            // 2. Fallback auto-discovery directly on SkinnedMeshRenderers (VRChat, VRM, Japanese, ARKit)
            if (!HasVisemes)
            {
                AutoDiscoverVisemes();
            }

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

        private void RebuildHannWindow(int windowSize)
        {
            _analysisWindow = Mathf.Clamp(windowSize, 256, MaxAnalysisWindow);
            float denom = Mathf.Max(1, _analysisWindow - 1);
            for (int i = 0; i < _analysisWindow; i++)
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
                // ~21-32 ms analysis window regardless of sample rate
                RebuildHannWindow(_activeSampleRate >= 32000 ? 1024 : 512);
                _micRunning = _micClip != null;
                Plugin.Log?.Info($"LipSync: micro '{_activeDevice}' @ {_activeSampleRate}Hz (win={_analysisWindow}, Visemes={HasVisemes}, Extra={_idxFf >= 0 || _idxPp >= 0}, Jaw={_jawBone != null})");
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

        private void OnDisable()
        {
            StopMicrophone();
        }

        private void OnDestroy()
        {
            StopMicrophone();
        }

        private static float GoertzelMag(float[] buf, int count, float sampleRate, float freq)
        {
            if (freq >= sampleRate * 0.48f) return 0f;
            float omega = 2f * Mathf.PI * freq / sampleRate;
            float coeff = 2f * Mathf.Cos(omega);
            float s0 = 0f, s1 = 0f, s2 = 0f;
            for (int i = 0; i < count; i++)
            {
                s0 = buf[i] + coeff * s1 - s2;
                s2 = s1;
                s1 = s0;
            }
            float power = s1 * s1 + s2 * s2 - coeff * s1 * s2;
            return power > 0f ? Mathf.Sqrt(power) / count : 0f;
        }

        private static float GaussianVowelScore(float f1, float f2, float targetF1, float sigmaF1, float targetF2, float sigmaF2)
        {
            float d1 = (f1 - targetF1) / sigmaF1;
            float d2 = (f2 - targetF2) / sigmaF2;
            return Mathf.Exp(-0.5f * (d1 * d1 + d2 * d2));
        }

        private void ClassifyPhoneme(int n, float sr, float rms)
        {
            // 1. Remove DC offset and compute BOTH raw Hann-windowed signal (for accurate F1/voicing)
            //    and pre-emphasized Hann-windowed signal (+6 dB/oct boost so F2 & sibilants aren't drowned out by F0/F1!)
            float mean = 0f;
            for (int i = 0; i < n; i++) mean += _samples[i];
            mean /= n;

            float prev = _samples[0] - mean;
            int zc = 0;
            for (int i = 0; i < n; i++)
            {
                float x = _samples[i] - mean;
                float w = _hann[i];
                _rawWin[i] = x * w;
                _emphWin[i] = (x - 0.95f * prev) * w;
                if ((x >= 0f && prev < 0f) || (x < 0f && prev >= 0f)) zc++;
                prev = x;
            }

            // Sample-rate-independent zero-crossing frequency (Hz)
            float zcHz = (zc * sr) / (2f * n);

            // 2. Measure voicing (fundamental + F1), F1 peak, F2 peak, and fricatives (CH / SS)
            float f1Sum = 0f, f1WeightedFreq = 0f, f1Peak = 0f;
            for (int k = 0; k < F1Freqs.Length; k++)
            {
                float m = GoertzelMag(_rawWin, n, sr, F1Freqs[k]);
                _f1Mags[k] = m;
                float w = m * m; // square magnifies the true formant peak over background
                f1Sum += w;
                f1WeightedFreq += w * F1Freqs[k];
                if (m > f1Peak) f1Peak = m;
            }

            // F2 measured on pre-emphasized signal so high front formants (EE/IH at 2000-2600 Hz) stand out clearly!
            float f2Sum = 0f, f2WeightedFreq = 0f, f2Peak = 0f;
            for (int k = 0; k < F2Freqs.Length; k++)
            {
                float m = GoertzelMag(_emphWin, n, sr, F2Freqs[k]);
                _f2Mags[k] = m;
                float w = m * m;
                f2Sum += w;
                f2WeightedFreq += w * F2Freqs[k];
                if (m > f2Peak) f2Peak = m;
            }

            float chMag = 0f;
            for (int k = 0; k < ChFreqs.Length; k++) chMag += GoertzelMag(_emphWin, n, sr, ChFreqs[k]);
            chMag /= ChFreqs.Length;

            float ssMag = 0f;
            for (int k = 0; k < SsFreqs.Length; k++) ssMag += GoertzelMag(_emphWin, n, sr, SsFreqs[k]);
            ssMag /= SsFreqs.Length;

            // Voicing energy (low band) vs high-frequency fricative energy
            float lowVoiced = GoertzelMag(_rawWin, n, sr, 150f) + f1Peak;
            float highFric = Mathf.Max(chMag, ssMag);

            _wAa = _wOh = _wOu = _wIh = _wEe = _wCh = _wSs = _wFf = _wPp = _wDd = _wNn = 0f;

            // 3. Unvoiced fricatives / sibilants ("S", "CH", "F") detection
            bool isSibilant = (zcHz > 2400f && highFric > lowVoiced * 0.22f) || (highFric > lowVoiced * 0.45f);
            if (isSibilant)
            {
                if (ssMag > chMag * 1.15f && zcHz > 3200f)
                {
                    _wSs = 1.0f;
                    _wCh = 0.25f;
                    _currentVisemeLabel = "SS";
                }
                else if (chMag >= ssMag * 0.75f)
                {
                    _wCh = 1.0f;
                    _wSs = 0.25f;
                    _currentVisemeLabel = "CH";
                }
                else
                {
                    _wFf = 0.90f;
                    _wCh = 0.25f;
                    _currentVisemeLabel = "FF";
                }
                return;
            }

            // 4. Bilabial / nasal closure ("M", "B", "P" hum: strong low voice, almost zero F2/HF energy)
            if (f1Sum < 1e-10f || (f2Peak < f1Peak * 0.08f && zcHz < 380f))
            {
                _wPp = 0.85f;
                _wOu = 0.25f;
                _currentVisemeLabel = "PP";
                return;
            }

            // 5. True (F1, F2) Vowel Triangle Estimation!
            float estF1 = f1Sum > 1e-12f ? (f1WeightedFreq / f1Sum) : 500f;
            float estF2 = f2Sum > 1e-12f ? (f2WeightedFreq / f2Sum) : 1300f;

            // Sharp formant prototypes calibrated for French & English speech (male + female range)
            float sAa = GaussianVowelScore(estF1, estF2, 740f, 175f, 1280f, 320f);
            float sOh = GaussianVowelScore(estF1, estF2, 520f, 145f,  900f, 230f);
            float sOu = GaussianVowelScore(estF1, estF2, 330f, 120f,  790f, 230f);
            float sEe = GaussianVowelScore(estF1, estF2, 490f, 150f, 1980f, 380f);
            float sIh = GaussianVowelScore(estF1, estF2, 320f, 130f, 2320f, 420f);

            // Detect crisp consonant onset transient ("T", "D", "N", "L")
            float onsetRatio = _prevRms > 1e-5f ? (rms / _prevRms) : 1f;
            float sDd = (onsetRatio > 2.2f && estF2 > 1400f && estF2 < 2100f && estF1 < 460f) ? 0.65f : 0f;

            // Sharpen winner so each vowel clearly takes shape (VRChat OVRLipSync feel!)
            float maxS = Mathf.Max(sAa, Mathf.Max(sOh, Mathf.Max(sOu, Mathf.Max(sEe, Mathf.Max(sIh, sDd)))));
            if (maxS < 1e-4f)
            {
                // Fallback by pure F1/F2 quadrant if voice is outside standard ranges
                if (estF1 > 600f) sAa = 1f;
                else if (estF2 > 1650f) { if (estF1 < 400f) sIh = 1f; else sEe = 1f; }
                else { if (estF1 < 410f) sOu = 1f; else sOh = 1f; }
                maxS = 1f;
            }

            // Normalize + sharpen (keep only primary vowel + subtle secondary blend)
            float invMax = 1f / maxS;
            sAa = Mathf.Pow(sAa * invMax, 2.2f);
            sOh = Mathf.Pow(sOh * invMax, 2.2f);
            sOu = Mathf.Pow(sOu * invMax, 2.2f);
            sEe = Mathf.Pow(sEe * invMax, 2.2f);
            sIh = Mathf.Pow(sIh * invMax, 2.2f);
            sDd = Mathf.Pow(sDd * invMax, 2.2f);

            _wAa = sAa > 0.18f ? sAa : 0f;
            _wOh = sOh > 0.18f ? sOh : 0f;
            _wOu = sOu > 0.18f ? sOu : 0f;
            _wEe = sEe > 0.18f ? sEe : 0f;
            _wIh = sIh > 0.18f ? sIh : 0f;
            _wDd = sDd > 0.18f ? sDd : 0f;

            // Label dominant phoneme for live UI meter
            if (_wAa >= 0.99f) _currentVisemeLabel = "AA";
            else if (_wEe >= 0.99f) _currentVisemeLabel = "EE";
            else if (_wIh >= 0.99f) _currentVisemeLabel = "IH";
            else if (_wOh >= 0.99f) _currentVisemeLabel = "OH";
            else if (_wOu >= 0.99f) _currentVisemeLabel = "OU";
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
                int n = _analysisWindow;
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

            // Skip all GPU blendshape uploads when mouth is already completely silent & closed!
            if (_targetNorm <= 0.001f && _smoothedLevel <= 0.002f && !_mouthDirty)
                return;

            // Fast syllabic attack & snappy release so the mouth articulates every syllable cleanly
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

                // Graceful fallbacks if an avatar only has the 5 VRM vowels (A/I/U/E/O)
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

            float visBlend = 1f - Mathf.Exp(-28f * dt);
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

            // Fallback jaw rotation if no viseme blendshapes exist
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
