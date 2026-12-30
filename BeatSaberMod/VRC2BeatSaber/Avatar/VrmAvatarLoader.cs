using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using VRC2BeatSaber.Models;
using Logger = IPA.Logging.Logger;

namespace VRC2BeatSaber.Avatar
{
    /// <summary>
    /// Built-in zero-dependency VRM (0.x & 1.0 / GLB 2.0) loader for VRC2BeatSaber.
    /// Builds the Unity GameObject, SkinnedMeshRenderers, Materials, Textures, BlendShapes (LipSync/Blink),
    /// and a full VrcBsAvatarManifest so .vrm avatars work identically to .vrcbs avatars!
    /// </summary>
    internal static class VrmAvatarLoader
    {
        private const uint GlbMagic = 0x46546C67; // "glTF"
        private const uint ChunkJson = 0x4E4F534A; // "JSON"
        private const uint ChunkBin = 0x004E4942;  // "BIN\0"

        public static bool TryLoadVrm(
            string filePath,
            string displayName,
            Logger log,
            out GameObject rootObject,
            out VrcBsAvatarManifest manifest)
        {
            rootObject = null;
            manifest = null;

            byte[] glbBytes = File.ReadAllBytes(filePath);
            if (glbBytes.Length < 20) return false;

            using var ms = new MemoryStream(glbBytes);
            using var br = new BinaryReader(ms);

            uint magic = br.ReadUInt32();
            uint version = br.ReadUInt32();
            uint totalLength = br.ReadUInt32();
            if (magic != GlbMagic || version != 2)
            {
                log?.Error($"Fichier .vrm invalide (pas GLB 2.0) : {filePath}");
                return false;
            }

            string jsonText = null;
            byte[] binChunk = null;
            while (ms.Position + 8 <= ms.Length && ms.Position < totalLength)
            {
                uint chunkLen = br.ReadUInt32();
                uint chunkType = br.ReadUInt32();
                if (ms.Position + chunkLen > ms.Length) break;

                byte[] chunkData = br.ReadBytes((int)chunkLen);
                if (chunkType == ChunkJson && jsonText == null)
                    jsonText = System.Text.Encoding.UTF8.GetString(chunkData);
                else if (chunkType == ChunkBin && binChunk == null)
                    binChunk = chunkData;
            }

            if (string.IsNullOrEmpty(jsonText) || binChunk == null)
            {
                log?.Error($"Chunks JSON/BIN manquants dans {filePath}");
                return false;
            }

            var gltf = JObject.Parse(jsonText);
            var textures = LoadTextures(gltf, binChunk);
            var materials = LoadMaterials(gltf, textures);

            var root = new GameObject($"[VRC2BS] {displayName}");
            UnityEngine.Object.DontDestroyOnLoad(root);

            // VRM 0.x models face -Z in glTF (180 deg reversed compared to Unity +Z forward); VRM 1.0 faces +Z.
            bool isVrm0 = gltf["extensions"]?["VRM"] != null && gltf["extensions"]?["VRMC_vrm"] == null;
            var modelPivot = new GameObject("VrmPivot").transform;
            modelPivot.SetParent(root.transform, false);
            if (isVrm0)
                modelPivot.localRotation = Quaternion.Euler(0f, 180f, 0f);

            var nodesArr = gltf["nodes"] as JArray ?? new JArray();
            var nodeTransforms = new Transform[nodesArr.Count];
            for (int i = 0; i < nodesArr.Count; i++)
            {
                var nodeObj = (JObject)nodesArr[i];
                string nodeName = nodeObj["name"]?.ToString() ?? $"Node_{i}";
                nodeTransforms[i] = new GameObject(nodeName).transform;
            }

            var hasParent = new bool[nodesArr.Count];
            for (int i = 0; i < nodesArr.Count; i++)
            {
                var nodeObj = (JObject)nodesArr[i];
                if (nodeObj["children"] is JArray children)
                {
                    foreach (var cToken in children)
                    {
                        int cIdx = cToken.Value<int>();
                        if (cIdx >= 0 && cIdx < nodeTransforms.Length)
                        {
                            nodeTransforms[cIdx].SetParent(nodeTransforms[i], false);
                            hasParent[cIdx] = true;
                        }
                    }
                }
            }

            for (int i = 0; i < nodesArr.Count; i++)
            {
                if (!hasParent[i])
                    nodeTransforms[i].SetParent(modelPivot, false);
                ApplyNodeTransform((JObject)nodesArr[i], nodeTransforms[i]);
            }

            var meshesArr = gltf["meshes"] as JArray;
            var skinsArr = gltf["skins"] as JArray;
            if (meshesArr != null)
            {
                for (int i = 0; i < nodesArr.Count; i++)
                {
                    var nodeObj = (JObject)nodesArr[i];
                    int? meshIdx = nodeObj["mesh"]?.Value<int?>();
                    if (!meshIdx.HasValue || meshIdx.Value < 0 || meshIdx.Value >= meshesArr.Count)
                        continue;

                    int? skinIdx = nodeObj["skin"]?.Value<int?>();
                    Transform[] skinBones = null;
                    Matrix4x4[] inverseBindPoses = null;

                    if (skinIdx.HasValue && skinsArr != null && skinIdx.Value >= 0 && skinIdx.Value < skinsArr.Count)
                    {
                        var skinObj = (JObject)skinsArr[skinIdx.Value];
                        if (skinObj["joints"] is JArray jointsArr)
                        {
                            skinBones = new Transform[jointsArr.Count];
                            for (int j = 0; j < jointsArr.Count; j++)
                            {
                                int jIdx = jointsArr[j].Value<int>();
                                skinBones[j] = jIdx >= 0 && jIdx < nodeTransforms.Length ? nodeTransforms[jIdx] : root.transform;
                            }

                            int? ibmAcc = skinObj["inverseBindMatrices"]?.Value<int?>();
                            if (ibmAcc.HasValue)
                                inverseBindPoses = ReadMatrix4x4Accessor(gltf, binChunk, ibmAcc.Value);
                            if (inverseBindPoses == null || inverseBindPoses.Length != skinBones.Length)
                            {
                                inverseBindPoses = new Matrix4x4[skinBones.Length];
                                for (int b = 0; b < skinBones.Length; b++)
                                    inverseBindPoses[b] = skinBones[b].worldToLocalMatrix * root.transform.localToWorldMatrix;
                            }
                        }
                    }

                    BuildMeshForNode(
                        gltf, binChunk, (JObject)meshesArr[meshIdx.Value],
                        nodeTransforms[i].gameObject, materials, skinBones, inverseBindPoses);
                }
            }

            manifest = BuildManifest(gltf, root.transform, nodeTransforms, displayName);
            rootObject = root;
            return true;
        }

        private static VrcBsAvatarManifest BuildManifest(
            JObject gltf,
            Transform root,
            Transform[] nodeTransforms,
            string displayName)
        {
            var m = new VrcBsAvatarManifest
            {
                avatarName = displayName,
                bones = new VrcBsHumanoidBoneMap()
            };

            string GetRelPath(Transform tf)
            {
                if (tf == null) return "";
                var stack = new Stack<string>();
                Transform cur = tf;
                while (cur != null && cur != root)
                {
                    stack.Push(cur.name);
                    cur = cur.parent;
                }
                return string.Join("/", stack);
            }

            var boneMap = new Dictionary<string, Transform>(StringComparer.OrdinalIgnoreCase);
            if (gltf["extensions"]?["VRM"]?["humanoid"]?["humanBones"] is JArray vrm0Bones)
            {
                foreach (var entry in vrm0Bones)
                {
                    string bName = entry["bone"]?.ToString();
                    int? nIdx = entry["node"]?.Value<int?>();
                    if (!string.IsNullOrEmpty(bName) && nIdx.HasValue && nIdx.Value >= 0 && nIdx.Value < nodeTransforms.Length)
                        boneMap[bName] = nodeTransforms[nIdx.Value];
                }
            }
            else if (gltf["extensions"]?["VRMC_vrm"]?["humanoid"]?["humanBones"] is JObject vrm1Bones)
            {
                foreach (var prop in vrm1Bones.Properties())
                {
                    int? nIdx = prop.Value["node"]?.Value<int?>();
                    if (nIdx.HasValue && nIdx.Value >= 0 && nIdx.Value < nodeTransforms.Length)
                        boneMap[prop.Name] = nodeTransforms[nIdx.Value];
                }
            }

            string P(string key) => boneMap.TryGetValue(key, out Transform tf) ? GetRelPath(tf) : "";

            m.bones.hips = P("hips");
            m.bones.spine = P("spine");
            m.bones.chest = P("chest");
            m.bones.upperChest = P("upperChest");
            m.bones.neck = P("neck");
            m.bones.head = P("head");
            m.bones.leftEye = P("leftEye");
            m.bones.rightEye = P("rightEye");
            m.bones.jaw = P("jaw");
            m.bones.leftShoulder = P("leftShoulder");
            m.bones.leftUpperArm = P("leftUpperArm");
            m.bones.leftLowerArm = P("leftLowerArm");
            m.bones.leftHand = P("leftHand");
            m.bones.rightShoulder = P("rightShoulder");
            m.bones.rightUpperArm = P("rightUpperArm");
            m.bones.rightLowerArm = P("rightLowerArm");
            m.bones.rightHand = P("rightHand");
            m.bones.leftUpperLeg = P("leftUpperLeg");
            m.bones.leftLowerLeg = P("leftLowerLeg");
            m.bones.leftFoot = P("leftFoot");
            m.bones.leftToes = P("leftToes");
            m.bones.rightUpperLeg = P("rightUpperLeg");
            m.bones.rightLowerLeg = P("rightLowerLeg");
            m.bones.rightFoot = P("rightFoot");
            m.bones.rightToes = P("rightToes");

            if (boneMap.TryGetValue("head", out Transform headTf))
            {
                float headY = headTf.position.y - root.position.y;
                m.eyeHeight = Mathf.Clamp(headY + 0.08f, 0.7f, 2.4f);
                m.avatarHeight = Mathf.Clamp(m.eyeHeight + 0.12f, 0.8f, 2.5f);
                m.viewPosition = new Vec3Data(0f, m.eyeHeight, 0.07f);
            }

            if (boneMap.TryGetValue("leftHand", out Transform lh) && boneMap.TryGetValue("rightHand", out Transform rh))
            {
                float span = Vector3.Distance(lh.position, rh.position);
                if (span > 0.4f && span < 3.0f) m.armSpan = span;
            }

            if (!string.IsNullOrEmpty(m.bones.head))
                m.firstPersonHiddenBonePaths.Add(m.bones.head);

            // Detect Blink & LipSync blendshapes on SkinnedMeshRenderers
            foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (smr.sharedMesh == null || smr.sharedMesh.blendShapeCount == 0) continue;
                string rel = GetRelPath(smr.transform);
                for (int b = 0; b < smr.sharedMesh.blendShapeCount; b++)
                {
                    string bsName = smr.sharedMesh.GetBlendShapeName(b);
                    string lower = bsName.ToLowerInvariant();
                    if (string.IsNullOrEmpty(m.blinkRendererPath) && (lower.Contains("blink") || lower == "fcl_eye_close"))
                    {
                        m.blinkRendererPath = rel;
                        if (!m.blinkBlendShapeNames.Contains(bsName)) m.blinkBlendShapeNames.Add(bsName);
                    }
                    if (string.IsNullOrEmpty(m.lipSyncRendererPath) && (lower.Contains("vrc.v_") || lower.Contains("mth_a") || lower == "a" || lower == "aa"))
                    {
                        m.lipSyncRendererPath = rel;
                    }
                    if (rel == m.lipSyncRendererPath)
                    {
                        if (string.IsNullOrEmpty(m.visemes.aa) && (lower.EndsWith("_aa") || lower.EndsWith("_a") || lower == "a" || lower == "aa")) m.visemes.aa = bsName;
                        else if (string.IsNullOrEmpty(m.visemes.ih) && (lower.EndsWith("_ih") || lower.EndsWith("_i") || lower == "i" || lower == "ih")) m.visemes.ih = bsName;
                        else if (string.IsNullOrEmpty(m.visemes.ou) && (lower.EndsWith("_ou") || lower.EndsWith("_u") || lower == "u" || lower == "ou")) m.visemes.ou = bsName;
                        else if (string.IsNullOrEmpty(m.visemes.ee) && (lower.EndsWith("_e") || lower == "e" || lower == "ee")) m.visemes.ee = bsName;
                        else if (string.IsNullOrEmpty(m.visemes.oh) && (lower.EndsWith("_oh") || lower.EndsWith("_o") || lower == "o" || lower == "oh")) m.visemes.oh = bsName;
                    }
                }
            }

            return m;
        }

        private static void ApplyNodeTransform(JObject nodeObj, Transform tf)
        {
            if (nodeObj["matrix"] is JArray mat && mat.Count == 16)
            {
                Matrix4x4 m = new Matrix4x4();
                for (int r = 0; r < 4; r++)
                    for (int c = 0; c < 4; c++)
                        m[r, c] = mat[c * 4 + r].Value<float>();
                Vector3 pos = m.GetColumn(3);
                tf.localPosition = new Vector3(-pos.x, pos.y, pos.z);
                Quaternion q = m.rotation;
                tf.localRotation = new Quaternion(q.x, -q.y, -q.z, q.w);
                tf.localScale = m.lossyScale;
                return;
            }
            if (nodeObj["translation"] is JArray t && t.Count >= 3)
                tf.localPosition = new Vector3(-t[0].Value<float>(), t[1].Value<float>(), t[2].Value<float>());
            if (nodeObj["rotation"] is JArray rArr && rArr.Count >= 4)
                tf.localRotation = new Quaternion(rArr[0].Value<float>(), -rArr[1].Value<float>(), -rArr[2].Value<float>(), rArr[3].Value<float>());
            if (nodeObj["scale"] is JArray s && s.Count >= 3)
                tf.localScale = new Vector3(s[0].Value<float>(), s[1].Value<float>(), s[2].Value<float>());
        }

        private static List<Texture2D> LoadTextures(JObject gltf, byte[] binChunk)
        {
            var result = new List<Texture2D>();
            var texturesArr = gltf["textures"] as JArray;
            var imagesArr = gltf["images"] as JArray;
            var bufferViewsArr = gltf["bufferViews"] as JArray;
            if (texturesArr == null || imagesArr == null || bufferViewsArr == null) return result;

            var imageCache = new Dictionary<int, Texture2D>();
            foreach (var texToken in texturesArr)
            {
                int? srcIdx = texToken["source"]?.Value<int?>();
                if (!srcIdx.HasValue || srcIdx.Value < 0 || srcIdx.Value >= imagesArr.Count)
                {
                    result.Add(null);
                    continue;
                }
                if (imageCache.TryGetValue(srcIdx.Value, out Texture2D cached))
                {
                    result.Add(cached);
                    continue;
                }

                Texture2D tex = null;
                try
                {
                    var imgObj = (JObject)imagesArr[srcIdx.Value];
                    int? bvIdx = imgObj["bufferView"]?.Value<int?>();
                    if (bvIdx.HasValue && bvIdx.Value >= 0 && bvIdx.Value < bufferViewsArr.Count)
                    {
                        var bv = (JObject)bufferViewsArr[bvIdx.Value];
                        int offset = bv["byteOffset"]?.Value<int>() ?? 0;
                        int length = bv["byteLength"]?.Value<int>() ?? 0;
                        if (offset >= 0 && length > 0 && offset + length <= binChunk.Length)
                        {
                            byte[] imgBytes = new byte[length];
                            Buffer.BlockCopy(binChunk, offset, imgBytes, 0, length);
                            tex = new Texture2D(2, 2, TextureFormat.RGBA32, true);
                            if (!ImageConversion.LoadImage(tex, imgBytes, false))
                            {
                                UnityEngine.Object.Destroy(tex);
                                tex = null;
                            }
                        }
                    }
                }
                catch { tex = null; }
                imageCache[srcIdx.Value] = tex;
                result.Add(tex);
            }
            return result;
        }

        private static Shader FindUnlitShader(Shader[] loadedShaders, params string[] names)
        {
            for (int i = 0; i < names.Length; i++)
            {
                string n = names[i];
                Shader s = Shader.Find(n);
                if (s != null && s.isSupported) return s;
                if (loadedShaders != null)
                {
                    for (int j = 0; j < loadedShaders.Length; j++)
                    {
                        Shader cand = loadedShaders[j];
                        if (cand != null && cand.isSupported && string.Equals(cand.name, n, StringComparison.OrdinalIgnoreCase))
                            return cand;
                    }
                }
            }
            return null;
        }

        private static List<Material> LoadMaterials(JObject gltf, List<Texture2D> textures)
        {
            var result = new List<Material>();
            bool isSrp = GraphicsSettings.currentRenderPipeline != null;
            Shader[] loadedShaders = isSrp ? Resources.FindObjectsOfTypeAll<Shader>() : null;

            // Beat Saber scenes have no directional lights on the avatar layer and disable light/reflection probes.
            // Custom/Glowing does NOT sample _MainTex properly on avatars, so use true Unlit shaders (Sprites/Default, Unlit/Texture).
            Shader opaqueTexShader = isSrp
                ? FindUnlitShader(loadedShaders, "Universal Render Pipeline/Unlit", "Unlit/Texture", "Sprites/Default")
                : FindUnlitShader(loadedShaders, "Sprites/Default", "Unlit/Texture");

            Shader colorOnlyShader = isSrp
                ? FindUnlitShader(loadedShaders, "Universal Render Pipeline/Unlit", "Unlit/Color", "Sprites/Default")
                : FindUnlitShader(loadedShaders, "Unlit/Color", "Sprites/Default");

            Shader cutoutShader = isSrp
                ? FindUnlitShader(loadedShaders, "Universal Render Pipeline/Unlit", "Unlit/Transparent Cutout", "Sprites/Default")
                : FindUnlitShader(loadedShaders, "Unlit/Transparent Cutout", "Sprites/Default", "Unlit/Texture");

            Shader transparentShader = isSrp
                ? FindUnlitShader(loadedShaders, "Universal Render Pipeline/Unlit", "Sprites/Default", "Unlit/Transparent")
                : FindUnlitShader(loadedShaders, "Sprites/Default", "Unlit/Transparent", "Unlit/Texture");

            Shader fallbackShader = opaqueTexShader ?? colorOnlyShader ?? Shader.Find("Sprites/Default");
            float brightness = Mathf.Clamp(Configuration.PluginConfig.Instance?.AvatarBrightness ?? 1.0f, 0.25f, 2.0f);

            var matsArr = gltf["materials"] as JArray;
            var vrm0MatProps = gltf["extensions"]?["VRM"]?["materialProperties"] as JArray;
            if (matsArr == null) return result;

            for (int i = 0; i < matsArr.Count; i++)
            {
                var matObj = (JObject)matsArr[i];
                var vrm0Props = (vrm0MatProps != null && i < vrm0MatProps.Count) ? vrm0MatProps[i] as JObject : null;

                Color baseColor = Color.white;
                Texture2D mainTex = null;

                var pbr = matObj["pbrMetallicRoughness"] as JObject;
                if (pbr != null)
                {
                    if (pbr["baseColorFactor"] is JArray bcf && bcf.Count >= 4)
                        baseColor = new Color(bcf[0].Value<float>(), bcf[1].Value<float>(), bcf[2].Value<float>(), bcf[3].Value<float>());

                    int? texIdx = pbr["baseColorTexture"]?["index"]?.Value<int?>();
                    if (texIdx.HasValue && texIdx.Value >= 0 && texIdx.Value < textures.Count)
                        mainTex = textures[texIdx.Value];
                }

                // Fallback to VRM 0.x MToon materialProperties if glTF PBR properties were omitted
                if (mainTex == null && vrm0Props?["textureProperties"]?["_MainTex"] != null)
                {
                    int? vrmTexIdx = vrm0Props["textureProperties"]["_MainTex"]?.Value<int?>();
                    if (vrmTexIdx.HasValue && vrmTexIdx.Value >= 0 && vrmTexIdx.Value < textures.Count)
                        mainTex = textures[vrmTexIdx.Value];
                }
                if (pbr?["baseColorFactor"] == null && vrm0Props?["vectorProperties"]?["_Color"] is JArray vrmCol && vrmCol.Count >= 4)
                {
                    baseColor = new Color(vrmCol[0].Value<float>(), vrmCol[1].Value<float>(), vrmCol[2].Value<float>(), vrmCol[3].Value<float>());
                }

                string alphaMode = matObj["alphaMode"]?.ToString();
                bool isTransparent = string.Equals(alphaMode, "BLEND", StringComparison.OrdinalIgnoreCase);
                bool isCutout = !isTransparent && string.Equals(alphaMode, "MASK", StringComparison.OrdinalIgnoreCase);
                float cutoff = matObj["alphaCutoff"]?.Value<float>() ?? 0.5f;
                bool doubleSided = matObj["doubleSided"]?.Value<bool>() ?? false;

                Shader shader = isTransparent
                    ? (transparentShader ?? fallbackShader)
                    : (isCutout ? (cutoutShader ?? fallbackShader) : (mainTex != null ? (opaqueTexShader ?? fallbackShader) : (colorOnlyShader ?? fallbackShader)));

                var mat = new Material(shader);
                Color litColor = new Color(
                    Mathf.Clamp(baseColor.r * brightness, 0f, 2f),
                    Mathf.Clamp(baseColor.g * brightness, 0f, 2f),
                    Mathf.Clamp(baseColor.b * brightness, 0f, 2f),
                    baseColor.a);

                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", litColor);
                if (mat.HasProperty("_Color")) mat.SetColor("_Color", litColor);
                if (mainTex != null)
                {
                    mat.mainTexture = mainTex;
                    if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", mainTex);
                }

                if (doubleSided && mat.HasProperty("_Cull"))
                    mat.SetFloat("_Cull", 0f);

                bool isUrp = shader != null && shader.name.StartsWith("Universal Render Pipeline/", StringComparison.OrdinalIgnoreCase);
                if (isCutout)
                {
                    if (mat.HasProperty("_AlphaClip")) mat.SetFloat("_AlphaClip", 1f);
                    if (mat.HasProperty("_Cutoff")) mat.SetFloat("_Cutoff", cutoff);
                    if (isUrp)
                    {
                        mat.EnableKeyword("_ALPHATEST_ON");
                        mat.SetOverrideTag("RenderType", "TransparentCutout");
                        mat.renderQueue = (int)RenderQueue.AlphaTest;
                    }
                }
                else if (isTransparent && isUrp)
                {
                    if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
                    if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
                    if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                    if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                    if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
                    mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    mat.SetOverrideTag("RenderType", "Transparent");
                    mat.renderQueue = (int)RenderQueue.Transparent;
                }

                result.Add(mat);
            }
            return result;
        }

        private static void BuildMeshForNode(
            JObject gltf, byte[] binChunk, JObject meshObj, GameObject targetGo,
            List<Material> materials, Transform[] skinBones, Matrix4x4[] inverseBindPoses)
        {
            var primitives = meshObj["primitives"] as JArray;
            if (primitives == null || primitives.Count == 0) return;
            Material fallbackMat = materials.Count > 0 ? materials[0] : new Material(Shader.Find("Standard") ?? Shader.Find("Sprites/Default"));

            for (int p = 0; p < primitives.Count; p++)
            {
                var prim = (JObject)primitives[p];
                var attrs = prim["attributes"] as JObject;
                if (attrs == null) continue;
                int? posAcc = attrs["POSITION"]?.Value<int?>();
                if (!posAcc.HasValue) continue;

                Vector3[] verts = ReadVector3Accessor(gltf, binChunk, posAcc.Value, true);
                if (verts == null || verts.Length == 0) continue;
                int? normAcc = attrs["NORMAL"]?.Value<int?>();
                Vector3[] norms = normAcc.HasValue ? ReadVector3Accessor(gltf, binChunk, normAcc.Value, true) : null;
                int? uvAcc = attrs["TEXCOORD_0"]?.Value<int?>();
                Vector2[] uvs = uvAcc.HasValue ? ReadVector2Accessor(gltf, binChunk, uvAcc.Value) : null;
                int? indAcc = prim["indices"]?.Value<int?>();
                int[] indices = indAcc.HasValue ? ReadIndicesAccessor(gltf, binChunk, indAcc.Value) : SequentialIndices(verts.Length);
                for (int i = 0; i + 2 < indices.Length; i += 3)
                {
                    int tmp = indices[i + 1];
                    indices[i + 1] = indices[i + 2];
                    indices[i + 2] = tmp;
                }

                var mesh = new Mesh
                {
                    indexFormat = verts.Length > 65535 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16,
                    vertices = verts
                };
                if (norms != null && norms.Length == verts.Length) mesh.normals = norms;
                if (uvs != null && uvs.Length == verts.Length) mesh.uv = uvs;
                mesh.triangles = indices;
                if (norms == null) mesh.RecalculateNormals();
                mesh.RecalculateBounds();

                Material mat = fallbackMat;
                int? matIdx = prim["material"]?.Value<int?>();
                if (matIdx.HasValue && matIdx.Value >= 0 && matIdx.Value < materials.Count)
                    mat = materials[matIdx.Value];

                GameObject primGo = p == 0 ? targetGo : new GameObject($"{targetGo.name}_sub{p}");
                if (p > 0) primGo.transform.SetParent(targetGo.transform, false);

                int? jointsAcc = attrs["JOINTS_0"]?.Value<int?>();
                int? weightsAcc = attrs["WEIGHTS_0"]?.Value<int?>();
                if (skinBones != null && inverseBindPoses != null && jointsAcc.HasValue && weightsAcc.HasValue)
                {
                    BoneWeight[] bws = ReadBoneWeights(gltf, binChunk, jointsAcc.Value, weightsAcc.Value, verts.Length);
                    if (bws != null)
                    {
                        mesh.boneWeights = bws;
                        mesh.bindposes = inverseBindPoses;
                        var smr = primGo.AddComponent<SkinnedMeshRenderer>();
                        smr.sharedMesh = mesh;
                        smr.sharedMaterial = mat;
                        smr.bones = skinBones;
                        smr.updateWhenOffscreen = true;
                        continue;
                    }
                }
                var mf = primGo.AddComponent<MeshFilter>();
                mf.sharedMesh = mesh;
                var mr = primGo.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
            }
        }

        private static void GetAccessorView(JObject gltf, int accIdx, out int offset, out int count, out int componentType, out int stride)
        {
            var acc = (JObject)gltf["accessors"][accIdx];
            int bvIdx = acc["bufferView"].Value<int>();
            var bv = (JObject)gltf["bufferViews"][bvIdx];
            offset = (bv["byteOffset"]?.Value<int>() ?? 0) + (acc["byteOffset"]?.Value<int>() ?? 0);
            count = acc["count"].Value<int>();
            componentType = acc["componentType"].Value<int>();
            stride = bv["byteStride"]?.Value<int>() ?? 0;
        }

        private static Vector3[] ReadVector3Accessor(JObject gltf, byte[] bin, int accIdx, bool flipX)
        {
            GetAccessorView(gltf, accIdx, out int offset, out int count, out _, out int stride);
            int step = stride > 0 ? stride : 12;
            var arr = new Vector3[count];
            for (int i = 0; i < count; i++)
            {
                int p = offset + i * step;
                if (p + 12 > bin.Length) break;
                float x = BitConverter.ToSingle(bin, p);
                arr[i] = new Vector3(flipX ? -x : x, BitConverter.ToSingle(bin, p + 4), BitConverter.ToSingle(bin, p + 8));
            }
            return arr;
        }

        private static Vector2[] ReadVector2Accessor(JObject gltf, byte[] bin, int accIdx)
        {
            GetAccessorView(gltf, accIdx, out int offset, out int count, out _, out int stride);
            int step = stride > 0 ? stride : 8;
            var arr = new Vector2[count];
            for (int i = 0; i < count; i++)
            {
                int p = offset + i * step;
                if (p + 8 > bin.Length) break;
                arr[i] = new Vector2(BitConverter.ToSingle(bin, p), 1f - BitConverter.ToSingle(bin, p + 4));
            }
            return arr;
        }

        private static int[] ReadIndicesAccessor(JObject gltf, byte[] bin, int accIdx)
        {
            GetAccessorView(gltf, accIdx, out int offset, out int count, out int compType, out int stride);
            int elemSize = compType == 5121 ? 1 : compType == 5123 ? 2 : 4;
            int step = stride > 0 ? stride : elemSize;
            var arr = new int[count];
            for (int i = 0; i < count; i++)
            {
                int p = offset + i * step;
                if (p + elemSize > bin.Length) break;
                arr[i] = compType == 5121 ? bin[p] : (compType == 5123 ? BitConverter.ToUInt16(bin, p) : (int)BitConverter.ToUInt32(bin, p));
            }
            return arr;
        }

        private static Matrix4x4[] ReadMatrix4x4Accessor(JObject gltf, byte[] bin, int accIdx)
        {
            GetAccessorView(gltf, accIdx, out int offset, out int count, out _, out int stride);
            int step = stride > 0 ? stride : 64;
            var arr = new Matrix4x4[count];
            for (int i = 0; i < count; i++)
            {
                int p = offset + i * step;
                if (p + 64 > bin.Length) break;
                Matrix4x4 m = new Matrix4x4();
                for (int c = 0; c < 4; c++)
                    for (int r = 0; r < 4; r++)
                        m[r, c] = BitConverter.ToSingle(bin, p + (c * 4 + r) * 4);
                m[0, 1] = -m[0, 1]; m[0, 2] = -m[0, 2]; m[0, 3] = -m[0, 3];
                m[1, 0] = -m[1, 0]; m[2, 0] = -m[2, 0];
                arr[i] = m;
            }
            return arr;
        }

        private static BoneWeight[] ReadBoneWeights(JObject gltf, byte[] bin, int jointsAcc, int weightsAcc, int vertCount)
        {
            GetAccessorView(gltf, jointsAcc, out int jOff, out int jCount, out int jComp, out int jStride);
            GetAccessorView(gltf, weightsAcc, out int wOff, out int wCount, out int wComp, out int wStride);
            if (jCount != vertCount || wCount != vertCount) return null;

            int jElem = jComp == 5121 ? 1 : 2;
            int jStep = jStride > 0 ? jStride : jElem * 4;
            int wElem = wComp == 5126 ? 4 : wComp == 5123 ? 2 : 1;
            int wStep = wStride > 0 ? wStride : wElem * 4;

            var bws = new BoneWeight[vertCount];
            for (int i = 0; i < vertCount; i++)
            {
                int jp = jOff + i * jStep;
                int wp = wOff + i * wStep;
                if (jp + jElem * 4 > bin.Length || wp + wElem * 4 > bin.Length) break;

                int j0 = jElem == 1 ? bin[jp] : BitConverter.ToUInt16(bin, jp);
                int j1 = jElem == 1 ? bin[jp + 1] : BitConverter.ToUInt16(bin, jp + 2);
                int j2 = jElem == 1 ? bin[jp + 2] : BitConverter.ToUInt16(bin, jp + 4);
                int j3 = jElem == 1 ? bin[jp + 3] : BitConverter.ToUInt16(bin, jp + 6);

                float w0 = ReadWeight(bin, wp, wComp, 0);
                float w1 = ReadWeight(bin, wp, wComp, 1);
                float w2 = ReadWeight(bin, wp, wComp, 2);
                float w3 = ReadWeight(bin, wp, wComp, 3);
                float sum = w0 + w1 + w2 + w3;
                if (sum > 1e-5f) { w0 /= sum; w1 /= sum; w2 /= sum; w3 /= sum; }
                else { w0 = 1f; }

                bws[i] = new BoneWeight { boneIndex0 = j0, weight0 = w0, boneIndex1 = j1, weight1 = w1, boneIndex2 = j2, weight2 = w2, boneIndex3 = j3, weight3 = w3 };
            }
            return bws;
        }

        private static float ReadWeight(byte[] bin, int basePos, int compType, int idx)
        {
            if (compType == 5126) return BitConverter.ToSingle(bin, basePos + idx * 4);
            if (compType == 5123) return BitConverter.ToUInt16(bin, basePos + idx * 2) / 65535f;
            return bin[basePos + idx] / 255f;
        }

        private static int[] SequentialIndices(int count)
        {
            var arr = new int[count];
            for (int i = 0; i < count; i++) arr[i] = i;
            return arr;
        }
    }
}
