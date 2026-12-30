using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR;
using VRC2BeatSaber.Configuration;
using VRC2BeatSaber.Localization;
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
        private readonly List<(Transform tf, Vector3 pos, Quaternion rot)> _rootChildrenInitial = new List<(Transform, Vector3, Quaternion)>();
        private bool _hasCapturedInitialChildren;
        private Quaternion _leftHandRestOffset = Quaternion.identity;
        private Quaternion _rightHandRestOffset = Quaternion.identity;
        private Vector3 _leftPalmCenterLocal = new Vector3(0f, 0.055f, 0f);
        private Vector3 _rightPalmCenterLocal = new Vector3(0f, 0.055f, 0f);
        private float _leftWristToPalmDist = 0.06f;
        private float _rightWristToPalmDist = 0.06f;
        private Quaternion _headRestOffset = Quaternion.identity;
        private Quaternion _neckRestOffset = Quaternion.identity;
        private Quaternion _hipsRestOffset = Quaternion.identity;
        private Quaternion _chestRestOffset = Quaternion.identity;
        private Quaternion _leftFootRestOffset = Quaternion.identity;
        private Quaternion _rightFootRestOffset = Quaternion.identity;
        private Vector3 _headToViewLocal;

        // Segment-scale-compensated arm rigs (axial length stretch with ZERO arm thickening and ZERO elbow/wrist shear!)
        private struct ArmScaleRig
        {
            public bool initialized;
            public Transform upperArm;
            public Transform lowerArm;
            public Transform hand;
            public Transform lowerPivot;
            public Transform handPivot;
            public Vector3 upperRestScale;
            public Vector3 lowerRestScale;
            public Vector3 handRestScale;
            public Vector3 upperAxisLocal;
            public Vector3 lowerAxisLocal;
            public Vector3 lowerRestLocalPos;
            public Vector3 handRestLocalPos;
        }

        private ArmScaleRig _leftArmRig;
        private ArmScaleRig _rightArmRig;

        // Finger grip curl data (rig-agnostic local curl axes, 0 GC per frame!)
        private enum FingerGroup : byte
        {
            Thumb = 0,
            Index = 1,
            Middle = 2,
            Ring = 3,
            Little = 4
        }

        private struct FingerBoneData
        {
            public Transform bone;
            public Quaternion restLocalRot;
            public Vector3 curlAxisLocal;
            public float maxCurlDegrees;
            public FingerGroup group;
        }

        private readonly List<FingerBoneData> _leftFingers = new List<FingerBoneData>();
        private readonly List<FingerBoneData> _rightFingers = new List<FingerBoneData>();
        private static readonly InputFeatureUsage<bool> TriggerTouchUsage = new InputFeatureUsage<bool>("TriggerTouch");
        private float _capLThumb, _capLIndex, _capLGrip;
        private float _capRThumb, _capRIndex, _capRGrip;
        private readonly HashSet<Renderer> _hiddenClothingRenderers = new HashSet<Renderer>();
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
        private readonly List<Color> _materialBaseColors = new List<Color>();
        // Beat Saber / Camera2 / CustomAvatars standard visibility layers (zero hard dependency on Camera2.dll!)
        // Camera2 sets bit 10 (Avatar) + bit 3 (ThirdPerson) or bit 6 (FirstPerson) per camera based on Visible Objects -> Avatar.
        public const int AvatarLayer = 10;
        public const int ThirdPersonAvatarLayer = 3;
        public const int FirstPersonAvatarLayer = 6;
        public const int AvatarLayerMask = 1 << AvatarLayer;
        public const int ThirdPersonAvatarMask = 1 << ThirdPersonAvatarLayer;
        public const int FirstPersonAvatarMask = 1 << FirstPersonAvatarLayer;

        public enum CameraAvatarRenderMode
        {
            Skip = 0,
            ThirdPerson = 1,
            FirstPerson = 2
        }

        private readonly Dictionary<int, byte> _cameraKindCache = new Dictionary<int, byte>(); // 1=mirror, 2=SmoothCamera, 3=generic/Cam2, 4=namedFP
        private bool _renderersVisible = true;
        private bool _headHiddenForCamera;
        private bool _allHiddenForCamera;
        private Camera _savedMaskCamera;
        private int _savedCameraCullingMask;
        private Vector3 _lastWorldHeadPos = new Vector3(0f, 1.65f, 0f);

        // External tracking sources (uses real Beat Saber SaberManager handles in gameplay!)
        private PlayerTransforms _playerTransforms;
        private SaberManager _saberManager;
        private Transform _menuHead;
        private Transform _menuLeftHand;
        private Transform _menuRightHand;

        // Opt-in Full-Body Tracking (FBT) manager (0 overhead when EnableFullBodyTracking == false!)
        private readonly FullBodyTrackerManager _fbt = new FullBodyTrackerManager();

        // Live tracking measurements (exposed for Calibration GUI!)
        public float LiveHeadHeight { get; private set; } = 1.65f;
        public float LiveHandDistance { get; private set; } = 0.70f;
        public float AppliedScale { get; private set; } = 1.0f;
        public bool IsFpfcOrIdleHands { get; private set; }
        public int ActiveFbtTrackerCount => _fbt.ActiveTrackerCount;
        public string ActiveFbtSummary => _fbt.ActiveRolesSummary;
        public bool HasFbtCalibratedOffsets => _fbt.HasCalibratedOffsets;
        public bool IsCalibrationCountdownRunning { get; private set; }
        public string CalibrationStatusMessage { get; private set; } = "Clique sur Calibrer T-Pose (4s) : debout, bras écartés, tête au milieu.";
        public string FbtStatusMessage { get; private set; } = "Tiens-toi droit face à l'avant puis clique sur Calibrer Trackers (3s).";
        public float AvatarReferenceEyeHeight => _avatarEyeHeight;
        public float AvatarReferenceArmSpan => _avatarArmSpan;

        private bool _fbtSmoothInit;
        private Vector3 _smoothWaistPos, _smoothLeftFootPos, _smoothRightFootPos;
        private Quaternion _smoothWaistRot = Quaternion.identity;
        private Quaternion _smoothLeftFootRot = Quaternion.identity;
        private Quaternion _smoothRightFootRot = Quaternion.identity;

        public void ResetFullBodyTracking()
        {
            _fbtSmoothInit = false;
            _fbt.ResetAssignmentsAndOffsets();
            var cfg = PluginConfig.Instance;
            _fbt.EnsureBackendState(
                cfg != null && cfg.EnableFullBodyTracking,
                cfg?.FbtTrackingSource ?? "Auto",
                cfg?.FbtOscPort ?? OscFullBodyReceiver.DefaultOscPort);
            FbtStatusMessage = "Trackers réinitialisés. Tiens-toi droit puis calibre.";
        }

        public void StartFbtCalibrationCountdown()
        {
            if (IsCalibrationCountdownRunning) return;
            _calibrationCoroutine = StartCoroutine(CalibrateFbtCoroutine());
        }

        private System.Collections.IEnumerator CalibrateFbtCoroutine()
        {
            IsCalibrationCountdownRunning = true;
            var cfg = PluginConfig.Instance;
            if (cfg != null && !cfg.EnableFullBodyTracking)
            {
                cfg.EnableFullBodyTracking = true;
                cfg.Changed();
            }

            for (int sec = 3; sec >= 1; sec--)
            {
                FbtStatusMessage = $"Calibration Trackers dans {sec}s... Tiens-toi droit face à l'avant !";
                yield return new WaitForSeconds(1f);
            }

            int calibrated = 0;
            if (TryGetTrackingPose(out Vector3 fbtHPos, out Quaternion fbtHRot, out _, out _, out _, out _, out _))
            {
                Vector3 fbtFwd = fbtHRot * Vector3.forward;
                fbtFwd.y = 0f;
                fbtFwd = fbtFwd.sqrMagnitude > 0.001f ? fbtFwd.normalized : Vector3.forward;
                Quaternion standYaw = Quaternion.LookRotation(fbtFwd, Vector3.up);
                float scale = ComputeTargetScale(cfg);
                float wFloor = cfg != null ? cfg.FloorOffset : 0f;
                Vector3 standRoot = new Vector3(fbtHPos.x, wFloor, fbtHPos.z);
                Vector3 idealHip = new Vector3(standRoot.x, wFloor + _avatarHipHeight * scale, standRoot.z);
                Vector3 idealL = new Vector3(standRoot.x, wFloor + _leftFootRestY * scale, standRoot.z) + standYaw * new Vector3(_leftFootRestX * scale, 0f, 0f);
                Vector3 idealR = new Vector3(standRoot.x, wFloor + _rightFootRestY * scale, standRoot.z) + standYaw * new Vector3(_rightFootRestX * scale, 0f, 0f);
                calibrated = _fbt.CalibrateFromCurrentStandingPose(
                    fbtHPos, fbtHRot, standYaw, idealHip, idealL, idealR,
                    cfg?.FbtTrackingSource ?? "Auto",
                    cfg?.FbtOscPort ?? OscFullBodyReceiver.DefaultOscPort);
                _fbtSmoothInit = false;
            }

            FbtStatusMessage = calibrated > 0
                ? $"Trackers calibrés : {calibrated} tracker(s) actif(s) [{_fbt.ActiveRolesSummary}]"
                : "Aucun tracker détecté. Vérifie SteamVR / OpenXR / OSC et réessaie.";
            IsCalibrationCountdownRunning = false;
            _calibrationCoroutine = null;
        }

        private Coroutine _calibrationCoroutine;

        // Smooth pelvis yaw & 0-GC procedural walk / stepping state
        private float _smoothedBodyYaw;
        private bool _yawInitialized;
        private bool _walkInitialized;
        private Vector3 _prevRootPos;
        private Vector3 _smoothedRootVel;
        private Vector3 _leftFootWorldPos, _rightFootWorldPos;
        private float _leftFootYaw, _rightFootYaw;
        private bool _leftStepping, _rightStepping;
        private float _leftStepT, _rightStepT;
        private Vector3 _leftStepStart, _leftStepEnd;
        private Vector3 _rightStepStart, _rightStepEnd;
        private float _leftStepStartYaw, _leftStepEndYaw;
        private float _rightStepStartYaw, _rightStepEndYaw;
        private bool _lastSteppedLeft;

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
            CaptureInitialRootChildren();
            ApplyAvatarOrientation(PluginConfig.Instance?.AvatarYawOffset ?? 0f, recaptureRest: false);
            CaptureRestPose(manifest);
            SetupFirstPersonTargets(manifest);
            SetupBlinkTargets(manifest);
            CacheRenderersAndMaterials();
            ApplyVisualSettings();
            ApplyQualitySettings();
        }

        private void CaptureInitialRootChildren()
        {
            if (_hasCapturedInitialChildren) return;
            _rootChildrenInitial.Clear();
            for (int i = 0; i < transform.childCount; i++)
            {
                Transform c = transform.GetChild(i);
                _rootChildrenInitial.Add((c, c.localPosition, c.localRotation));
            }
            _hasCapturedInitialChildren = true;
        }

        public void ApplyAvatarOrientation(float yawDegrees, bool recaptureRest = true)
        {
            if (!_hasCapturedInitialChildren) return;

            if (recaptureRest)
            {
                foreach (var kv in _restLocalRots)
                {
                    if (kv.Key != null) kv.Key.localRotation = kv.Value;
                }
            }

            Quaternion q = Quaternion.Euler(0f, yawDegrees, 0f);
            for (int i = 0; i < _rootChildrenInitial.Count; i++)
            {
                var entry = _rootChildrenInitial[i];
                if (entry.tf == null) continue;
                entry.tf.localPosition = q * entry.pos;
                entry.tf.localRotation = q * entry.rot;
            }

            if (recaptureRest && _manifest != null)
            {
                Vector3 savedPos = transform.position;
                Quaternion savedRot = transform.rotation;
                transform.position = Vector3.zero;
                transform.rotation = Quaternion.identity;
                CaptureRestPose(_manifest);
                transform.position = savedPos;
                transform.rotation = savedRot;
            }
        }

        private bool _usingSrp;

        private void OnEnable()
        {
            _usingSrp = GraphicsSettings.currentRenderPipeline != null;
            if (_usingSrp)
            {
                RenderPipelineManager.beginCameraRendering += OnSrpBeginCameraRendering;
                RenderPipelineManager.endCameraRendering += OnSrpEndCameraRendering;
            }
            else
            {
                Camera.onPreCull += OnCameraPreCull;
                Camera.onPostRender += OnCameraPostRender;
            }
        }

        private void OnDisable()
        {
            if (_usingSrp)
            {
                RenderPipelineManager.beginCameraRendering -= OnSrpBeginCameraRendering;
                RenderPipelineManager.endCameraRendering -= OnSrpEndCameraRendering;
            }
            else
            {
                Camera.onPreCull -= OnCameraPreCull;
                Camera.onPostRender -= OnCameraPostRender;
            }
            RestoreHeadAfterCamera();
        }

        private void OnSrpBeginCameraRendering(ScriptableRenderContext context, Camera cam)
        {
            OnCameraPreCull(cam);
        }

        private void OnSrpEndCameraRendering(ScriptableRenderContext context, Camera cam)
        {
            OnCameraPostRender(cam);
        }

        private void OnDestroy()
        {
            _fbt.Dispose();
            RestoreHeadAfterCamera();
            for (int i = 0; i < _fpMeshSwaps.Count; i++)
            {
                if (_fpMeshSwaps[i].headlessMesh != null)
                    UnityEngine.Object.Destroy(_fpMeshSwaps[i].headlessMesh);
            }
            _fpMeshSwaps.Clear();
        }

        public void BindGameplay(PlayerTransforms playerTransforms, SaberManager saberManager = null)
        {
            _playerTransforms = playerTransforms;
            _saberManager = saberManager;
            _menuHead = null;
            _menuLeftHand = null;
            _menuRightHand = null;
        }

        public void BindMenu(Transform head, Transform leftHand, Transform rightHand)
        {
            _playerTransforms = null;
            _saberManager = null;
            _menuHead = head;
            _menuLeftHand = leftHand;
            _menuRightHand = rightHand;
        }

        public void ClearBindings()
        {
            _playerTransforms = null;
            _saberManager = null;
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
                CalibrationStatusMessage = ModLocalization.Fmt("cal_countdown", secCeil);
                yield return new WaitForSecondsRealtime(0.1f);
                remaining -= 0.1f;
            }

            // Sample 8 frames (0.4s) to average out minor VR tracking jitter
            // and strictly verify BOTH left and right saber tracking throughout the measurement!
            float sumHeight = 0f;
            float sumSpan = 0f;
            float sumHeadForwardFromArms = 0f;
            int samples = 0;
            int validHandSamples = 0;
            int leftLostCount = 0;
            int rightLostCount = 0;

            for (int i = 0; i < 8; i++)
            {
                if (TryGetTrackingPose(out Vector3 hPos, out Quaternion hRot,
                                       out Vector3 lPos, out Quaternion lRot, out Vector3 rPos, out Quaternion rRot, out bool tracked))
                {
                    sumHeight += hPos.y;
                    samples++;

                    bool leftOk = IsSingleHandTracked(hPos, lPos, XRNode.LeftHand);
                    bool rightOk = IsSingleHandTracked(hPos, rPos, XRNode.RightHand);

                    if (!leftOk) leftLostCount++;
                    if (!rightOk) rightLostCount++;

                    if (tracked && leftOk && rightOk)
                    {
                        // Measure between true saber HANDLE CENTERS (not the emitters, which overshoot +6.8cm
                        // on each side when both sabers point 180° opposite in T-Pose!)
                        Vector3 lHandle = lPos + lRot * new Vector3(0f, 0f, -0.068f);
                        Vector3 rHandle = rPos + rRot * new Vector3(0f, 0f, -0.068f);
                        float directSpan = Vector3.Distance(lHandle, rHandle);
                        if (directSpan >= 0.55f && directSpan <= 2.5f)
                        {
                            // Measure arm span centered around the head (left-to-head + head-to-right horizontal)
                            Vector3 midArms = (lHandle + rHandle) * 0.5f;
                            Vector3 headFwd = hRot * Vector3.forward;
                            headFwd.y = 0f;
                            headFwd = headFwd.sqrMagnitude > 0.001f ? headFwd.normalized : Vector3.forward;

                            // Project hands onto the left-right line passing through the head
                            Vector3 headRight = Vector3.Cross(Vector3.up, headFwd).normalized;
                            float leftReach = Mathf.Abs(Vector3.Dot(lHandle - hPos, headRight));
                            float rightReach = Mathf.Abs(Vector3.Dot(rHandle - hPos, headRight));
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

            // Abort calibration with explicit localized error if left and/or right saber lost tracking!
            bool leftLost = leftLostCount >= 2;
            bool rightLost = rightLostCount >= 2;
            if (leftLost || rightLost)
            {
                string lostLabel = (leftLost && rightLost)
                    ? ModLocalization.T("cal_lost_both")
                    : (leftLost ? ModLocalization.T("cal_lost_left") : ModLocalization.T("cal_lost_right"));
                CalibrationStatusMessage = ModLocalization.Fmt("cal_lost_error", lostLabel);
                Plugin.Log?.Warn(CalibrationStatusMessage);
                IsCalibrationCountdownRunning = false;
                _calibrationCoroutine = null;
                yield break;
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

            // Scale proportionally from arm span ONLY (never force avatar eyes to IRL eye height!)
            float avatarPalmSpan = Mathf.Max(0.5f, _avatarArmSpan + _leftWristToPalmDist + _rightWristToPalmDist);
            float bodyScale = 1.0f;

            if (validHandSamples >= 4)
            {
                float avgSpan = sumSpan / validHandSamples;
                float avgHeadFwd = sumHeadForwardFromArms / validHandSamples;

                cfg.CalibratedPlayerArmSpan = avgSpan;
                cfg.CalibrationMode = "Auto";
                cfg.ArmScaleMultiplier = 1.0f;
                bodyScale = Mathf.Clamp(avgSpan / avatarPalmSpan, 0.5f, 2.0f);

                // Keep head naturally centered between both arms (clamped so body never drifts far from HMD)
                cfg.HeadZOffset = Mathf.Clamp(-avgHeadFwd * 0.5f, -0.10f, 0.06f);

                cfg.Changed();

                int calibratedFbt = 0;
                if (cfg.EnableFullBodyTracking && TryGetTrackingPose(out Vector3 fbtHPos, out Quaternion fbtHRot, out _, out _, out _, out _, out _))
                {
                    Vector3 fbtFwd = fbtHRot * Vector3.forward;
                    fbtFwd.y = 0f;
                    fbtFwd = fbtFwd.sqrMagnitude > 0.001f ? fbtFwd.normalized : Vector3.forward;
                    Quaternion standYaw = Quaternion.LookRotation(fbtFwd, Vector3.up);
                    float wFloor = cfg.FloorOffset;
                    Vector3 standRoot = new Vector3(fbtHPos.x, wFloor, fbtHPos.z);
                    Vector3 idealHip = new Vector3(standRoot.x, wFloor + _avatarHipHeight * bodyScale, standRoot.z);
                    Vector3 idealL = new Vector3(standRoot.x, wFloor + _leftFootRestY * bodyScale, standRoot.z) + standYaw * new Vector3(_leftFootRestX * bodyScale, 0f, 0f);
                    Vector3 idealR = new Vector3(standRoot.x, wFloor + _rightFootRestY * bodyScale, standRoot.z) + standYaw * new Vector3(_rightFootRestX * bodyScale, 0f, 0f);
                    calibratedFbt = _fbt.CalibrateFromCurrentStandingPose(
                        fbtHPos, fbtHRot, standYaw, idealHip, idealL, idealR,
                        cfg.FbtTrackingSource, cfg.FbtOscPort);
                }

                string okMsg = ModLocalization.Fmt("cal_ok", cfg.CalibratedPlayerHeight, bodyScale, cfg.ArmScaleMultiplier);
                if (cfg.EnableFullBodyTracking)
                {
                    okMsg += calibratedFbt > 0
                        ? $"  |  FBT: {calibratedFbt} tracker(s) OK"
                        : "  |  FBT: 0 tracker";
                }
                CalibrationStatusMessage = okMsg;
            }
            else
            {
                CalibrationStatusMessage = ModLocalization.T("cal_spread_error");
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
            cfg.CalibrationMode = "Auto";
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
            _fbt.ResetAssignmentsAndOffsets();
            CalibrationStatusMessage = ModLocalization.T("cal_reset");
        }

        public void ApplyVisualSettings()
        {
            var cfg = PluginConfig.Instance;
            if (cfg == null) return;

            float brightness = Mathf.Clamp(cfg.AvatarBrightness, 0.25f, 2.0f);
            float bloom = Mathf.Clamp01(cfg.AvatarBloom);

            for (int i = 0; i < _allMaterials.Count; i++)
            {
                var mat = _allMaterials[i];
                if (mat == null) continue;
                if (mat.HasProperty(BrightnessId))
                {
                    mat.SetFloat(BrightnessId, brightness);
                }
                else if (mat.shader != null && i < _materialBaseColors.Count)
                {
                    string sn = mat.shader.name ?? string.Empty;
                    if (sn.Equals("Universal Render Pipeline/Unlit", StringComparison.OrdinalIgnoreCase)
                        || sn.Equals("Unlit/Color", StringComparison.OrdinalIgnoreCase)
                        || sn.Equals("Sprites/Default", StringComparison.OrdinalIgnoreCase))
                    {
                        Color bc = _materialBaseColors[i];
                        Color scaled = new Color(
                            Mathf.Clamp(bc.r * brightness, 0f, 2f),
                            Mathf.Clamp(bc.g * brightness, 0f, 2f),
                            Mathf.Clamp(bc.b * brightness, 0f, 2f),
                            bc.a);
                        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", scaled);
                        if (mat.HasProperty("_Color")) mat.SetColor("_Color", scaled);
                    }
                }
                if (mat.HasProperty(BloomAlphaId))
                    mat.SetFloat(BloomAlphaId, bloom);
            }
        }

        /// <summary>
        /// Applies live in-game avatar rendering quality (skinning bone quality + texture sharpness/aniso)
        /// without requiring any avatar reload.
        /// </summary>
        public void ApplyQualitySettings()
        {
            string q = (PluginConfig.Instance?.AvatarQuality ?? "Haute").Trim();
            SkinQuality skinQuality;
            int aniso;
            float mipBias;

            if (q.Equals("Basse", StringComparison.OrdinalIgnoreCase))
            {
                skinQuality = SkinQuality.Bone2;
                aniso = 1;
                mipBias = 0.5f;
            }
            else if (q.Equals("Moyenne", StringComparison.OrdinalIgnoreCase))
            {
                skinQuality = SkinQuality.Bone2;
                aniso = 4;
                mipBias = 0f;
            }
            else if (q.Equals("Ultra", StringComparison.OrdinalIgnoreCase))
            {
                skinQuality = SkinQuality.Bone4;
                aniso = 16;
                mipBias = -0.6f;
            }
            else // "Haute"
            {
                skinQuality = SkinQuality.Bone4;
                aniso = 8;
                mipBias = -0.35f;
            }

            for (int i = 0; i < _allRenderers.Count; i++)
            {
                if (_allRenderers[i] is SkinnedMeshRenderer smr)
                    smr.quality = skinQuality;
            }

            var seenTex = new HashSet<Texture>();
            for (int i = 0; i < _allMaterials.Count; i++)
            {
                var mat = _allMaterials[i];
                if (mat == null) continue;
                Texture mainTex = mat.mainTexture;
                if (mainTex != null && seenTex.Add(mainTex))
                {
                    mainTex.anisoLevel = aniso;
                    mainTex.mipMapBias = mipBias;
                }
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

            // 1. Compute exact lowest sole Y in local avatar space FIRST so all heights are relative to soles!
            float minLocalY = float.MaxValue;
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                if (r == null || !r.enabled) continue;
                Vector3 localMin = transform.InverseTransformPoint(r.bounds.min);
                if (localMin.y < minLocalY) minLocalY = localMin.y;
            }
            _avatarLowestFootY = (minLocalY < 0.5f && minLocalY > -0.5f) ? minLocalY : 0f;

            // 2. Measure TRUE standing eye height directly from the live skeleton (Eyes / Head) so an outdated
            //    or default manifest.eyeHeight (1.55m) NEVER causes a standing player to crouch/squat!
            Transform leftEyeTr = !string.IsNullOrEmpty(manifest.bones?.leftEye) ? transform.Find(manifest.bones.leftEye) : null;
            Transform rightEyeTr = !string.IsNullOrEmpty(manifest.bones?.rightEye) ? transform.Find(manifest.bones.rightEye) : null;

            Vector3 trueViewLocal = manifest.viewPosition.ToVector3();
            bool measuredFromRig = false;
            if (leftEyeTr != null && rightEyeTr != null)
            {
                Vector3 midEyeLocal = transform.InverseTransformPoint((leftEyeTr.position + rightEyeTr.position) * 0.5f);
                if (midEyeLocal.y > 0.4f)
                {
                    trueViewLocal = midEyeLocal;
                    measuredFromRig = true;
                }
            }
            if (!measuredFromRig && _head != null)
            {
                Vector3 headLocal = transform.InverseTransformPoint(_head.position);
                if (headLocal.y > 0.4f)
                {
                    // Only trust manifest.viewPosition if it actually sits near the live Head bone
                    if (Mathf.Abs(trueViewLocal.y - headLocal.y) > 0.22f)
                    {
                        trueViewLocal = new Vector3(headLocal.x, headLocal.y + 0.085f, headLocal.z + 0.075f);
                    }
                    measuredFromRig = true;
                }
            }

            float rawEyeHeight = measuredFromRig
                ? (trueViewLocal.y - _avatarLowestFootY)
                : (manifest.eyeHeight > 0.2f ? manifest.eyeHeight : trueViewLocal.y);
            _avatarEyeHeight = Mathf.Max(0.5f, rawEyeHeight);

            _avatarArmSpan = Mathf.Max(0.6f, manifest.armSpan > 0.4f ? manifest.armSpan : _avatarEyeHeight);
            if (_leftHand != null && _rightHand != null)
            {
                float measured = Vector3.Distance(_leftHand.position, _rightHand.position);
                if (measured > 0.5f) _avatarArmSpan = measured;
            }

            if (_hips != null)
            {
                _avatarHipHeight = Mathf.Max(0.25f, transform.InverseTransformPoint(_hips.position).y - _avatarLowestFootY);
                _hipsRestOffset = Quaternion.Inverse(transform.rotation) * _hips.rotation;
            }
            if (_upperChest != null)
            {
                _chestRestOffset = Quaternion.Inverse(transform.rotation) * _upperChest.rotation;
            }
            else if (_chest != null)
            {
                _chestRestOffset = Quaternion.Inverse(transform.rotation) * _chest.rotation;
            }

            if (_head != null)
            {
                Vector3 viewWorld = transform.TransformPoint(trueViewLocal);
                _headToViewLocal = _head.InverseTransformPoint(viewWorld);
                _headRestOffset = Quaternion.Inverse(transform.rotation) * _head.rotation;
            }
            if (_neck != null)
            {
                _neckRestOffset = Quaternion.Inverse(transform.rotation) * _neck.rotation;
            }

            // Rig-agnostic T-pose sword/saber hand grip & finger curl setup (Media 2 / Media 3 grip!):
            // Closed fist wraps cleanly around the cylindrical Beat Saber handle with thumb/index at emitter.
            SetupHandAndFingers(_leftHand, _leftLowerArm, true, out _leftHandRestOffset, out _leftPalmCenterLocal, out _leftWristToPalmDist, _leftFingers);
            SetupHandAndFingers(_rightHand, _rightLowerArm, false, out _rightHandRestOffset, out _rightPalmCenterLocal, out _rightWristToPalmDist, _rightFingers);

            if (_leftFoot != null)
            {
                Vector3 lp = transform.InverseTransformPoint(_leftFoot.position);
                _leftFootRestX = lp.x;
                _leftFootRestY = Mathf.Max(0.02f, lp.y - _avatarLowestFootY);
                _leftFootRestOffset = Quaternion.Inverse(transform.rotation) * _leftFoot.rotation;
            }
            if (_rightFoot != null)
            {
                Vector3 rp = transform.InverseTransformPoint(_rightFoot.position);
                _rightFootRestX = rp.x;
                _rightFootRestY = Mathf.Max(0.02f, rp.y - _avatarLowestFootY);
                _rightFootRestOffset = Quaternion.Inverse(transform.rotation) * _rightFoot.rotation;
            }

            // Setup segment-scale-compensated arm pivots AFTER capturing all rest metrics & finger axes
            _leftArmRig = SetupArmScaleRig(_leftUpperArm, _leftLowerArm, _leftHand, "L");
            _rightArmRig = SetupArmScaleRig(_rightUpperArm, _rightLowerArm, _rightHand, "R");
        }

        private ArmScaleRig SetupArmScaleRig(Transform upper, Transform lower, Transform hand, string sideLabel)
        {
            var rig = new ArmScaleRig();
            if (upper == null || lower == null || hand == null || upper.parent == null)
                return rig;

            Vector3 upperRestScale = upper.localScale;
            Vector3 lowerRestScale = lower.localScale;
            Vector3 handRestScale = hand.localScale;

            Vector3 lowerRestLocalPos = upper.InverseTransformPoint(lower.position);
            Vector3 handRestLocalPos = lower.InverseTransformPoint(hand.position);
            if (lowerRestLocalPos.sqrMagnitude < 0.000001f || handRestLocalPos.sqrMagnitude < 0.000001f)
                return rig;

            Quaternion lowerRestRelToUpper = Quaternion.Inverse(upper.rotation) * lower.rotation;
            Quaternion handRestRelToLower = Quaternion.Inverse(lower.rotation) * hand.rotation;

            Transform sharedParent = upper.parent;

            var lowerPivotGo = new GameObject($"[VRC2BS_ArmPivot_{sideLabel}_Lower]");
            Transform lowerPivot = lowerPivotGo.transform;
            lowerPivot.SetParent(sharedParent, false);
            lowerPivot.position = lower.position;
            lowerPivot.rotation = upper.rotation;
            lowerPivot.localScale = upperRestScale;

            lower.SetParent(lowerPivot, false);
            lower.localPosition = Vector3.zero;
            lower.localRotation = lowerRestRelToUpper;
            lower.localScale = lowerRestScale;
            _restLocalRots[lower] = lowerRestRelToUpper;

            var handPivotGo = new GameObject($"[VRC2BS_ArmPivot_{sideLabel}_Hand]");
            Transform handPivot = handPivotGo.transform;
            handPivot.SetParent(sharedParent, false);
            handPivot.position = hand.position;
            handPivot.rotation = lower.rotation;
            handPivot.localScale = Vector3.Scale(upperRestScale, lowerRestScale);

            hand.SetParent(handPivot, false);
            hand.localPosition = Vector3.zero;
            hand.localRotation = handRestRelToLower;
            hand.localScale = handRestScale;
            _restLocalRots[hand] = handRestRelToLower;

            rig.initialized = true;
            rig.upperArm = upper;
            rig.lowerArm = lower;
            rig.hand = hand;
            rig.lowerPivot = lowerPivot;
            rig.handPivot = handPivot;
            rig.upperRestScale = upperRestScale;
            rig.lowerRestScale = lowerRestScale;
            rig.handRestScale = handRestScale;
            rig.upperAxisLocal = lowerRestLocalPos.normalized;
            rig.lowerAxisLocal = handRestLocalPos.normalized;
            rig.lowerRestLocalPos = lowerRestLocalPos;
            rig.handRestLocalPos = handRestLocalPos;
            return rig;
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
                            bool isBodyMeshName = lower.Contains("body") || lower.Contains("corps") || lower.Contains("fur") || lower.Contains("skin");
                            int bodyVertCount = weights.Length - headVertCount;
                            if (headRatio >= 0.92f && (!isBodyMeshName || bodyVertCount < 64))
                            {
                                // Truly head-only mesh (hair, glasses, eyes, lashes) -> hide entire renderer
                                AddHiddenRenderer(r);
                            }
                            else if (headVertCount > 0 && bodyVertCount > 0)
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
            _materialBaseColors.Clear();
            var matSet = new HashSet<Material>();
            float initBright = Mathf.Clamp(PluginConfig.Instance?.AvatarBrightness ?? 1.0f, 0.25f, 2.0f);

            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                if (r.gameObject.layer != AvatarLayer)
                    r.gameObject.layer = AvatarLayer;
                _allRenderers.Add(r);
                foreach (var m in r.materials)
                {
                    if (m != null && matSet.Add(m))
                    {
                        _allMaterials.Add(m);
                        Color c = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor")
                            : (m.HasProperty("_Color") ? m.GetColor("_Color") : Color.white);
                        // Un-apply initial brightness applied during URP migration so live slider scales cleanly
                        if (!m.HasProperty(BrightnessId) && initBright > 0.01f)
                            c = new Color(c.r / initBright, c.g / initBright, c.b / initBright, c.a);
                        _materialBaseColors.Add(c);
                    }
                }
            }
        }

        private void LateUpdate()
        {
            var cfg = PluginConfig.Instance;
            bool inMenu = _playerTransforms == null;
            bool disabledForFpfc = cfg != null && cfg.DisableInFpfc && Integration.CameraFixController.IsFpfcModeActive();
            bool shouldShow = !disabledForFpfc && (cfg == null || (cfg.Enabled && (!inMenu || cfg.ShowInMenu)));

            SetAvatarRenderersVisible(shouldShow);
            if (!shouldShow) return;

            if (!TryGetTrackingPose(out Vector3 headPos, out Quaternion headRot,
                                    out Vector3 leftPos, out Quaternion leftRot,
                                    out Vector3 rightPos, out Quaternion rightRot,
                                    out bool handsTracked))
            {
                return;
            }

            if (cfg != null && cfg.SwapHandControllers)
            {
                (leftPos, rightPos) = (rightPos, leftPos);
                (leftRot, rightRot) = (rightRot, leftRot);
            }

            LiveHeadHeight = headPos.y;
            LiveHandDistance = handsTracked ? Vector3.Distance(leftPos, rightPos) : 0f;
            IsFpfcOrIdleHands = !handsTracked;

            // 1. Scale calibration (Height vs ArmSpan vs Manual) + Automatic Floor Leveling!
            float scale = ComputeTargetScale(cfg);
            AppliedScale = scale;
            transform.localScale = Vector3.one * scale;

            // Beat Saber world floor is y = 0 + FloorOffset; shift avatar root by -_avatarLowestFootY * scale
            // so the soles sit flush on worldFloorY (and all sole-relative bone heights align with 0 double-counting!).
            float worldFloorY = cfg != null ? cfg.FloorOffset : 0f;
            float rootY = worldFloorY - _avatarLowestFootY * scale;

            // 2. Natural VRChat-style head rotation freedom (55° free yaw deadzone before body follows!)
            Vector3 headFwd = headRot * Vector3.forward;
            headFwd.y = 0f;
            if (headFwd.sqrMagnitude < 0.001f) headFwd = Vector3.forward;
            headFwd.Normalize();

            float targetYaw = Mathf.Atan2(headFwd.x, headFwd.z) * Mathf.Rad2Deg;
            float dtFrame = Mathf.Clamp(Time.deltaTime, 0.001f, 0.05f);
            if (!_yawInitialized)
            {
                _smoothedBodyYaw = targetYaw;
                _yawInitialized = true;
            }
            else
            {
                const float freeHeadYawDeadzone = 55f;
                float yawDiff = Mathf.DeltaAngle(_smoothedBodyYaw, targetYaw);
                float absYaw = Mathf.Abs(yawDiff);

                if (absYaw > freeHeadYawDeadzone)
                {
                    // Pull body smoothly only for the excess beyond the 55° free head-turn zone
                    float desiredBodyYaw = targetYaw - Mathf.Sign(yawDiff) * freeHeadYawDeadzone;
                    float followSpeed = absYaw > 85f ? 10f : 6.5f;
                    _smoothedBodyYaw = Mathf.LerpAngle(_smoothedBodyYaw, desiredBodyYaw, 1f - Mathf.Exp(-followSpeed * dtFrame));
                }
                else if (_smoothedRootVel.sqrMagnitude > 0.12f)
                {
                    // While actively walking, gently align body toward gaze direction
                    _smoothedBodyYaw = Mathf.LerpAngle(_smoothedBodyYaw, targetYaw, 1f - Mathf.Exp(-2.2f * dtFrame));
                }
            }

            Quaternion bodyYawRot = Quaternion.Euler(0f, _smoothedBodyYaw, 0f);

            // 3. Position avatar root on the floor beneath the player's head
            _lastWorldHeadPos = headPos;
            float refEyeH = cfg != null ? Mathf.Max(0.8f, cfg.CalibratedPlayerHeight) : 1.65f;
            float headZ = cfg != null ? cfg.HeadZOffset : -0.04f;
            Vector3 viewOffsetWorld = headRot * (_headToViewLocal * scale) - (bodyYawRot * Vector3.forward) * headZ;
            Vector3 targetHeadWorld = headPos - viewOffsetWorld;
            float crouchDelta = Mathf.Clamp(refEyeH - headPos.y, 0f, 0.85f);

            Vector3 rootPos = new Vector3(targetHeadWorld.x, rootY, targetHeadWorld.z);
            rootPos -= (bodyYawRot * Vector3.forward) * (0.04f + crouchDelta * 0.14f);

            // 3b. Opt-in Full-Body Tracking (FBT): 0 overhead when EnableFullBodyTracking is false!
            bool useFbt = cfg != null && cfg.EnableFullBodyTracking;
            FullBodyPoseSnapshot fbtPose = default;
            if (useFbt)
            {
                Vector3 idealHipForFbt = new Vector3(rootPos.x, worldFloorY + _avatarHipHeight * scale, rootPos.z);
                Vector3 idealLeftForFbt = new Vector3(rootPos.x, worldFloorY + _leftFootRestY * scale, rootPos.z)
                                          + bodyYawRot * new Vector3(_leftFootRestX * scale, 0f, 0f);
                Vector3 idealRightForFbt = new Vector3(rootPos.x, worldFloorY + _rightFootRestY * scale, rootPos.z)
                                           + bodyYawRot * new Vector3(_rightFootRestX * scale, 0f, 0f);

                _fbt.UpdateTrackers(
                    Time.time, headPos, headRot, bodyYawRot,
                    idealHipForFbt, idealLeftForFbt, idealRightForFbt,
                    out fbtPose,
                    cfg.FbtTrackingSource,
                    cfg.FbtOscPort);

                // Apply user-configured FBT fine-tuning offsets & smoothing
                float hipYawOff = cfg.FbtHipYawOffset;
                if (Mathf.Abs(hipYawOff) > 0.01f && fbtPose.HasWaist)
                    fbtPose.WaistRot = Quaternion.AngleAxis(hipYawOff, Vector3.up) * fbtPose.WaistRot;

                if (fbtPose.HasWaist)
                {
                    Vector3 waistFwdFlat = fbtPose.WaistRot * Vector3.forward;
                    waistFwdFlat.y = 0f;
                    waistFwdFlat = waistFwdFlat.sqrMagnitude > 0.001f ? waistFwdFlat.normalized : (bodyYawRot * Vector3.forward);
                    fbtPose.WaistPos += Vector3.up * cfg.FbtHipHeightOffset + waistFwdFlat * cfg.FbtHipForwardOffset;
                }

                Quaternion footPitchQ = Mathf.Abs(cfg.FbtFootPitchOffset) > 0.01f
                    ? Quaternion.Euler(cfg.FbtFootPitchOffset, 0f, 0f)
                    : Quaternion.identity;
                if (fbtPose.HasLeftFoot)
                {
                    fbtPose.LeftFootRot = fbtPose.LeftFootRot * footPitchQ;
                    Vector3 lfFwd = fbtPose.LeftFootRot * Vector3.forward;
                    lfFwd.y = 0f;
                    lfFwd = lfFwd.sqrMagnitude > 0.001f ? lfFwd.normalized : (bodyYawRot * Vector3.forward);
                    fbtPose.LeftFootPos += Vector3.up * cfg.FbtFootHeightOffset + lfFwd * cfg.FbtFootForwardOffset;
                }
                if (fbtPose.HasRightFoot)
                {
                    fbtPose.RightFootRot = fbtPose.RightFootRot * footPitchQ;
                    Vector3 rfFwd = fbtPose.RightFootRot * Vector3.forward;
                    rfFwd.y = 0f;
                    rfFwd = rfFwd.sqrMagnitude > 0.001f ? rfFwd.normalized : (bodyYawRot * Vector3.forward);
                    fbtPose.RightFootPos += Vector3.up * cfg.FbtFootHeightOffset + rfFwd * cfg.FbtFootForwardOffset;
                }

                float fbtSmooth = Mathf.Clamp(cfg.FbtSmoothing, 0f, 0.92f);
                if (fbtSmooth > 0.005f)
                {
                    float alpha = 1f - Mathf.Pow(fbtSmooth, dtFrame * 60f);
                    if (!_fbtSmoothInit)
                    {
                        _smoothWaistPos = fbtPose.WaistPos; _smoothWaistRot = fbtPose.WaistRot;
                        _smoothLeftFootPos = fbtPose.LeftFootPos; _smoothLeftFootRot = fbtPose.LeftFootRot;
                        _smoothRightFootPos = fbtPose.RightFootPos; _smoothRightFootRot = fbtPose.RightFootRot;
                        _fbtSmoothInit = true;
                    }
                    else
                    {
                        if (fbtPose.HasWaist)
                        {
                            _smoothWaistPos = Vector3.Lerp(_smoothWaistPos, fbtPose.WaistPos, alpha);
                            _smoothWaistRot = Quaternion.Slerp(_smoothWaistRot, fbtPose.WaistRot, alpha);
                            fbtPose.WaistPos = _smoothWaistPos; fbtPose.WaistRot = _smoothWaistRot;
                        }
                        if (fbtPose.HasLeftFoot)
                        {
                            _smoothLeftFootPos = Vector3.Lerp(_smoothLeftFootPos, fbtPose.LeftFootPos, alpha);
                            _smoothLeftFootRot = Quaternion.Slerp(_smoothLeftFootRot, fbtPose.LeftFootRot, alpha);
                            fbtPose.LeftFootPos = _smoothLeftFootPos; fbtPose.LeftFootRot = _smoothLeftFootRot;
                        }
                        if (fbtPose.HasRightFoot)
                        {
                            _smoothRightFootPos = Vector3.Lerp(_smoothRightFootPos, fbtPose.RightFootPos, alpha);
                            _smoothRightFootRot = Quaternion.Slerp(_smoothRightFootRot, fbtPose.RightFootRot, alpha);
                            fbtPose.RightFootPos = _smoothRightFootPos; fbtPose.RightFootRot = _smoothRightFootRot;
                        }
                    }
                }
                else
                {
                    _fbtSmoothInit = false;
                }

                if (!cfg.FbtUseChestTracker)
                    fbtPose.HasChest = false;

                if (fbtPose.HasWaist)
                {
                    Vector3 waistFwd = fbtPose.WaistRot * Vector3.forward;
                    waistFwd.y = 0f;
                    if (waistFwd.sqrMagnitude > 0.001f)
                    {
                        float waistYaw = Mathf.Atan2(waistFwd.x, waistFwd.z) * Mathf.Rad2Deg;
                        _smoothedBodyYaw = Mathf.LerpAngle(_smoothedBodyYaw, waistYaw, 1f - Mathf.Exp(-18f * dtFrame));
                        bodyYawRot = Quaternion.Euler(0f, _smoothedBodyYaw, 0f);
                    }
                    rootPos.x = fbtPose.WaistPos.x;
                    rootPos.z = fbtPose.WaistPos.z;
                }
            }
            else if (_fbt.IsOscListening)
            {
                _fbt.EnsureBackendState(false, null, OscFullBodyReceiver.DefaultOscPort);
            }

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

            // 5. Pelvis height & torso orientation (Real FBT Waist + Spine Aim OR 3-Point Procedural Crouch)
            bool fbtWaistActive = useFbt && fbtPose.HasWaist && _hips != null;
            if (fbtWaistActive)
            {
                Vector3 trackedHipPos = fbtPose.WaistPos;
                trackedHipPos.y = Mathf.Max(worldFloorY + 0.18f * scale, trackedHipPos.y);

                // Spine-length safety tether so tracking glitches can never detach hips from upper body
                float maxSpineDist = Mathf.Max(0.45f, (_avatarEyeHeight - _avatarHipHeight) * 1.45f) * scale;
                Vector3 headToHip = trackedHipPos - targetHeadWorld;
                if (headToHip.sqrMagnitude > maxSpineDist * maxSpineDist)
                {
                    trackedHipPos = targetHeadWorld + headToHip.normalized * maxSpineDist;
                }

                _hips.position = trackedHipPos;
                _hips.rotation = fbtPose.WaistRot * _hipsRestOffset;

                // Smoothly aim spine/chest from tracked hips toward real head position
                if (_head != null)
                {
                    Vector3 curSpineDir = _head.position - _hips.position;
                    Vector3 targetSpineDir = targetHeadWorld - _hips.position;
                    if (curSpineDir.sqrMagnitude > 0.0025f && targetSpineDir.sqrMagnitude > 0.0025f)
                    {
                        Quaternion fullAim = Quaternion.FromToRotation(curSpineDir.normalized, targetSpineDir.normalized);
                        Quaternion clampedAim = Quaternion.RotateTowards(Quaternion.identity, fullAim, 50f);
                        Quaternion halfAim = Quaternion.Slerp(Quaternion.identity, clampedAim, 0.5f);
                        if (_spine != null) _spine.rotation = halfAim * _spine.rotation;
                        if (_chest != null) _chest.rotation = halfAim * _chest.rotation;
                    }
                }

                if (fbtPose.HasChest)
                {
                    Transform chestBone = _upperChest != null ? _upperChest : _chest;
                    if (chestBone != null)
                    {
                        Quaternion chestTarget = fbtPose.ChestRot * _chestRestOffset;
                        chestBone.rotation = Quaternion.Slerp(chestBone.rotation, chestTarget, 0.55f);
                    }
                }
            }
            else
            {
                if (_hips != null)
                {
                    float targetHipY = Mathf.Max(0.25f * scale, _avatarHipHeight * scale - crouchDelta * 0.85f);
                    _hips.position = new Vector3(rootPos.x, worldFloorY + targetHipY, rootPos.z);
                }

                float leanPitch = Mathf.Clamp(crouchDelta * 32f, 0f, 28f);
                if (_spine != null)
                    _spine.rotation = Quaternion.AngleAxis(leanPitch * 0.55f, bodyYawRot * Vector3.right) * _spine.rotation;
                if (_chest != null)
                    _chest.rotation = Quaternion.AngleAxis(leanPitch * 0.45f, bodyYawRot * Vector3.right) * _chest.rotation;
            }

            // 6. UpperChest subtle twist + Neck & Head free 1:1 orientation + exact head position lock
            if (_upperChest != null && !(useFbt && fbtPose.HasChest))
            {
                float headRelYaw = Mathf.DeltaAngle(_smoothedBodyYaw, targetYaw);
                float chestTwist = Mathf.Clamp(headRelYaw * 0.18f, -14f, 14f);
                if (Mathf.Abs(chestTwist) > 0.1f)
                    _upperChest.rotation = Quaternion.AngleAxis(chestTwist, Vector3.up) * _upperChest.rotation;
            }
            if (_neck != null)
                _neck.rotation = Quaternion.Slerp(bodyYawRot, headRot, 0.35f) * _neckRestOffset;
            if (_head != null)
            {
                _head.rotation = headRot * _headRestOffset;
                Vector3 headErr = targetHeadWorld - _head.position;
                if (_hips != null)
                {
                    float corrXZ = fbtWaistActive ? 0.25f : 0.85f;
                    float corrY = fbtWaistActive ? 0.25f : 0.0f;
                    _hips.position += new Vector3(headErr.x * corrXZ, headErr.y * corrY, headErr.z * corrXZ);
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
            if (_leftArmRig.initialized)
                ApplyArmLengthScale(_leftArmRig, armScale);
            else if (_leftUpperArm != null)
                _leftUpperArm.localScale = Vector3.one * armScale;

            if (_rightArmRig.initialized)
                ApplyArmLengthScale(_rightArmRig, armScale);
            else if (_rightUpperArm != null)
                _rightUpperArm.localScale = Vector3.one * armScale;

            Vector3 extraHandL = new Vector3(
                cfg != null ? -cfg.HandSideOffset : 0f,
                cfg != null ? cfg.HandUpOffset : 0f,
                cfg != null ? cfg.HandForwardOffset : 0f);
            Vector3 extraHandR = new Vector3(
                cfg != null ? cfg.HandSideOffset : 0f,
                cfg != null ? cfg.HandUpOffset : 0f,
                cfg != null ? cfg.HandForwardOffset : 0f);

            // Beat Saber Saber handle geometry: controller/saber pivot (handlePos) is at the EMITTER (z = 0),
            // and the visual red/blue handle cylinder extends backward along the TRUE SABER AXIS (leftRot/rightRot)
            // to z = -0.15m (center at z = -0.068m).
            bool alignPalm = handsTracked && (cfg == null || cfg.AlignPalmToSaber);
            bool dynamicStretch = handsTracked && (cfg == null || cfg.EnableDynamicArmStretch);
            float handRoll = cfg != null ? cfg.HandRollOffset : 0f;
            float handPitch = cfg != null ? cfg.HandPitchOffset : 0f;

            Quaternion leftTargetRot = leftRot * Quaternion.Euler(_manifest.leftHandRotationEuler.ToVector3()) * Quaternion.Euler(handPitch, 0f, handRoll);
            Quaternion rightTargetRot = rightRot * Quaternion.Euler(_manifest.rightHandRotationEuler.ToVector3()) * Quaternion.Euler(handPitch, 0f, -handRoll);

            Quaternion desiredLeftHandRot = leftTargetRot * _leftHandRestOffset;
            Quaternion desiredRightHandRot = rightTargetRot * _rightHandRestOffset;

            Vector3 leftHandleCenter = leftPos + leftRot * (_manifest.leftHandOffset.ToVector3() + extraHandL + (alignPalm ? new Vector3(0f, 0f, -0.068f) : Vector3.zero));
            Vector3 rightHandleCenter = rightPos + rightRot * (_manifest.rightHandOffset.ToVector3() + extraHandR + (alignPalm ? new Vector3(0f, 0f, -0.068f) : Vector3.zero));

            // With segment-scale-compensated arm rigs, hands always retain true avatar body scale (never inflated by armScale/stretch!)
            float leftPalmScale = _leftArmRig.initialized ? scale : (scale * armScale);
            float rightPalmScale = _rightArmRig.initialized ? scale : (scale * armScale);

            Vector3 leftTargetPos = alignPalm
                ? leftHandleCenter - desiredLeftHandRot * (_leftPalmCenterLocal * leftPalmScale)
                : leftHandleCenter;
            Vector3 rightTargetPos = alignPalm
                ? rightHandleCenter - desiredRightHandRot * (_rightPalmCenterLocal * rightPalmScale)
                : rightHandleCenter;

            // Live dynamic arm reach adaptation: subtle shoulder protraction + axial-only arm length extension
            // (keeps arm diameter constant / never thickens arms, and keeps hands unstretched with 0 shear!)
            if (dynamicStretch)
            {
                ApplyDynamicArmReach(_leftShoulder, _leftUpperArm, _leftLowerArm, _leftHand, leftTargetPos, armScale, in _leftArmRig);
                ApplyDynamicArmReach(_rightShoulder, _rightUpperArm, _rightLowerArm, _rightHand, rightTargetPos, armScale, in _rightArmRig);
            }

            Vector3 leftElbowPole = (useFbt && fbtPose.HasLeftElbow)
                ? fbtPose.LeftElbowPos
                : (rootPos + bodyYawRot * new Vector3(-0.65f * scale, 0.85f * scale, -0.55f * scale));
            Vector3 rightElbowPole = (useFbt && fbtPose.HasRightElbow)
                ? fbtPose.RightElbowPos
                : (rootPos + bodyYawRot * new Vector3(0.65f * scale, 0.85f * scale, -0.55f * scale));

            SolveTwoBoneIK(_leftUpperArm, _leftLowerArm, _leftHand, leftTargetPos, leftElbowPole, in _leftArmRig);
            ApplyNaturalForearmTwist(_leftLowerArm, _leftHand, desiredLeftHandRot, in _leftArmRig);
            if (_leftHand != null)
                _leftHand.rotation = desiredLeftHandRot;

            SolveTwoBoneIK(_rightUpperArm, _rightLowerArm, _rightHand, rightTargetPos, rightElbowPole, in _rightArmRig);
            ApplyNaturalForearmTwist(_rightLowerArm, _rightHand, desiredRightHandRot, in _rightArmRig);
            if (_rightHand != null)
                _rightHand.rotation = desiredRightHandRot;

            // 7b. Close fingers naturally around the Beat Saber saber handles, OR VRChat-style capacitive touch curls!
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

            bool useCapacitive = handsTracked && (cfg == null || cfg.EnableCapacitiveFingerTracking) &&
                                 (inMenu || (cfg != null && cfg.CapacitiveInGameplay));
            if (useCapacitive)
            {
                XRNode leftNode = (cfg != null && cfg.SwapHandControllers) ? XRNode.RightHand : XRNode.LeftHand;
                XRNode rightNode = (cfg != null && cfg.SwapHandControllers) ? XRNode.LeftHand : XRNode.RightHand;
                float capDt = Mathf.Clamp(Time.deltaTime, 0.001f, 0.05f);

                if (SampleCapacitiveHand(leftNode, capDt, ref _capLThumb, ref _capLIndex, ref _capLGrip))
                    ApplyFingerGripCapacitive(_leftFingers, _capLThumb, _capLIndex, _capLGrip);
                else
                    ApplyFingerGrip(_leftFingers, gripAmount);

                if (SampleCapacitiveHand(rightNode, capDt, ref _capRThumb, ref _capRIndex, ref _capRGrip))
                    ApplyFingerGripCapacitive(_rightFingers, _capRThumb, _capRIndex, _capRGrip);
                else
                    ApplyFingerGrip(_rightFingers, gripAmount);
            }
            else
            {
                ApplyFingerGrip(_leftFingers, gripAmount);
                ApplyFingerGrip(_rightFingers, gripAmount);
            }

            // 8. Grounded legs: Full-Body Trackers (when active) OR 0-GC alternating walk/stepping animation!
            bool fbtLeftFoot = useFbt && fbtPose.HasLeftFoot;
            bool fbtRightFoot = useFbt && fbtPose.HasRightFoot;

            Vector3 idealLeftFoot = new Vector3(rootPos.x, worldFloorY + _leftFootRestY * scale, rootPos.z)
                                    + bodyYawRot * new Vector3(_leftFootRestX * scale, 0f, 0f);
            Vector3 idealRightFoot = new Vector3(rootPos.x, worldFloorY + _rightFootRestY * scale, rootPos.z)
                                     + bodyYawRot * new Vector3(_rightFootRestX * scale, 0f, 0f);

            bool enableWalk = (cfg == null || cfg.EnableWalkAnimation) && !(fbtLeftFoot && fbtRightFoot);
            float dt = Mathf.Clamp(Time.deltaTime, 0.001f, 0.05f);

            Vector3 leftFootTarget;
            Vector3 rightFootTarget;
            float leftFootYaw = _smoothedBodyYaw;
            float rightFootYaw = _smoothedBodyYaw;
            float leftFootSwingPitch = 0f;
            float rightFootSwingPitch = 0f;

            if (enableWalk)
            {
                UpdateProceduralWalk(
                    rootPos, worldFloorY, scale, dt,
                    idealLeftFoot, idealRightFoot,
                    out leftFootTarget, out rightFootTarget,
                    out leftFootYaw, out rightFootYaw,
                    out leftFootSwingPitch, out rightFootSwingPitch,
                    out float hipStepBob);

                if (_hips != null && !fbtWaistActive && hipStepBob > 0.0001f)
                {
                    _hips.position += Vector3.up * hipStepBob;
                }
            }
            else
            {
                _walkInitialized = false;
                leftFootTarget = idealLeftFoot;
                rightFootTarget = idealRightFoot;
            }

            Quaternion leftFootYawRot = Quaternion.Euler(0f, leftFootYaw, 0f);
            Quaternion rightFootYawRot = Quaternion.Euler(0f, rightFootYaw, 0f);

            Vector3 kneePoleL = leftFootTarget + leftFootYawRot * new Vector3(-0.08f, 0.45f * scale, 0.65f);
            Vector3 kneePoleR = rightFootTarget + rightFootYawRot * new Vector3(0.08f, 0.45f * scale, 0.65f);

            if (fbtLeftFoot)
            {
                leftFootTarget = fbtPose.LeftFootPos;
                leftFootTarget.y = Mathf.Max(worldFloorY + _leftFootRestY * scale, leftFootTarget.y);

                Vector3 footFwdL = fbtPose.LeftFootRot * Vector3.forward;
                footFwdL.y = 0f;
                Vector3 hipFwd = bodyYawRot * Vector3.forward;
                Vector3 bendFwdL = (footFwdL.sqrMagnitude > 0.001f ? (hipFwd * 0.45f + footFwdL.normalized * 0.55f) : hipFwd).normalized;
                kneePoleL = fbtPose.HasLeftKnee
                    ? fbtPose.LeftKneePos
                    : (leftFootTarget + bendFwdL * (0.65f * scale) + Vector3.up * (0.45f * scale));
            }

            if (fbtRightFoot)
            {
                rightFootTarget = fbtPose.RightFootPos;
                rightFootTarget.y = Mathf.Max(worldFloorY + _rightFootRestY * scale, rightFootTarget.y);

                Vector3 footFwdR = fbtPose.RightFootRot * Vector3.forward;
                footFwdR.y = 0f;
                Vector3 hipFwd = bodyYawRot * Vector3.forward;
                Vector3 bendFwdR = (footFwdR.sqrMagnitude > 0.001f ? (hipFwd * 0.45f + footFwdR.normalized * 0.55f) : hipFwd).normalized;
                kneePoleR = fbtPose.HasRightKnee
                    ? fbtPose.RightKneePos
                    : (rightFootTarget + bendFwdR * (0.65f * scale) + Vector3.up * (0.45f * scale));
            }

            SolveTwoBoneIK(_leftUpperLeg, _leftLowerLeg, _leftFoot, leftFootTarget, kneePoleL);
            SolveTwoBoneIK(_rightUpperLeg, _rightLowerLeg, _rightFoot, rightFootTarget, kneePoleR);

            if (_leftFoot != null)
            {
                if (fbtLeftFoot)
                {
                    _leftFoot.rotation = fbtPose.LeftFootRot * _leftFootRestOffset;
                }
                else
                {
                    Quaternion swingL = Mathf.Abs(leftFootSwingPitch) > 0.01f
                        ? Quaternion.AngleAxis(leftFootSwingPitch, leftFootYawRot * Vector3.right)
                        : Quaternion.identity;
                    _leftFoot.rotation = swingL * leftFootYawRot * _leftFootRestOffset;
                }
            }
            if (_rightFoot != null)
            {
                if (fbtRightFoot)
                {
                    _rightFoot.rotation = fbtPose.RightFootRot * _rightFootRestOffset;
                }
                else
                {
                    Quaternion swingR = Mathf.Abs(rightFootSwingPitch) > 0.01f
                        ? Quaternion.AngleAxis(rightFootSwingPitch, rightFootYawRot * Vector3.right)
                        : Quaternion.identity;
                    _rightFoot.rotation = swingR * rightFootYawRot * _rightFootRestOffset;
                }
            }

            // 9. Natural Eye Blinking
            if (cfg == null || cfg.EnableEyeBlink)
                UpdateEyeBlink(Time.deltaTime);

            // 10. Step VRChat PhysBones AFTER IK (passing exact worldFloorY so the tail brushes/slides on the floor!)
            if (_physBones != null)
                _physBones.StepSimulation(Time.deltaTime, worldFloorY);
        }

        private float ComputeTargetScale(PluginConfig cfg)
        {
            if (cfg == null) return 1.0f;
            float manual = Mathf.Clamp(cfg.ManualScale, 0.4f, 2.5f);
            string mode = cfg.CalibrationMode ?? "Auto";

            // "Manual" / "Manuel" uses manual scale directly; "Auto" (and legacy "Height"/"ArmSpan") scales to real player height.
            if (mode.Equals("Manual", StringComparison.OrdinalIgnoreCase) ||
                mode.Equals("Manuel", StringComparison.OrdinalIgnoreCase))
            {
                return manual;
            }

            // Scale proportionally from calibrated arm span (keeps avatar proportions & head height natural!)
            float avatarPalmSpan = Mathf.Max(0.5f, _avatarArmSpan + _leftWristToPalmDist + _rightWristToPalmDist);
            float span = cfg.CalibratedPlayerArmSpan > 0.4f ? cfg.CalibratedPlayerArmSpan : avatarPalmSpan;
            float ratio = Mathf.Clamp(span / avatarPalmSpan, 0.5f, 2.0f);
            return ratio * manual;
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

            // Priority 1: Beat Saber Gameplay (uses real in-game Saber handles from SaberManager when available!)
            if (_playerTransforms != null)
            {
                headPos = _playerTransforms.headWorldPos;
                headRot = _playerTransforms.headWorldRot;

                if (_saberManager != null && _saberManager.leftSaber != null && _saberManager.rightSaber != null)
                {
                    leftPos = _saberManager.leftSaber.handlePos;
                    leftRot = _saberManager.leftSaber.transform.rotation;
                    rightPos = _saberManager.rightSaber.handlePos;
                    rightRot = _saberManager.rightSaber.transform.rotation;
                }
                else
                {
                    leftPos = _playerTransforms.leftHandPseudoLocalPos;
                    leftRot = _playerTransforms.leftHandPseudoLocalRot;
                    rightPos = _playerTransforms.rightHandPseudoLocalPos;
                    rightRot = _playerTransforms.rightHandPseudoLocalRot;
                }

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

        private static bool IsSingleHandTracked(Vector3 headPos, Vector3 handPos, XRNode node)
        {
            if (handPos.sqrMagnitude < 0.001f) return false;
            float distFromHeadSq = (handPos - headPos).sqrMagnitude;
            if (distFromHeadSq < 0.0036f || distFromHeadSq > 2.25f) return false; // < 6cm (inside camera) or > 1.5m (lost/drifted)

            var dev = InputDevices.GetDeviceAtXRNode(node);
            if (dev.isValid && dev.TryGetFeatureValue(CommonUsages.isTracked, out bool xrTracked) && !xrTracked)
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
            out Vector3 palmCenterLocal,
            out float wristToPalmDist,
            List<FingerBoneData> outFingers)
        {
            outFingers.Clear();
            handRestOffset = Quaternion.identity;
            palmCenterLocal = new Vector3(0f, 0.055f, 0f);
            wristToPalmDist = 0.06f;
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

            // 3. Rig-agnostic sword / Beat Saber grip basis (Media 2 & Media 3 grip!):
            //    blade exits out the thumb/index side, pinky toward pommel, 4 fingers wrap around the handle!
            const float gripRad = 78f * Mathf.Deg2Rad;
            float cosG = Mathf.Cos(gripRad);
            float sinG = Mathf.Sin(gripRad);
            Vector3 saberBladeOnHand = (fingerDir * cosG + thumbSideUp * sinG).normalized;
            Vector3 saberUpOnHand = (-fingerDir * sinG + thumbSideUp * cosG).normalized;

            Quaternion tposeSaberRot = Quaternion.LookRotation(saberBladeOnHand, saberUpOnHand);
            handRestOffset = Quaternion.Inverse(tposeSaberRot) * hand.rotation;

            // 4. Measure exact wrist-to-palm-hollow vector in hand-local space so the closed fist
            //    locks dead-center onto the Beat Saber handle cylinder at any rotation & scale!
            float rootScale = Mathf.Max(0.001f, transform.lossyScale.y);
            if (middleRoot != null)
            {
                float dist = Vector3.Distance(hand.position, middleRoot.position) / rootScale;
                wristToPalmDist = Mathf.Clamp(dist * 0.62f, 0.03f, 0.09f);
            }
            else if (indexRoot != null)
            {
                float dist = Vector3.Distance(hand.position, indexRoot.position) / rootScale;
                wristToPalmDist = Mathf.Clamp(dist * 0.60f, 0.03f, 0.09f);
            }

            // 5. Compute exact palm normal & rig-agnostic local curl axes for every finger phalanx!
            // Cross(thumbSideUp, fingerDir) == +palmNormal on Left hand, -palmNormal on Right hand.
            Vector3 ctrlRight = Vector3.Cross(thumbSideUp, fingerDir).normalized;
            Vector3 palmNormal = isLeft ? ctrlRight : -ctrlRight;
            Vector3 mainCurlAxisWorld = Vector3.Cross(fingerDir, palmNormal).normalized;

            // Hollow of closed fist (where the cylindrical saber handle sits inside the curled fingers!)
            Vector3 palmCenterWorld = hand.position
                + fingerDir * (wristToPalmDist * rootScale)
                + palmNormal * (0.032f * rootScale);
            palmCenterLocal = hand.InverseTransformPoint(palmCenterWorld);

            void AddFingerChain(Transform rootBone, float proxDeg, float interDeg, float distDeg, Vector3 curlAxisWorld, FingerGroup group)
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
                            maxCurlDegrees = angles[depth],
                            group = group
                        });
                    }
                    cur = cur.childCount > 0 ? cur.GetChild(0) : null;
                }
            }

            // 4 main fingers wrap tightly around the cylindrical saber handle (matches Media 2 & Media 3!)
            AddFingerChain(indexRoot,  78f, 92f, 64f, mainCurlAxisWorld, FingerGroup.Index);
            AddFingerChain(middleRoot, 84f, 96f, 68f, mainCurlAxisWorld, FingerGroup.Middle);
            AddFingerChain(ringRoot,   88f, 98f, 70f, mainCurlAxisWorld, FingerGroup.Ring);
            AddFingerChain(littleRoot, 92f, 100f, 72f, mainCurlAxisWorld, FingerGroup.Little);

            // Thumb curls inward toward palm & slightly across the index finger
            if (thumbRoot != null)
            {
                Vector3 thumbDir = (thumbRoot.childCount > 0 && Vector3.Distance(thumbRoot.GetChild(0).position, thumbRoot.position) > 0.004f)
                    ? (thumbRoot.GetChild(0).position - thumbRoot.position).normalized
                    : (fingerDir * 0.7f + thumbSideUp * 0.7f).normalized;
                Vector3 thumbBendTarget = (palmNormal * 0.75f - thumbSideUp * 0.65f).normalized;
                Vector3 thumbAxisWorld = Vector3.Cross(thumbDir, thumbBendTarget).normalized;
                if (thumbAxisWorld.sqrMagnitude < 0.0001f) thumbAxisWorld = mainCurlAxisWorld;
                AddFingerChain(thumbRoot, 36f, 44f, 36f, thumbAxisWorld, FingerGroup.Thumb);
            }
        }

        private static bool SampleCapacitiveHand(XRNode node, float dt, ref float thumb, ref float index, ref float grip)
        {
            InputDevice dev = InputDevices.GetDeviceAtXRNode(node);
            if (!dev.isValid) return false;

            float targetThumb = 0f;
            bool btnPrimary = false, btnSecondary = false, btnAxis = false;
            bool tchPrimary = false, tchSecondary = false, tchAxis = false;
            dev.TryGetFeatureValue(CommonUsages.primaryButton, out btnPrimary);
            dev.TryGetFeatureValue(CommonUsages.secondaryButton, out btnSecondary);
            dev.TryGetFeatureValue(CommonUsages.primary2DAxisClick, out btnAxis);
            dev.TryGetFeatureValue(CommonUsages.primaryTouch, out tchPrimary);
            dev.TryGetFeatureValue(CommonUsages.secondaryTouch, out tchSecondary);
            dev.TryGetFeatureValue(CommonUsages.primary2DAxisTouch, out tchAxis);
            if (btnPrimary || btnSecondary || btnAxis) targetThumb = 1.0f;
            else if (tchPrimary || tchSecondary || tchAxis) targetThumb = 0.55f;

            float targetIndex = 0f;
            float trigVal = 0f;
            bool trigBtn = false, trigTouch = false;
            dev.TryGetFeatureValue(CommonUsages.trigger, out trigVal);
            dev.TryGetFeatureValue(CommonUsages.triggerButton, out trigBtn);
            dev.TryGetFeatureValue(TriggerTouchUsage, out trigTouch);
            targetIndex = Mathf.Clamp01(Mathf.Max(trigVal, trigBtn ? 1.0f : (trigTouch ? 0.30f : 0f)));

            float targetGrip = 0f;
            float gripVal = 0f;
            bool gripBtn = false;
            dev.TryGetFeatureValue(CommonUsages.grip, out gripVal);
            dev.TryGetFeatureValue(CommonUsages.gripButton, out gripBtn);
            targetGrip = Mathf.Clamp01(Mathf.Max(gripVal, gripBtn ? 1.0f : 0f));

            float smooth = 1f - Mathf.Exp(-18f * dt);
            thumb = Mathf.Lerp(thumb, targetThumb, smooth);
            index = Mathf.Lerp(index, targetIndex, smooth);
            grip = Mathf.Lerp(grip, targetGrip, smooth);
            return true;
        }

        private static void ApplyFingerGripCapacitive(List<FingerBoneData> fingers, float thumbCurl, float indexCurl, float gripCurl)
        {
            for (int i = 0; i < fingers.Count; i++)
            {
                var f = fingers[i];
                if (f.bone == null) continue;
                float curl;
                if (f.group == FingerGroup.Thumb) curl = thumbCurl;
                else if (f.group == FingerGroup.Index) curl = indexCurl;
                else curl = gripCurl;
                float angle = f.maxCurlDegrees * curl;
                f.bone.localRotation = f.restLocalRot * Quaternion.AngleAxis(angle, f.curlAxisLocal);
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

        /// <summary>
        /// Computes a non-uniform bone localScale that stretches along the bone's length axis
        /// (boneAxisLocal) by lengthScale while NEVER thickening the arm diameter (radial <= 1.0).
        /// When shortening below 1.0, diameter scales gently proportionally (35%) so short arms stay natural.
        /// </summary>
        public static Vector3 ComputeAxialBoneScale(Vector3 restScale, Vector3 boneAxisLocal, float lengthScale)
        {
            float len = Mathf.Clamp(lengthScale, 0.5f, 1.8f);
            float radial = len < 1.0f ? Mathf.Lerp(1.0f, len, 0.35f) : 1.0f;

            Vector3 axis = boneAxisLocal.sqrMagnitude > 0.0001f ? boneAxisLocal.normalized : Vector3.up;
            float wx = axis.x * axis.x;
            float wy = axis.y * axis.y;
            float wz = axis.z * axis.z;

            return new Vector3(
                restScale.x * Mathf.Lerp(radial, len, wx),
                restScale.y * Mathf.Lerp(radial, len, wy),
                restScale.z * Mathf.Lerp(radial, len, wz));
        }

        private static void SyncArmScaleRig(in ArmScaleRig rig)
        {
            if (!rig.initialized) return;
            if (rig.lowerPivot != null && rig.upperArm != null)
            {
                rig.lowerPivot.position = rig.upperArm.TransformPoint(rig.lowerRestLocalPos);
                rig.lowerPivot.rotation = rig.upperArm.rotation;
            }
            if (rig.handPivot != null && rig.lowerArm != null)
            {
                rig.handPivot.position = rig.lowerArm.TransformPoint(rig.handRestLocalPos);
                rig.handPivot.rotation = rig.lowerArm.rotation;
            }
        }

        private static void ApplyArmLengthScale(in ArmScaleRig rig, float lengthScale)
        {
            if (!rig.initialized) return;
            if (rig.upperArm != null)
                rig.upperArm.localScale = ComputeAxialBoneScale(rig.upperRestScale, rig.upperAxisLocal, lengthScale);
            if (rig.lowerArm != null)
                rig.lowerArm.localScale = ComputeAxialBoneScale(rig.lowerRestScale, rig.lowerAxisLocal, lengthScale);
            if (rig.hand != null)
                rig.hand.localScale = rig.handRestScale;
            SyncArmScaleRig(in rig);
        }

        /// <summary>
        /// Dynamically adapts shoulder protraction and axial arm reach length in real time so hands NEVER
        /// detach from the Beat Saber sabers when stretching straight forward or wide out, while keeping
        /// arm diameter strictly unchanged (never thickening) and hands unstretched with zero shear.
        /// </summary>
        private static void ApplyDynamicArmReach(
            Transform shoulder,
            Transform upperArm,
            Transform lowerArm,
            Transform hand,
            Vector3 targetPos,
            float baseArmScale,
            in ArmScaleRig armRig)
        {
            if (upperArm == null || lowerArm == null || hand == null) return;

            float abLen = Vector3.Distance(upperArm.position, lowerArm.position);
            float bcLen = Vector3.Distance(lowerArm.position, hand.position);
            float armLen = abLen + bcLen;
            if (armLen < 0.05f) return;

            // 1. Subtle natural shoulder protraction (up to 14°) when reaching beyond ~88% of arm length
            if (shoulder != null)
            {
                float distBefore = Vector3.Distance(upperArm.position, targetPos);
                if (distBefore > armLen * 0.88f)
                {
                    Vector3 curShDir = (upperArm.position - shoulder.position);
                    Vector3 toTarget = (targetPos - shoulder.position);
                    if (curShDir.sqrMagnitude > 0.0001f && toTarget.sqrMagnitude > 0.0001f)
                    {
                        float pullRatio = Mathf.Clamp01((distBefore - armLen * 0.88f) / (armLen * 0.35f));
                        Quaternion fullDelta = Quaternion.FromToRotation(curShDir.normalized, toTarget.normalized);
                        shoulder.rotation = Quaternion.RotateTowards(Quaternion.identity, fullDelta, pullRatio * 14f) * shoulder.rotation;
                        if (armRig.initialized) SyncArmScaleRig(in armRig);
                    }
                }
            }

            // 2. Smoothly stretch arm LENGTH ONLY (never diameter!) if the saber target still exceeds 98.5% of arm reach
            float neededDist = Vector3.Distance(upperArm.position, targetPos);
            float maxNaturalReach = armLen * 0.985f;
            if (neededDist > maxNaturalReach)
            {
                float stretch = Mathf.Clamp(neededDist / maxNaturalReach, 1.0f, 1.45f);
                if (armRig.initialized)
                {
                    ApplyArmLengthScale(in armRig, baseArmScale * stretch);
                }
                else
                {
                    upperArm.localScale = Vector3.one * (baseArmScale * stretch);
                    hand.localScale = Vector3.one / stretch;
                }
            }
        }

        private static void SolveTwoBoneIK(
            Transform upper,
            Transform lower,
            Transform end,
            Vector3 targetPos,
            Vector3 polePos)
        {
            ArmScaleRig empty = default;
            SolveTwoBoneIK(upper, lower, end, targetPos, polePos, in empty);
        }

        private static void SolveTwoBoneIK(
            Transform upper,
            Transform lower,
            Transform end,
            Vector3 targetPos,
            Vector3 polePos,
            in ArmScaleRig armRig)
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
                if (armRig.initialized) SyncArmScaleRig(in armRig);
            }

            Vector3 newB = lower.position;
            Vector3 newC = end.position;
            Vector3 curLowerDir = (newC - newB).normalized;
            Vector3 newLowerDir = (targetPos - newB).normalized;
            if (curLowerDir.sqrMagnitude > 0.0001f && newLowerDir.sqrMagnitude > 0.0001f)
            {
                lower.rotation = Quaternion.FromToRotation(curLowerDir, newLowerDir) * lower.rotation;
                if (armRig.initialized && armRig.handPivot != null)
                {
                    armRig.handPivot.position = armRig.lowerArm.TransformPoint(armRig.handRestLocalPos);
                    armRig.handPivot.rotation = armRig.lowerArm.rotation;
                }
            }
        }

        /// <summary>
        /// Distributes ~65% of wrist pronation/supination twist onto the forearm (lowerArm) around
        /// the exact forearm axis so the hand position stays invariant while eliminating wrist pinch.
        /// </summary>
        private static void ApplyNaturalForearmTwist(
            Transform lowerArm,
            Transform hand,
            Quaternion desiredHandRot,
            in ArmScaleRig armRig)
        {
            if (lowerArm == null || hand == null) return;

            Vector3 forearmVec = hand.position - lowerArm.position;
            float lenSq = forearmVec.sqrMagnitude;
            if (lenSq < 0.0001f) return;

            Vector3 forearmAxis = forearmVec / Mathf.Sqrt(lenSq);

            // Delta from current IK hand orientation to desired target hand orientation
            Quaternion delta = desiredHandRot * Quaternion.Inverse(hand.rotation);
            if (delta.w < 0f)
                delta = new Quaternion(-delta.x, -delta.y, -delta.z, -delta.w);

            // Swing-twist decomposition: extract twist around forearmAxis
            float dot = delta.x * forearmAxis.x + delta.y * forearmAxis.y + delta.z * forearmAxis.z;
            Quaternion fullTwist = new Quaternion(
                forearmAxis.x * dot,
                forearmAxis.y * dot,
                forearmAxis.z * dot,
                delta.w);

            float normSq = fullTwist.x * fullTwist.x + fullTwist.y * fullTwist.y + fullTwist.z * fullTwist.z + fullTwist.w * fullTwist.w;
            if (normSq < 1e-8f) return;

            float invNorm = 1f / Mathf.Sqrt(normSq);
            fullTwist.x *= invNorm;
            fullTwist.y *= invNorm;
            fullTwist.z *= invNorm;
            fullTwist.w *= invNorm;

            Quaternion partialTwist = Quaternion.Slerp(Quaternion.identity, fullTwist, 0.65f);
            lowerArm.rotation = partialTwist * lowerArm.rotation;

            if (armRig.initialized && armRig.handPivot != null)
            {
                armRig.handPivot.position = armRig.lowerArm.TransformPoint(armRig.handRestLocalPos);
                armRig.handPivot.rotation = armRig.lowerArm.rotation;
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

            if (_blinkRenderer.sharedMesh == null) return;
            int bsCount = _blinkRenderer.sharedMesh.blendShapeCount;
            for (int i = 0; i < _blinkIndices.Count; i++)
            {
                int idx = _blinkIndices[i];
                if (idx >= 0 && idx < bsCount)
                    _blinkRenderer.SetBlendShapeWeight(idx, weight);
            }
        }

        private void UpdateProceduralWalk(
            Vector3 rootPos,
            float floorY,
            float scale,
            float dt,
            Vector3 idealLeft,
            Vector3 idealRight,
            out Vector3 outLeftPos,
            out Vector3 outRightPos,
            out float outLeftYaw,
            out float outRightYaw,
            out float outLeftPitch,
            out float outRightPitch,
            out float outHipBob)
        {
            outLeftPitch = 0f;
            outRightPitch = 0f;
            outHipBob = 0f;

            // Initialize or snap on teleport / scene change (> 1.2m)
            Vector3 delta = rootPos - _prevRootPos;
            float deltaHorizSq = delta.x * delta.x + delta.z * delta.z;
            if (!_walkInitialized || deltaHorizSq > 1.44f)
            {
                _walkInitialized = true;
                _prevRootPos = rootPos;
                _smoothedRootVel = Vector3.zero;
                _leftFootWorldPos = idealLeft;
                _rightFootWorldPos = idealRight;
                _leftFootYaw = _smoothedBodyYaw;
                _rightFootYaw = _smoothedBodyYaw;
                _leftStepping = false;
                _rightStepping = false;
                outLeftPos = idealLeft;
                outRightPos = idealRight;
                outLeftYaw = _smoothedBodyYaw;
                outRightYaw = _smoothedBodyYaw;
                return;
            }

            Vector3 instVel = new Vector3(delta.x / dt, 0f, delta.z / dt);
            float velLerp = 1f - Mathf.Exp(-10f * dt);
            _smoothedRootVel = Vector3.Lerp(_smoothedRootVel, instVel, velLerp);
            _prevRootPos = rootPos;

            float leftFloorY = floorY + _leftFootRestY * scale;
            float rightFloorY = floorY + _rightFootRestY * scale;
            if (!_leftStepping) _leftFootWorldPos.y = leftFloorY;
            if (!_rightStepping) _rightFootWorldPos.y = rightFloorY;

            float speed = _smoothedRootVel.magnitude;
            float stepDuration = Mathf.Clamp(0.27f - speed * 0.055f, 0.15f, 0.27f);
            float stepDistThresh = 0.15f * scale;
            float stepYawThresh = 26f;

            // Check whether a planted foot needs to take a step
            float ldx = idealLeft.x - _leftFootWorldPos.x;
            float ldz = idealLeft.z - _leftFootWorldPos.z;
            float leftErr = Mathf.Sqrt(ldx * ldx + ldz * ldz);
            float leftYawErr = Mathf.Abs(Mathf.DeltaAngle(_leftFootYaw, _smoothedBodyYaw));

            float rdx = idealRight.x - _rightFootWorldPos.x;
            float rdz = idealRight.z - _rightFootWorldPos.z;
            float rightErr = Mathf.Sqrt(rdx * rdx + rdz * rdz);
            float rightYawErr = Mathf.Abs(Mathf.DeltaAngle(_rightFootYaw, _smoothedBodyYaw));

            bool leftNeedsStep = !_leftStepping && (leftErr > stepDistThresh || leftYawErr > stepYawThresh);
            bool rightNeedsStep = !_rightStepping && (rightErr > stepDistThresh || rightYawErr > stepYawThresh);

            bool canStartLeft = leftNeedsStep && (!_rightStepping || _rightStepT > 0.72f);
            bool canStartRight = rightNeedsStep && (!_leftStepping || _leftStepT > 0.72f);

            if (canStartLeft && canStartRight)
            {
                // Pick the foot lagging further behind, or alternate naturally
                if (Mathf.Abs(leftErr - rightErr) < 0.02f)
                {
                    if (_lastSteppedLeft) canStartLeft = false;
                    else canStartRight = false;
                }
                else if (leftErr >= rightErr) canStartRight = false;
                else canStartLeft = false;
            }

            Vector3 strideLead = Vector3.ClampMagnitude(_smoothedRootVel * 0.13f, 0.20f * scale);

            if (canStartLeft)
            {
                _leftStepping = true;
                _leftStepT = 0f;
                _leftStepStart = _leftFootWorldPos;
                _leftStepEnd = new Vector3(idealLeft.x + strideLead.x, leftFloorY, idealLeft.z + strideLead.z);
                _leftStepStartYaw = _leftFootYaw;
                _leftStepEndYaw = _smoothedBodyYaw;
                _lastSteppedLeft = true;
            }
            else if (canStartRight)
            {
                _rightStepping = true;
                _rightStepT = 0f;
                _rightStepStart = _rightFootWorldPos;
                _rightStepEnd = new Vector3(idealRight.x + strideLead.x, rightFloorY, idealRight.z + strideLead.z);
                _rightStepStartYaw = _rightFootYaw;
                _rightStepEndYaw = _smoothedBodyYaw;
                _lastSteppedLeft = false;
            }

            // Advance active left step
            if (_leftStepping)
            {
                _leftStepT += dt / stepDuration;
                // Keep step target gently tracking ongoing motion
                _leftStepEnd.x = idealLeft.x + strideLead.x;
                _leftStepEnd.y = leftFloorY;
                _leftStepEnd.z = idealLeft.z + strideLead.z;
                _leftStepEndYaw = _smoothedBodyYaw;

                if (_leftStepT >= 1f)
                {
                    _leftStepping = false;
                    _leftStepT = 1f;
                    _leftFootWorldPos = _leftStepEnd;
                    _leftFootYaw = _leftStepEndYaw;
                }
                else
                {
                    float sDist = Vector3.Distance(_leftStepStart, _leftStepEnd);
                    float liftH = Mathf.Clamp(sDist * 0.34f, 0.055f * scale, 0.125f * scale);
                    float smoothT = _leftStepT * _leftStepT * (3f - 2f * _leftStepT);
                    float arc = EvaluateStepArc(_leftStepT, liftH);
                    _leftFootWorldPos = Vector3.Lerp(_leftStepStart, _leftStepEnd, smoothT);
                    _leftFootWorldPos.y += arc;
                    _leftFootYaw = Mathf.LerpAngle(_leftStepStartYaw, _leftStepEndYaw, smoothT);
                    outLeftPitch = Mathf.Sin(_leftStepT * Mathf.PI) * 14f;
                    outHipBob = Mathf.Max(outHipBob, arc * 0.14f);
                }
            }

            // Advance active right step
            if (_rightStepping)
            {
                _rightStepT += dt / stepDuration;
                _rightStepEnd.x = idealRight.x + strideLead.x;
                _rightStepEnd.y = rightFloorY;
                _rightStepEnd.z = idealRight.z + strideLead.z;
                _rightStepEndYaw = _smoothedBodyYaw;

                if (_rightStepT >= 1f)
                {
                    _rightStepping = false;
                    _rightStepT = 1f;
                    _rightFootWorldPos = _rightStepEnd;
                    _rightFootYaw = _rightStepEndYaw;
                }
                else
                {
                    float sDist = Vector3.Distance(_rightStepStart, _rightStepEnd);
                    float liftH = Mathf.Clamp(sDist * 0.34f, 0.055f * scale, 0.125f * scale);
                    float smoothT = _rightStepT * _rightStepT * (3f - 2f * _rightStepT);
                    float arc = EvaluateStepArc(_rightStepT, liftH);
                    _rightFootWorldPos = Vector3.Lerp(_rightStepStart, _rightStepEnd, smoothT);
                    _rightFootWorldPos.y += arc;
                    _rightFootYaw = Mathf.LerpAngle(_rightStepStartYaw, _rightStepEndYaw, smoothT);
                    outRightPitch = Mathf.Sin(_rightStepT * Mathf.PI) * 14f;
                    outHipBob = Mathf.Max(outHipBob, arc * 0.14f);
                }
            }

            outLeftPos = _leftFootWorldPos;
            outRightPos = _rightFootWorldPos;
            outLeftYaw = _leftFootYaw;
            outRightYaw = _rightFootYaw;
        }

        private static float EvaluateStepArc(float t, float stepHeight)
        {
            if (t <= 0f || t >= 1f) return 0f;
            return Mathf.Sin(t * Mathf.PI) * stepHeight;
        }

        private void SetAvatarRenderersVisible(bool visible)
        {
            if (_renderersVisible == visible) return;
            _renderersVisible = visible;
            for (int i = 0; i < _allRenderers.Count; i++)
            {
                var r = _allRenderers[i];
                if (r == null) continue;
                bool target = visible && !_hiddenClothingRenderers.Contains(r);
                if (r.enabled != target)
                    r.enabled = target;
            }
        }

        private byte GetCameraKindCached(Camera cam)
        {
            int id = cam.GetInstanceID();
            if (_cameraKindCache.TryGetValue(id, out byte kind))
                return kind;

            string camName = cam.name ?? "";
            if (camName == VrcAvatarMirror.MirrorCameraName)
                kind = 1;
            else if (camName.IndexOf("SmoothCamera", StringComparison.OrdinalIgnoreCase) >= 0)
                kind = 2;
            else if (camName.IndexOf("FirstPerson", StringComparison.OrdinalIgnoreCase) >= 0)
                kind = 4;
            else
                kind = 3;

            if (_cameraKindCache.Count > 64) _cameraKindCache.Clear();
            _cameraKindCache[id] = kind;
            return kind;
        }

        /// <summary>
        /// Classifies a non-HMD camera (Camera2, CameraPlus, LIV, Beat Saber Floor Mirror, etc.)
        /// using standard Beat Saber / Camera2 visibility layer bits:
        /// - Avatar bit (10) absent  -> Skip (Camera2 Visible Objects -> Avatar = Hidden)
        /// - ThirdPerson (3) only    -> ThirdPerson (Camera2 Positionable OR FirstPerson with ForceVisibleInFP, e.g. Facecam)
        /// - FirstPerson (6) only    -> FirstPerson (Camera2 FirstPerson with Avatar = Visible)
        /// - Both or neither         -> Fallback to camera name / distance heuristic
        /// </summary>
        public static CameraAvatarRenderMode EvaluateCameraAvatarMode(int cullingMask, bool isNamedFirstPerson, bool isNearHead)
        {
            if ((cullingMask & AvatarLayerMask) == 0)
                return CameraAvatarRenderMode.Skip;

            bool hasThirdPerson = (cullingMask & ThirdPersonAvatarMask) != 0;
            bool hasFirstPerson = (cullingMask & FirstPersonAvatarMask) != 0;

            if (hasThirdPerson && !hasFirstPerson)
                return CameraAvatarRenderMode.ThirdPerson;

            if (hasFirstPerson && !hasThirdPerson)
                return CameraAvatarRenderMode.FirstPerson;

            return (isNamedFirstPerson || isNearHead)
                ? CameraAvatarRenderMode.FirstPerson
                : CameraAvatarRenderMode.ThirdPerson;
        }

        private void OnCameraPreCull(Camera cam)
        {
            // Defensive cleanup in case a previous camera aborted before OnPostRender
            if (_headHiddenForCamera || _savedMaskCamera != null)
                RestoreHeadAfterCamera();

            if (cam == null || cam.cullingMask == 0 || !_renderersVisible) return;
            var cfg = PluginConfig.Instance;
            if (cfg == null || !cfg.Enabled) return;
            if (cfg.DisableInFpfc && Integration.CameraFixController.IsFpfcModeActive()) return;

            byte camKind = GetCameraKindCached(cam);
            if (camKind == 1) return; // VRC2BS_MirrorCamera isolates layer 30 and always renders full head

            bool isVrCam = cam.stereoEnabled;
            bool isDesktopMainCam = !cam.stereoEnabled && cam == Camera.main;
            bool isSmoothCam = camKind == 2; // Beat Saber built-in SmoothCamera (when Camera2 is absent)

            if (isDesktopMainCam)
            {
                // In FPFC / desktop preview, always render the full avatar (body + head) on Camera.main
                // regardless of VisibleInVR (which only controls the VR headset view!).
                if ((cam.cullingMask & AvatarLayerMask) == 0)
                {
                    _savedMaskCamera = cam;
                    _savedCameraCullingMask = cam.cullingMask;
                    cam.cullingMask |= AvatarLayerMask;
                }
                return;
            }

            if (isVrCam)
            {
                // Completely hide avatar in VR headset when VisibleInVR (or VisibleInFirstPerson) is disabled
                // while keeping Camera2 & 3D Mirror 100% visible!
                if (!cfg.VisibleInVR || !cfg.VisibleInFirstPerson)
                {
                    SetAvatarRenderersVisible(false);
                    _allHiddenForCamera = true;
                    _headHiddenForCamera = true;
                    return;
                }

                // Ensure VR HMD camera renders AvatarLayer (10) even without CustomAvatars installed
                if ((cam.cullingMask & AvatarLayerMask) == 0)
                {
                    _savedMaskCamera = cam;
                    _savedCameraCullingMask = cam.cullingMask;
                    cam.cullingMask |= AvatarLayerMask;
                }

                if (cfg.HideHeadInFirstPerson)
                    ApplyFirstPersonHeadHide();
                return;
            }

            if (isSmoothCam)
            {
                if (!cfg.VisibleInFirstPerson)
                {
                    SetAvatarRenderersVisible(false);
                    _allHiddenForCamera = true;
                    _headHiddenForCamera = true;
                    return;
                }

                if ((cam.cullingMask & AvatarLayerMask) == 0)
                {
                    _savedMaskCamera = cam;
                    _savedCameraCullingMask = cam.cullingMask;
                    cam.cullingMask |= AvatarLayerMask;
                }

                if (cfg.HideHeadInFirstPerson)
                    ApplyFirstPersonHeadHide();
                return;
            }

            // Camera2 / third-party cameras: respect Camera2 Visible Objects -> Avatar natively via layer 10/3/6!
            // - Avatar = Hidden           -> bit 10 absent -> Unity culls AvatarLayer (10) automatically!
            // - Avatar = Visible (3rdP)   -> bit 10 + bit 3 -> full body + full head!
            // - Avatar = ForceVisibleInFP -> bit 10 + bit 3 -> full body + full head (even close-up Facecam)!
            // - Avatar = Visible (1stP)   -> bit 10 + bit 6 -> headless 1st-person view!
            Vector3 camPos = cam.transform.position;
            Vector3 headAnchor = _head != null ? _head.position : _lastWorldHeadPos;
            bool nearHead = (camPos - headAnchor).sqrMagnitude < 0.2025f ||
                            (camPos - _lastWorldHeadPos).sqrMagnitude < 0.2025f;

            CameraAvatarRenderMode mode = EvaluateCameraAvatarMode(cam.cullingMask, camKind == 4, nearHead);
            if (mode != CameraAvatarRenderMode.FirstPerson)
                return;

            if (!cfg.VisibleInFirstPerson)
            {
                SetAvatarRenderersVisible(false);
                _allHiddenForCamera = true;
                _headHiddenForCamera = true;
                return;
            }

            if (cfg.HideHeadInFirstPerson)
                ApplyFirstPersonHeadHide();
        }

        private void ApplyFirstPersonHeadHide()
        {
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
            if (!_headHiddenForCamera && _savedMaskCamera == null) return;
            RestoreHeadAfterCamera();
        }

        private void RestoreHeadAfterCamera()
        {
            if (_savedMaskCamera != null)
            {
                _savedMaskCamera.cullingMask = _savedCameraCullingMask;
                _savedMaskCamera = null;
            }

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
                var r = _fpHiddenRenderers[i];
                if (r != null && !_hiddenClothingRenderers.Contains(r))
                    r.enabled = _fpHiddenRenderersSavedEnabled[i];
            }
        }

        // --- Clothing / Outfit Toggles (VRChat radial-menu style, strictly excluding Body / Fur / Anatomy!) ---

        private static readonly HashSet<string> ClothingFolderTokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "cloth", "clothes", "clothing", "outfit", "outfits", "apparel", "wardrobe",
            "wearable", "wearables", "accessory", "accessories", "acc", "vetement", "vetements",
            "tenue", "tenues", "garment", "garments", "costume", "costumes", "toggle", "toggles",
            "prop", "props", "gear", "equip", "item", "items", "wear", "outfitsroot", "clothesroot"
        };

        private static readonly HashSet<string> ExplicitClothingTokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "shirt", "tshirt", "tee", "hoodie", "jacket", "coat", "sweater", "sweatshirt", "vest",
            "top", "tank", "tanktop", "crop", "croptop", "bra", "bikini", "swimsuit", "pants",
            "trousers", "jeans", "shorts", "short", "skirt", "dress", "leggings", "tights",
            "stockings", "thighhigh", "thighhighs", "socks", "sock", "shoes", "shoe", "boots", "boot",
            "sneakers", "sneaker", "heels", "heel", "sandals", "sandal", "slippers", "slipper",
            "gloves", "glove", "mittens", "sleeves", "sleeve", "armwarmer", "armwarmers",
            "legwarmer", "legwarmers", "hat", "cap", "beanie", "beret", "crown", "tiara",
            "headband", "bandana", "scarf", "tie", "bowtie", "necktie", "collar", "choker",
            "necklace", "pendant", "bracelet", "ring", "rings", "earring", "earrings", "piercing",
            "piercings", "glasses", "sunglasses", "shades", "goggles", "visor", "mask", "belt",
            "harness", "strap", "straps", "buckle", "bag", "backpack", "pouch", "holster", "cape",
            "cloak", "poncho", "apron", "armor", "pauldron", "gauntlet", "plush", "plushie",
            "headphones", "headset", "earpiece", "badge", "lanyard", "watch", "ribbon", "bow",
            "underwear", "boxer", "boxers", "brief", "briefs", "panties", "lingerie", "suit",
            "bodysuit", "uniform", "kimono", "yukata", "haori", "obi", "robe", "cardigan",
            "pullover", "jersey", "overalls", "jumpsuit", "romper", "garter", "fishnet", "cuff",
            "cuffs", "anklet", "anklets", "leash", "tag", "bell", "zipper", "pocket", "patch",
            "sword", "weapon", "staff", "wand", "gun", "katana", "shield", "guitar", "phone",
            "drink", "cup", "mug", "lollipop", "flower", "rose", "halo", "windbreaker", "tracksuit",
            "jogger", "joggers", "cargo", "denim", "flannel", "blazer", "trench", "parka", "tunic",
            "corset", "shawl", "fedora", "hood", "monocle", "eyepatch", "blindfold", "amulet",
            "brooch", "scrunchie", "wristband", "sweatband", "kneepad", "suspenders", "sash",
            "clothe", "clothes", "clothing", "outfit", "accessory", "accessories", "vetement", "tenue"
        };

        private static readonly HashSet<string> AnatomyExcludeTokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "body", "fur", "fluff", "floof", "head", "face", "eye", "eyes", "eyeball", "eyeballs",
            "iris", "pupil", "cornea", "eyeshine", "eyelash", "eyelashes", "lash", "lashes",
            "eyebrow", "eyebrows", "brow", "brows", "teeth", "tooth", "fang", "fangs", "tongue",
            "mouth", "innermouth", "jaw", "gum", "gums", "ear", "ears", "tail", "hair", "mane",
            "whisker", "whiskers", "muzzle", "snout", "nose", "beak", "skin", "base", "flesh",
            "paw", "paws", "bean", "beans", "pad", "pads", "claw", "claws", "nail", "nails",
            "hand", "hands", "foot", "feet", "leg", "legs", "arm", "arms", "torso", "chest",
            "neck", "pelvis", "wing", "wings", "horn", "horns", "antler", "antlers", "feather",
            "feathers", "scale", "scales", "tuft", "tufts", "cheek", "cheeks", "lip", "lips",
            "eyelid", "eyelids", "sclera", "tear", "tears", "blush", "corps", "fourrure", "tete",
            "visage", "yeux", "oreille", "oreilles", "queue", "poil", "poils", "peau", "skeleton",
            "armature", "hips", "spine", "collider", "physbone", "avatar", "character", "model",
            "fox", "wolf", "cat", "dog", "dragon", "protogen", "canine", "feline", "furry",
            "nardo", "nardoragon", "rex", "rexouium", "novabeast", "wickerbeast", "avali", "skylar"
        };

        private static List<string> TokenizeIdentifier(string raw)
        {
            var tokens = new List<string>();
            if (string.IsNullOrEmpty(raw)) return tokens;

            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < raw.Length; i++)
            {
                char c = raw[i];
                if (!char.IsLetter(c))
                {
                    if (sb.Length > 0) { tokens.Add(sb.ToString()); sb.Clear(); }
                    continue;
                }
                // Split CamelCase boundaries (e.g. "FurFluff" -> "Fur", "Fluff")
                if (sb.Length > 0 && char.IsUpper(c) && char.IsLower(raw[i - 1]))
                {
                    tokens.Add(sb.ToString());
                    sb.Clear();
                }
                sb.Append(char.ToLowerInvariant(c));
            }
            if (sb.Length > 0) tokens.Add(sb.ToString());
            return tokens;
        }

        private static bool HasVisemeOrFaceBlendShapes(Renderer r)
        {
            if (!(r is SkinnedMeshRenderer smr) || smr.sharedMesh == null) return false;
            int count = smr.sharedMesh.blendShapeCount;
            if (count == 0) return false;
            for (int i = 0; i < count; i++)
            {
                string bn = smr.sharedMesh.GetBlendShapeName(i).ToLowerInvariant();
                if (bn.Contains("vrc.v_") || bn.Contains("viseme") || bn.Contains("fcl_mth_") || bn.Contains("fcl_eye_"))
                    return true;
            }
            return false;
        }

        private bool IsBodyOrAnatomyRenderer(Renderer r, string relPath, out bool inClothingFolder, out bool matchesClothingKeyword)
        {
            inClothingFolder = false;
            matchesClothingKeyword = false;

            if (r == null || string.IsNullOrEmpty(relPath)) return true;

            // Never treat LipSync or Blink face/body renderer as clothing!
            if (_manifest != null)
            {
                if (!string.IsNullOrEmpty(_manifest.lipSyncRendererPath) &&
                    relPath.Equals(_manifest.lipSyncRendererPath, StringComparison.OrdinalIgnoreCase))
                    return true;
                if (!string.IsNullOrEmpty(_manifest.blinkRendererPath) &&
                    relPath.Equals(_manifest.blinkRendererPath, StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            if (HasVisemeOrFaceBlendShapes(r))
                return true;

            string[] segments = relPath.Split('/');
            for (int s = 0; s < segments.Length - 1; s++)
            {
                foreach (var tok in TokenizeIdentifier(segments[s]))
                {
                    if (ClothingFolderTokens.Contains(tok))
                        inClothingFolder = true;
                }
            }

            string leaf = segments[segments.Length - 1];
            var leafTokens = TokenizeIdentifier(leaf);
            bool hasAnatomy = false;
            foreach (var tok in leafTokens)
            {
                if (ExplicitClothingTokens.Contains(tok))
                    matchesClothingKeyword = true;
                if (AnatomyExcludeTokens.Contains(tok))
                    hasAnatomy = true;
            }

            // Explicit clothing keywords (e.g. "Fur_Coat", "Arm_Warmers", "Ear_Ring", "Tail_Ribbon", "Body_Suit")
            // ALWAYS beat anatomy tokens!
            if (matchesClothingKeyword)
                return false;

            // Anything purely named Body / Fur / Eyes / Head / Hair / Ears / Tail / Paws / Claws is NEVER clothing!
            if (hasAnatomy)
                return true;

            return false;
        }

        public List<string> GetClothingRendererPaths()
        {
            var result = new List<string>();

            // 1. If the .vrcbs manifest explicitly recorded VRChat Radial Menu clothing toggles, use them directly!
            if (_manifest?.clothingToggles != null && _manifest.clothingToggles.Count > 0)
            {
                for (int i = 0; i < _manifest.clothingToggles.Count; i++)
                {
                    var t = _manifest.clothingToggles[i];
                    if (t != null && !string.IsNullOrEmpty(t.name) && t.targetPaths != null && t.targetPaths.Count > 0)
                        result.Add("VRC:" + t.name);
                }
                if (result.Count > 0) return result;
            }

            // 2. Otherwise inspect avatar renderers, strictly excluding Body / Fur / Face / Anatomy
            var renderers = GetComponentsInChildren<Renderer>(true);
            var folderOrKeywordHits = new List<string>();
            var inactiveNonAnatomyHits = new List<string>();

            for (int i = 0; i < renderers.Length; i++)
            {
                var r = renderers[i];
                if (r == null) continue;
                if (!(r is SkinnedMeshRenderer) && !(r is MeshRenderer)) continue;

                string rel = GetRelativePath(transform, r.transform);
                if (string.IsNullOrEmpty(rel)) continue;

                if (IsBodyOrAnatomyRenderer(r, rel, out bool inClothingFolder, out bool matchesClothingKeyword))
                    continue;

                if (inClothingFolder || matchesClothingKeyword)
                {
                    folderOrKeywordHits.Add(rel);
                }
                else if (!r.gameObject.activeSelf || !r.enabled)
                {
                    // VRChat radial menu toggles are very often inactive GameObjects by default
                    inactiveNonAnatomyHits.Add(rel);
                }
            }

            // Always include explicit clothing folder/keyword items + inactive radial-menu toggle candidates
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in folderOrKeywordHits)
                if (seen.Add(p)) result.Add(p);
            foreach (var p in inactiveNonAnatomyHits)
                if (seen.Add(p)) result.Add(p);

            // Only if NOTHING matched clothing folders/keywords/inactive toggles, fall back to remaining non-anatomy renderers
            if (result.Count == 0)
            {
                for (int i = 0; i < renderers.Length; i++)
                {
                    var r = renderers[i];
                    if (r == null) continue;
                    if (!(r is SkinnedMeshRenderer) && !(r is MeshRenderer)) continue;
                    string rel = GetRelativePath(transform, r.transform);
                    if (string.IsNullOrEmpty(rel)) continue;
                    if (IsBodyOrAnatomyRenderer(r, rel, out _, out _)) continue;
                    if (seen.Add(rel)) result.Add(rel);
                }
            }

            result.Sort(StringComparer.OrdinalIgnoreCase);
            return result;
        }

        private List<Transform> ResolveClothingTargets(string key)
        {
            var targets = new List<Transform>();
            if (string.IsNullOrEmpty(key)) return targets;

            if (key.StartsWith("VRC:", StringComparison.Ordinal) && _manifest?.clothingToggles != null)
            {
                string name = key.Substring(4);
                for (int i = 0; i < _manifest.clothingToggles.Count; i++)
                {
                    var t = _manifest.clothingToggles[i];
                    if (t != null && string.Equals(t.name, name, StringComparison.OrdinalIgnoreCase))
                    {
                        foreach (var p in t.targetPaths)
                        {
                            var tr = transform.Find(p);
                            if (tr != null) targets.Add(tr);
                        }
                        break;
                    }
                }
                return targets;
            }

            var direct = transform.Find(key);
            if (direct != null) targets.Add(direct);
            return targets;
        }

        public bool IsClothingVisible(string key)
        {
            var targets = ResolveClothingTargets(key);
            if (targets.Count == 0) return false;
            for (int i = 0; i < targets.Count; i++)
            {
                var tr = targets[i];
                if (tr == null) continue;
                var r = tr.GetComponent<Renderer>();
                if (r != null)
                {
                    if (tr.gameObject.activeInHierarchy && r.enabled && !_hiddenClothingRenderers.Contains(r))
                        return true;
                }
                else if (tr.gameObject.activeInHierarchy)
                {
                    return true;
                }
            }
            return false;
        }

        private void ActivateHierarchyUpToRoot(Transform target)
        {
            Transform cur = target;
            while (cur != null && cur != transform)
            {
                if (!cur.gameObject.activeSelf)
                    cur.gameObject.SetActive(true);
                cur = cur.parent;
            }
        }

        private void ApplyClothingTargetState(Transform tr, bool visible)
        {
            if (tr == null) return;
            var renderers = tr.GetComponentsInChildren<Renderer>(true);
            if (visible)
            {
                ActivateHierarchyUpToRoot(tr);
                for (int i = 0; i < renderers.Length; i++)
                {
                    var r = renderers[i];
                    if (r == null) continue;
                    _hiddenClothingRenderers.Remove(r);
                    r.enabled = true;
                }
            }
            else
            {
                tr.gameObject.SetActive(false);
                for (int i = 0; i < renderers.Length; i++)
                {
                    var r = renderers[i];
                    if (r == null) continue;
                    _hiddenClothingRenderers.Add(r);
                    r.enabled = false;
                }
            }
        }

        public void SetClothingVisible(string key, bool visible, string avatarFileName)
        {
            var targets = ResolveClothingTargets(key);
            if (targets.Count == 0) return;

            for (int i = 0; i < targets.Count; i++)
                ApplyClothingTargetState(targets[i], visible);

            if (!string.IsNullOrEmpty(avatarFileName))
            {
                var overrides = LoadClothingOverrides(avatarFileName);
                overrides[key] = visible;
                SaveClothingOverrides(avatarFileName, overrides);
            }
        }

        public void ShowAllClothing(string avatarFileName)
        {
            var items = GetClothingRendererPaths();
            for (int i = 0; i < items.Count; i++)
            {
                var targets = ResolveClothingTargets(items[i]);
                for (int j = 0; j < targets.Count; j++)
                    ApplyClothingTargetState(targets[j], true);
            }
            _hiddenClothingRenderers.Clear();

            if (!string.IsNullOrEmpty(avatarFileName))
            {
                SaveClothingOverrides(avatarFileName, new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase));
            }
        }

        public void ApplySavedClothingState(string avatarFileName)
        {
            _hiddenClothingRenderers.Clear();
            if (string.IsNullOrEmpty(avatarFileName)) return;

            var overrides = LoadClothingOverrides(avatarFileName);
            if (overrides.Count == 0) return;

            foreach (var kv in overrides)
            {
                // Safety: never apply a stale saved hide onto a Body/Fur/Anatomy renderer!
                if (!kv.Key.StartsWith("VRC:", StringComparison.Ordinal))
                {
                    var direct = transform.Find(kv.Key);
                    var r = direct != null ? direct.GetComponent<Renderer>() : null;
                    if (r != null && IsBodyOrAnatomyRenderer(r, kv.Key, out _, out _))
                        continue;
                }

                var targets = ResolveClothingTargets(kv.Key);
                for (int i = 0; i < targets.Count; i++)
                    ApplyClothingTargetState(targets[i], kv.Value);
            }
        }

        public int HiddenClothingCount
        {
            get
            {
                var items = GetClothingRendererPaths();
                int hidden = 0;
                for (int i = 0; i < items.Count; i++)
                    if (!IsClothingVisible(items[i])) hidden++;
                return hidden;
            }
        }

        private static string GetRelativePath(Transform root, Transform target)
        {
            if (target == null || root == null) return "";
            if (target == root) return target.name;
            var parts = new List<string>();
            Transform cur = target;
            while (cur != null && cur != root)
            {
                parts.Add(cur.name);
                cur = cur.parent;
            }
            parts.Reverse();
            return string.Join("/", parts);
        }

        private static Dictionary<string, Dictionary<string, bool>> ParseAllClothingOverrides()
        {
            var dict = new Dictionary<string, Dictionary<string, bool>>(StringComparer.OrdinalIgnoreCase);
            string raw = PluginConfig.Instance?.HiddenClothingByAvatar ?? "";
            if (string.IsNullOrEmpty(raw)) return dict;

            string[] entries = raw.Split(new[] { "||" }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var entry in entries)
            {
                int sep = entry.IndexOf("::", StringComparison.Ordinal);
                if (sep <= 0) continue;
                string avatarKey = entry.Substring(0, sep);
                string vals = entry.Substring(sep + 2);
                var map = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
                foreach (var p in vals.Split(new[] { ";;" }, StringSplitOptions.RemoveEmptyEntries))
                {
                    if (p.StartsWith("+", StringComparison.Ordinal))
                        map[p.Substring(1)] = true;
                    else if (p.StartsWith("-", StringComparison.Ordinal))
                        map[p.Substring(1)] = false;
                    else
                        map[p] = false; // Backward compatible with v1.2.5-pre7 format
                }
                if (map.Count > 0)
                    dict[avatarKey] = map;
            }
            return dict;
        }

        private static Dictionary<string, bool> LoadClothingOverrides(string avatarFileName)
        {
            var all = ParseAllClothingOverrides();
            return all.TryGetValue(avatarFileName, out var map)
                ? map
                : new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        }

        private static void SaveClothingOverrides(string avatarFileName, Dictionary<string, bool> map)
        {
            var cfg = PluginConfig.Instance;
            if (cfg == null || string.IsNullOrEmpty(avatarFileName)) return;

            var all = ParseAllClothingOverrides();
            if (map == null || map.Count == 0)
                all.Remove(avatarFileName);
            else
                all[avatarFileName] = map;

            var parts = new List<string>();
            foreach (var kv in all)
            {
                if (kv.Value.Count > 0)
                {
                    var items = new List<string>();
                    foreach (var ov in kv.Value)
                        items.Add((ov.Value ? "+" : "-") + ov.Key);
                    parts.Add(kv.Key + "::" + string.Join(";;", items));
                }
            }
            cfg.HiddenClothingByAvatar = string.Join("||", parts);
            cfg.Changed();
        }
    }
}
