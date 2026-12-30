using System;
using UnityEngine;
using VRC2BeatSaber.Configuration;
using VRC2BeatSaber.Models;

namespace VRC2BeatSaber.Audio
{
    /// <summary>
    /// Real-time Microphone LipSync controller for Beat Saber avatars.
    /// Uses a 0-GC, sample-rate-independent Goertzel vocal formant filter bank
    /// (F1/F2 vowel formants + sibilant band) to transcribe VRChat-style phonemes
    /// (AA, EE, IH, OH, OU, CH, SS) with winner-take-most sharpening and automatic
    /// Jaw-bone fallback when the avatar has no viseme blendshapes.
    /// </summary>
    public class AvatarLipSyncController : MonoBehaviour
    {
        private const int PreferredSampleRate = 16000;
        private const int MaxAnalysisWindow = 1024;
        private const float MicSampleInterval = 1f / 35f; // ~35 Hz sampling, low overhead

        private SkinnedMeshRenderer _faceRenderer;
        private Transform _jawBone;
        private Quaternion _jawRestLocalRot;

        private int _idxAa = -1;
        private int _idxOh = -1;
        private int _idxOu = -1;
        private int _idxIh = -1;
        private int _idxEe = -1;
        private int _idxCh = -1;
        private int _idxSs = -1;

        private AudioClip _micClip;
        private string _activeDevice;
        private int _activeSampleRate = 44100;
        private int _analysisWindow = 1024;
        private bool _micRunning;

        private readonly float[] _samples = new float[MaxAnalysisWindow];
        private readonly float[] _windowed = new float[MaxAnalysisWindow];
        private readonly float[] _hann = new float[MaxAnalysisWindow];

        private float _sampleTimer;
        private float _targetNorm;
        private float _wAa, _wOh, _wOu, _wIh, _wEe, _wCh, _wSs;
        private bool _mouthDirty = true;
        private float _curAa, _curOh, _curOu, _curIh, _curEe, _curCh, _curSs;
        private float _smoothedLevel;
        private string _currentVisemeLabel = "—";

        public float CurrentVoiceLevel => _smoothedLevel;
        public string CurrentVisemeLabel => _smoothedLevel > 0.03f ? _currentVisemeLabel : "—";
        public bool HasVisemes => _faceRenderer != null && (_idxAa >= 0 || _idxOh >= 0 || _idxOu >= 0 || _idxIh >= 0 || _idxEe >= 0);
        public string ActiveMicrophoneName => _activeDevice ?? "(Défaut)";

        /// <summary>
        /// Maps raw microphone RMS to a normalized 0..1 mouth opening level using a noise gate
        /// and gentle perceptual compression (pow 0.72) with high headroom for quiet VR headset mics.
        /// </summary>
        public static float EvaluateVoiceLevel(float rms, float threshold, float sensitivity)
        {
            float thr = Mathf.Clamp(threshold, 0.0005f, 0.15f);
            float sens = Mathf.Clamp(sensitivity, 0.5f, 25.0f);
            if (rms <= thr) return 0f;

            float raw = (rms - thr) * sens * 18.0f;
            return Mathf.Clamp01(Mathf.Pow(Mathf.Max(0f, raw), 0.72f));
        }

        public void Initialize(VrcBsAvatarManifest manifest)
        {
            _faceRenderer = null;
            _jawBone = null;
            _idxAa = _idxOh = _idxOu = _idxIh = _idxEe = _idxCh = _idxSs = -1;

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
                    _idxAa = FindIndex(_faceRenderer.sharedMesh, manifest.visemes.aa);
                    _idxOh = FindIndex(_faceRenderer.sharedMesh, manifest.visemes.oh);
                    _idxOu = FindIndex(_faceRenderer.sharedMesh, manifest.visemes.ou);
                    _idxIh = FindIndex(_faceRenderer.sharedMesh, manifest.visemes.ih);
                    _idxEe = FindIndex(_faceRenderer.sharedMesh, manifest.visemes.ee);
                    _idxCh = FindIndex(_faceRenderer.sharedMesh, manifest.visemes.ch);
                    _idxSs = FindIndex(_faceRenderer.sharedMesh, manifest.visemes.ss);
                }
            }

            // 2. Fallback auto-discovery directly on SkinnedMeshRenderers (VRChat, VRM, Japanese, ARKit)
            if (!HasVisemes)
            {
                AutoDiscoverVisemes();
            }

            RefreshMicrophone();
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
            Mesh m = best.sharedMesh;

            _idxAa = FindVisemeIndex(m,
                new[] { "vrc.v_aa", "viseme_aa", "fcl_mth_a", "mth_a", "mouth_a", "jaw_open", "jawopen", "mouth_open", "あ" },
                new[] { "aa", "a" });
            _idxOh = FindVisemeIndex(m,
                new[] { "vrc.v_oh", "viseme_oh", "fcl_mth_o", "mth_o", "mouth_o", "お" },
                new[] { "oh", "o" });
            _idxOu = FindVisemeIndex(m,
                new[] { "vrc.v_ou", "viseme_ou", "fcl_mth_u", "mth_u", "mouth_u", "う" },
                new[] { "ou", "u" });
            _idxIh = FindVisemeIndex(m,
                new[] { "vrc.v_ih", "viseme_ih", "fcl_mth_i", "mth_i", "mouth_i", "い" },
                new[] { "ih", "i" });
            _idxEe = FindVisemeIndex(m,
                new[] { "vrc.v_e", "vrc.v_ee", "viseme_e", "viseme_ee", "fcl_mth_e", "mth_e", "mouth_e", "え" },
                new[] { "ee", "e" });
            _idxCh = FindVisemeIndex(m,
                new[] { "vrc.v_ch", "viseme_ch", "mth_ch", "mouth_ch" },
                new[] { "ch" });
            _idxSs = FindVisemeIndex(m,
                new[] { "vrc.v_ss", "viseme_ss", "mth_ss", "mouth_ss" },
                new[] { "ss" });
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
                // ~21-32 ms analysis window regardless of sample rate (multiple pitch periods!)
                RebuildHannWindow(_activeSampleRate >= 32000 ? 1024 : 512);
                _micRunning = _micClip != null;
                Plugin.Log?.Info($"LipSync: micro '{_activeDevice}' @ {_activeSampleRate}Hz (win={_analysisWindow}, actif={_micRunning}, Visemes={HasVisemes}, Jaw={_jawBone != null})");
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

        /// <summary>
        /// Zero-GC Goertzel power measurement averaged across evenly spaced bins in [fLow, fHigh].
        /// </summary>
        private static float GoertzelBandEnergy(float[] buf, int count, float sampleRate, float fLow, float fHigh, int bins)
        {
            float nyquist = sampleRate * 0.48f;
            if (fLow >= nyquist) return 0f;
            if (fHigh > nyquist) fHigh = nyquist;
            if (bins < 1) bins = 1;

            float total = 0f;
            for (int b = 0; b < bins; b++)
            {
                float t = bins == 1 ? 0.5f : (float)b / (bins - 1);
                float freq = Mathf.Lerp(fLow, fHigh, t);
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
                if (power > 0f) total += power;
            }

            // Normalize by bin count and window length squared so energies are comparable across rates
            return Mathf.Sqrt(total / (bins * count * (float)count));
        }

        private void ClassifyFormants(int n, float sr)
        {
            // Apply Hann window (0 GC)
            for (int i = 0; i < n; i++)
                _windowed[i] = _samples[i] * _hann[i];

            // Vocal formant energy bands (Hz)
            float f1Low  = GoertzelBandEnergy(_windowed, n, sr, 260f,  420f, 3);  // OU, IH
            float f1Mid  = GoertzelBandEnergy(_windowed, n, sr, 440f,  630f, 3);  // OH, EE
            float f1High = GoertzelBandEnergy(_windowed, n, sr, 670f,  960f, 3);  // AA

            float f2Low  = GoertzelBandEnergy(_windowed, n, sr, 650f,  1080f, 3); // OU, OH (back rounded)
            float f2Mid  = GoertzelBandEnergy(_windowed, n, sr, 1150f, 1550f, 3); // AA (central)
            float f2High = GoertzelBandEnergy(_windowed, n, sr, 1750f, 2650f, 4); // EE, IH (front)

            float fSib   = GoertzelBandEnergy(_windowed, n, sr, 3400f, 6800f, 4); // CH, SS (fricatives/sibilants)

            float totalVocal = f1Low + f1Mid + f1High + f2Low + f2Mid + f2High + fSib;
            if (totalVocal < 1e-6f)
            {
                _wAa = _wOh = _wOu = _wIh = _wEe = _wCh = _wSs = 0f;
                return;
            }

            float inv = 1f / totalVocal;
            f1Low  *= inv; f1Mid  *= inv; f1High *= inv;
            f2Low  *= inv; f2Mid  *= inv; f2High *= inv;
            fSib   *= inv;

            // Vowel / consonant formant prototypes (normalized ratios)
            float sAa = (f1High * 1.35f + f2Mid * 1.15f) * (1f - fSib * 0.8f);
            float sOh = (f1Mid  * 1.25f + f2Low * 1.10f) * (1f - f2High * 0.7f) * (1f - fSib * 0.8f);
            float sOu = (f1Low  * 1.35f + f2Low * 1.20f) * (1f - f1High * 0.9f) * (1f - f2High * 0.9f);
            float sEe = (f1Mid  * 1.10f + f2High * 1.35f) * (1f - f2Low * 0.6f);
            float sIh = (f1Low  * 1.05f + f2High * 1.45f) * (1f - f1High * 0.85f);
            float sCh = fSib * 1.85f * (0.4f + f2High * 0.8f);
            float sSs = fSib * 2.25f * (0.35f + fSib * 0.9f);

            // Clamp non-negative
            sAa = Mathf.Max(0f, sAa);
            sOh = Mathf.Max(0f, sOh);
            sOu = Mathf.Max(0f, sOu);
            sEe = Mathf.Max(0f, sEe);
            sIh = Mathf.Max(0f, sIh);
            sCh = Mathf.Max(0f, sCh);
            sSs = Mathf.Max(0f, sSs);

            // Winner-take-most sharpening so vowels articulate distinctly (VRChat-like clarity!)
            const float sharp = 2.0f;
            sAa = Mathf.Pow(sAa, sharp);
            sOh = Mathf.Pow(sOh, sharp);
            sOu = Mathf.Pow(sOu, sharp);
            sEe = Mathf.Pow(sEe, sharp);
            sIh = Mathf.Pow(sIh, sharp);
            sCh = Mathf.Pow(sCh, sharp);
            sSs = Mathf.Pow(sSs, sharp);

            float maxScore = Mathf.Max(sAa, Mathf.Max(sOh, Mathf.Max(sOu, Mathf.Max(sEe, Mathf.Max(sIh, Mathf.Max(sCh, sSs))))));
            if (maxScore < 1e-6f)
            {
                _wAa = 1f;
                _wOh = _wOu = _wEe = _wIh = _wCh = _wSs = 0f;
                _currentVisemeLabel = "AA";
                return;
            }

            float norm = 1f / maxScore;
            _wAa = sAa * norm;
            _wOh = sOh * norm;
            _wOu = sOu * norm;
            _wEe = sEe * norm;
            _wIh = sIh * norm;
            _wCh = sCh * norm;
            _wSs = sSs * norm;

            // Track dominant label for live UI display
            if (_wAa >= 0.999f) _currentVisemeLabel = "AA";
            else if (_wEe >= 0.999f) _currentVisemeLabel = "EE";
            else if (_wIh >= 0.999f) _currentVisemeLabel = "IH";
            else if (_wOh >= 0.999f) _currentVisemeLabel = "OH";
            else if (_wOu >= 0.999f) _currentVisemeLabel = "OU";
            else if (_wCh >= 0.999f) _currentVisemeLabel = "CH";
            else _currentVisemeLabel = "SS";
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
                            ClassifyFormants(n, _activeSampleRate);
                        }
                    }
                }
            }

            // Skip all GPU blendshape uploads when mouth is already completely silent & closed!
            if (_targetNorm <= 0.001f && _smoothedLevel <= 0.002f && !_mouthDirty)
                return;

            float attack = 1f - Mathf.Exp(-28f * dt);
            float release = 1f - Mathf.Exp(-16f * dt);
            _smoothedLevel = Mathf.Lerp(_smoothedLevel, _targetNorm, _targetNorm > _smoothedLevel ? attack : release);

            float tAa = 0f, tOh = 0f, tOu = 0f, tIh = 0f, tEe = 0f, tCh = 0f, tSs = 0f;
            if (_smoothedLevel > 0.02f)
            {
                // Keep subtle secondary shaping (< 0.45) while the dominant vowel reaches full expression
                tAa = _smoothedLevel * (_wAa > 0.2f ? _wAa : 0f);
                tOh = _smoothedLevel * (_wOh > 0.2f ? _wOh : 0f);
                tOu = _smoothedLevel * (_wOu > 0.2f ? _wOu : 0f);
                tIh = _smoothedLevel * (_wIh > 0.2f ? _wIh : 0f);
                tEe = _smoothedLevel * (_wEe > 0.2f ? _wEe : 0f);
                tCh = _smoothedLevel * (_wCh > 0.2f ? _wCh : 0f);
                tSs = _smoothedLevel * (_wSs > 0.2f ? _wSs : 0f);

                // If the avatar lacks a specific viseme (e.g. no SS/CH), gently route sibilant energy to IH/EE
                if (_idxCh < 0 && _idxSs < 0)
                {
                    float sib = Mathf.Max(tCh, tSs);
                    if (sib > 0f)
                    {
                        tIh = Mathf.Max(tIh, sib * 0.65f);
                        tEe = Mathf.Max(tEe, sib * 0.40f);
                    }
                }
            }

            float blend = 1f - Mathf.Exp(-22f * dt);
            _curAa = Mathf.Lerp(_curAa, tAa, blend);
            _curOh = Mathf.Lerp(_curOh, tOh, blend);
            _curOu = Mathf.Lerp(_curOu, tOu, blend);
            _curIh = Mathf.Lerp(_curIh, tIh, blend);
            _curEe = Mathf.Lerp(_curEe, tEe, blend);
            _curCh = Mathf.Lerp(_curCh, tCh, blend);
            _curSs = Mathf.Lerp(_curSs, tSs, blend);

            float sumActive = _curAa + _curOh + _curOu + _curIh + _curEe + _curCh + _curSs + _smoothedLevel;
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
            }

            // Fallback jaw rotation if no viseme blendshapes exist
            if (!HasVisemes && _jawBone != null)
            {
                _jawBone.localRotation = _jawRestLocalRot * Quaternion.Euler(_smoothedLevel * 18f, 0f, 0f);
            }
        }

        private void ResetMouth()
        {
            _curAa = _curOh = _curOu = _curIh = _curEe = _curCh = _curSs = _smoothedLevel = _targetNorm = 0f;
            _wAa = _wOh = _wOu = _wIh = _wEe = _wCh = _wSs = 0f;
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
