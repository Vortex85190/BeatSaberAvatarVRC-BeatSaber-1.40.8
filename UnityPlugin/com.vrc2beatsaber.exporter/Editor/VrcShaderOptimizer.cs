using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace VRC2BeatSaber.Editor
{
    [Serializable]
    public class ShaderConversionOptions
    {
        public Color defaultShadowTint = new Color(0.74f, 0.74f, 0.82f, 1f);
        public float defaultRimIntensity = 0.22f;
        public float defaultBloomAlpha = 0.0f;
        public float defaultEmissionBloom = 0.25f;
        public float defaultBrightness = 1.0f;
        public int maxTextureSize = 2048; // 0 = keep original
        public bool preserveTransparency = true;
        public bool keepOriginalEyeAndScreenShaders = true;
        public List<string> keepOriginalMaterialNames = new List<string>();
    }

    public class MaterialConversionSummary
    {
        public string materialName;
        public string originalShader;
        public string targetShader;
        public bool isTransparent;
        public bool hasEmission;
        public bool hasNormalMap;
    }

    /// <summary>
    /// Converts VRChat shaders (Poiyomi Toon/Pro/TwoPass, lilToon, MToon, UTS2, Standard, Dragon Eye, etc.)
    /// into lightweight Beat Saber VR Single-Pass Instanced Toon/Lit shaders (VRCBS/BeatSaberToon).
    /// Non-destructive: always creates new Material assets inside the temporary export directory.
    /// </summary>
    public static class VrcShaderOptimizer
    {
        public const string OpaqueShaderName = "VRCBS/BeatSaberToon";
        public const string TransparentShaderName = "VRCBS/BeatSaberToonTransparent";

        private static readonly string[] MainTexProps = { "_MainTex", "_BaseMap", "_AlbedoMap" };
        private static readonly string[] ColorProps = { "_Color", "_BaseColor", "_TintColor" };
        private static readonly string[] NormalProps = { "_BumpMap", "_NormalMap", "_DetailNormalMap" };
        private static readonly string[] NormalScaleProps = { "_BumpScale", "_NormalScale" };
        private static readonly string[] ShadowColorProps = { "_ShadowColor", "_1st_ShadeColor", "_ShadowTint", "_ShadeColor" };
        private static readonly string[] EmissionMapProps = { "_EmissionMap", "_EmissionMask", "_EmissionMap1", "_EmissionMask1", "_Emissive_Tex", "_EmissionMap0" };
        private static readonly string[] EmissionColorProps = { "_EmissionColor", "_EmissionColor0", "_EmissionColor1", "_EmissiveColor" };
        private static readonly string[] EmissionStrengthProps = { "_EmissionStrength", "_EmissionStrength0", "_EmissionStrength1", "_EmissiveStrength" };
        private static readonly string[] RimColorProps = { "_RimColor", "_RimLightColor" };
        private static readonly string[] CutoffProps = { "_Cutoff", "_AlphaCutoff", "_Clip" };
        private static readonly string[] CullProps = { "_Cull", "_CullMode" };

        private static readonly string[] KeepOriginalEyeAndScreenKeywords =
        {
            "eye", "eyes", "iris", "pupil", "cornea", "eyeball", "sclera", "oeil", "yeux", "dragoneye", "cateye",
            "screen", "ecran", "display", "monitor", "led", "lcd", "oled", "visor", "hud", "panel",
            "matrix", "pixel", "glitch", "hologram", "holo", "flipbook", "gif", "video", "tv", "proto"
        };

        public static bool IsEyeOrScreenMaterial(Material mat, string rendererName = "")
        {
            if (mat == null) return false;
            string combined = ((mat.name ?? "") + " " + (mat.shader != null ? mat.shader.name : "") + " " + (rendererName ?? "")).ToLowerInvariant();
            for (int i = 0; i < KeepOriginalEyeAndScreenKeywords.Length; i++)
            {
                string kw = KeepOriginalEyeAndScreenKeywords[i];
                if (ContainsTokenOrSubstring(combined, kw))
                    return true;
            }
            return false;
        }

        private static bool ContainsTokenOrSubstring(string text, string kw)
        {
            if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(kw)) return false;
            // Short keywords (<= 3 chars like "eye", "led", "lcd", "hud", "gif", "tv") require non-letter boundaries
            if (kw.Length <= 3)
            {
                int idx = 0;
                while ((idx = text.IndexOf(kw, idx, StringComparison.Ordinal)) >= 0)
                {
                    bool leftOk = idx == 0 || !char.IsLetter(text[idx - 1]);
                    int end = idx + kw.Length;
                    bool rightOk = end >= text.Length || !char.IsLetter(text[end]);
                    if (leftOk && rightOk) return true;
                    idx += kw.Length;
                }
                return false;
            }
            return text.Contains(kw);
        }

        private static bool ShouldKeepOriginalShader(Material src, string rendererName, ShaderConversionOptions options)
        {
            if (src == null || options == null) return false;
            if (options.keepOriginalMaterialNames != null && options.keepOriginalMaterialNames.Count > 0)
            {
                for (int i = 0; i < options.keepOriginalMaterialNames.Count; i++)
                {
                    if (string.Equals(options.keepOriginalMaterialNames[i], src.name, StringComparison.OrdinalIgnoreCase))
                        return true;
                }
            }
            return options.keepOriginalEyeAndScreenShaders && IsEyeOrScreenMaterial(src, rendererName);
        }

        public static List<MaterialConversionSummary> ConvertAvatarMaterials(
            GameObject clonedAvatarRoot,
            string tempAssetFolder,
            ShaderConversionOptions options,
            out int originalCount,
            out int optimizedCount)
        {
            var summaries = new List<MaterialConversionSummary>();
            Shader opaqueShader = Shader.Find(OpaqueShaderName);
            Shader transparentShader = Shader.Find(TransparentShaderName);

            if (opaqueShader == null)
            {
                throw new InvalidOperationException(
                    $"Shader '{OpaqueShaderName}' introuvable. Vérifie que VRCBS_BeatSaberToon.shader est présent dans le projet.");
            }
            if (transparentShader == null)
                transparentShader = opaqueShader;

            var convertedCache = new Dictionary<Material, Material>();
            var resizedTexCache = new Dictionary<Texture, Texture2D>();
            var originalSet = new HashSet<Material>();

            var renderers = clonedAvatarRoot.GetComponentsInChildren<Renderer>(true);
            foreach (var r in renderers)
            {
                var shared = r.sharedMaterials;
                bool changed = false;

                for (int i = 0; i < shared.Length; i++)
                {
                    Material src = shared[i];
                    if (src == null) continue;
                    originalSet.Add(src);

                    if (!convertedCache.TryGetValue(src, out Material dst))
                    {
                        if (ShouldKeepOriginalShader(src, r.gameObject.name, options))
                        {
                            dst = new Material(src)
                            {
                                name = SanitizeAssetName(src.name) + "_Orig",
                                enableInstancing = true
                            };
                            string assetPath = AssetDatabase.GenerateUniqueAssetPath($"{tempAssetFolder}/{dst.name}.mat");
                            AssetDatabase.CreateAsset(dst, assetPath);

                            string origSh = src.shader != null ? src.shader.name : "(None)";
                            summaries.Add(new MaterialConversionSummary
                            {
                                materialName = src.name,
                                originalShader = origSh,
                                targetShader = $"{origSh} (Conservé)",
                                isTransparent = DetectTransparent(src, origSh),
                                hasEmission = true,
                                hasNormalMap = false
                            });
                        }
                        else
                        {
                            dst = CreateOptimizedMaterial(
                                src,
                                opaqueShader,
                                transparentShader,
                                tempAssetFolder,
                                options,
                                resizedTexCache,
                                out MaterialConversionSummary summary);
                            summaries.Add(summary);
                        }

                        convertedCache[src] = dst;
                    }

                    shared[i] = dst;
                    changed = true;
                }

                if (changed)
                    r.sharedMaterials = shared;
            }

            originalCount = originalSet.Count;
            optimizedCount = convertedCache.Count;
            return summaries;
        }

        private static Material CreateOptimizedMaterial(
            Material src,
            Shader opaqueShader,
            Shader transparentShader,
            string tempAssetFolder,
            ShaderConversionOptions options,
            Dictionary<Texture, Texture2D> resizedTexCache,
            out MaterialConversionSummary summary)
        {
            string origShaderName = src.shader != null ? src.shader.name : "(None)";
            bool isTransparent = options.preserveTransparency && DetectTransparent(src, origShaderName);
            bool isCutout = !isTransparent && DetectCutout(src, origShaderName);

            Shader targetShader = isTransparent ? transparentShader : opaqueShader;
            var dst = new Material(targetShader)
            {
                name = SanitizeAssetName(src.name) + "_VRCBS",
                enableInstancing = true
            };

            // Main texture & tiling/offset
            Texture mainTex = FindTexture(src, MainTexProps, out Vector2 mainScale, out Vector2 mainOffset);
            if (mainTex != null)
            {
                dst.SetTexture("_MainTex", MaybeResizeTexture(mainTex, options.maxTextureSize, false, tempAssetFolder, resizedTexCache));
                dst.SetTextureScale("_MainTex", mainScale);
                dst.SetTextureOffset("_MainTex", mainOffset);
            }

            // Base color
            Color baseColor = FindColor(src, ColorProps, Color.white);
            if (!isTransparent) baseColor.a = 1f;
            dst.SetColor("_Color", baseColor);
            dst.SetFloat("_Brightness", options.defaultBrightness);

            // Shadow tint
            Color shadowTint = FindColor(src, ShadowColorProps, options.defaultShadowTint);
            // Clamp overly dark/black Poiyomi shadow colors that look muddy in Beat Saber
            shadowTint.r = Mathf.Clamp(shadowTint.r, 0.35f, 0.95f);
            shadowTint.g = Mathf.Clamp(shadowTint.g, 0.35f, 0.95f);
            shadowTint.b = Mathf.Clamp(shadowTint.b, 0.35f, 0.95f);
            shadowTint.a = 1f;
            dst.SetColor("_ShadowColor", shadowTint);

            // Rim light
            Color rimColor = FindColor(src, RimColorProps, Color.white);
            dst.SetColor("_RimColor", rimColor);
            dst.SetFloat("_RimIntensity", options.defaultRimIntensity);

            // Normal map (opaque shader)
            bool hasNormal = false;
            if (!isTransparent && dst.HasProperty("_BumpMap"))
            {
                Texture normalTex = FindTexture(src, NormalProps, out _, out _);
                if (normalTex != null)
                {
                    dst.SetTexture("_BumpMap", MaybeResizeTexture(normalTex, options.maxTextureSize, true, tempAssetFolder, resizedTexCache));
                    float bumpScale = FindFloat(src, NormalScaleProps, 1.0f);
                    dst.SetFloat("_BumpScale", Mathf.Clamp(bumpScale, 0f, 2f));
                    hasNormal = true;
                }
            }

            // Emission
            bool hasEmission = false;
            Texture emTex = FindTexture(src, EmissionMapProps, out Vector2 emScale, out Vector2 emOffset);
            Color emColor = FindColor(src, EmissionColorProps, Color.black);
            float emStrength = FindFloat(src, EmissionStrengthProps, 1.0f);

            // Poiyomi often gates emission behind _EnableEmission or _EmissionStrength > 0
            bool poiEmissionDisabled = src.HasProperty("_EnableEmission") && src.GetFloat("_EnableEmission") < 0.5f;
            if (poiEmissionDisabled)
            {
                emStrength = 0f;
            }

            if (emStrength > 0.001f && (emTex != null || emColor.maxColorComponent > 0.01f))
            {
                if (emTex != null)
                {
                    dst.SetTexture("_EmissionMap", MaybeResizeTexture(emTex, options.maxTextureSize, false, tempAssetFolder, resizedTexCache));
                    dst.SetTextureScale("_EmissionMap", emScale);
                    dst.SetTextureOffset("_EmissionMap", emOffset);
                }
                else
                {
                    // Solid color emission without texture -> use white texture so color applies cleanly
                    dst.SetTexture("_EmissionMap", Texture2D.whiteTexture);
                }
                dst.SetColor("_EmissionColor", emColor.maxColorComponent > 0.001f ? emColor : Color.white);
                dst.SetFloat("_EmissionStrength", Mathf.Clamp(emStrength, 0f, 3f));
                hasEmission = true;
            }
            else
            {
                dst.SetColor("_EmissionColor", Color.black);
                dst.SetFloat("_EmissionStrength", 0f);
            }

            // Detect Poiyomi / VRChat AudioLink properties (including POI_AL_DECAL screens!) so Beat Saber music blasts neon light!
            bool hasAudioLink = DetectAudioLink(src, out int audioBand);
            if (hasAudioLink && !hasEmission)
            {
                // Poiyomi AudioLink Decal / Screen (e.g., Ultra_MidScreen) with black base _EmissionColor -> enable neon equalizer glow!
                Color decalCol = FindColor(src, new[] { "_ALDecalVolumeColorMid", "_ALDecalVolumeColorLow", "_ALDecalVolumeColorHigh" }, new Color(0.05f, 0.92f, 1.0f, 1f));
                Texture decalMask = FindTexture(src, new[] { "_ALDecalColorMask", "_EmissionMask", "_EmissionMask1" }, out Vector2 dScale, out Vector2 dOffset);
                dst.SetTexture("_EmissionMap", decalMask != null ? MaybeResizeTexture(decalMask, options.maxTextureSize, false, tempAssetFolder, resizedTexCache) : Texture2D.whiteTexture);
                if (decalMask != null)
                {
                    dst.SetTextureScale("_EmissionMap", dScale);
                    dst.SetTextureOffset("_EmissionMap", dOffset);
                }
                dst.SetColor("_EmissionColor", decalCol.maxColorComponent > 0.02f ? decalCol : new Color(0.05f, 0.92f, 1.0f, 1f));
                dst.SetFloat("_EmissionStrength", 1.5f);
                hasEmission = true;
            }

            if (hasAudioLink && hasEmission && dst.HasProperty("_AudioLinkEnabled"))
            {
                dst.SetFloat("_AudioLinkEnabled", 1f);
                dst.SetFloat("_AudioLinkBand", audioBand);
                dst.SetFloat("_AudioLinkStrength", 3.2f);
                if (dst.HasProperty("_EmissionBloom"))
                    dst.SetFloat("_EmissionBloom", 0.90f);
            }
            else if (dst.HasProperty("_AudioLinkEnabled"))
            {
                dst.SetFloat("_AudioLinkEnabled", 0f);
            }

            // Cull mode (keep double-sided for fur cards/ears/clothes)
            float cull = FindFloat(src, CullProps, isTransparent ? 0f : 2f);
            dst.SetFloat("_Cull", cull);

            // Cutout & Beat Saber Bloom Alpha
            if (!isTransparent)
            {
                dst.SetFloat("_AlphaCutout", isCutout ? 1f : 0f);
                if (isCutout)
                {
                    dst.SetFloat("_Cutoff", Mathf.Clamp01(FindFloat(src, CutoffProps, 0.5f)));
                    dst.renderQueue = 2450; // AlphaTest
                }
                dst.SetFloat("_BloomAlpha", options.defaultBloomAlpha);
                dst.SetFloat("_EmissionBloom", hasAudioLink ? 0.90f : options.defaultEmissionBloom);
            }

            // Persist material as temporary asset so AssetBundle packs it cleanly
            string matPath = AssetDatabase.GenerateUniqueAssetPath($"{tempAssetFolder}/{dst.name}.mat");
            AssetDatabase.CreateAsset(dst, matPath);

            summary = new MaterialConversionSummary
            {
                materialName = src.name,
                originalShader = origShaderName,
                targetShader = targetShader.name,
                isTransparent = isTransparent,
                hasEmission = hasEmission,
                hasNormalMap = hasNormal
            };

            return dst;
        }

        private static bool DetectAudioLink(Material mat, out int band)
        {
            band = 0;
            if (mat == null) return false;

            bool enabled = mat.IsKeywordEnabled("POI_AUDIOLINK")
                || mat.IsKeywordEnabled("AUDIOLINK")
                || FindFloat(mat, new[] { "_EmissionAL0Enabled", "_EmissionAL1Enabled", "_EmissionAL2Enabled", "_EmissionAL3Enabled", "_AudioLinkEnabled", "_EnableAudioLink" }, 0f) > 0.5f
                || FindFloat(mat, new[] { "_ALDecalLowEmission", "_ALDecalMidEmission", "_ALDecalHighEmission" }, 0f) > 0.1f;

            if (!enabled) return false;

            float b = FindFloat(mat, new[] { "_EmissionAL0MultipliersBand", "_EmissionAL1MultipliersBand", "_EmissionAL2StrengthBand", "_EmissionAL3MultipliersBand", "_AudioLinkBand" }, 0f);
            band = Mathf.Clamp(Mathf.RoundToInt(b), 0, 3);
            return true;
        }

        private static bool DetectTransparent(Material mat, string shaderName)
        {
            string lowerShader = shaderName.ToLowerInvariant();
            string lowerMat = mat.name.ToLowerInvariant();

            if (lowerShader.Contains("transparent") || lowerShader.Contains("fade") || lowerShader.Contains("glass"))
                return true;
            if (lowerMat.Contains("transparent") || lowerMat.Contains("eyeglass") || lowerMat.Contains("glass") || lowerMat.Contains("lens"))
                return true;

            string renderType = mat.GetTag("RenderType", false, "");
            if (renderType.Equals("Transparent", StringComparison.OrdinalIgnoreCase))
                return true;

            if (mat.renderQueue >= 3000)
                return true;

            // Poiyomi / Standard _Mode: 0=Opaque, 1=Cutout, 2=Fade, 3=Transparent
            if (mat.HasProperty("_Mode"))
            {
                int mode = Mathf.RoundToInt(mat.GetFloat("_Mode"));
                if (mode == 2 || mode == 3) return true;
            }

            return false;
        }

        private static bool DetectCutout(Material mat, string shaderName)
        {
            string lowerShader = shaderName.ToLowerInvariant();
            if (lowerShader.Contains("cutout")) return true;

            string renderType = mat.GetTag("RenderType", false, "");
            if (renderType.Equals("TransparentCutout", StringComparison.OrdinalIgnoreCase))
                return true;

            if (mat.renderQueue >= 2400 && mat.renderQueue < 2900)
                return true;

            if (mat.HasProperty("_Mode") && Mathf.RoundToInt(mat.GetFloat("_Mode")) == 1)
                return true;

            if (mat.IsKeywordEnabled("_ALPHATEST_ON"))
                return true;

            return false;
        }

        private static Texture MaybeResizeTexture(
            Texture src,
            int maxSize,
            bool isNormalMap,
            string tempAssetFolder,
            Dictionary<Texture, Texture2D> cache)
        {
            if (src == null || maxSize <= 0) return src;
            if (!(src is Texture2D tex2D)) return src;
            if (tex2D.width <= maxSize && tex2D.height <= maxSize) return src;
            if (isNormalMap) return src; // Preserve normal map encoding precision

            if (cache.TryGetValue(src, out Texture2D cached))
                return cached;

            try
            {
                float scale = Mathf.Min((float)maxSize / tex2D.width, (float)maxSize / tex2D.height);
                int w = Mathf.Max(4, Mathf.RoundToInt(tex2D.width * scale));
                int h = Mathf.Max(4, Mathf.RoundToInt(tex2D.height * scale));

                RenderTexture rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                RenderTexture prev = RenderTexture.active;
                Graphics.Blit(tex2D, rt);
                RenderTexture.active = rt;

                var resized = new Texture2D(w, h, TextureFormat.RGBA32, true, false)
                {
                    name = SanitizeAssetName(tex2D.name) + $"_{maxSize}"
                };
                resized.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                resized.Apply(true, false);
                resized.Compress(false);

                RenderTexture.active = prev;
                RenderTexture.ReleaseTemporary(rt);

                string texPath = AssetDatabase.GenerateUniqueAssetPath($"{tempAssetFolder}/{resized.name}.asset");
                AssetDatabase.CreateAsset(resized, texPath);
                cache[src] = resized;
                return resized;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[VRC2BS] Redimensionnement ignoré pour {tex2D.name}: {ex.Message}");
                return src;
            }
        }

        private static Texture FindTexture(Material mat, string[] names, out Vector2 scale, out Vector2 offset)
        {
            scale = Vector2.one;
            offset = Vector2.zero;
            foreach (string n in names)
            {
                if (mat.HasProperty(n))
                {
                    Texture t = mat.GetTexture(n);
                    if (t != null)
                    {
                        scale = mat.GetTextureScale(n);
                        offset = mat.GetTextureOffset(n);
                        return t;
                    }
                }
            }
            return null;
        }

        private static Color FindColor(Material mat, string[] names, Color def)
        {
            foreach (string n in names)
            {
                if (mat.HasProperty(n))
                    return mat.GetColor(n);
            }
            return def;
        }

        private static float FindFloat(Material mat, string[] names, float def)
        {
            foreach (string n in names)
            {
                if (mat.HasProperty(n))
                    return mat.GetFloat(n);
            }
            return def;
        }

        public static string SanitizeAssetName(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "Asset";
            char[] invalid = System.IO.Path.GetInvalidFileNameChars();
            foreach (char c in invalid)
                raw = raw.Replace(c, '_');
            return raw.Replace('/', '_').Replace('\\', '_').Replace(':', '_');
        }
    }
}
