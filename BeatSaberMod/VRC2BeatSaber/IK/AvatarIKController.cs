using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;
using VRC2BeatSaber.Configuration;
using VRC2BeatSaber.Models;
using VRC2BeatSaber.UI;

namespace VRC2BeatSaber.IK
{
    /// <summary>
    /// 3-Point Procedural Full-Body IK Controller for Beat Saber 1.40.8 (no FBT required!).
    /// Features:
    /// - Height AND Arm-Span calibration (1-click auto-calibrate in VR!)
    /// - Relaxed standing idle/breathing pose in FPFC / when controllers are inactive (no stiff T-pose!)
    /// - Analytical 2-bone arm IK + grounded plantigrade/digitigrade leg IK
    /// - VRChat-style 1st-person head hiding (Camera.onPreCull/onPostRender -> full head visible in Camera2!)
    /// - Automatic natural eye blinking + runtime shader brightness/bloom control
    /// </summary>
    public class AvatarIKController : MonoBehaviour
    {
        private VrcBsAvatarManifest _manifest;
        private Physics.VrcPhysBoneSimulator _physBones;

        // Resolved Humanoid Bones
        private Transform _hips, _spine, _chest, _upperChest, _neck, _head;
        private Transform _leftShoulder, _leftUpperArm, _leftLowerArm, _leftHand;
        private Transform _rightShoulder, _rightUpperArm, _rightLowerArm, _rightHand;
        private Transform _leftUpperLeg, _leftLowerLeg, _leftFoot;
        private Transform _rightUpperLeg, _rightLowerLeg, _rightFoot;

        // Rest local rotations & reference metrics
        private readonly Dictionary<Transform, Quaternion> _restLocalRots = new Dictionary<Transform, Quaternion>();
        private Quaternion _leftHandRestOffset = Quaternion.identity;
        private Quaternion _rightHandRestOffset = Quaternion.identity;
        private float _leftWristToPalmDist = 0.075f;
        private float _rightWristToPalmDist = 0.075f;
        private Quaternion _headRestOffset = Quaternion.identity;
        private Quaternion _neckRestOffset = Quaternion.identity;
        private Quaternion _leftFootRestOffset = Quaternion.identity;
        private Quaternion _rightFootRestOffset = Quaternion.identity;
        private Vector3 _headToViewLocal;

        // Finger grip curl data (rig-agnostic local curl axes, 0 GC per frame!)
        private struct FingerBoneData
        {
            public Transform bone;
            public Quaternion restLocalRot;
            public Vector3 curlAxisLocal;
            public float maxCurlDegrees;
        }

        private readonly List<FingerBoneData> _leftFingers = new List<FingerBoneData>();
        private readonly List<FingerBoneData> _rightFingers = new List<FingerBoneData>();
        private float _avatarEyeHeight = 1.55f;
        private float _avatarArmSpan = 1.55f;
        private float _avatarHipHeight = 0.90f;
        private float _avatarLowestFootY = 0.0f;
        private float _leftFootRestX = -0.11f;
        private float _rightFootRestX = 0.11f;
        private float _leftFootRestY = 0.06f;
        private float _rightFootRestY = 0.06f;

        // First-person head hiding (True headless mesh split + separate head renderers -> 0% inside-of-head!)
        private struct FirstPersonMeshSwap
        {
            public SkinnedMeshRenderer renderer;
            public Mesh fullMesh;
            public Mesh headlessMesh;
        }

        private readonly List<FirstPersonMeshSwap> _fpMeshSwaps = new List<FirstPersonMeshSwap>();
        private readonly List<Transform> _fpHiddenBones = new List<Transform>();
        private readonly List<Vector3> _fpHiddenBonesSavedScales = new List<Vector3>();
        private readonly List<Renderer> _fpHiddenRenderers = new List<Renderer>();
        private readonly List<bool> _fpHiddenRenderersSavedEnabled = new List<bool>();
        private readonly List<Renderer> _allRenderers = new List<Renderer>();
        private readonly List<Material> _allMaterials = new List<Material>();
        private bool _headHiddenForCamera;
        private bool _allHiddenForCamera;
        private Vector3 _lastWorldHeadPos = new Vector3(0f, 1.65f, 0f);

        // External tracking sources
        private PlayerTransforms _playerTransforms;
        private Transform _menuHead;
        private Transform _menuLeftHand;
        private Transform _menuRightHand;

        // Live tracking measurements (exposed for Calibration GUI!)
        public float LiveHeadHeight { get; private set; } = 1.65f;
        public float LiveHandDistance { get; private set; } = 0.70f;
        public float AppliedScale { get; private set; } = 1.0f;
        public bool IsFpfcOrIdleHands { get; private set; }
        public bool IsCalibrationCountdownRunning { get; private set; }
        public string CalibrationStatusMessage { get; private set; } = "Clique sur Calibrer T-Pose (4s) : debout, bras écartés, tête au milieu.";
        public float AvatarReferenceEyeHeight => _avatarEyeHeight;
        public float AvatarReferenceArmSpan => _avatarArmSpan;

        private Coroutine _calibrationCoroutine;

        // Smooth pelvis yaw
        private float _smoothedBodyYaw;
        private bool _yawInitialized;

        // Eye Blink state
        private SkinnedMeshRenderer _blinkRenderer;
        private readonly List<int> _blinkIndices = new List<int>();
        private float _nextBlinkTimer = 2.5f;
        private float _blinkPhase = -1f;

        private static readonly int BrightnessId = Shader.PropertyToID("_Brightness");
        private static readonly int BloomAlphaId = Shader.PropertyToID("_BloomAlpha");

        public void Initialize(VrcBsAvatarManifest manifest, Physics.VrcPhysBoneSimulator physBones)
        {
            _manifest = manifest;
            _physBones = physBones;

            foreach (var anim in GetComponentsInChildren<Animator>(true))
            {
                anim.enabled = false;
            }

            ResolveBones(manifest.bones);
            CaptureRestPose(manifest);
            SetupFirstPersonTargets(manifest);
            SetupBlinkTargets(manifest);
            CacheRenderersAndMaterials();
            ApplyVisualSettings();
        }

        private void OnEnable()
        {
            Camera.onPreCull += OnCameraPreCull;
            Camera.onPostRender += OnCameraPostRender;
        }

        private void OnDisable()
        {
            Camera.onPreCull -= OnCameraPreCull;
            Camera.onPostRender -= OnCameraPostRender;
            RestoreHeadAfterCamera();
        }

        private void OnDestroy()
        {
            RestoreHeadAfterCamera();
            for (int i = 0; i < _fpMeshSwaps.Count; i++)
            {
                if (_fpMeshSwaps[i].headlessMesh != null)
                    UnityEngine.Object.Destroy(_fpMeshSwaps[i].headlessMesh);
            }
            _fpMeshSwaps.Clear();
        }

        public void BindGameplay(PlayerTransforms playerTransforms)
        {
            _playerTransforms = playerTransforms;
            _menuHead = null;
            _menuLeftHand = null;
            _menuRightHand = null;
        }

        public void BindMenu(Transform head, Transform leftHand, Transform rightHand)
        {
            _playerTransforms = null;
            _menuHead = head;
            _menuLeftHand = leftHand;
            _menuRightHand = rightHand;
        }

        public void ClearBindings()
        {
            _playerTransforms = null;
            _menuHead = null;
            _menuLeftHand = null;
            _menuRightHand = null;
        }

        /// <summary>
        /// Unified 1-button T-Pose calibration (4s countdown):
        /// Stand straight with arms stretched out horizontally and head centered between both arms.
        /// Calibrates in one shot:
        /// 1) Player height -> true body scale (never giant)
        /// 2) Centered arm span (head centered between left & right hands) -> ArmScaleMultiplier
        /// 3) Head-to-shoulder forward alignment (keeps head centered on the arm line)
        /// 4) Automatic floor grounding (FloorOffset = 0)
        /// </summary>
        public void StartTimedUnifiedTPoseCalibration(float countdownSeconds = 4f)
        {
            if (_calibrationCoroutine != null) StopCoroutine(_calibrationCoroutine);
            _calibrationCoroutine = StartCoroutine(CalibrationCountdownRoutine(countdownSeconds));
        }

        private IEnumerator CalibrationCountdownRoutine(float seconds)
        {
            IsCalibrationCountdownRunning = true;
            float remaining = Mathf.Max(1f, seconds);

            while (remaining > 0f)
            {
                int secCeil = Mathf.CeilToInt(remaining);
                CalibrationStatusMessage =
                    $"Debout en T-Pose (bras écartés, tête au milieu) ! {secCeil}s... (H:{LiveHeadHeight:F2}m | Bras:{LiveHandDistance:F2}m)";
                yield return new WaitForSecondsRealtime(0.1f);
                remaining -= 0.1f;
            }

            // Sample 8 frames (0.4s) to average out minor VR tracking jitter
            float sumHeight = 0f;
            float sumSpan = 0f;
            float sumHeadForwardFromArms = 0f;
            int samples = 0;
            int validHandSamples = 0;

            for (int i = 0; i < 8; i++)
            {
                if (TryGetTrackingPose(out Vector3 hPos, out Quaternion hRot,
                                       out Vector3 lPos, out _, out Vector3 rPos, out _, out bool tracked))
                {
                    sumHeight += hPos.y;
                    samples++;

                    if (tracked)
                    {
                        float directSpan = Vector3.Distance(lPos, rPos);
                        if (directSpan >= 0.55f && directSpan <= 2.5f)
                        {
                            // Measure arm span centered around the head (left-to-head + head-to-right horizontal)
                            Vector3 midArms = (lPos + rPos) * 0.5f;
                            Vector3 headFwd = hRot * Vector3.forward;
                            headFwd.y = 0f;
                            headFwd = headFwd.sqrMagnitude > 0.001f ? headFwd.normalized : Vector3.forward;

                            // Project hands onto the left-right line passing through the head
                            Vector3 headRight = Vector3.Cross(Vector3.up, headFwd).normalized;
                            float leftReach = Mathf.Abs(Vector3.Dot(lPos - hPos, headRight));
                            float rightReach = Mathf.Abs(Vector3.Dot(rPos - hPos, headRight));
                            float centeredSpan = Mathf.Max(directSpan, leftReach + rightReach);

                            sumSpan += centeredSpan;
                            // How far forward the HMD sits ahead of the arm midpoint line
                            sumHeadForwardFromArms += Vector3.Dot(hPos - midArms, headFwd);
                            validHandSamples++;
                        }
                    }
                }
                yield return new WaitForSecondsRealtime(0.05f);
            }

            float avgHeight = samples > 0 ? (sumHeight / samples) : LiveHeadHeight;
            var cfg = PluginConfig.Instance;

            if (avgHeight >= 0.7f && avgHeight <= 2.5f)
            {
                cfg.CalibratedPlayerHeight = avgHeight;
            }

            // Auto-level floor so soles rest flush on Beat Saber's y = 0 platform!
            cfg.FloorOffset = 0f;
            cfg.AutoHeightScale = true;
            cfg.ManualScale = 1.0f;

            float bodyScale = Mathf.Clamp(cfg.CalibratedPlayerHeight / Mathf.Max(0.5f, _avatarEyeHeight), 0.5f, 2.0f);

            if (validHandSamples >= 4)
            {
                float avgSpan = sumSpan / validHandSamples;
                float avgHeadFwd = sumHeadForwardFromArms / validHandSamples;

                cfg.CalibratedPlayerArmSpan = avgSpan;
                cfg.CalibrationMode = "ArmSpan";

                // Keep body height true to the player (NEVER giant!) and calibrate ARM LENGTH from T-Pose span!
                float shoulderSpan = 0.30f * bodyScale;
                if (_leftUpperArm != null && _rightUpperArm != null)
                {
                    float unscaledShoulders = Vector3.Distance(_leftUpperArm.position, _rightUpperArm.position)
                                              / Mathf.Max(0.001f, transform.lossyScale.y);
                    if (unscaledShoulders > 0.12f && unscaledShoulders < 0.7f)
                        shoulderSpan = unscaledShoulders * bodyScale;
                }
                float avatarPalmSpan = (_avatarArmSpan + _leftWristToPalmDist + _rightWristToPalmDist) * bodyScale;
                float armReachAvail = Mathf.Max(0.25f, avatarPalmSpan - shoulderSpan);
                float armReachNeeded = Mathf.Max(0.25f, avgSpan - shoulderSpan);
                cfg.ArmScaleMultiplier = Mathf.Clamp(armReachNeeded / armReachAvail, 0.75f, 1.35f);

                // Keep head naturally centered between both arms (clamped so body never drifts far from HMD)
                cfg.HeadZOffset = Mathf.Clamp(-avgHeadFwd * 0.5f, -0.10f, 0.06f);

                cfg.Changed();
                CalibrationStatusMessage =
                    $"OK T-Pose ! Taille {cfg.CalibratedPlayerHeight:F2}m ({bodyScale:F2}x) | Bras {cfg.ArmScaleMultiplier:F2}x | Sol auto";
            }
            else
            {
                cfg.CalibrationMode = "Height";
                cfg.Changed();
                CalibrationStatusMessage =
                    $"OK Taille {cfg.CalibratedPlayerHeight:F2}m ({bodyScale:F2}x) + Sol auto (écarte les bras en VR pour l'envergure)";
            }

            IsCalibrationCountdownRunning = false;
            _calibrationCoroutine = null;
        }

        public void ResetCalibration()
        {
            if (_calibrationCoroutine != null)
            {
                StopCoroutine(_calibrationCoroutine);
                _calibrationCoroutine = null;
            }
            IsCalibrationCountdownRunning = false;
            var cfg = PluginConfig.Instance;
            cfg.CalibrationMode = "Height";
            cfg.AutoHeightScale = true;
            cfg.CalibratedPlayerHeight = 1.65f;
            cfg.CalibratedPlayerArmSpan = _avatarArmSpan;
            cfg.ManualScale = 1.0f;
            cfg.ArmScaleMultiplier = 1.0f;
            cfg.FloorOffset = 0f;
            cfg.HeadZOffset = -0.04f;
            cfg.HandForwardOffset = 0f;
            cfg.HandUpOffset = 0f;
            cfg.HandSideOffset = 0f;
            cfg.HandRollOffset = 0f;
            cfg.HandPitchOffset = 0f;
            cfg.AlignPalmToSaber = true;
            cfg.CloseHandsOnSabers = true;
            cfg.FingerGripStrength = 0.95f;
            cfg.Changed();
            CalibrationStatusMessage = "Calibration réinitialisée (sol auto actif).";
        }

        public void ApplyVisualSettings()
        {
            var cfg = PluginConfig.Instance;
            if (cfg == null) return;

            for (int i = 0; i < _allMaterials.Count; i++)
            {
                var mat = _allMaterials[i];
                if (mat == null) continue;
                if (mat.HasProperty(BrightnessId))
                    mat.SetFloat(BrightnessId, Mathf.Clamp(cfg.AvatarBrightness, 0.25f, 2.0f));
                if (mat.HasProperty(BloomAlphaId))
                    mat.SetFloat(BloomAlphaId, Mathf.Clamp01(cfg.AvatarBloom));
            }
        }

        private void ResolveBones(VrcBsHumanoidBoneMap map)
        {
            if (map == null) return;
            Transform F(string path) => string.IsNullOrEmpty(path) ? null : transform.Find(path);

            _hips = F(map.hips);
            _spine = F(map.spine);
            _chest = F(map.chest);
            _upperChest = F(map.upperChest);
            _neck = F(map.neck);
            _head = F(map.head);

            _leftShoulder = F(map.leftShoulder);
            _leftUpperArm = F(map.leftUpperArm);
            _leftLowerArm = F(map.leftLowerArm);
            _leftHand = F(map.leftHand);

            _rightShoulder = F(map.rightShoulder);
            _rightUpperArm = F(map.rightUpperArm);
            _rightLowerArm = F(map.rightLowerArm);
            _rightHand = F(map.rightHand);

            _leftUpperLeg = F(map.leftUpperLeg);
            _leftLowerLeg = F(map.leftLowerLeg);
            _leftFoot = F(map.leftFoot);

            _rightUpperLeg = F(map.rightUpperLeg);
            _rightLowerLeg = F(map.rightLowerLeg);
            _rightFoot = F(map.rightFoot);
        }

        private void CaptureRestPose(VrcBsAvatarManifest manifest)
        {
            _restLocalRots.Clear();
            foreach (var tr in GetComponentsInChildren<Transform>(true))
            {
                _restLocalRots[tr] = tr.localRotation;
            }

            _avatarEyeHeight = Mathf.Max(0.5f, manifest.eyeHeight > 0.2f ? manifest.eyeHeight : manifest.viewPosition.y);
            _avatarArmSpan = Mathf.Max(0.6f, manifest.armSpan > 0.4f ? manifest.armSpan : _avatarEyeHeight);

            if (_leftHand != null && _rightHand != null)
            {
                float measured = Vector3.Distance(_leftHand.position, _rightHand.position);
                if (measured > 0.5f) _avatarArmSpan = measured;
            }

            if (_hips != null)
            {
                _avatarHipHeight = Mathf.Max(0.25f, transform.InverseTransformPoint(_hips.position).y);
            }

            if (_head != null)
            {
                Vector3 viewWorld = transform.TransformPoint(manifest.viewPosition.ToVector3());
                _headToViewLocal = _head.InverseTransformPoint(viewWorld);
                _headRestOffset = Quaternion.Inverse(transform.rotation) * _head.rotation;
            }
            if (_neck != null)
            {
                _neckRestOffset = Quaternion.Inverse(transform.rotation) * _neck.rotation;
            }

            // Rig-agnostic T-pose saber hand alignment & finger curl setup.
            // Measures actual finger knuckles (index/middle/little/thumb) so in T-pose:
            //   +Z_ctrl = fingers / saber pointing outward along the extended arms (-X left, +X right)
            //   +Y_ctrl = pinky -> index (thumb side up)
            //   +X_ctrl = left palm normal / right back-of-hand
            // Also measures wrist-to-palm distance so the saber handle sits inside the closed palm!
            SetupHandAndFingers(_leftHand, _leftLowerArm, true, out _leftHandRestOffset, out _leftWristToPalmDist, _leftFingers);
            SetupHandAndFingers(_rightHand, _rightLowerArm, false, out _rightHandRestOffset, out _rightWristToPalmDist, _rightFingers);

            if (_leftFoot != null)
            {
                Vector3 lp = transform.InverseTransformPoint(_leftFoot.position);
                _leftFootRestX = lp.x;
                _leftFootRestY = Mathf.Max(0.02f, lp.y);
                _leftFootRestOffset = Quaternion.Inverse(transform.rotation) * _leftFoot.rotation;
            }
            if (_rightFoot != null)
            {
                Vector3 rp = transform.InverseTransformPoint(_rightFoot.position);
                _rightFootRestX = rp.x;
                _rightFootRestY = Mathf.Max(0.02f, rp.y);
                _rightFootRestOffset = Quaternion.Inverse(transform.rotation) * _rightFoot.rotation;
            }

            // Compute exact lowest sole Y in local avatar space so feet/shoes rest flush on Beat Saber floor (y = 0)
            float minLocalY = float.MaxValue;
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                if (r == null || !r.enabled) continue;
                Vector3 localMin = transform.InverseTransformPoint(r.bounds.min);
                if (localMin.y < minLocalY) minLocalY = localMin.y;
            }
            if (minLocalY < 0.5f && minLocalY > -0.5f)
            {
                _avatarLowestFootY = minLocalY;
            }
            else
            {
                _avatarLowestFootY = 0f;
            }
        }

        private void SetupFirstPersonTargets(VrcBsAvatarManifest manifest)
        {
            for (int i = 0; i < _fpMeshSwaps.Count; i++)
            {
                if (_fpMeshSwaps[i].headlessMesh != null)
                    UnityEngine.Object.Destroy(_fpMeshSwaps[i].headlessMesh);
            }
            _fpMeshSwaps.Clear();
            _fpHiddenBones.Clear();
            _fpHiddenBonesSavedScales.Clear();
            _fpHiddenRenderers.Clear();
            _fpHiddenRenderersSavedEnabled.Clear();

            // Build complete set of Head + all child bones (ears, snout, jaw, eyes, hair, visor, etc.)
            var headBoneSet = new HashSet<Transform>();
            if (_head != null)
            {
                foreach (var t in _head.GetComponentsInChildren<Transform>(true))
                    headBoneSet.Add(t);
            }
            if (manifest.firstPersonHiddenBonePaths != null)
            {
                foreach (var p in manifest.firstPersonHiddenBonePaths)
                {
                    if (string.IsNullOrEmpty(p)) continue;
                    var t = transform.Find(p);
                    if (t != null)
                    {
                        foreach (var child in t.GetComponentsInChildren<Transform>(true))
                            headBoneSet.Add(child);
                        if (!_fpHiddenBones.Contains(t))
                        {
                            _fpHiddenBones.Add(t);
                            _fpHiddenBonesSavedScales.Add(t.localScale);
                        }
                    }
                }
            }
            if (_fpHiddenBones.Count == 0 && _head != null)
            {
                _fpHiddenBones.Add(_head);
                _fpHiddenBonesSavedScales.Add(_head.localScale);
            }

            // Explicit head-only renderers from manifest
            var explicitHiddenRenderers = new HashSet<Renderer>();
            if (manifest.firstPersonHiddenRendererPaths != null)
            {
                foreach (var p in manifest.firstPersonHiddenRendererPaths)
                {
                    if (string.IsNullOrEmpty(p)) continue;
                    var t = transform.Find(p);
                    var r = t != null ? t.GetComponent<Renderer>() : null;
                    if (r != null) explicitHiddenRenderers.Add(r);
                }
            }

            string[] headOnlyKeywords =
            {
                "hair", "eyeglass", "glass", "visor", "goggle", "sclera", "iris",
                "eyelash", "brow", "droll", "tongue", "teeth", "tooth", "ear", "horn", "hat", "whisker"
            };

            // Inspect every Renderer:
            // - Separate head-only meshes -> disable completely in 1st person
            // - Shared Body SkinnedMeshRenderers -> build a true Headless Mesh (removes ALL head/snout/neck-seam triangles!)
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                if (r == null) continue;
                string lower = r.gameObject.name.ToLowerInvariant();
                bool isUnderHead = _head != null && r.transform.IsChildOf(_head);
                bool matchesHeadKeyword = false;
                for (int k = 0; k < headOnlyKeywords.Length; k++)
                {
                    if (lower.Contains(headOnlyKeywords[k])) { matchesHeadKeyword = true; break; }
                }

                if (r is SkinnedMeshRenderer smr && smr.sharedMesh != null && headBoneSet.Count > 0)
                {
                    if (explicitHiddenRenderers.Contains(r) || isUnderHead)
                    {
                        AddHiddenRenderer(r);
                        continue;
                    }

                    // Analyze how many vertices of this SkinnedMeshRenderer are weighted to Head / Head children
                    var bones = smr.bones;
                    if (bones != null && bones.Length > 0 && smr.sharedMesh.isReadable)
                    {
                        var isHeadBone = new bool[bones.Length];
                        bool anyHeadBone = false;
                        for (int b = 0; b < bones.Length; b++)
                        {
                            if (bones[b] != null && headBoneSet.Contains(bones[b]))
                            {
                                isHeadBone[b] = true;
                                anyHeadBone = true;
                            }
                        }

                        if (!anyHeadBone)
                        {
                            if (matchesHeadKeyword) AddHiddenRenderer(r);
                            continue;
                        }

                        var weights = smr.sharedMesh.boneWeights;
                        if (weights != null && weights.Length > 0)
                        {
                            int headVertCount = 0;
                            var dropVert = new bool[weights.Length];

                            for (int v = 0; v < weights.Length; v++)
                            {
                                BoneWeight bw = weights[v];
                                float hw = 0f;
                                if (bw.boneIndex0 >= 0 && bw.boneIndex0 < isHeadBone.Length && isHeadBone[bw.boneIndex0]) hw += bw.weight0;
                                if (bw.boneIndex1 >= 0 && bw.boneIndex1 < isHeadBone.Length && isHeadBone[bw.boneIndex1]) hw += bw.weight1;
                                if (bw.boneIndex2 >= 0 && bw.boneIndex2 < isHeadBone.Length && isHeadBone[bw.boneIndex2]) hw += bw.weight2;
                                if (bw.boneIndex3 >= 0 && bw.boneIndex3 < isHeadBone.Length && isHeadBone[bw.boneIndex3]) hw += bw.weight3;

                                if (hw > 0.05f)
                                {
                                    dropVert[v] = true;
                                    headVertCount++;
                                }
                            }

                            float headRatio = (float)headVertCount / weights.Length;
                            if (headRatio >= 0.65f)
                            {
                                // Mostly head mesh (hair, glasses, eyes, lashes) -> hide entire renderer
                                AddHiddenRenderer(r);
                            }
                            else if (headVertCount > 0)
                            {
                                // Shared Body mesh -> build headless index-buffer clone (0% head, 0% stretched neck!)
                                Mesh headless = BuildHeadlessMesh(smr.sharedMesh, dropVert);
                                if (headless != null)
                                {
                                    _fpMeshSwaps.Add(new FirstPersonMeshSwap
                                    {
                                        renderer = smr,
                                        fullMesh = smr.sharedMesh,
                                        headlessMesh = headless
                                    });
                                }
                            }
                        }
                    }
                    else if (matchesHeadKeyword)
                    {
                        AddHiddenRenderer(r);
                    }
                }
                else
                {
                    if (explicitHiddenRenderers.Contains(r) || isUnderHead || matchesHeadKeyword)
                        AddHiddenRenderer(r);
                }
            }
        }

        private void AddHiddenRenderer(Renderer r)
        {
            if (r == null || _fpHiddenRenderers.Contains(r)) return;
            _fpHiddenRenderers.Add(r);
            _fpHiddenRenderersSavedEnabled.Add(r.enabled);
        }

        private static Mesh BuildHeadlessMesh(Mesh source, bool[] dropVertex)
        {
            try
            {
                Mesh copy = UnityEngine.Object.Instantiate(source);
                copy.name = source.name + "_FirstPersonHeadless";

                for (int s = 0; s < source.subMeshCount; s++)
                {
                    int[] tris = source.GetTriangles(s);
                    var kept = new List<int>(tris.Length);
                    for (int i = 0; i + 2 < tris.Length; i += 3)
                    {
                        int a = tris[i];
                        int b = tris[i + 1];
                        int c = tris[i + 2];
                        if (dropVertex[a] || dropVertex[b] || dropVertex[c])
                            continue;
                        kept.Add(a);
                        kept.Add(b);
                        kept.Add(c);
                    }
                    copy.SetTriangles(kept, s, false);
                }

                return copy;
            }
            catch (Exception ex)
            {
                Plugin.Log?.Warn($"Impossible de créer le mesh sans tête 1P pour {source.name}: {ex.Message}");
                return null;
            }
        }

        private void SetupBlinkTargets(VrcBsAvatarManifest manifest)
        {
            _blinkRenderer = null;
            _blinkIndices.Clear();
            if (string.IsNullOrEmpty(manifest.blinkRendererPath) || manifest.blinkBlendShapeNames == null)
                return;

            var tr = transform.Find(manifest.blinkRendererPath);
            if (tr == null) return;
            var smr = tr.GetComponent<SkinnedMeshRenderer>();
            if (smr == null || smr.sharedMesh == null) return;

            foreach (var name in manifest.blinkBlendShapeNames)
            {
                int idx = smr.sharedMesh.GetBlendShapeIndex(name);
                if (idx >= 0) _blinkIndices.Add(idx);
            }

            if (_blinkIndices.Count > 0)
                _blinkRenderer = smr;
        }

        private void CacheRenderersAndMaterials()
        {
            _allRenderers.Clear();
            _allMaterials.Clear();
            var matSet = new HashSet<Material>();

            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                _allRenderers.Add(r);
                foreach (var m in r.materials)
                {
                    if (m != null && matSet.Add(m))
                        _allMaterials.Add(m);
                }
            }
        }

        private void LateUpdate()
        {
            var cfg = PluginConfig.Instance;
            bool inMenu = _playerTransforms == null;
            bool shouldShow = cfg == null || (cfg.Enabled && (!inMenu || cfg.ShowInMenu));

            SetAvatarRenderersVisible(shouldShow);
            if (!shouldShow) return;

            if (!TryGetTrackingPose(out Vector3 headPos, out Quaternion headRot,
                                    out Vector3 leftPos, out Quaternion leftRot,
                                    out Vector3 rightPos, out Quaternion rightRot,
                                    out bool handsTracked))
            {
                return;
            }

            LiveHeadHeight = headPos.y;
            LiveHandDistance = handsTracked ? Vector3.Distance(leftPos, rightPos) : 0f;
            IsFpfcOrIdleHands = !handsTracked;

            // 1. Scale calibration (Height vs ArmSpan vs Manual) + Automatic Floor Leveling!
            float scale = ComputeTargetScale(cfg);
            AppliedScale = scale;
            transform.localScale = Vector3.one * scale;

            // Auto-level floor: compensates any root/sole offset so shoes/paws rest flush on y = 0.00m
            float autoFloorY = -_avatarLowestFootY * scale;
            float floorY = autoFloorY + (cfg != null ? cfg.FloorOffset : 0f);

            // 2. Smooth body yaw from head
            Vector3 headFwd = headRot * Vector3.forward;
            headFwd.y = 0f;
            if (headFwd.sqrMagnitude < 0.001f) headFwd = Vector3.forward;
            headFwd.Normalize();

            float targetYaw = Mathf.Atan2(headFwd.x, headFwd.z) * Mathf.Rad2Deg;
            if (!_yawInitialized)
            {
                _smoothedBodyYaw = targetYaw;
                _yawInitialized = true;
            }
            else
            {
                float yawDiff = Mathf.DeltaAngle(_smoothedBodyYaw, targetYaw);
                float followSpeed = Mathf.Abs(yawDiff) > 35f ? 10f : 4.5f;
                _smoothedBodyYaw = Mathf.LerpAngle(_smoothedBodyYaw, targetYaw, 1f - Mathf.Exp(-followSpeed * Time.deltaTime));
            }

            Quaternion bodyYawRot = Quaternion.Euler(0f, _smoothedBodyYaw, 0f);

            // 3. Position avatar root on the floor beneath the player's head
            _lastWorldHeadPos = headPos;
            float refEyeH = cfg != null ? Mathf.Max(0.8f, cfg.CalibratedPlayerHeight) : 1.65f;
            float headZ = cfg != null ? cfg.HeadZOffset : -0.04f;
            Vector3 viewOffsetWorld = headRot * (_headToViewLocal * scale) - (bodyYawRot * Vector3.forward) * headZ;
            Vector3 targetHeadWorld = headPos - viewOffsetWorld;
            float crouchDelta = Mathf.Clamp(refEyeH - headPos.y, 0f, 0.85f);

            Vector3 rootPos = new Vector3(targetHeadWorld.x, floorY, targetHeadWorld.z);
            rootPos -= (bodyYawRot * Vector3.forward) * (0.04f + crouchDelta * 0.14f);

            transform.position = rootPos;
            transform.rotation = bodyYawRot;

            // 4. Restore base rest local rotations on IK bones before solving
            RestoreRestRotation(_hips);
            RestoreRestRotation(_spine);
            RestoreRestRotation(_chest);
            RestoreRestRotation(_upperChest);
            RestoreRestRotation(_neck);
            RestoreRestRotation(_head);
            RestoreRestRotation(_leftShoulder);
            RestoreRestRotation(_leftUpperArm);
            RestoreRestRotation(_leftLowerArm);
            RestoreRestRotation(_leftHand);
            RestoreRestRotation(_rightShoulder);
            RestoreRestRotation(_rightUpperArm);
            RestoreRestRotation(_rightLowerArm);
            RestoreRestRotation(_rightHand);
            RestoreRestRotation(_leftUpperLeg);
            RestoreRestRotation(_leftLowerLeg);
            RestoreRestRotation(_leftFoot);
            RestoreRestRotation(_rightUpperLeg);
            RestoreRestRotation(_rightLowerLeg);
            RestoreRestRotation(_rightFoot);

            // 5. Pelvis height & subtle torso lean (crouch-friendly for Beat Saber walls!)
            if (_hips != null)
            {
                float targetHipY = Mathf.Max(0.25f * scale, _avatarHipHeight * scale - crouchDelta * 0.85f);
                _hips.position = new Vector3(rootPos.x, floorY + targetHipY, rootPos.z);
            }

            float leanPitch = Mathf.Clamp(crouchDelta * 32f, 0f, 28f);
            if (_spine != null)
                _spine.rotation = Quaternion.AngleAxis(leanPitch * 0.55f, bodyYawRot * Vector3.right) * _spine.rotation;
            if (_chest != null)
                _chest.rotation = Quaternion.AngleAxis(leanPitch * 0.45f, bodyYawRot * Vector3.right) * _chest.rotation;

            // 6. Neck & Head orientation + exact head position lock
            if (_neck != null)
                _neck.rotation = Quaternion.Slerp(bodyYawRot, headRot, 0.45f) * _neckRestOffset;
            if (_head != null)
            {
                _head.rotation = headRot * _headRestOffset;
                Vector3 headErr = targetHeadWorld - _head.position;
                if (_hips != null)
                {
                    _hips.position += new Vector3(headErr.x * 0.85f, headErr.y * 0.9f, headErr.z * 0.85f);
                }
            }

            // 7. Arm IK — if in FPFC / idle hands, use a natural relaxed A-pose + subtle breathing!
            if (!handsTracked)
            {
                float breath = Mathf.Sin(Time.time * 1.8f) * 0.012f * scale;
                Vector3 chestCenter = _chest != null ? _chest.position : (rootPos + Vector3.up * (1.22f * scale));
                leftPos = chestCenter + bodyYawRot * new Vector3(-0.27f * scale, -0.44f * scale + breath, 0.06f * scale);
                rightPos = chestCenter + bodyYawRot * new Vector3(0.27f * scale, -0.44f * scale + breath, 0.06f * scale);
                // Relaxed palms facing inward, fingers pointing downward-forward
                leftRot = Quaternion.LookRotation(bodyYawRot * new Vector3(-0.12f, -0.95f, 0.28f), bodyYawRot * Vector3.forward);
                rightRot = Quaternion.LookRotation(bodyYawRot * new Vector3(0.12f, -0.95f, 0.28f), bodyYawRot * Vector3.forward);
            }

            float armScale = cfg != null ? Mathf.Clamp(cfg.ArmScaleMultiplier, 0.7f, 1.4f) : 1.0f;
            if (_leftUpperArm != null) _leftUpperArm.localScale = Vector3.one * armScale;
            if (_rightUpperArm != null) _rightUpperArm.localScale = Vector3.one * armScale;

            Vector3 extraHandL = new Vector3(
                cfg != null ? -cfg.HandSideOffset : 0f,
                cfg != null ? cfg.HandUpOffset : 0f,
                cfg != null ? cfg.HandForwardOffset : 0f);
            Vector3 extraHandR = new Vector3(
                cfg != null ? cfg.HandSideOffset : 0f,
                cfg != null ? cfg.HandUpOffset : 0f,
                cfg != null ? cfg.HandForwardOffset : 0f);

            // Shift wrist backward to TRUE PALM CENTER & slightly outward so the saber handle passes
            // directly through the hollow of the closed palm (and pitches naturally into a saber grip)!
            bool alignPalm = handsTracked && (cfg == null || cfg.AlignPalmToSaber);
            float saberGripPitch = 0f;
            if (alignPalm)
            {
                extraHandL += new Vector3(-0.026f * scale, -0.012f * scale, -_leftWristToPalmDist * scale);
                extraHandR += new Vector3(0.026f * scale, -0.012f * scale, -_rightWristToPalmDist * scale);
                saberGripPitch = 18f;
            }

            float handRoll = cfg != null ? cfg.HandRollOffset : 0f;
            float handPitch = (cfg != null ? cfg.HandPitchOffset : 0f) + saberGripPitch;

            Quaternion leftTargetRot = leftRot * Quaternion.Euler(_manifest.leftHandRotationEuler.ToVector3()) * Quaternion.Euler(handPitch, 0f, handRoll);
            Quaternion rightTargetRot = rightRot * Quaternion.Euler(_manifest.rightHandRotationEuler.ToVector3()) * Quaternion.Euler(handPitch, 0f, -handRoll);

            Vector3 leftTargetPos = leftPos + leftTargetRot * (_manifest.leftHandOffset.ToVector3() + extraHandL);
            Vector3 rightTargetPos = rightPos + rightTargetRot * (_manifest.rightHandOffset.ToVector3() + extraHandR);

            Vector3 leftElbowPole = rootPos + bodyYawRot * new Vector3(-0.65f * scale, 0.85f * scale, -0.55f * scale);
            Vector3 rightElbowPole = rootPos + bodyYawRot * new Vector3(0.65f * scale, 0.85f * scale, -0.55f * scale);

            SolveTwoBoneIK(_leftUpperArm, _leftLowerArm, _leftHand, leftTargetPos, leftElbowPole);
            if (_leftHand != null)
                _leftHand.rotation = leftTargetRot * _leftHandRestOffset;

            SolveTwoBoneIK(_rightUpperArm, _rightLowerArm, _rightHand, rightTargetPos, rightElbowPole);
            if (_rightHand != null)
                _rightHand.rotation = rightTargetRot * _rightHandRestOffset;

            // 7b. Close fingers naturally around the Beat Saber saber handles (or relaxed curl in FPFC)
            float gripAmount;
            if (!handsTracked)
            {
                gripAmount = 0.22f; // Subtle natural relaxed finger curl in FPFC
            }
            else if (cfg == null || cfg.CloseHandsOnSabers)
            {
                gripAmount = cfg != null ? Mathf.Clamp(cfg.FingerGripStrength, 0f, 1.3f) : 0.90f;
            }
            else
            {
                gripAmount = 0f;
            }
            ApplyFingerGrip(_leftFingers, gripAmount);
            ApplyFingerGrip(_rightFingers, gripAmount);

            // 8. Grounded procedural legs (plantigrade & furry digitigrade safe!)
            Vector3 leftFootTarget = new Vector3(rootPos.x, floorY + _leftFootRestY * scale, rootPos.z)
                                     + bodyYawRot * new Vector3(_leftFootRestX * scale, 0f, 0f);
            Vector3 rightFootTarget = new Vector3(rootPos.x, floorY + _rightFootRestY * scale, rootPos.z)
                                      + bodyYawRot * new Vector3(_rightFootRestX * scale, 0f, 0f);

            Vector3 kneePoleL = leftFootTarget + bodyYawRot * new Vector3(-0.08f, 0.45f * scale, 0.65f);
            Vector3 kneePoleR = rightFootTarget + bodyYawRot * new Vector3(0.08f, 0.45f * scale, 0.65f);

            SolveTwoBoneIK(_leftUpperLeg, _leftLowerLeg, _leftFoot, leftFootTarget, kneePoleL);
            SolveTwoBoneIK(_rightUpperLeg, _rightLowerLeg, _rightFoot, rightFootTarget, kneePoleR);

            if (_leftFoot != null)
                _leftFoot.rotation = bodyYawRot * _leftFootRestOffset;
            if (_rightFoot != null)
                _rightFoot.rotation = bodyYawRot * _rightFootRestOffset;

            // 9. Natural Eye Blinking
            if (cfg == null || cfg.EnableEyeBlink)
                UpdateEyeBlink(Time.deltaTime);

            // 10. Step VRChat PhysBones AFTER IK (passing exact floorY so the tail brushes/slides on the floor!)
            if (_physBones != null)
                _physBones.StepSimulation(Time.deltaTime, floorY);
        }

        private float ComputeTargetScale(PluginConfig cfg)
        {
            if (cfg == null) return 1.0f;
            float manual = Mathf.Clamp(cfg.ManualScale, 0.4f, 2.5f);
            string mode = cfg.CalibrationMode ?? "Height";

            // Both Height and ArmSpan modes keep body height matched to the player's real eye height
            // (ArmSpan adjusts ArmScaleMultiplier so arms match T-pose reach without making the body giant!).
            if (mode.Equals("ArmSpan", StringComparison.OrdinalIgnoreCase) ||
                (mode.Equals("Height", StringComparison.OrdinalIgnoreCase) && cfg.AutoHeightScale))
            {
                float ratio = Mathf.Clamp(cfg.CalibratedPlayerHeight / Mathf.Max(0.5f, _avatarEyeHeight), 0.5f, 2.0f);
                return ratio * manual;
            }

            return manual;
        }

        private bool TryGetTrackingPose(
            out Vector3 headPos, out Quaternion headRot,
            out Vector3 leftPos, out Quaternion leftRot,
            out Vector3 rightPos, out Quaternion rightRot,
            out bool handsTracked)
        {
            headPos = new Vector3(0f, 1.65f, 0f);
            headRot = Quaternion.identity;
            leftPos = Vector3.zero;
            leftRot = Quaternion.identity;
            rightPos = Vector3.zero;
            rightRot = Quaternion.identity;
            handsTracked = false;

            // Priority 1: Beat Saber Gameplay PlayerTransforms
            if (_playerTransforms != null)
            {
                headPos = _playerTransforms.headWorldPos;
                headRot = _playerTransforms.headWorldRot;
                leftPos = _playerTransforms.leftHandPseudoLocalPos;
                leftRot = _playerTransforms.leftHandPseudoLocalRot;
                rightPos = _playerTransforms.rightHandPseudoLocalPos;
                rightRot = _playerTransforms.rightHandPseudoLocalRot;
                handsTracked = AreHandsActive(headPos, leftPos, rightPos);
                return true;
            }

            // Priority 2: Beat Saber MenuPlayerController transforms
            if (_menuHead != null)
            {
                headPos = _menuHead.position;
                headRot = _menuHead.rotation;
                if (_menuLeftHand != null)
                {
                    leftPos = _menuLeftHand.position;
                    leftRot = _menuLeftHand.rotation;
                }
                if (_menuRightHand != null)
                {
                    rightPos = _menuRightHand.position;
                    rightRot = _menuRightHand.rotation;
                }
                handsTracked = AreHandsActive(headPos, leftPos, rightPos);
                return true;
            }

            // Priority 3: Direct UnityEngine.XR fallback + Camera.main
            bool hasAny = false;
            if (TryReadXRNode(XRNode.Head, out Vector3 xrHp, out Quaternion xrHr))
            {
                headPos = xrHp;
                headRot = xrHr;
                hasAny = true;
            }
            else if (Camera.main != null)
            {
                headPos = Camera.main.transform.position;
                headRot = Camera.main.transform.rotation;
                hasAny = true;
            }

            bool okL = TryReadXRNode(XRNode.LeftHand, out Vector3 xrLp, out Quaternion xrLr);
            bool okR = TryReadXRNode(XRNode.RightHand, out Vector3 xrRp, out Quaternion xrRr);
            if (okL) { leftPos = xrLp; leftRot = xrLr; }
            if (okR) { rightPos = xrRp; rightRot = xrRr; }
            handsTracked = okL && okR && AreHandsActive(headPos, leftPos, rightPos);

            return hasAny;
        }

        private static bool AreHandsActive(Vector3 headPos, Vector3 leftPos, Vector3 rightPos)
        {
            // In FPFC mode, hands are either at (0,0,0), stacked on top of each other, or glued directly inside the camera!
            if (leftPos.sqrMagnitude < 0.001f && rightPos.sqrMagnitude < 0.001f)
                return false;
            if (Vector3.Distance(leftPos, rightPos) < 0.04f)
                return false;
            if (Vector3.Distance(leftPos, headPos) < 0.06f && Vector3.Distance(rightPos, headPos) < 0.06f)
                return false;
            return true;
        }

        private static bool TryReadXRNode(XRNode node, out Vector3 pos, out Quaternion rot)
        {
            pos = Vector3.zero;
            rot = Quaternion.identity;
            var dev = InputDevices.GetDeviceAtXRNode(node);
            if (!dev.isValid) return false;
            bool okP = dev.TryGetFeatureValue(CommonUsages.devicePosition, out pos);
            bool okR = dev.TryGetFeatureValue(CommonUsages.deviceRotation, out rot);
            return okP && okR;
        }

        private void SetupHandAndFingers(
            Transform hand,
            Transform lowerArm,
            bool isLeft,
            out Quaternion handRestOffset,
            out float wristToPalmDist,
            List<FingerBoneData> outFingers)
        {
            outFingers.Clear();
            handRestOffset = Quaternion.identity;
            wristToPalmDist = 0.075f;
            if (hand == null) return;

            Transform FindFingerRoot(params string[] keywords)
            {
                for (int i = 0; i < hand.childCount; i++)
                {
                    Transform ch = hand.GetChild(i);
                    string lower = ch.name.ToLowerInvariant();
                    for (int k = 0; k < keywords.Length; k++)
                    {
                        if (lower.Contains(keywords[k])) return ch;
                    }
                }
                // Check 1 level deeper (e.g. if a "metacarpal" or container sits between hand & proximal)
                foreach (Transform tr in hand.GetComponentsInChildren<Transform>(true))
                {
                    if (tr == hand) continue;
                    string lower = tr.name.ToLowerInvariant();
                    if (lower.Contains("distal") || lower.Contains("inter") || lower.Contains("tip") || lower.Contains("end"))
                        continue;
                    for (int k = 0; k < keywords.Length; k++)
                    {
                        if (lower.Contains(keywords[k])) return tr;
                    }
                }
                return null;
            }

            Transform thumbRoot = FindFingerRoot("thumb");
            Transform indexRoot = FindFingerRoot("index");
            Transform middleRoot = FindFingerRoot("middle");
            Transform ringRoot = FindFingerRoot("ring");
            Transform littleRoot = FindFingerRoot("little", "pinky");

            // 1. Exact outward finger/saber direction (+Z_ctrl in T-pose)
            Vector3 fingerDir;
            if (middleRoot != null && Vector3.Distance(middleRoot.position, hand.position) > 0.01f)
            {
                Vector3 tipRef = middleRoot.childCount > 0 ? middleRoot.GetChild(0).position : middleRoot.position;
                fingerDir = (tipRef - hand.position).normalized;
            }
            else if (lowerArm != null && Vector3.Distance(hand.position, lowerArm.position) > 0.01f)
            {
                fingerDir = (hand.position - lowerArm.position).normalized;
            }
            else
            {
                fingerDir = isLeft ? -transform.right : transform.right;
            }

            // 2. Exact thumb-side UP direction (+Y_ctrl in Beat Saber saber grip: pinky -> index)
            Vector3 rawUp;
            if (indexRoot != null && littleRoot != null && Vector3.Distance(indexRoot.position, littleRoot.position) > 0.005f)
            {
                rawUp = (indexRoot.position - littleRoot.position).normalized;
            }
            else if (thumbRoot != null && Vector3.Distance(thumbRoot.position, hand.position) > 0.005f)
            {
                rawUp = (thumbRoot.position - hand.position).normalized;
            }
            else
            {
                rawUp = transform.forward;
            }

            Vector3 thumbSideUp = Vector3.ProjectOnPlane(rawUp, fingerDir);
            thumbSideUp = thumbSideUp.sqrMagnitude > 0.0001f ? thumbSideUp.normalized : transform.forward;

            // 3. Rig-agnostic T-pose controller basis -> hand rest offset
            Quaternion tposeCtrlRot = Quaternion.LookRotation(fingerDir, thumbSideUp);
            handRestOffset = Quaternion.Inverse(tposeCtrlRot) * hand.rotation;

            // 4. Measure wrist-to-palm CENTER distance in unscaled avatar units (~58% of wrist->knuckle distance)
            float rootScale = Mathf.Max(0.001f, transform.lossyScale.y);
            if (middleRoot != null)
            {
                float dist = Vector3.Distance(hand.position, middleRoot.position) / rootScale;
                wristToPalmDist = Mathf.Clamp(dist * 0.58f, 0.03f, 0.085f);
            }
            else if (indexRoot != null)
            {
                float dist = Vector3.Distance(hand.position, indexRoot.position) / rootScale;
                wristToPalmDist = Mathf.Clamp(dist * 0.56f, 0.03f, 0.085f);
            }

            // 5. Compute exact palm normal & rig-agnostic local curl axes for every finger phalanx!
            // In Beat Saber controller space: left palm = +X_ctrl, right palm = -X_ctrl.
            Vector3 ctrlRight = Vector3.Cross(thumbSideUp, fingerDir).normalized;
            Vector3 palmNormal = isLeft ? ctrlRight : -ctrlRight;
            Vector3 mainCurlAxisWorld = Vector3.Cross(fingerDir, palmNormal).normalized;

            void AddFingerChain(Transform rootBone, float proxDeg, float interDeg, float distDeg, Vector3 curlAxisWorld)
            {
                if (rootBone == null || curlAxisWorld.sqrMagnitude < 0.0001f) return;
                float[] angles = { proxDeg, interDeg, distDeg };
                Transform cur = rootBone;
                for (int depth = 0; depth < 3 && cur != null; depth++)
                {
                    Vector3 axisLocal = cur.InverseTransformDirection(curlAxisWorld);
                    if (axisLocal.sqrMagnitude > 0.0001f)
                    {
                        outFingers.Add(new FingerBoneData
                        {
                            bone = cur,
                            restLocalRot = cur.localRotation,
                            curlAxisLocal = axisLocal.normalized,
                            maxCurlDegrees = angles[depth]
                        });
                    }
                    cur = cur.childCount > 0 ? cur.GetChild(0) : null;
                }
            }

            // 4 main fingers wrap tightly around the saber handle
            AddFingerChain(indexRoot,  68f, 80f, 55f, mainCurlAxisWorld);
            AddFingerChain(middleRoot, 74f, 84f, 58f, mainCurlAxisWorld);
            AddFingerChain(ringRoot,   78f, 86f, 60f, mainCurlAxisWorld);
            AddFingerChain(littleRoot, 82f, 88f, 62f, mainCurlAxisWorld);

            // Thumb curls inward toward palm & slightly across the index finger
            if (thumbRoot != null)
            {
                Vector3 thumbDir = (thumbRoot.childCount > 0 && Vector3.Distance(thumbRoot.GetChild(0).position, thumbRoot.position) > 0.004f)
                    ? (thumbRoot.GetChild(0).position - thumbRoot.position).normalized
                    : (fingerDir * 0.7f + thumbSideUp * 0.7f).normalized;
                Vector3 thumbBendTarget = (palmNormal * 0.75f - thumbSideUp * 0.65f).normalized;
                Vector3 thumbAxisWorld = Vector3.Cross(thumbDir, thumbBendTarget).normalized;
                if (thumbAxisWorld.sqrMagnitude < 0.0001f) thumbAxisWorld = mainCurlAxisWorld;
                AddFingerChain(thumbRoot, 36f, 44f, 36f, thumbAxisWorld);
            }
        }

        private static void ApplyFingerGrip(List<FingerBoneData> fingers, float gripAmount)
        {
            for (int i = 0; i < fingers.Count; i++)
            {
                var f = fingers[i];
                if (f.bone == null) continue;
                float angle = f.maxCurlDegrees * gripAmount;
                f.bone.localRotation = f.restLocalRot * Quaternion.AngleAxis(angle, f.curlAxisLocal);
            }
        }

        private void RestoreRestRotation(Transform t)
        {
            if (t != null && _restLocalRots.TryGetValue(t, out Quaternion r))
                t.localRotation = r;
        }

        private static void SolveTwoBoneIK(
            Transform upper,
            Transform lower,
            Transform end,
            Vector3 targetPos,
            Vector3 polePos)
        {
            if (upper == null || lower == null || end == null) return;

            Vector3 a = upper.position;
            Vector3 b = lower.position;
            Vector3 c = end.position;

            float abLen = Vector3.Distance(a, b);
            float bcLen = Vector3.Distance(b, c);
            if (abLen < 0.001f || bcLen < 0.001f) return;

            Vector3 at = targetPos - a;
            float maxReach = (abLen + bcLen) * 0.999f;
            float minReach = Mathf.Abs(abLen - bcLen) + 0.001f;
            float dist = Mathf.Clamp(at.magnitude, minReach, maxReach);
            if (at.sqrMagnitude < 0.00001f) return;

            Vector3 atDir = at.normalized;

            float cosAngleA = Mathf.Clamp(
                (abLen * abLen + dist * dist - bcLen * bcLen) / (2f * abLen * dist),
                -1f, 1f);
            float angleA = Mathf.Acos(cosAngleA);

            Vector3 poleDir = polePos - a;
            Vector3 bendNormal = Vector3.Cross(atDir, poleDir);
            if (bendNormal.sqrMagnitude < 0.0001f)
                bendNormal = Vector3.Cross(atDir, Vector3.up);
            if (bendNormal.sqrMagnitude < 0.0001f)
                bendNormal = Vector3.right;
            bendNormal.Normalize();

            Vector3 bendDir = Vector3.Cross(bendNormal, atDir).normalized;
            Vector3 desiredMidPos = a + (atDir * Mathf.Cos(angleA) + bendDir * Mathf.Sin(angleA)) * abLen;

            Vector3 curUpperDir = (b - a).normalized;
            Vector3 newUpperDir = (desiredMidPos - a).normalized;
            if (curUpperDir.sqrMagnitude > 0.0001f && newUpperDir.sqrMagnitude > 0.0001f)
            {
                upper.rotation = Quaternion.FromToRotation(curUpperDir, newUpperDir) * upper.rotation;
            }

            Vector3 newB = lower.position;
            Vector3 newC = end.position;
            Vector3 curLowerDir = (newC - newB).normalized;
            Vector3 newLowerDir = (targetPos - newB).normalized;
            if (curLowerDir.sqrMagnitude > 0.0001f && newLowerDir.sqrMagnitude > 0.0001f)
            {
                lower.rotation = Quaternion.FromToRotation(curLowerDir, newLowerDir) * lower.rotation;
            }
        }

        private void UpdateEyeBlink(float dt)
        {
            if (_blinkRenderer == null || _blinkIndices.Count == 0) return;

            if (_blinkPhase < 0f)
            {
                _nextBlinkTimer -= dt;
                if (_nextBlinkTimer <= 0f)
                {
                    _blinkPhase = 0f;
                    _nextBlinkTimer = UnityEngine.Random.Range(2.4f, 5.8f);
                }
                return;
            }

            _blinkPhase += dt / 0.16f;
            float weight;
            if (_blinkPhase >= 1f)
            {
                _blinkPhase = -1f;
                weight = 0f;
            }
            else
            {
                weight = Mathf.Sin(_blinkPhase * Mathf.PI) * 100f;
            }

            for (int i = 0; i < _blinkIndices.Count; i++)
                _blinkRenderer.SetBlendShapeWeight(_blinkIndices[i], weight);
        }

        private void SetAvatarRenderersVisible(bool visible)
        {
            for (int i = 0; i < _allRenderers.Count; i++)
            {
                if (_allRenderers[i] != null && _allRenderers[i].enabled != visible)
                    _allRenderers[i].enabled = visible;
            }
        }

        private bool IsFirstPersonCamera(Camera cam)
        {
            if (cam == null) return false;
            // Never hide the head on our dedicated 3D Menu Mirror camera!
            if (cam.name == VrcAvatarMirror.MirrorCameraName) return false;

            // 1. VR HMD main camera
            if (cam == Camera.main || cam.stereoEnabled) return true;

            // 2. Desktop / SmoothCamera / Camera2 First-Person camera (positioned near the player's head!)
            Vector3 headAnchor = _head != null ? _head.position : _lastWorldHeadPos;
            if (Vector3.Distance(cam.transform.position, headAnchor) < 0.45f)
                return true;
            if (Vector3.Distance(cam.transform.position, _lastWorldHeadPos) < 0.45f)
                return true;

            string camName = cam.name ?? "";
            if (camName.IndexOf("SmoothCamera", StringComparison.OrdinalIgnoreCase) >= 0 ||
                camName.IndexOf("FirstPerson", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }

            return false;
        }

        private bool IsVrHmdCamera(Camera cam)
        {
            if (cam == null) return false;
            if (cam.name == VrcAvatarMirror.MirrorCameraName) return false;
            return cam.stereoEnabled || cam == Camera.main;
        }

        private void OnCameraPreCull(Camera cam)
        {
            if (cam == null) return;
            var cfg = PluginConfig.Instance;
            if (cfg == null || !cfg.Enabled) return;

            bool isVrCam = IsVrHmdCamera(cam);
            bool isFpCam = isVrCam || IsFirstPersonCamera(cam);
            if (!isFpCam) return;

            // Completely hide avatar in VR headset when VisibleInVR is disabled (still visible in Camera2 & 3D Mirror!)
            if ((!cfg.VisibleInVR && isVrCam) || !cfg.VisibleInFirstPerson)
            {
                SetAvatarRenderersVisible(false);
                _allHiddenForCamera = true;
                _headHiddenForCamera = true;
                return;
            }

            if (!cfg.HideHeadInFirstPerson) return;

            _headHiddenForCamera = true;

            // 1. Swap shared Body meshes to their clean Headless 1st-person mesh (0% head/snout/inside-of-head!)
            for (int i = 0; i < _fpMeshSwaps.Count; i++)
            {
                var swap = _fpMeshSwaps[i];
                if (swap.renderer != null && swap.headlessMesh != null)
                    swap.renderer.sharedMesh = swap.headlessMesh;
            }

            // 2. Hide all separate head-only renderers (hair, visor, glasses, eyes, eyelashes)
            for (int i = 0; i < _fpHiddenRenderers.Count; i++)
            {
                var r = _fpHiddenRenderers[i];
                if (r == null) continue;
                _fpHiddenRenderersSavedEnabled[i] = r.enabled;
                r.enabled = false;
            }

            // 3. Fallback bone collapse only if no headless mesh could be built (e.g. non-readable mesh)
            if (_fpMeshSwaps.Count == 0)
            {
                for (int i = 0; i < _fpHiddenBones.Count; i++)
                {
                    var b = _fpHiddenBones[i];
                    if (b == null) continue;
                    _fpHiddenBonesSavedScales[i] = b.localScale;
                    b.localScale = Vector3.zero;
                }
            }
        }

        private void OnCameraPostRender(Camera cam)
        {
            if (!_headHiddenForCamera) return;
            RestoreHeadAfterCamera();
        }

        private void RestoreHeadAfterCamera()
        {
            if (!_headHiddenForCamera) return;
            _headHiddenForCamera = false;

            if (_allHiddenForCamera)
            {
                _allHiddenForCamera = false;
                var cfg = PluginConfig.Instance;
                if (cfg == null || cfg.Enabled)
                    SetAvatarRenderersVisible(true);
                return;
            }

            for (int i = 0; i < _fpMeshSwaps.Count; i++)
            {
                var swap = _fpMeshSwaps[i];
                if (swap.renderer != null && swap.fullMesh != null)
                    swap.renderer.sharedMesh = swap.fullMesh;
            }

            if (_fpMeshSwaps.Count == 0)
            {
                for (int i = 0; i < _fpHiddenBones.Count; i++)
                {
                    if (_fpHiddenBones[i] != null)
                        _fpHiddenBones[i].localScale = _fpHiddenBonesSavedScales[i];
                }
            }

            for (int i = 0; i < _fpHiddenRenderers.Count; i++)
            {
                if (_fpHiddenRenderers[i] != null)
                    _fpHiddenRenderers[i].enabled = _fpHiddenRenderersSavedEnabled[i];
            }
        }
    }
}
