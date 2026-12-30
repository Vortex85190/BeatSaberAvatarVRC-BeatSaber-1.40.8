using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using IPA.Utilities;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.Rendering;
using VRC2BeatSaber.Audio;
using VRC2BeatSaber.IK;
using VRC2BeatSaber.Models;
using VRC2BeatSaber.Physics;
using Logger = IPA.Logging.Logger;

namespace VRC2BeatSaber.Avatar
{
    public class AvatarEntry
    {
        public string FilePath { get; set; }
        public string FileName { get; set; }
        public string DisplayName { get; set; }
    }

    public class LoadedAvatarInstance : IDisposable
    {
        public AvatarEntry Entry { get; set; }
        public VrcBsAvatarManifest Manifest { get; set; }
        public AssetBundle Bundle { get; set; }
        public GameObject RootObject { get; set; }
        public AvatarIKController IKController { get; set; }
        public VrcPhysBoneSimulator PhysBones { get; set; }
        public AvatarLipSyncController LipSync { get; set; }
        public AvatarAudioLinkController AudioLink { get; set; }

        public void Dispose()
        {
            if (RootObject != null)
            {
                UnityEngine.Object.Destroy(RootObject);
                RootObject = null;
            }
            if (Bundle != null)
            {
                Bundle.Unload(true);
                Bundle = null;
            }
        }
    }

    public class AvatarLoader
    {
        private readonly Logger _log;
        public string PrimaryAvatarsFolder { get; }
        public string SharedAvatarsFolder { get; }

        public AvatarLoader(Logger log)
        {
            _log = log;
            PrimaryAvatarsFolder = Path.Combine(UnityGame.InstallPath, "VrcAvatars");
            Directory.CreateDirectory(PrimaryAvatarsFolder);

            // Also support BSManager's SharedContent/VrcAvatars automatically!
            string parentDir = Directory.GetParent(UnityGame.InstallPath)?.Parent?.FullName;
            if (!string.IsNullOrEmpty(parentDir))
            {
                string shared = Path.Combine(parentDir, "SharedContent", "VrcAvatars");
                if (Directory.Exists(shared))
                    SharedAvatarsFolder = shared;
            }
            if (string.IsNullOrEmpty(SharedAvatarsFolder))
            {
                string fallbackShared = @"D:\BSManager\SharedContent\VrcAvatars";
                if (Directory.Exists(fallbackShared))
                    SharedAvatarsFolder = fallbackShared;
            }
        }

        public List<AvatarEntry> DiscoverAvatars()
        {
            var entries = new List<AvatarEntry>();
            var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            void ScanDir(string dir)
            {
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
                var files = Directory.GetFiles(dir, "*.vrcbs", SearchOption.TopDirectoryOnly)
                    .Concat(Directory.GetFiles(dir, "*.vrm", SearchOption.TopDirectoryOnly));
                foreach (string path in files)
                {
                    string fileName = Path.GetFileName(path);
                    if (!seenNames.Add(fileName)) continue;
                    entries.Add(new AvatarEntry
                    {
                        FilePath = path,
                        FileName = fileName,
                        DisplayName = Path.GetFileNameWithoutExtension(path)
                    });
                }
            }

            ScanDir(PrimaryAvatarsFolder);
            ScanDir(SharedAvatarsFolder);

            return entries.OrderBy(e => e.DisplayName, StringComparer.OrdinalIgnoreCase).ToList();
        }

        public LoadedAvatarInstance LoadAvatar(AvatarEntry entry)
        {
            if (entry == null || !File.Exists(entry.FilePath))
                return null;

            if (entry.FilePath.EndsWith(".vrm", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    _log.Info($"Chargement de l'avatar VRM : {entry.FileName}...");
                    if (!VrmAvatarLoader.TryLoadVrm(entry.FilePath, entry.DisplayName, _log, out GameObject vrmInstance, out VrcBsAvatarManifest vrmManifest))
                        return null;

                    VerifyAndRepairShaders(vrmInstance, _log);
                    OptimizeAvatarRenderersForVR(vrmInstance);

                    var physBones = vrmInstance.AddComponent<VrcPhysBoneSimulator>();
                    physBones.Initialize(vrmManifest);
                    physBones.SetQualityPreset(Configuration.PluginConfig.Instance?.AvatarQuality);

                    var lipSync = vrmInstance.AddComponent<AvatarLipSyncController>();
                    lipSync.Initialize(vrmManifest);

                    var audioLink = vrmInstance.AddComponent<AvatarAudioLinkController>();
                    audioLink.Initialize();

                    var ik = vrmInstance.AddComponent<AvatarIKController>();
                    ik.Initialize(vrmManifest, physBones);

                    return new LoadedAvatarInstance
                    {
                        Entry = entry,
                        Manifest = vrmManifest,
                        Bundle = null,
                        RootObject = vrmInstance,
                        IKController = ik,
                        PhysBones = physBones,
                        LipSync = lipSync,
                        AudioLink = audioLink
                    };
                }
                catch (Exception ex)
                {
                    _log.Error($"Erreur chargement VRM {entry.FileName} : {ex}");
                    return null;
                }
            }

            AssetBundle bundle = null;
            try
            {
                _log.Info($"Chargement de l'avatar VRCBS : {entry.FileName}...");
                bundle = AssetBundle.LoadFromFile(entry.FilePath);
                if (bundle == null)
                {
                    _log.Error($"Impossible d'ouvrir le bundle AssetBundle : {entry.FilePath}");
                    return null;
                }

                // 1. Parse JSON manifest (zero script GUID dependency!)
                VrcBsAvatarManifest manifest = null;
                TextAsset manifestAsset = bundle.LoadAsset<TextAsset>("vrcbs_manifest")
                                          ?? bundle.LoadAsset<TextAsset>("vrcbs_manifest.json")
                                          ?? bundle.LoadAllAssets<TextAsset>().FirstOrDefault();

                if (manifestAsset != null && !string.IsNullOrWhiteSpace(manifestAsset.text))
                {
                    manifest = JsonConvert.DeserializeObject<VrcBsAvatarManifest>(manifestAsset.text);
                }

                if (manifest == null)
                {
                    _log.Warn("vrcbs_manifest.json absent du bundle, utilisation des paramètres par défaut.");
                    manifest = new VrcBsAvatarManifest { avatarName = entry.DisplayName };
                }

                // 2. Load avatar prefab
                GameObject prefab = null;
                if (!string.IsNullOrEmpty(manifest.prefabAssetName))
                    prefab = bundle.LoadAsset<GameObject>(manifest.prefabAssetName);
                if (prefab == null)
                    prefab = bundle.LoadAllAssets<GameObject>().FirstOrDefault();

                if (prefab == null)
                {
                    _log.Error($"Aucun prefab GameObject trouvé dans {entry.FileName}.");
                    bundle.Unload(true);
                    return null;
                }

                GameObject instance = UnityEngine.Object.Instantiate(prefab);
                instance.name = $"[VRC2BS] {manifest.avatarName}";
                UnityEngine.Object.DontDestroyOnLoad(instance);

                // 3. Validate shaders & apply low-GPU VR renderer optimizations
                VerifyAndRepairShaders(instance, _log);
                OptimizeAvatarRenderersForVR(instance);

                // 3b. Runtime safety-net: merge any unmerged clothing/accessory armatures (e.g. Ultra_Armature
                //     nested inside Head or AvatarRoot) onto the main Humanoid skeleton so sleeves & gloves follow arms!
                int reboundClothing = RebindDuplicateClothingArmatures(instance.transform, manifest);
                if (reboundClothing > 0)
                {
                    _log.Info($"Fusion vêtements runtime : {reboundClothing} os de vêtements reliés au squelette principal.");
                }

                // 4. Attach PhysBones simulator, LipSync, AudioLink, & IK controller
                var physBones = instance.AddComponent<VrcPhysBoneSimulator>();
                physBones.Initialize(manifest);
                physBones.SetQualityPreset(Configuration.PluginConfig.Instance?.AvatarQuality);

                var lipSync = instance.AddComponent<AvatarLipSyncController>();
                lipSync.Initialize(manifest);

                var audioLink = instance.AddComponent<AvatarAudioLinkController>();
                audioLink.Initialize();

                var ik = instance.AddComponent<AvatarIKController>();
                ik.Initialize(manifest, physBones);

                _log.Info(
                    $"Avatar chargé : {manifest.avatarName} (Digitigrade={manifest.isDigitigrade}, " +
                    $"PhysBones={physBones.ActiveChainCount} chaînes / {physBones.ActiveBoneCount} bones, " +
                    $"LipSync={(lipSync.HasVisemes ? "Visèmes OK" : "Mâchoire/Fallback")}, AudioLink={audioLink.ReactiveMaterialCount} mat.)");

                return new LoadedAvatarInstance
                {
                    Entry = entry,
                    Manifest = manifest,
                    Bundle = bundle,
                    RootObject = instance,
                    IKController = ik,
                    PhysBones = physBones,
                    LipSync = lipSync,
                    AudioLink = audioLink
                };
            }
            catch (Exception ex)
            {
                _log.Error($"Erreur chargement avatar {entry.FileName} : {ex}");
                if (bundle != null) bundle.Unload(true);
                return null;
            }
        }

        public static int RebindDuplicateClothingArmatures(Transform root, VrcBsAvatarManifest manifest)
        {
            if (root == null || manifest?.bones == null) return 0;

            Transform F(string path) => string.IsNullOrEmpty(path) ? null : root.Find(path);
            Transform mainHips = F(manifest.bones.hips);
            if (mainHips == null) return 0;

            var humanoidSet = new HashSet<Transform>();
            void AddH(Transform t) { if (t != null) humanoidSet.Add(t); }
            AddH(mainHips);
            AddH(F(manifest.bones.spine));
            AddH(F(manifest.bones.chest));
            AddH(F(manifest.bones.upperChest));
            AddH(F(manifest.bones.neck));
            AddH(F(manifest.bones.head));
            AddH(F(manifest.bones.leftShoulder));
            AddH(F(manifest.bones.leftUpperArm));
            AddH(F(manifest.bones.leftLowerArm));
            AddH(F(manifest.bones.leftHand));
            AddH(F(manifest.bones.rightShoulder));
            AddH(F(manifest.bones.rightUpperArm));
            AddH(F(manifest.bones.rightLowerArm));
            AddH(F(manifest.bones.rightHand));
            AddH(F(manifest.bones.leftUpperLeg));
            AddH(F(manifest.bones.leftLowerLeg));
            AddH(F(manifest.bones.leftFoot));
            AddH(F(manifest.bones.rightUpperLeg));
            AddH(F(manifest.bones.rightLowerLeg));
            AddH(F(manifest.bones.rightFoot));

            Transform mainUpperChest = F(manifest.bones.upperChest) ?? F(manifest.bones.chest) ?? mainHips;

            // Detect secondary Armatures AND enclosing clothing/Physic containers so Physic/Bag_Physic at y=0
            // is NEVER treated as a canonical skeleton bone!
            var secondaryRoots = new HashSet<Transform>();
            var excludedContainers = new HashSet<Transform>();
            var allTransforms = root.GetComponentsInChildren<Transform>(true);

            foreach (var tr in allTransforms)
            {
                if (tr == root || tr == mainHips || tr == mainHips.parent) continue;
                string lower = tr.name.ToLowerInvariant();
                if (lower.Contains("armature") || (lower == "hips" && tr != mainHips))
                {
                    secondaryRoots.Add(tr);
                    excludedContainers.Add(tr);
                    if (tr.parent != null && tr.parent != root && tr.parent != mainHips && tr.parent != mainHips.parent && !humanoidSet.Contains(tr.parent))
                    {
                        excludedContainers.Add(tr.parent);
                    }
                }
                else if (lower == "physic" || lower == "physics" || lower == "colliders" || lower.Contains("contact"))
                {
                    excludedContainers.Add(tr);
                }
            }

            var mainSet = new HashSet<Transform>();
            var mainExact = new Dictionary<string, Transform>(StringComparer.OrdinalIgnoreCase);
            var mainNorm = new Dictionary<string, Transform>(StringComparer.OrdinalIgnoreCase);

            void Register(Transform t)
            {
                if (t == null) return;
                mainSet.Add(t);
                if (!mainExact.ContainsKey(t.name)) mainExact[t.name] = t;
                string n = NormalizeBone(t.name);
                if (!string.IsNullOrEmpty(n) && !mainNorm.ContainsKey(n)) mainNorm[n] = t;
            }

            foreach (var h in humanoidSet) Register(h);

            // Walk mainHips hierarchy (fingers, ears, tail, etc.), stopping at secondary armatures & Physic/clothing containers
            void WalkMain(Transform cur)
            {
                if (cur == null || secondaryRoots.Contains(cur) || excludedContainers.Contains(cur)) return;
                if (cur.GetComponent<Renderer>() == null)
                    Register(cur);
                for (int i = 0; i < cur.childCount; i++)
                    WalkMain(cur.GetChild(i));
            }
            WalkMain(mainHips);

            Transform FindMatch(string name)
            {
                if (string.IsNullOrEmpty(name)) return null;
                if (mainExact.TryGetValue(name, out Transform t)) return t;
                string norm = NormalizeBone(name);
                if (!string.IsNullOrEmpty(norm) && mainNorm.TryGetValue(norm, out t)) return t;
                int sep = name.IndexOfAny(new[] { '_', '.', ' ', '-' });
                if (sep > 0 && sep + 1 < name.Length)
                {
                    string tail = name.Substring(sep + 1);
                    if (mainExact.TryGetValue(tail, out t)) return t;
                    string tailNorm = NormalizeBone(tail);
                    if (!string.IsNullOrEmpty(tailNorm) && mainNorm.TryGetValue(tailNorm, out t)) return t;
                }
                return null;
            }

            // Helper to heal older .vrcbs exports where a bone (e.g. Bag_Physic) was mistakenly bound
            // to an empty Physic/Bag_Physic holder at (0,0,0) instead of the real bone inside Ultra_Armature!
            bool IsInsidePhysicHolder(Transform t)
            {
                Transform p = t != null ? t.parent : null;
                while (p != null && p != root)
                {
                    string pl = p.name.ToLowerInvariant();
                    if (pl == "physic" || pl == "physics") return true;
                    p = p.parent;
                }
                return false;
            }

            Transform FindRealBoneCandidate(Transform wrongHolder)
            {
                if (wrongHolder == null) return null;
                Transform best = null;
                foreach (var tr in allTransforms)
                {
                    if (tr == null || tr == wrongHolder) continue;
                    if (!string.Equals(tr.name, wrongHolder.name, StringComparison.OrdinalIgnoreCase)) continue;
                    if (IsInsidePhysicHolder(tr)) continue;
                    if (tr.GetComponent<Renderer>() != null) continue;
                    best = tr;
                    break;
                }
                return best;
            }

            int rebound = 0;
            var reparentUnique = new List<(Transform child, Transform targetParent)>();

            foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (smr == null || smr.bones == null || smr.bones.Length == 0) continue;
                var bones = smr.bones;
                bool changed = false;

                for (int i = 0; i < bones.Length; i++)
                {
                    Transform b = bones[i];
                    if (b == null) continue;

                    // Runtime self-heal for older .vrcbs bundles: repair Physic/Bag_Physic -> real upperchest/Bag_Physic!
                    if (IsInsidePhysicHolder(b))
                    {
                        Transform realBone = FindRealBoneCandidate(b);
                        if (realBone != null)
                        {
                            bones[i] = realBone;
                            b = realBone;
                            changed = true;
                            rebound++;
                        }
                    }

                    if (mainSet.Contains(b)) continue;

                    Transform match = FindMatch(b.name);
                    // World-space pose proximity guard (< 0.25m) prevents binding a bone to an unrelated namesake!
                    if (match != null && Vector3.Distance(b.position, match.position) < 0.25f)
                    {
                        bones[i] = match;
                        changed = true;
                        rebound++;
                    }
                    else if (b.parent != null && !mainSet.Contains(b.parent))
                    {
                        // Walk up unique clothing bone chain (e.g. Bag_Physic -> upperchest, FlagJig -> Ultra_Armature)
                        Transform topUnique = b;
                        Transform targetMainParent = null;
                        while (topUnique.parent != null && topUnique.parent != root && !mainSet.Contains(topUnique.parent))
                        {
                            if (secondaryRoots.Contains(topUnique.parent))
                            {
                                targetMainParent = mainUpperChest;
                                break;
                            }
                            Transform pm = FindMatch(topUnique.parent.name);
                            if (pm != null && Vector3.Distance(topUnique.parent.position, pm.position) < 0.25f)
                            {
                                targetMainParent = pm;
                                break;
                            }
                            topUnique = topUnique.parent;
                        }
                        if (targetMainParent != null)
                        {
                            reparentUnique.Add((topUnique, targetMainParent));
                        }
                    }
                }

                if (changed)
                {
                    smr.bones = bones;
                    if (smr.rootBone != null && !mainSet.Contains(smr.rootBone))
                    {
                        smr.rootBone = FindMatch(smr.rootBone.name) ?? mainHips;
                    }
                }
            }

            var moved = new HashSet<Transform>();
            foreach (var (child, targetParent) in reparentUnique)
            {
                if (child == null || targetParent == null || !moved.Add(child)) continue;
                if (targetParent.IsChildOf(child)) continue;
                child.SetParent(targetParent, true);
                rebound++;
            }

            return rebound;
        }

        private static string NormalizeBone(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            var chars = new List<char>(name.Length);
            foreach (char c in name.ToLowerInvariant())
            {
                if (char.IsLetterOrDigit(c)) chars.Add(c);
            }
            return new string(chars.ToArray());
        }

        /// <summary>
        /// Cuts GPU/CPU skinning overhead across VR eyes + Camera2 + Mirror:
        /// disables shadows, light/reflection probes, motion vectors, and replaces expensive
        /// per-frame updateWhenOffscreen bounds recomputation with generous static localBounds.
        /// </summary>
        private static void OptimizeAvatarRenderersForVR(GameObject root)
        {
            var generousBounds = new Bounds(new Vector3(0f, 0.9f, 0f), new Vector3(2.6f, 2.6f, 2.6f));
            foreach (var tr in root.GetComponentsInChildren<Transform>(true))
            {
                if (tr != null)
                    tr.gameObject.layer = AvatarIKController.AvatarLayer;
            }
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null) continue;
                r.gameObject.layer = AvatarIKController.AvatarLayer;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                r.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;

                if (r is SkinnedMeshRenderer smr)
                {
                    smr.updateWhenOffscreen = false;
                    smr.localBounds = generousBounds;
                }
            }
        }

        internal static void VerifyAndRepairShaders(GameObject root, Logger log = null)
        {
            if (root == null) return;
            bool isSrp = GraphicsSettings.currentRenderPipeline != null;
            bool needsRepair = false;
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                foreach (var m in r.sharedMaterials)
                {
                    if (m == null) continue;
                    if (NeedsShaderRepair(m, isSrp))
                    {
                        needsRepair = true;
                        break;
                    }
                }
                if (needsRepair) break;
            }

            if (!needsRepair) return;

            // Built-in pipeline (Beat Saber 1.40.8): try AssetBundleLoadingTools first
            if (!isSrp)
            {
                try
                {
                    Type repairType = Type.GetType("AssetBundleLoadingTools.Utilities.ShaderRepair, AssetBundleLoadingTools");
                    MethodInfo fixMethod = repairType?.GetMethod("FixShadersOnGameObject", BindingFlags.Public | BindingFlags.Static);
                    if (fixMethod != null)
                    {
                        log?.Info("Réparation automatique des shaders via AssetBundleLoadingTools...");
                        fixMethod.Invoke(null, new object[] { root });
                        return;
                    }
                }
                catch (Exception ex)
                {
                    log?.Warn($"ShaderRepair indisponible : {ex.Message}");
                }
            }

            // Locate guaranteed-valid shaders (checking both Shader.Find AND loaded Addressables via FindObjectsOfTypeAll!)
            // IMPORTANT for Beat Saber 1.47+ (Unity 6 URP): Beat Saber scenes have NO Unity directional lights and
            // strip the _EMISSION variant from URP/Lit, so URP/Lit always renders dark! Always prefer true Unlit shaders.
            Shader[] loadedShaders = isSrp ? Resources.FindObjectsOfTypeAll<Shader>() : null;

            Shader opaqueShader = isSrp
                ? (FindShaderByName(loadedShaders, "Universal Render Pipeline/Unlit")
                    ?? FindShaderByName(loadedShaders, "Unlit/Texture")
                    ?? FindShaderByName(loadedShaders, "Sprites/Default"))
                : (Shader.Find("Custom/Glowing") ?? Shader.Find("Standard") ?? Shader.Find("Mobile/Diffuse") ?? Shader.Find("Unlit/Texture"));

            Shader cutoutShader = isSrp
                ? (FindShaderByName(loadedShaders, "Universal Render Pipeline/Unlit")
                    ?? FindShaderByName(loadedShaders, "Unlit/Transparent Cutout")
                    ?? opaqueShader)
                : opaqueShader;

            Shader transparentShader = isSrp
                ? (FindShaderByName(loadedShaders, "Universal Render Pipeline/Unlit")
                    ?? FindShaderByName(loadedShaders, "Sprites/Default")
                    ?? FindShaderByName(loadedShaders, "Unlit/Transparent")
                    ?? opaqueShader)
                : opaqueShader;

            Shader colorOnlyShader = isSrp
                ? (FindShaderByName(loadedShaders, "Universal Render Pipeline/Unlit")
                    ?? FindShaderByName(loadedShaders, "Unlit/Color")
                    ?? FindShaderByName(loadedShaders, "Sprites/Default")
                    ?? opaqueShader)
                : opaqueShader;

            if (opaqueShader == null)
            {
                log?.Error("Aucun shader de secours disponible pour réparer les matériaux de l'avatar !");
                return;
            }

            float brightness = Mathf.Clamp(Configuration.PluginConfig.Instance?.AvatarBrightness ?? 1.0f, 0.25f, 2.0f);
            int migratedCount = 0;
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                foreach (var m in r.materials)
                {
                    if (m == null || !NeedsShaderRepair(m, isSrp)) continue;

                    string origShaderName = m.shader != null ? m.shader.name : string.Empty;
                    Texture mainTex = m.HasProperty("_MainTex") ? m.GetTexture("_MainTex") : null;
                    Vector2 mainScale = m.HasProperty("_MainTex") ? m.GetTextureScale("_MainTex") : Vector2.one;
                    Vector2 mainOffset = m.HasProperty("_MainTex") ? m.GetTextureOffset("_MainTex") : Vector2.zero;
                    Color baseColor = m.HasProperty("_Color") ? m.GetColor("_Color") : Color.white;
                    bool isTransparent = origShaderName.IndexOf("Transparent", StringComparison.OrdinalIgnoreCase) >= 0 || m.renderQueue >= 3000;
                    bool isCutout = !isTransparent && ((m.HasProperty("_AlphaCutout") && m.GetFloat("_AlphaCutout") > 0.5f)
                        || (m.renderQueue >= 2400 && m.renderQueue < 2700));
                    float cutoff = m.HasProperty("_Cutoff") ? m.GetFloat("_Cutoff") : 0.5f;
                    float cull = m.HasProperty("_Cull") ? m.GetFloat("_Cull") : 2f;

                    Shader targetShader = isTransparent
                        ? transparentShader
                        : (isCutout ? cutoutShader : (mainTex != null ? opaqueShader : colorOnlyShader));
                    if (targetShader == null) targetShader = opaqueShader;

                    m.shader = targetShader;
                    migratedCount++;

                    bool targetIsUrp = targetShader.name.StartsWith("Universal Render Pipeline/", StringComparison.OrdinalIgnoreCase);
                    Color litColor = new Color(
                        Mathf.Clamp(baseColor.r * brightness, 0f, 2f),
                        Mathf.Clamp(baseColor.g * brightness, 0f, 2f),
                        Mathf.Clamp(baseColor.b * brightness, 0f, 2f),
                        baseColor.a);

                    // Always preserve _MainTex / _Color
                    if (mainTex != null && m.HasProperty("_MainTex"))
                    {
                        m.SetTexture("_MainTex", mainTex);
                        m.SetTextureScale("_MainTex", mainScale);
                        m.SetTextureOffset("_MainTex", mainOffset);
                    }
                    if (m.HasProperty("_Color")) m.SetColor("_Color", litColor);
                    if (isCutout && m.HasProperty("_Cutoff")) m.SetFloat("_Cutoff", cutoff);

                    if (targetIsUrp)
                    {
                        if (mainTex != null && m.HasProperty("_BaseMap"))
                        {
                            m.SetTexture("_BaseMap", mainTex);
                            m.SetTextureScale("_BaseMap", mainScale);
                            m.SetTextureOffset("_BaseMap", mainOffset);
                        }
                        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", litColor);
                        if (m.HasProperty("_Cull")) m.SetFloat("_Cull", cull);
                        if (isTransparent)
                        {
                            if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f);
                            if (m.HasProperty("_Blend")) m.SetFloat("_Blend", 0f);
                            if (m.HasProperty("_SrcBlend")) m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                            if (m.HasProperty("_DstBlend")) m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                            if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 0f);
                            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                            m.SetOverrideTag("RenderType", "Transparent");
                            m.renderQueue = (int)RenderQueue.Transparent;
                        }
                        else if (isCutout)
                        {
                            if (m.HasProperty("_AlphaClip")) m.SetFloat("_AlphaClip", 1f);
                            if (m.HasProperty("_Cutoff")) m.SetFloat("_Cutoff", cutoff);
                            m.EnableKeyword("_ALPHATEST_ON");
                            m.SetOverrideTag("RenderType", "TransparentCutout");
                            m.renderQueue = (int)RenderQueue.AlphaTest;
                        }
                    }
                }
            }

            if (migratedCount > 0)
            {
                log?.Info($"Migration shaders {(isSrp ? "URP" : "Built-in")} : {migratedCount} matériau(x) converti(s) (opaque={opaqueShader.name}, cutout={cutoutShader?.name}, transparent={transparentShader?.name}, colorOnly={colorOnlyShader?.name}, brightness={brightness:F2}).");
            }
        }

        private static Shader FindShaderByName(Shader[] loadedShaders, string name)
        {
            Shader s = Shader.Find(name);
            if (s != null && s.isSupported) return s;
            if (loadedShaders != null)
            {
                for (int i = 0; i < loadedShaders.Length; i++)
                {
                    var cand = loadedShaders[i];
                    if (cand != null && cand.isSupported && string.Equals(cand.name, name, StringComparison.OrdinalIgnoreCase))
                        return cand;
                }
            }
            return null;
        }

        private static bool NeedsShaderRepair(Material m, bool isSrp)
        {
            if (m.shader == null || !m.shader.isSupported || m.shader.name == "Hidden/InternalErrorShader")
                return true;
            if (!isSrp)
                return false;

            // Under Unity 6 URP (Beat Saber 1.47+), legacy Built-in ForwardBase-only shaders
            // (including Unity 2022 exported VRCBS/BeatSaberToon bundles) are skipped by URP.
            string n = m.shader.name;
            if (n.StartsWith("Universal Render Pipeline/", StringComparison.OrdinalIgnoreCase)
                || n.StartsWith("Shader Graphs/", StringComparison.OrdinalIgnoreCase)
                || n.StartsWith("Custom/", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            return n.StartsWith("VRCBS/", StringComparison.OrdinalIgnoreCase)
                || n.Equals("Standard", StringComparison.OrdinalIgnoreCase)
                || n.StartsWith("Mobile/", StringComparison.OrdinalIgnoreCase)
                || n.StartsWith("Legacy Shaders/", StringComparison.OrdinalIgnoreCase);
        }
    }
}
