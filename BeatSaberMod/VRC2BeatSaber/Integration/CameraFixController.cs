using System;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR;
using VRC2BeatSaber.Configuration;

namespace VRC2BeatSaber.Integration
{
    /// <summary>
    /// Fixes Beat Saber camera &amp; Camera2 issues without modifying the original Camera2 mod:
    /// 1. Forces opaque alpha (1.0) on external RenderTexture cameras (Camera2 additional cameras
    ///    such as Static Thirdperson, Facecam, etc.) so they never render transparent on desktop
    ///    viewRects or in VR WorldCam previews.
    /// 2. Bridges FPFC detection into Camera2's HookFPFCToggle when Camera2's own Harmony hook fails
    ///    on newer Beat Saber / SiraUtil versions (preventing Camera2 from loading the VR Menu/Facecam
    ///    scene and flipping the view when opening Camera2 in FPFC!).
    /// 3. Forces the desktop/FPFC FOV reliably on MainCamera and active FirstPerson Camera2 cameras
    ///    when ForceFpfcFov is enabled.
    /// </summary>
    public class CameraFixController : MonoBehaviour
    {
        private Material _opaqueAlphaMat;
        private bool _hasColorMaskProperty;

        private static float _nextFpfcCheckTime;
        private static bool _cachedHasActiveFpfcController;
        private static Type _fpfcType;
        private static bool _fpfcTypeResolved;
        private static bool? _hasFpfcCliArg;

        // Reflection cache for official Camera2 FPFC bridge (verified against official Camera2 0.6.118 & 0.6.119)
        private static bool _cam2RefResolved;
        private static Type _cam2HookFpfcType;
        private static PropertyInfo _cam2IsInFpfcProp;
        private static MethodInfo _cam2SetFpfcActiveMethod;
        private static PropertyInfo _cam2CustomScreenProp;
        private static PropertyInfo _cam2LoadedSceneProp;
        private static Type _siraSimpleCamType;
        private static Type _siraCam35Type;
        private static Type _cam2ComponentType;
        private static PropertyInfo _cam2SettingsProp;
        private static FieldInfo _cam2SettingsTypeField;
        private static PropertyInfo _cam2SettingsTypeProp;
        private static float _nextCam2SyncTime;
        private static bool _weActivatedCamera2Fpfc;

        private void OnEnable()
        {
            Camera.onPreCull += OnCameraPreCull;
            Camera.onPreRender += OnCameraPreRender;
            Camera.onPostRender += OnCameraPostRender;
        }

        private void OnDisable()
        {
            Camera.onPreCull -= OnCameraPreCull;
            Camera.onPreRender -= OnCameraPreRender;
            Camera.onPostRender -= OnCameraPostRender;
        }

        private void OnDestroy()
        {
            if (_opaqueAlphaMat != null)
            {
                Destroy(_opaqueAlphaMat);
                _opaqueAlphaMat = null;
            }
        }

        private void LateUpdate()
        {
            bool fpfc = IsFpfcActive();
            SyncCamera2FpfcBridge(fpfc);

            var cfg = PluginConfig.Instance;
            if (cfg == null || !cfg.ForceFpfcFov || !fpfc) return;

            float targetFov = Mathf.Clamp(cfg.FpfcFov, 45f, 130f);
            Camera mainCam = Camera.main;
            if (mainCam != null && !mainCam.stereoEnabled && mainCam.targetTexture == null)
            {
                ApplySafeFov(mainCam, targetFov);
            }
        }

        private static void ApplySafeFov(Camera cam, float targetFov)
        {
            if (cam == null) return;
            // Reset inverted/broken custom projection matrices so fieldOfView actually takes effect
            Matrix4x4 proj = cam.projectionMatrix;
            if (proj.m11 < 0f || proj.m00 < 0f || float.IsNaN(proj.m11))
            {
                cam.ResetProjectionMatrix();
            }
            if (Mathf.Abs(cam.fieldOfView - targetFov) > 0.01f)
            {
                cam.fieldOfView = targetFov;
            }
        }

        private void OnCameraPreCull(Camera cam)
        {
            if (cam == null) return;

            // Fix Unity default cornflower-blue skybox/background on desktop/FPFC & Camera2 replay cameras
            if (!cam.stereoEnabled &&
                !cam.name.StartsWith("VRC2BS_", StringComparison.Ordinal) &&
                !cam.name.StartsWith("[VortexMR]", StringComparison.Ordinal))
            {
                if (cam.clearFlags == CameraClearFlags.Skybox && RenderSettings.skybox == null)
                {
                    cam.clearFlags = CameraClearFlags.SolidColor;
                    cam.backgroundColor = Color.black;
                }
                else if (cam.clearFlags == CameraClearFlags.SolidColor && IsUnityDefaultBlue(cam.backgroundColor))
                {
                    cam.backgroundColor = Color.black;
                }
            }

            var cfg = PluginConfig.Instance;
            if (cfg == null || !cfg.ForceFpfcFov) return;
            if (!IsFpfcActive()) return;

            float targetFov = Mathf.Clamp(cfg.FpfcFov, 45f, 130f);

            if (!cam.stereoEnabled && cam.targetTexture == null &&
                (cam == Camera.main ||
                 string.Equals(cam.name, "MenuMainCamera", StringComparison.Ordinal) ||
                 string.Equals(cam.name, "MainCamera", StringComparison.Ordinal)))
            {
                ApplySafeFov(cam, targetFov);
            }
            else if (!cam.stereoEnabled && cam.targetTexture != null &&
                     string.Equals(cam.name, "Cam", StringComparison.Ordinal) &&
                     IsCamera2FirstPersonCamera(cam))
            {
                // Keep Camera2's active FPFC FirstPerson camera locked to the user's requested FPFC FOV
                ApplySafeFov(cam, targetFov);
            }
        }

        private static void ResolveCamera2Reflection()
        {
            if (_cam2RefResolved) return;
            _cam2RefResolved = true;
            try
            {
                foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    string asmName = asm.GetName().Name;
                    if (string.Equals(asmName, "Camera2", StringComparison.OrdinalIgnoreCase))
                    {
                        _cam2HookFpfcType = asm.GetType("Camera2.HarmonyPatches.HookFPFCToggle");
                        if (_cam2HookFpfcType != null)
                        {
                            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
                            _cam2IsInFpfcProp = _cam2HookFpfcType.GetProperty("isInFPFC", flags);
                            _cam2SetFpfcActiveMethod = _cam2HookFpfcType.GetMethod("SetFPFCActive", flags);
                        }
                        _cam2ComponentType = asm.GetType("Camera2.Behaviours.Cam2");
                        if (_cam2ComponentType != null)
                        {
                            const BindingFlags iflags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                            _cam2SettingsProp = _cam2ComponentType.GetProperty("settings", iflags);
                        }
                        var camMgrType = asm.GetType("Camera2.Managers.CamManager");
                        if (camMgrType != null)
                        {
                            const BindingFlags sflags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
                            _cam2CustomScreenProp = camMgrType.GetProperty("customScreen", sflags);
                        }
                        var scenesMgrType = asm.GetType("Camera2.Managers.ScenesManager");
                        if (scenesMgrType != null)
                        {
                            const BindingFlags sflags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
                            _cam2LoadedSceneProp = scenesMgrType.GetProperty("loadedScene", sflags);
                        }
                    }
                    else if (string.Equals(asmName, "SiraUtil", StringComparison.OrdinalIgnoreCase))
                    {
                        _siraSimpleCamType = asm.GetType("SiraUtil.Tools.FPFC.SimpleCameraController");
                        _siraCam35Type = asm.GetType("SiraUtil.Tools.FPFC.CameraController");
                    }
                }
            }
            catch { /* optional integration */ }
        }

        private static void SyncCamera2FpfcBridge(bool fpfcActive)
        {
            float now = Time.unscaledTime;
            if (now < _nextCam2SyncTime) return;
            _nextCam2SyncTime = now + 0.5f;

            ResolveCamera2Reflection();
            if (_cam2HookFpfcType == null || _cam2SetFpfcActiveMethod == null) return;

            try
            {
                // Wait until official Camera2 has initialized its customScreen so SetFPFCActive -> ActiveSceneChanged actually switches scene!
                if (_cam2CustomScreenProp != null)
                {
                    object screen = _cam2CustomScreenProp.GetValue(null, null);
                    if (screen == null) return;
                }

                bool cam2KnowsFpfc = false;
                if (_cam2IsInFpfcProp != null)
                {
                    object val = _cam2IsInFpfcProp.GetValue(null, null);
                    cam2KnowsFpfc = val is bool b && b;
                }

                if (!fpfcActive)
                {
                    if (_weActivatedCamera2Fpfc && cam2KnowsFpfc)
                    {
                        _weActivatedCamera2Fpfc = false;
                        InvokeSetFpfcActive(null, false);
                    }
                    return;
                }

                // Also resync once if Camera2 was initialized after our first SetFPFCActive call and still has non-FPFC scene loaded
                bool loadedIsFpfc = true;
                if (_cam2LoadedSceneProp != null)
                {
                    object sc = _cam2LoadedSceneProp.GetValue(null, null);
                    loadedIsFpfc = sc != null && string.Equals(sc.ToString(), "FPFC", StringComparison.Ordinal);
                }

                if (cam2KnowsFpfc && loadedIsFpfc)
                    return;

                Transform fpfcTr = FindActiveFpfcTransform();
                if (fpfcTr == null) return;

                InvokeSetFpfcActive(fpfcTr, true);
                _weActivatedCamera2Fpfc = true;
                Plugin.Log?.Info($"CameraFix: FPFC synchronisé avec Camera2 officiel sur '{fpfcTr.name}' (scene=FPFC).");
            }
            catch { /* ignore */ }
        }

        private static void InvokeSetFpfcActive(Transform tr, bool active)
        {
            var parms = _cam2SetFpfcActiveMethod.GetParameters();
            if (parms.Length == 2)
                _cam2SetFpfcActiveMethod.Invoke(null, new object[] { tr, active });
            else if (parms.Length == 1)
                _cam2SetFpfcActiveMethod.Invoke(null, new object[] { tr });
        }

        private static Transform FindActiveFpfcTransform()
        {
            if (_siraCam35Type != null)
            {
                var obj = FindObjectOfType(_siraCam35Type) as Behaviour;
                if (obj != null && obj.isActiveAndEnabled && obj.gameObject.activeInHierarchy)
                    return obj.transform;
            }
            if (_siraSimpleCamType != null)
            {
                var obj = FindObjectOfType(_siraSimpleCamType) as Behaviour;
                if (obj != null && obj.isActiveAndEnabled && obj.gameObject.activeInHierarchy)
                    return obj.transform;
            }
            if (_fpfcType == null && !_fpfcTypeResolved)
            {
                _fpfcTypeResolved = true;
                _fpfcType = Type.GetType("FirstPersonFlyingController, Main");
            }
            if (_fpfcType != null)
            {
                var obj = FindObjectOfType(_fpfcType) as Behaviour;
                if (obj != null && obj.isActiveAndEnabled && obj.gameObject.activeInHierarchy)
                    return obj.transform;
            }
            Camera main = Camera.main;
            return main != null && !main.stereoEnabled ? main.transform : null;
        }

        private static bool IsCamera2FirstPersonCamera(Camera cam)
        {
            ResolveCamera2Reflection();
            if (_cam2ComponentType == null || _cam2SettingsProp == null || cam == null) return false;
            try
            {
                Transform parent = cam.transform.parent;
                if (parent == null) return false;
                Component cam2 = parent.GetComponent(_cam2ComponentType);
                if (cam2 == null) return false;
                object settings = _cam2SettingsProp.GetValue(cam2, null);
                if (settings == null) return false;

                if (_cam2SettingsTypeProp == null && _cam2SettingsTypeField == null)
                {
                    Type st = settings.GetType();
                    const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                    _cam2SettingsTypeProp = st.GetProperty("type", flags);
                    _cam2SettingsTypeField = st.GetField("type", flags);
                }

                object typeVal = _cam2SettingsTypeProp != null
                    ? _cam2SettingsTypeProp.GetValue(settings, null)
                    : _cam2SettingsTypeField?.GetValue(settings);
                return typeVal != null && string.Equals(typeVal.ToString(), "FirstPerson", StringComparison.Ordinal);
            }
            catch
            {
                return false;
            }
        }

        private static bool IsUnityDefaultBlue(Color c)
        {
            // Unity's default Camera backgroundColor is (49/255, 77/255, 121/255) = (0.192, 0.302, 0.475)
            return Mathf.Abs(c.r - 0.192f) < 0.03f &&
                   Mathf.Abs(c.g - 0.302f) < 0.03f &&
                   Mathf.Abs(c.b - 0.475f) < 0.03f;
        }

        private void OnCameraPreRender(Camera cam)
        {
            var cfg = PluginConfig.Instance;
            if (cfg == null || !cfg.FixTransparentCameras) return;
            if (cfg.DisableInFpfc && IsFpfcModeActive()) return;
            if (!IsExternalRenderTextureCamera(cam)) return;

            if (cam.clearFlags == CameraClearFlags.SolidColor && cam.backgroundColor.a < 0.999f)
            {
                Color bg = cam.backgroundColor;
                cam.backgroundColor = new Color(bg.r, bg.g, bg.b, 1f);
            }
        }

        private void OnCameraPostRender(Camera cam)
        {
            var cfg = PluginConfig.Instance;
            if (cfg == null || !cfg.FixTransparentCameras) return;
            if (cfg.DisableInFpfc && IsFpfcModeActive()) return;
            if (!IsExternalRenderTextureCamera(cam)) return;

            EnsureOpaqueAlphaMaterial();
            if (_opaqueAlphaMat == null) return;

            GL.PushMatrix();
            GL.LoadOrtho();
            _opaqueAlphaMat.SetPass(0);
            GL.Begin(GL.QUADS);
            GL.Vertex3(0f, 0f, 0f);
            GL.Vertex3(0f, 1f, 0f);
            GL.Vertex3(1f, 1f, 0f);
            GL.Vertex3(1f, 0f, 0f);
            GL.End();
            GL.PopMatrix();
        }

        private static bool IsExternalRenderTextureCamera(Camera cam)
        {
            if (cam == null || cam.targetTexture == null || cam.stereoEnabled)
                return false;

            string name = cam.name;
            if (string.IsNullOrEmpty(name))
                return false;

            // Never interfere with VRC2BeatSaber's own mirror/preview cameras or VortexMR's foreground alpha pass
            if (name.StartsWith("VRC2BS_", StringComparison.Ordinal) ||
                name.StartsWith("[VortexMR]", StringComparison.Ordinal))
                return false;

            return true;
        }

        private static bool IsFpfcActive() => IsFpfcModeActive();

        public static bool IsFpfcModeActive()
        {
            if (!_hasFpfcCliArg.HasValue)
            {
                bool found = false;
                try
                {
                    foreach (string arg in Environment.GetCommandLineArgs())
                    {
                        if (string.Equals(arg, "fpfc", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(arg, "-fpfc", StringComparison.OrdinalIgnoreCase))
                        {
                            found = true;
                            break;
                        }
                    }
                }
                catch { }
                _hasFpfcCliArg = found;
            }
            if (_hasFpfcCliArg.Value)
                return true;

            float now = Time.unscaledTime;
            if (now >= _nextFpfcCheckTime)
            {
                _nextFpfcCheckTime = now + 0.5f;
                _cachedHasActiveFpfcController = CheckActiveFpfcController();
            }

            if (_cachedHasActiveFpfcController)
                return true;

            // In desktop/FPFC mode without an active VR HMD, stereoEnabled is false and Head XRNode is invalid
            if (InputDevices.GetDeviceAtXRNode(XRNode.Head).isValid)
                return false;

            Camera mainCam = Camera.main;
            return mainCam != null && !mainCam.stereoEnabled;
        }

        private static bool CheckActiveFpfcController()
        {
            if (!_fpfcTypeResolved)
            {
                _fpfcTypeResolved = true;
                _fpfcType = Type.GetType("FirstPersonFlyingController, Main");
            }

            if (_fpfcType == null) return false;
            var obj = FindObjectOfType(_fpfcType) as Behaviour;
            return obj != null && obj.isActiveAndEnabled;
        }

        private void EnsureOpaqueAlphaMaterial()
        {
            if (_opaqueAlphaMat != null) return;

            Shader shader = Shader.Find("Hidden/Internal-Colored");
            if (shader == null) return;

            _opaqueAlphaMat = new Material(shader)
            {
                hideFlags = HideFlags.HideAndDontSave
            };

            _opaqueAlphaMat.SetColor("_Color", new Color(0f, 0f, 0f, 1f));
            _opaqueAlphaMat.SetInt("_ZWrite", 0);
            _opaqueAlphaMat.SetInt("_ZTest", (int)CompareFunction.Always);
            _opaqueAlphaMat.SetInt("_Cull", (int)CullMode.Off);

            _hasColorMaskProperty = _opaqueAlphaMat.HasProperty("_ColorMask");
            if (_hasColorMaskProperty)
            {
                _opaqueAlphaMat.SetInt("_ColorMask", (int)ColorWriteMask.Alpha);
                _opaqueAlphaMat.SetInt("_SrcBlend", (int)BlendMode.One);
                _opaqueAlphaMat.SetInt("_DstBlend", (int)BlendMode.Zero);
            }
            else
            {
                // Fallback: add (0,0,0,1) so RGB is untouched and alpha clamps to 1.0
                _opaqueAlphaMat.SetInt("_SrcBlend", (int)BlendMode.One);
                _opaqueAlphaMat.SetInt("_DstBlend", (int)BlendMode.One);
            }
        }
    }
}
