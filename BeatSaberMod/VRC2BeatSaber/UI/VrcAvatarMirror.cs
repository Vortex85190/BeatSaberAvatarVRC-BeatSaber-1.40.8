using UnityEngine;
using UnityEngine.Rendering;
using VRC2BeatSaber.Configuration;

namespace VRC2BeatSaber.UI
{
    /// <summary>
    /// Real 3D RenderTexture mirror for VRC2BeatSaber.
    /// - When VRC2BeatSaber settings are open: positioned cleanly ABOVE the menu panel.
    /// - In main menu or gameplay: uses user-configurable position/rotation/scale.
    /// - Supports a transparent-background mode (enabled automatically in gameplay when
    ///   ShowMirrorInGameplay is ON, or optionally in menu via MirrorTransparentBackground)
    ///   using a depth-tested alpha pass so the avatar stays 100% opaque while the background
    ///   remains 100% transparent.
    /// </summary>
    public class VrcAvatarMirror : MonoBehaviour
    {
        public const string MirrorCameraName = "VRC2BS_MirrorCamera";
        private const int MirrorOnlyLayer = 30;
        private const int MirrorOnlyMask = 1 << MirrorOnlyLayer;

        private GameObject _mirrorRoot;
        private GameObject _frameObj;
        private Camera _mirrorCam;
        private RenderTexture _renderTexture;
        private Material _mirrorMat;
        private Material _frameMat;
        private Material _opaqueAlphaMat;
        private Material _avatarOnlyAlphaMat;
        private bool _isVisible;

        private Transform _avatarTarget;
        private Renderer[] _cachedAvatarRenderers;
        private int[] _savedAvatarLayers;
        private bool _isMenuOpen;
        private bool _keepInMainMenu;
        private bool _inGameplay;
        private bool _useTransparentBg;
        private float _renderTimer;
        private float _renderInterval = 1f / 36f;
        private int _rtWidth = 1024;
        private int _rtHeight = 1536;
        private int _rtAntiAliasing = 1;

        public bool IsMirrorActive => _isVisible;

        public void ApplyQuality(string qualityPreset)
        {
            string q = (qualityPreset ?? "Haute").Trim();
            int w, h;
            float hz;

            if (q.Equals("Basse", System.StringComparison.OrdinalIgnoreCase))
            {
                w = 512; h = 768; hz = 30f;
            }
            else if (q.Equals("Moyenne", System.StringComparison.OrdinalIgnoreCase))
            {
                w = 768; h = 1152; hz = 30f;
            }
            else if (q.Equals("Ultra", System.StringComparison.OrdinalIgnoreCase))
            {
                w = 1440; h = 2160; hz = 45f;
            }
            else // "Haute"
            {
                w = 1024; h = 1536; hz = 36f;
            }

            const int aa = 1;
            _renderInterval = 1f / hz;
            if (w == _rtWidth && h == _rtHeight && aa == _rtAntiAliasing && _renderTexture != null)
                return;

            _rtWidth = w;
            _rtHeight = h;
            _rtAntiAliasing = aa;

            if (_mirrorRoot != null)
            {
                RebuildRenderTexture();
            }
        }

        private void RebuildRenderTexture()
        {
            if (_mirrorCam != null) _mirrorCam.targetTexture = null;
            if (_renderTexture != null)
            {
                _renderTexture.Release();
                Destroy(_renderTexture);
                _renderTexture = null;
            }

            _renderTexture = new RenderTexture(_rtWidth, _rtHeight, 24, RenderTextureFormat.ARGB32)
            {
                name = "VRC2BS_MirrorRT",
                antiAliasing = 1,
                filterMode = FilterMode.Bilinear,
                useMipMap = false
            };
            _renderTexture.Create();

            if (_mirrorMat != null)
            {
                _mirrorMat.mainTexture = _renderTexture;
                if (_mirrorMat.HasProperty("_BaseMap"))
                    _mirrorMat.SetTexture("_BaseMap", _renderTexture);
            }
            if (_mirrorCam != null)
            {
                _mirrorCam.targetTexture = _renderTexture;
                _mirrorCam.allowMSAA = false;
            }
            _renderTimer = _renderInterval;
        }

        public void SetAvatarTarget(Transform avatarRoot)
        {
            _avatarTarget = avatarRoot;
            if (_avatarTarget != null)
            {
                _cachedAvatarRenderers = _avatarTarget.GetComponentsInChildren<Renderer>(true);
                _savedAvatarLayers = new int[_cachedAvatarRenderers.Length];
            }
            else
            {
                _cachedAvatarRenderers = null;
                _savedAvatarLayers = null;
            }
            UpdateVisibility();
        }

        public void SetMenuOpen(bool open)
        {
            _isMenuOpen = open;
            UpdateVisibility();
        }

        public void SetKeepInMainMenu(bool keep)
        {
            _keepInMainMenu = keep;
            UpdateVisibility();
        }

        public void SetGameplayActive(bool inGameplay)
        {
            _inGameplay = inGameplay;
            if (inGameplay) _isMenuOpen = false;
            UpdateVisibility();
        }

        public void ForceHideForGameplay()
        {
            SetGameplayActive(true);
        }

        public void ApplyTransformAndStyle()
        {
            UpdateVisibility();
        }

        private void UpdateVisibility()
        {
            var cfg = PluginConfig.Instance;
            bool allowGameplay = cfg != null && cfg.ShowMirrorInGameplay;
            bool wantShow = _avatarTarget != null &&
                            (_isMenuOpen || (!_inGameplay && _keepInMainMenu) || (_inGameplay && allowGameplay));

            SetActiveInternal(wantShow);
            if (!wantShow || _mirrorRoot == null) return;

            if (_isMenuOpen)
            {
                // Positioned cleanly ABOVE the Beat Saber settings menu panel, tilted slightly down toward the player
                _mirrorRoot.transform.position = new Vector3(0.0f, 3.05f, 2.75f);
                _mirrorRoot.transform.rotation = Quaternion.Euler(18f, 0f, 0f);
                _mirrorRoot.transform.localScale = Vector3.one * 0.88f;
            }
            else
            {
                float px = cfg != null ? Mathf.Clamp(cfg.MirrorPosX, -4.0f, 4.0f) : 2.10f;
                float py = cfg != null ? Mathf.Clamp(cfg.MirrorPosY, 0.3f, 4.5f) : 1.32f;
                float pz = cfg != null ? Mathf.Clamp(cfg.MirrorPosZ, 0.8f, 6.0f) : 2.25f;
                float yaw = cfg != null ? Mathf.Clamp(cfg.MirrorYaw, -90f, 90f) : 34f;
                float sc = cfg != null ? Mathf.Clamp(cfg.MirrorScale, 0.35f, 2.2f) : 1.0f;

                _mirrorRoot.transform.position = new Vector3(px, py, pz);
                _mirrorRoot.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
                _mirrorRoot.transform.localScale = Vector3.one * sc;
            }

            // Transparent background in gameplay (always) OR when user enables MirrorTransparentBackground
            _useTransparentBg = _inGameplay || (cfg != null && cfg.MirrorTransparentBackground);
            if (_frameObj != null)
                _frameObj.SetActive(!_useTransparentBg);
            if (_mirrorCam != null)
            {
                _mirrorCam.clearFlags = CameraClearFlags.SolidColor;
                _mirrorCam.backgroundColor = _useTransparentBg
                    ? new Color(0f, 0f, 0f, 0f)
                    : new Color(0.08f, 0.05f, 0.16f, 1f);
            }
            _renderTimer = _renderInterval;
        }

        private void EnsureCreated()
        {
            if (_mirrorRoot != null) return;

            _mirrorRoot = new GameObject("[VRC2BS] MenuMirror");
            _mirrorRoot.transform.SetParent(transform, false);
            _mirrorRoot.transform.position = new Vector3(2.10f, 1.32f, 2.25f);
            _mirrorRoot.transform.rotation = Quaternion.Euler(0f, 34f, 0f);

            ApplyQuality(PluginConfig.Instance?.AvatarQuality);
            _renderTexture = new RenderTexture(_rtWidth, _rtHeight, 24, RenderTextureFormat.ARGB32)
            {
                name = "VRC2BS_MirrorRT",
                antiAliasing = 1,
                filterMode = FilterMode.Bilinear,
                useMipMap = false
            };
            _renderTexture.Create();

            // Outer frame (hidden automatically when transparent background is active!)
            _frameObj = GameObject.CreatePrimitive(PrimitiveType.Quad);
            _frameObj.name = "MirrorFrame";
            _frameObj.layer = 0;
            _frameObj.transform.SetParent(_mirrorRoot.transform, false);
            _frameObj.transform.localPosition = new Vector3(0f, 0f, 0.015f);
            _frameObj.transform.localScale = new Vector3(1.58f, 2.28f, 1f);
            DestroyCollider(_frameObj);

            bool isSrp = GraphicsSettings.currentRenderPipeline != null;
            Shader unlitColor = isSrp
                ? (Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Color") ?? Shader.Find("Standard"))
                : (Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Color") ?? Shader.Find("Standard"));
            _frameMat = new Material(unlitColor);
            Color frameCol = new Color(0.28f, 0.16f, 0.55f, 1f);
            if (_frameMat.HasProperty("_BaseColor"))
                _frameMat.SetColor("_BaseColor", frameCol);
            if (_frameMat.HasProperty("_Color"))
                _frameMat.SetColor("_Color", frameCol);
            _frameObj.GetComponent<MeshRenderer>().sharedMaterial = _frameMat;

            // Mirror surface quad with horizontally-flipped mesh UVs (works with EVERY shader, incl. Sprites/Default!)
            GameObject glass = GameObject.CreatePrimitive(PrimitiveType.Quad);
            glass.name = "MirrorSurface";
            glass.layer = 0;
            glass.transform.SetParent(_mirrorRoot.transform, false);
            glass.transform.localPosition = Vector3.zero;
            glass.transform.localScale = new Vector3(1.50f, 2.20f, 1f);
            DestroyCollider(glass);

            var mf = glass.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null)
            {
                Mesh flipped = Instantiate(mf.sharedMesh);
                flipped.name = "VRC2BS_MirrorQuadMesh";
                Vector2[] uvs = flipped.uv;
                for (int i = 0; i < uvs.Length; i++)
                    uvs[i] = new Vector2(1f - uvs[i].x, uvs[i].y);
                flipped.uv = uvs;
                mf.sharedMesh = flipped;
            }

            // Sprites/Default is guaranteed Unlit + alpha-blended in ALL Beat Saber builds (1.29.1 -> 1.47.0),
            // supporting both opaque and transparent-background mirrors cleanly!
            Shader unlitTex = Shader.Find("Sprites/Default")
                              ?? Shader.Find("Universal Render Pipeline/Unlit")
                              ?? Shader.Find("Unlit/Texture")
                              ?? Shader.Find("Standard");
            _mirrorMat = new Material(unlitTex);
            _mirrorMat.mainTexture = _renderTexture;
            if (_mirrorMat.HasProperty("_BaseMap"))
                _mirrorMat.SetTexture("_BaseMap", _renderTexture);
            if (_mirrorMat.HasProperty("_BaseColor"))
                _mirrorMat.SetColor("_BaseColor", Color.white);
            if (_mirrorMat.HasProperty("_Color"))
                _mirrorMat.SetColor("_Color", Color.white);
            glass.GetComponent<MeshRenderer>().sharedMaterial = _mirrorMat;

            GameObject camObj = new GameObject(MirrorCameraName);
            camObj.transform.SetParent(_mirrorRoot.transform, false);
            _mirrorCam = camObj.AddComponent<Camera>();
            _mirrorCam.targetTexture = _renderTexture;
            _mirrorCam.clearFlags = CameraClearFlags.SolidColor;
            _mirrorCam.backgroundColor = new Color(0.08f, 0.05f, 0.16f, 1f);
            _mirrorCam.fieldOfView = 46f;
            _mirrorCam.nearClipPlane = 0.10f;
            _mirrorCam.farClipPlane = 8f;
            _mirrorCam.stereoTargetEye = StereoTargetEyeMask.None;
            _mirrorCam.allowHDR = false;
            _mirrorCam.allowMSAA = false;
            _mirrorCam.useOcclusionCulling = false;
            _mirrorCam.depth = -10f;
            _mirrorCam.enabled = false;
            _mirrorCam.cullingMask = MirrorOnlyMask;
        }

        private Material BuildAlphaFixMaterial(CompareFunction zTest)
        {
            Shader shader = Shader.Find("Hidden/Internal-Colored");
            if (shader == null) return null;

            var mat = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            mat.SetColor("_Color", new Color(0f, 0f, 0f, 1f));
            mat.SetInt("_ZWrite", 0);
            mat.SetInt("_ZTest", (int)zTest);
            mat.SetInt("_Cull", (int)CullMode.Off);

            if (mat.HasProperty("_ColorMask"))
            {
                mat.SetInt("_ColorMask", (int)ColorWriteMask.Alpha);
                mat.SetInt("_SrcBlend", (int)BlendMode.One);
                mat.SetInt("_DstBlend", (int)BlendMode.Zero);
            }
            else
            {
                mat.SetInt("_SrcBlend", (int)BlendMode.One);
                mat.SetInt("_DstBlend", (int)BlendMode.One);
            }
            return mat;
        }

        private void ForceRenderTextureAlpha(bool avatarPixelsOnly)
        {
            if (_renderTexture == null) return;
            Material mat;
            float quadZ;

            if (avatarPixelsOnly)
            {
                // Only write Alpha=1.0 where the avatar wrote to the depth buffer, keeping background Alpha=0.0!
                bool revZ = SystemInfo.usesReversedZBuffer;
                if (_avatarOnlyAlphaMat == null)
                    _avatarOnlyAlphaMat = BuildAlphaFixMaterial(revZ ? CompareFunction.Less : CompareFunction.Greater);
                mat = _avatarOnlyAlphaMat;
                quadZ = revZ ? 0.0001f : 0.9999f;
            }
            else
            {
                if (_opaqueAlphaMat == null)
                    _opaqueAlphaMat = BuildAlphaFixMaterial(CompareFunction.Always);
                mat = _opaqueAlphaMat;
                quadZ = 0f;
            }

            if (mat == null) return;

            RenderTexture prev = RenderTexture.active;
            try
            {
                RenderTexture.active = _renderTexture;
                GL.PushMatrix();
                GL.LoadOrtho();
                mat.SetPass(0);
                GL.Begin(GL.QUADS);
                GL.Vertex3(0f, 0f, quadZ);
                GL.Vertex3(0f, 1f, quadZ);
                GL.Vertex3(1f, 1f, quadZ);
                GL.Vertex3(1f, 0f, quadZ);
                GL.End();
                GL.PopMatrix();
            }
            finally
            {
                RenderTexture.active = prev;
            }
        }

        private void SetActiveInternal(bool active)
        {
            if (active) EnsureCreated();
            _isVisible = active;
            _renderTimer = _renderInterval;
            if (_mirrorRoot != null)
                _mirrorRoot.SetActive(active);
            if (_mirrorCam != null)
                _mirrorCam.enabled = false;
        }

        private void LateUpdate()
        {
            if (!_isVisible || _mirrorCam == null || _avatarTarget == null) return;

            _renderTimer += Time.unscaledDeltaTime;
            if (_renderTimer < _renderInterval) return;
            _renderTimer = 0f;

            Vector3 avatarPos = _avatarTarget.position;
            Vector3 avatarFwd = _avatarTarget.forward;
            avatarFwd.y = 0f;
            if (avatarFwd.sqrMagnitude < 0.001f) avatarFwd = Vector3.forward;
            avatarFwd.Normalize();

            float scale = Mathf.Clamp(_avatarTarget.localScale.y, 0.5f, 2.0f);
            Vector3 lookCenter = avatarPos + Vector3.up * (0.98f * scale);
            Vector3 camPos = lookCenter + avatarFwd * (2.55f * scale) + Vector3.up * (0.08f * scale);

            _mirrorCam.transform.position = camPos;
            _mirrorCam.transform.LookAt(lookCenter, Vector3.up);
            _mirrorCam.ResetProjectionMatrix();

            var renderers = _cachedAvatarRenderers;
            var savedLayers = _savedAvatarLayers;
            if (renderers == null || savedLayers == null) return;

            int count = renderers.Length;
            try
            {
                for (int i = 0; i < count; i++)
                {
                    var r = renderers[i];
                    if (r == null) continue;
                    var go = r.gameObject;
                    savedLayers[i] = go.layer;
                    go.layer = MirrorOnlyLayer;
                }

                _mirrorCam.Render();
                ForceRenderTextureAlpha(_useTransparentBg);
            }
            finally
            {
                for (int i = 0; i < count; i++)
                {
                    var r = renderers[i];
                    if (r == null) continue;
                    r.gameObject.layer = savedLayers[i];
                }
            }
        }

        private static void DestroyCollider(GameObject go)
        {
            var col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
        }

        private void OnDestroy()
        {
            if (_mirrorCam != null) _mirrorCam.targetTexture = null;
            if (_renderTexture != null)
            {
                _renderTexture.Release();
                Destroy(_renderTexture);
            }
            if (_mirrorMat != null) Destroy(_mirrorMat);
            if (_frameMat != null) Destroy(_frameMat);
            if (_opaqueAlphaMat != null) Destroy(_opaqueAlphaMat);
            if (_avatarOnlyAlphaMat != null) Destroy(_avatarOnlyAlphaMat);
            if (_mirrorRoot != null) Destroy(_mirrorRoot);
        }
    }
}
