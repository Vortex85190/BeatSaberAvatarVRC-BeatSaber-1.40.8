using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR;
using VRC2BeatSaber.Configuration;

namespace VRC2BeatSaber.Integration
{
    /// <summary>
    /// Fixes two Beat Saber camera issues without modifying the original Camera2 mod:
    /// 1. Forces opaque alpha (1.0) on external RenderTexture cameras (Camera2 additional cameras
    ///    such as Static Thirdperson, Facecam, etc.) so they never render transparent on desktop
    ///    viewRects or in VR WorldCam previews.
    /// 2. Forces the desktop/FPFC main camera FOV when FPFC (FirstPersonFlyingController / non-VR)
    ///    is active, even when Camera2's HookFPFCToggle fails on newer Beat Saber versions.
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
            var cfg = PluginConfig.Instance;
            if (cfg == null || !cfg.ForceFpfcFov) return;
            if (!IsFpfcActive()) return;

            Camera mainCam = Camera.main;
            if (mainCam != null && !mainCam.stereoEnabled && mainCam.targetTexture == null)
            {
                float targetFov = Mathf.Clamp(cfg.FpfcFov, 45f, 130f);
                if (Mathf.Abs(mainCam.fieldOfView - targetFov) > 0.01f)
                    mainCam.fieldOfView = targetFov;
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

            if (!cam.stereoEnabled && cam.targetTexture == null &&
                (cam == Camera.main ||
                 string.Equals(cam.name, "MenuMainCamera", StringComparison.Ordinal) ||
                 string.Equals(cam.name, "MainCamera", StringComparison.Ordinal)))
            {
                float targetFov = Mathf.Clamp(cfg.FpfcFov, 45f, 130f);
                if (Mathf.Abs(cam.fieldOfView - targetFov) > 0.01f)
                    cam.fieldOfView = targetFov;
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
