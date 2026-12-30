using UnityEngine;
using UnityEngine.Rendering;

namespace VRC2BeatSaber.UI
{
    /// <summary>
    /// Real 3D RenderTexture mirror placed beside the VRC2BeatSaber menu in VR.
    /// Shows a true horizontally-mirrored full-body reflection (including full head, ears,
    /// visor, PhysBones, and LipSync mouth!) while your VR HMD remains headless in 1st-person.
    /// Automatically disabled during gameplay (0 FPS cost in songs).
    /// </summary>
    public class VrcAvatarMirror : MonoBehaviour
    {
        public const string MirrorCameraName = "VRC2BS_MirrorCamera";
        private const int MirrorOnlyLayer = 30;
        private const int MirrorOnlyMask = 1 << MirrorOnlyLayer;

        private GameObject _mirrorRoot;
        private Camera _mirrorCam;
        private RenderTexture _renderTexture;
        private Material _mirrorMat;
        private Material _frameMat;
        private Material _opaqueAlphaMat;
        private bool _isVisible;

        private Transform _avatarTarget;
        private Renderer[] _cachedAvatarRenderers;
        private int[] _savedAvatarLayers;
        private bool _isMenuOpen;
        private bool _keepInMainMenu;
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
            else // "Haute" (crisp default with avatar-only layer = very fast!)
            {
                w = 1024; h = 1536; hz = 36f;
            }

            // Keep MSAA=1 on manual RenderTexture.Render() for 100% DX11 reliability across BS 1.29.1 -> 1.47.0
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

        public void ForceHideForGameplay()
        {
            _isMenuOpen = false;
            SetActiveInternal(false);
        }

        private void UpdateVisibility()
        {
            bool wantShow = (_isMenuOpen || _keepInMainMenu) && _avatarTarget != null;
            SetActiveInternal(wantShow);
        }

        private void EnsureCreated()
        {
            if (_mirrorRoot != null) return;

            _mirrorRoot = new GameObject("[VRC2BS] MenuMirror");
            _mirrorRoot.transform.SetParent(transform, false);

            // Positioned to the right of the Beat Saber main menu panel, facing slightly toward the player
            _mirrorRoot.transform.position = new Vector3(2.10f, 1.32f, 2.25f);
            _mirrorRoot.transform.rotation = Quaternion.Euler(0f, 34f, 0f);

            // RenderTexture sized by active AvatarQuality preset (depth=24, AA=1 -> never black on DX11!)
            ApplyQuality(Configuration.PluginConfig.Instance?.AvatarQuality);
            _renderTexture = new RenderTexture(_rtWidth, _rtHeight, 24, RenderTextureFormat.ARGB32)
            {
                name = "VRC2BS_MirrorRT",
                antiAliasing = 1,
                filterMode = FilterMode.Bilinear,
                useMipMap = false
            };
            _renderTexture.Create();

            // Outer frame (dark sleek border)
            GameObject frame = GameObject.CreatePrimitive(PrimitiveType.Quad);
            frame.name = "MirrorFrame";
            frame.layer = 0;
            frame.transform.SetParent(_mirrorRoot.transform, false);
            frame.transform.localPosition = new Vector3(0f, 0f, 0.015f);
            frame.transform.localScale = new Vector3(1.58f, 2.28f, 1f);
            DestroyCollider(frame);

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
            frame.GetComponent<MeshRenderer>().sharedMaterial = _frameMat;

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

            // Sprites/Default is guaranteed Unlit and present in ALL Beat Saber builds (1.29.1 -> 1.47.0),
            // never turns black from missing lights!
            Shader unlitTex = isSrp
                ? (Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Texture") ?? Shader.Find("Standard"))
                : (Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Texture") ?? Shader.Find("Standard"));
            _mirrorMat = new Material(unlitTex);
            _mirrorMat.mainTexture = _renderTexture;
            if (_mirrorMat.HasProperty("_BaseMap"))
                _mirrorMat.SetTexture("_BaseMap", _renderTexture);
            if (_mirrorMat.HasProperty("_BaseColor"))
                _mirrorMat.SetColor("_BaseColor", Color.white);
            if (_mirrorMat.HasProperty("_Color"))
                _mirrorMat.SetColor("_Color", Color.white);
            glass.GetComponent<MeshRenderer>().sharedMaterial = _mirrorMat;

            // Dedicated Mirror Camera (manually rendered at 30-45 Hz for minimal VR GPU overhead!)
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
            _mirrorCam.enabled = false; // Manual throttled Render() in LateUpdate
            // Render ONLY the isolated avatar layer (zero Beat Saber environment / fog planes / UI occlusion!)
            _mirrorCam.cullingMask = MirrorOnlyMask;
        }

        private void EnsureOpaqueAlphaMaterial()
        {
            if (_opaqueAlphaMat != null) return;
            Shader shader = Shader.Find("Hidden/Internal-Colored");
            if (shader == null) return;

            _opaqueAlphaMat = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            _opaqueAlphaMat.SetColor("_Color", new Color(0f, 0f, 0f, 1f));
            _opaqueAlphaMat.SetInt("_ZWrite", 0);
            _opaqueAlphaMat.SetInt("_ZTest", (int)CompareFunction.Always);
            _opaqueAlphaMat.SetInt("_Cull", (int)CullMode.Off);

            if (_opaqueAlphaMat.HasProperty("_ColorMask"))
            {
                _opaqueAlphaMat.SetInt("_ColorMask", (int)ColorWriteMask.Alpha);
                _opaqueAlphaMat.SetInt("_SrcBlend", (int)BlendMode.One);
                _opaqueAlphaMat.SetInt("_DstBlend", (int)BlendMode.Zero);
            }
            else
            {
                _opaqueAlphaMat.SetInt("_SrcBlend", (int)BlendMode.One);
                _opaqueAlphaMat.SetInt("_DstBlend", (int)BlendMode.One);
            }
        }

        private void ForceRenderTextureOpaqueAlpha()
        {
            if (_renderTexture == null) return;
            EnsureOpaqueAlphaMaterial();
            if (_opaqueAlphaMat == null) return;

            RenderTexture prev = RenderTexture.active;
            try
            {
                RenderTexture.active = _renderTexture;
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
            finally
            {
                RenderTexture.active = prev;
            }
        }

        private void SetActiveInternal(bool active)
        {
            if (active) EnsureCreated();
            _isVisible = active;
            _renderTimer = _renderInterval; // Render immediately on next frame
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

            // Keep mirror camera cleanly framed on the avatar from the front (~2.5m away)
            // so the full body (feet on floor -> ears at top) fits inside the mirror!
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

            // Isolate ONLY the avatar's renderers onto MirrorOnlyLayer during this render pass
            // so Beat Saber's environment/walls/blue fog planes NEVER obscure the reflection!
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
                // Beat Saber avatar shaders write AvatarBloom (often 0.0!) into the Alpha channel:
                // force Alpha=1.0 on the mirror RT so the avatar NEVER turns transparent/black!
                ForceRenderTextureOpaqueAlpha();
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
            if (_mirrorRoot != null) Destroy(_mirrorRoot);
        }
    }
}
