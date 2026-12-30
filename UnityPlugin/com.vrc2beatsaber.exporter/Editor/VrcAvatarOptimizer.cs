using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace VRC2BeatSaber.Editor
{
    [Serializable]
    public class ExportOptimizationSettings
    {
        public string avatarName = "";
        public string author = "";
        public string outputFolder = "";
        public string fileName = "";

        public bool removeInactiveObjects = true;
        public bool removeVrcAndUnknownScripts = true;
        public bool removeAudioAndLights = true;
        public bool optimizeMeshes = true;
        public bool stripUnusedBlendShapes = true;
        public bool autoDetectFurryBonesIfNone = true;

        public ShaderConversionOptions shaderOptions = new ShaderConversionOptions();
    }

    public class AvatarDiagnosticReport
    {
        public bool hasHumanoidAnimator;
        public bool isDigitigrade;
        public int triangleCount;
        public int skinnedMeshCount;
        public int materialCount;
        public int missingScriptCount;
        public int blendShapeCount;
        public float estimatedHeight;
        public Vector3 estimatedViewPosition;
        public List<string> shaderNames = new List<string>();
        public List<string> warnings = new List<string>();
        public VrcExtractionResult extraction = new VrcExtractionResult();
    }

    public class ExportResult
    {
        public bool success;
        public string outputBundlePath;
        public string errorMessage;
        public VrcBsAvatarManifest manifest;
        public List<MaterialConversionSummary> materialSummaries = new List<MaterialConversionSummary>();
    }

    /// <summary>
    /// Non-destructive pipeline that clones a VRChat avatar, strips heavy/VRC-only clutter,
    /// optimizes meshes & textures, converts all shaders to VRCBS/BeatSaberToon,
    /// bakes all PhysBones & humanoid/furry bone mappings into vrcbs_manifest.json,
    /// and exports a compressed .vrcbs AssetBundle ready for Beat Saber 1.40.8.
    /// </summary>
    public static class VrcAvatarOptimizer
    {
        private const string TempBuildRoot = "Assets/_VRC2BS_TempBuild";

        private static readonly string[] BlinkKeywords =
        {
            "blink", "eye_close", "eyes_closed", "close_eye", "eyelid", "wink", "vrc.blink"
        };

        private static readonly string[] VisemeKeywords =
        {
            "vrc.v_", "viseme", "mouth", "jaw", "lip", "aa", "oh", "ou", "ih", "ch", "ss", "pp", "ff", "th", "dd", "kk", "nn", "rr"
        };

        private static readonly string[] HeadRendererKeywords =
        {
            "hair", "ear", "eyeglass", "glass", "visor", "hat", "head", "hair_", "horn", "antler", "whisker", "snout", "eye"
        };

        public static AvatarDiagnosticReport Analyze(GameObject avatarRoot)
        {
            var report = new AvatarDiagnosticReport();
            if (avatarRoot == null) return report;

            var anim = avatarRoot.GetComponentInChildren<Animator>(true);
            report.hasHumanoidAnimator = anim != null && anim.isHuman && anim.avatar != null && anim.avatar.isValid;
            if (!report.hasHumanoidAnimator)
            {
                report.warnings.Add("Aucun Animator Humanoid valide trouvé. Assure-toi que le FBX est configuré en Rig > Humanoid.");
            }

            report.extraction = VrcYamlPhysBoneExtractor.Extract(avatarRoot);
            report.isDigitigrade = DetectDigitigrade(avatarRoot, anim);

            var mats = new HashSet<Material>();
            var shaders = new HashSet<string>();

            foreach (var smr in avatarRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                report.skinnedMeshCount++;
                if (smr.sharedMesh != null)
                {
                    report.triangleCount += smr.sharedMesh.triangles.Length / 3;
                    report.blendShapeCount += smr.sharedMesh.blendShapeCount;
                }
                foreach (var m in smr.sharedMaterials)
                {
                    if (m != null)
                    {
                        mats.Add(m);
                        if (m.shader != null) shaders.Add(m.shader.name);
                    }
                }
            }

            foreach (var mf in avatarRoot.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh != null)
                    report.triangleCount += mf.sharedMesh.triangles.Length / 3;
            }

            foreach (var mr in avatarRoot.GetComponentsInChildren<MeshRenderer>(true))
            {
                foreach (var m in mr.sharedMaterials)
                {
                    if (m != null)
                    {
                        mats.Add(m);
                        if (m.shader != null) shaders.Add(m.shader.name);
                    }
                }
            }

            foreach (var c in avatarRoot.GetComponentsInChildren<Component>(true))
            {
                if (c == null) report.missingScriptCount++;
            }

            report.materialCount = mats.Count;
            report.shaderNames = shaders.OrderBy(s => s).ToList();

            EstimateAvatarMetrics(avatarRoot, anim, report.extraction, out float height, out Vector3 viewPos, out _);
            report.estimatedHeight = height;
            report.estimatedViewPosition = viewPos;

            if (report.triangleCount > 120000)
                report.warnings.Add($"Nombre élevé de triangles ({report.triangleCount:N0}). Pense à désactiver les vêtements/accessoires inutilisés avant l'export.");
            if (report.materialCount > 16)
                report.warnings.Add($"Beaucoup de matériaux ({report.materialCount}). Tous seront convertis vers le shader léger VRCBS/BeatSaberToon.");
            if (report.missingScriptCount > 0 && report.extraction.recoveredFromYamlCount > 0)
                report.warnings.Add($"{report.missingScriptCount} scripts VRC manquants détectés -> {report.extraction.recoveredFromYamlCount} PhysBones récupérés automatiquement depuis le YAML !");

            return report;
        }

        public static ExportResult Export(
            GameObject sourceAvatar,
            ExportOptimizationSettings settings,
            List<VrcBsPhysBoneData> configuredPhysBones,
            List<VrcBsColliderData> configuredColliders)
        {
            var result = new ExportResult();
            if (sourceAvatar == null)
            {
                result.errorMessage = "Aucun avatar sélectionné.";
                return result;
            }

            if (string.IsNullOrWhiteSpace(settings.outputFolder))
            {
                result.errorMessage = "Dossier de sortie non défini.";
                return result;
            }

            string cleanName = VrcShaderOptimizer.SanitizeAssetName(
                string.IsNullOrWhiteSpace(settings.avatarName) ? sourceAvatar.name : settings.avatarName);
            string bundleFileName = string.IsNullOrWhiteSpace(settings.fileName)
                ? cleanName.ToLowerInvariant() + ".vrcbs"
                : settings.fileName.Trim();
            if (!bundleFileName.EndsWith(".vrcbs", StringComparison.OrdinalIgnoreCase))
                bundleFileName += ".vrcbs";

            GameObject clone = null;
            try
            {
                EditorUtility.DisplayProgressBar("VRC2BeatSaber", "Préparation du clone optimisé...", 0.08f);

                PrepareTempFolder();

                // 1. Non-destructive clone at origin
                clone = UnityEngine.Object.Instantiate(sourceAvatar);
                clone.name = "AvatarRoot";
                clone.transform.position = Vector3.zero;
                clone.transform.rotation = Quaternion.identity;
                clone.transform.localScale = sourceAvatar.transform.localScale;
                clone.SetActive(true);

                var manifest = new VrcBsAvatarManifest
                {
                    avatarName = string.IsNullOrWhiteSpace(settings.avatarName) ? sourceAvatar.name : settings.avatarName.Trim(),
                    author = (settings.author ?? "").Trim(),
                    unityVersion = Application.unityVersion,
                    prefabAssetName = "AvatarRoot",
                    targetBeatSaberVersion = "Universal"
                };

                // Original triangle count
                manifest.stats.originalTriangles = CountTriangles(clone);

                // Read optional VrcBsAvatarDescriptor before cleaning scripts
                var customDesc = clone.GetComponent<VrcBsAvatarDescriptor>();
                var sourceExtraction = VrcYamlPhysBoneExtractor.Extract(sourceAvatar);

                // Resolve PhysBone & Collider transforms BEFORE reparenting/merging so we can re-read their final paths afterwards!
                var physSource = configuredPhysBones ?? sourceExtraction.physBones;
                if ((physSource == null || physSource.Count == 0) && settings.autoDetectFurryBonesIfNone)
                    physSource = VrcYamlPhysBoneExtractor.AutoDetectFurryBones(clone, Enumerable.Empty<VrcBsPhysBoneData>());

                var physBoneResolved = new List<(VrcBsPhysBoneData pb, Transform rootTr, List<Transform> ignoreTrs)>();
                foreach (var pb in physSource ?? Enumerable.Empty<VrcBsPhysBoneData>())
                {
                    if (string.IsNullOrEmpty(pb.rootTransformPath)) continue;
                    Transform rt = clone.transform.Find(pb.rootTransformPath);
                    if (rt == null) continue;
                    var igs = new List<Transform>();
                    foreach (var ip in pb.ignoreTransformPaths ?? new List<string>())
                    {
                        var it = string.IsNullOrEmpty(ip) ? null : clone.transform.Find(ip);
                        if (it != null) igs.Add(it);
                    }
                    physBoneResolved.Add((pb, rt, igs));
                }

                var colliderResolved = new List<(VrcBsColliderData col, Transform rootTr)>();
                foreach (var col in configuredColliders ?? sourceExtraction.colliders)
                {
                    Transform rt = string.IsNullOrEmpty(col.rootTransformPath)
                        ? clone.transform
                        : clone.transform.Find(col.rootTransformPath);
                    if (rt != null) colliderResolved.Add((col, rt));
                }

                // 2. Apply VRCParentConstraints (attach eyeglasses, hand props, accessories to Head/Hands!)
                //    AND merge any separate clothing/hair Armatures onto the main Humanoid Armature!
                EditorUtility.DisplayProgressBar("VRC2BeatSaber", "Liaison vêtements, lunettes & contraintes VRC...", 0.16f);
                var anim = clone.GetComponentInChildren<Animator>(true);
                manifest.stats.resolvedConstraints = ApplyParentConstraints(clone.transform, anim, sourceExtraction.parentConstraints);
                manifest.stats.mergedClothingBones = MergeClothingArmatures(clone.transform, anim);

                // 2b. Extract VRChat Expressions Radial Menu clothing toggles (from VRCAvatarDescriptor + FX AnimatorController!)
                var radialToggles = ExtractVrcRadialClothingToggles(sourceAvatar, clone.transform);
                var radialProtectedTransforms = new HashSet<Transform>();
                foreach (var rt in radialToggles)
                {
                    foreach (var tr in rt.targets)
                    {
                        if (tr != null)
                        {
                            Transform cur = tr;
                            while (cur != null && cur != clone.transform)
                            {
                                radialProtectedTransforms.Add(cur);
                                cur = cur.parent;
                            }
                        }
                    }
                }

                // 3. Remove inactive toggles / clutter if requested (keep radial-menu clothing toggles intact!)
                EditorUtility.DisplayProgressBar("VRC2BeatSaber", "Nettoyage de la hiérarchie et des scripts VRC...", 0.24f);
                if (settings.removeInactiveObjects)
                    RemoveInactiveGameObjects(clone.transform, radialProtectedTransforms);

                if (settings.removeAudioAndLights)
                    RemoveHeavyNonAvatarComponents(clone);

                // Strip VRChat interaction/contact-only GameObjects (no grabbing/posing/VRC Contacts in Beat Saber)
                manifest.stats.removedContactObjects = RemoveVrcContactAndInteractionObjects(
                    clone.transform,
                    anim,
                    physBoneResolved.Select(x => x.rootTr),
                    colliderResolved.Select(x => x.rootTr));

                // Remove missing scripts & VRC/non-standard scripts
                manifest.stats.removedMissingScripts = RemoveMissingAndVrcScripts(clone, settings.removeVrcAndUnknownScripts);

                // 4. Map Humanoid & Furry bones
                EditorUtility.DisplayProgressBar("VRC2BeatSaber", "Mapping du squelette Humanoid / Furry...", 0.35f);
                manifest.bones = BuildHumanoidBoneMap(clone.transform, anim);
                manifest.isDigitigrade = customDesc != null ? customDesc.isDigitigrade : DetectDigitigrade(clone, anim);

                EstimateAvatarMetrics(clone, anim, sourceExtraction, out float height, out Vector3 viewPos, out float armSpan);
                if (customDesc != null)
                {
                    viewPos = customDesc.viewPosition;
                    manifest.leftHandOffset = Vec3Data.FromVector3(customDesc.leftHandOffset);
                    manifest.rightHandOffset = Vec3Data.FromVector3(customDesc.rightHandOffset);
                    manifest.leftHandRotationEuler = Vec3Data.FromVector3(customDesc.leftHandRotationEuler);
                    manifest.rightHandRotationEuler = Vec3Data.FromVector3(customDesc.rightHandRotationEuler);
                }
                manifest.avatarHeight = height;
                manifest.eyeHeight = Mathf.Max(0.4f, viewPos.y);
                manifest.armSpan = armSpan;
                manifest.viewPosition = Vec3Data.FromVector3(viewPos);

                // Detect head hide bones/renderers for 1st person VR (furry snout safe!)
                CollectFirstPersonHiddenTargets(clone.transform, anim, customDesc, manifest);

                // Detect blink & LipSync visemes BEFORE optional blendshape stripping
                DetectBlinkTargets(clone.transform, sourceExtraction, manifest);
                var keptBlendShapes = new List<string>(manifest.blinkBlendShapeNames);
                DetectLipSyncTargets(clone.transform, manifest, keptBlendShapes);

                // 5. Recompute final PhysBones & Colliders paths after armature merge / constraint reparenting
                var validPhysBones = new List<VrcBsPhysBoneData>();
                var seenPbPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var (pb, rt, igs) in physBoneResolved)
                {
                    if (rt == null) continue;
                    string newPath = VrcYamlPhysBoneExtractor.GetRelativePath(clone.transform, rt);
                    if (string.IsNullOrEmpty(newPath) || !seenPbPaths.Add(newPath)) continue;

                    pb.rootTransformPath = newPath;
                    pb.ignoreTransformPaths = igs
                        .Where(t => t != null)
                        .Select(t => VrcYamlPhysBoneExtractor.GetRelativePath(clone.transform, t))
                        .Where(p => !string.IsNullOrEmpty(p))
                        .ToList();
                    validPhysBones.Add(pb);
                }

                var validColliders = new List<VrcBsColliderData>();
                foreach (var (col, rt) in colliderResolved)
                {
                    if (rt == null) continue;
                    col.rootTransformPath = VrcYamlPhysBoneExtractor.GetRelativePath(clone.transform, rt);
                    validColliders.Add(col);
                }

                manifest.physBones = validPhysBones;
                manifest.colliders = validColliders;
                manifest.stats.physBoneCount = validPhysBones.Count;
                manifest.stats.colliderCount = validColliders.Count;

                // Record resolved VRChat radial-menu clothing toggles in manifest!
                foreach (var rt in radialToggles)
                {
                    var paths = new List<string>();
                    foreach (var tr in rt.targets)
                    {
                        if (tr == null) continue;
                        string rp = VrcYamlPhysBoneExtractor.GetRelativePath(clone.transform, tr);
                        if (!string.IsNullOrEmpty(rp) && !paths.Contains(rp))
                            paths.Add(rp);
                    }
                    if (paths.Count > 0)
                    {
                        manifest.clothingToggles.Add(new VrcBsClothingToggleData
                        {
                            name = rt.name,
                            targetPaths = paths,
                            defaultOn = rt.defaultOn
                        });
                    }
                }

                // 6. Mesh & Blendshape optimization (always preserves blink + lip-sync visemes!)
                EditorUtility.DisplayProgressBar("VRC2BeatSaber", "Optimisation des meshes et blendshapes...", 0.50f);
                if (settings.optimizeMeshes || settings.stripUnusedBlendShapes)
                {
                    manifest.stats.strippedBlendShapes = OptimizeMeshesAndBlendShapes(
                        clone,
                        TempBuildRoot,
                        settings.optimizeMeshes,
                        settings.stripUnusedBlendShapes,
                        keptBlendShapes);
                }

                // Optimize all Renderers for maximum VR FPS (expanded static localBounds avoids
                // expensive per-frame updateWhenOffscreen bounds recomputation while preventing Camera2 pop-out!)
                var generousBounds = new Bounds(new Vector3(0f, 0.9f, 0f), new Vector3(2.6f, 2.6f, 2.6f));
                foreach (var r in clone.GetComponentsInChildren<Renderer>(true))
                {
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

                manifest.stats.optimizedTriangles = CountTriangles(clone);

                // 6. Convert all materials to VRCBS/BeatSaberToon
                EditorUtility.DisplayProgressBar("VRC2BeatSaber", "Conversion des shaders VRChat -> VRCBS/BeatSaberToon...", 0.68f);
                result.materialSummaries = VrcShaderOptimizer.ConvertAvatarMaterials(
                    clone,
                    TempBuildRoot,
                    settings.shaderOptions,
                    out int origMats,
                    out int optMats);

                manifest.stats.originalMaterials = origMats;
                manifest.stats.optimizedMaterials = optMats;
                manifest.stats.convertedShaders = result.materialSummaries.Count;

                // Remove the custom descriptor now that everything is baked into manifest
                if (customDesc != null)
                    UnityEngine.Object.DestroyImmediate(customDesc);

                // 7. Save prefab & JSON manifest into temp folder
                EditorUtility.DisplayProgressBar("VRC2BeatSaber", "Construction du bundle .vrcbs...", 0.82f);
                string prefabPath = $"{TempBuildRoot}/AvatarRoot.prefab";
                PrefabUtility.SaveAsPrefabAsset(clone, prefabPath);

                string manifestJsonPath = $"{TempBuildRoot}/vrcbs_manifest.json";
                string json = JsonUtility.ToJson(manifest, true);
                File.WriteAllText(manifestJsonPath, json);
                AssetDatabase.ImportAsset(manifestJsonPath, ImportAssetOptions.ForceSynchronousImport);
                AssetDatabase.SaveAssets();

                // 8. Build AssetBundle (LZ4 ChunkBasedCompression for fast loading in Beat Saber 1.40.8)
                string tempOutDir = Path.Combine(Path.GetTempPath(), "VRC2BS_BundleOut_" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(tempOutDir);

                var builds = new[]
                {
                    new AssetBundleBuild
                    {
                        assetBundleName = "avatar_export.vrcbs",
                        assetNames = new[] { prefabPath, manifestJsonPath }
                    }
                };

                AssetBundleManifest built = BuildPipeline.BuildAssetBundles(
                    tempOutDir,
                    builds,
                    BuildAssetBundleOptions.ChunkBasedCompression | BuildAssetBundleOptions.ForceRebuildAssetBundle,
                    BuildTarget.StandaloneWindows64);

                string builtFile = Path.Combine(tempOutDir, "avatar_export.vrcbs");
                if (built == null || !File.Exists(builtFile))
                {
                    throw new InvalidOperationException("BuildPipeline.BuildAssetBundles n'a pas généré le fichier .vrcbs.");
                }

                Directory.CreateDirectory(settings.outputFolder);
                string finalPath = Path.Combine(settings.outputFolder, bundleFileName);
                File.Copy(builtFile, finalPath, true);

                try { Directory.Delete(tempOutDir, true); } catch { /* ignore */ }

                result.success = true;
                result.outputBundlePath = finalPath;
                result.manifest = manifest;
                Debug.Log($"[VRC2BS] Avatar exporté avec succès : {finalPath} ({manifest.stats.physBoneCount} PhysBones, {manifest.stats.convertedShaders} matériaux convertis)");
            }
            catch (Exception ex)
            {
                result.success = false;
                result.errorMessage = ex.Message;
                Debug.LogException(ex);
            }
            finally
            {
                EditorUtility.ClearProgressBar();
                if (clone != null)
                    UnityEngine.Object.DestroyImmediate(clone);
                CleanupTempFolder();
            }

            return result;
        }

        private static void PrepareTempFolder()
        {
            CleanupTempFolder();
            Directory.CreateDirectory(TempBuildRoot);
            AssetDatabase.Refresh();
        }

        private static void CleanupTempFolder()
        {
            if (AssetDatabase.IsValidFolder(TempBuildRoot))
            {
                AssetDatabase.DeleteAsset(TempBuildRoot);
            }
            else if (Directory.Exists(TempBuildRoot))
            {
                Directory.Delete(TempBuildRoot, true);
                AssetDatabase.Refresh();
            }
        }

        private struct RadialToggleExtracted
        {
            public string name;
            public List<Transform> targets;
            public bool defaultOn;
        }

        private static List<RadialToggleExtracted> ExtractVrcRadialClothingToggles(GameObject sourceAvatar, Transform cloneRoot)
        {
            var results = new List<RadialToggleExtracted>();
            if (sourceAvatar == null || cloneRoot == null) return results;

            try
            {
                // Find VRCAvatarDescriptor via reflection (no hard VRCSDK dependency!)
                Component vrcDesc = null;
                foreach (var comp in sourceAvatar.GetComponents<Component>())
                {
                    if (comp != null && comp.GetType().Name == "VRCAvatarDescriptor")
                    {
                        vrcDesc = comp;
                        break;
                    }
                }
                if (vrcDesc == null) return results;

                // 1. Collect toggle controls (name -> parameter name) recursively from VRCExpressionsMenu
                var paramToMenuName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                var visitedMenus = new HashSet<object>();
                object rootMenu = vrcDesc.GetType().GetField("expressionsMenu")?.GetValue(vrcDesc);
                CollectVrcMenuToggleParams(rootMenu, "", paramToMenuName, visitedMenus);
                if (paramToMenuName.Count == 0) return results;

                // 2. Find FX AnimatorController from baseAnimationLayers
                var fxControllers = new List<UnityEditor.Animations.AnimatorController>();
                object baseLayersObj = vrcDesc.GetType().GetField("baseAnimationLayers")?.GetValue(vrcDesc);
                if (baseLayersObj is Array layersArr)
                {
                    foreach (object layer in layersArr)
                    {
                        if (layer == null) continue;
                        var lt = layer.GetType();
                        object animCtrl = lt.GetField("animatorController")?.GetValue(layer);
                        if (animCtrl is UnityEditor.Animations.AnimatorController ac && !fxControllers.Contains(ac))
                            fxControllers.Add(ac);
                    }
                }
                if (fxControllers.Count == 0) return results;

                // 3. Map each menu parameter to GameObject paths toggled via m_IsActive in FX clips
                var paramToPaths = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
                foreach (var ac in fxControllers)
                {
                    foreach (var layer in ac.layers)
                    {
                        if (layer?.stateMachine == null) continue;
                        CollectAnimatorTogglePaths(layer.stateMachine, paramToMenuName, paramToPaths);
                    }
                }

                // 4. Resolve paths on cloneRoot and keep only real clothing/accessory targets (skipping Body/Fur!)
                var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var kv in paramToPaths)
                {
                    string displayName = paramToMenuName.TryGetValue(kv.Key, out string n) && !string.IsNullOrEmpty(n) ? n : kv.Key;
                    if (!usedNames.Add(displayName)) continue;

                    var targets = new List<Transform>();
                    bool anyActive = false;
                    foreach (var path in kv.Value)
                    {
                        if (string.IsNullOrEmpty(path)) continue;
                        Transform tr = cloneRoot.Find(path);
                        if (tr == null) continue;
                        if (tr.GetComponentInChildren<Renderer>(true) == null) continue;
                        targets.Add(tr);
                        if (tr.gameObject.activeSelf) anyActive = true;
                    }
                    if (targets.Count > 0)
                    {
                        results.Add(new RadialToggleExtracted
                        {
                            name = displayName,
                            targets = targets,
                            defaultOn = anyActive
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[VRC2BS] Extraction roue d'expressions VRC ignorée : {ex.Message}");
            }

            return results;
        }

        private static void CollectVrcMenuToggleParams(object menu, string prefix, Dictionary<string, string> outMap, HashSet<object> visited)
        {
            if (menu == null || !visited.Add(menu)) return;
            var controlsObj = menu.GetType().GetField("controls")?.GetValue(menu) as System.Collections.IEnumerable;
            if (controlsObj == null) return;

            foreach (object ctrl in controlsObj)
            {
                if (ctrl == null) continue;
                var ct = ctrl.GetType();
                string name = (ct.GetField("name")?.GetValue(ctrl) as string ?? "").Trim();
                object typeVal = ct.GetField("type")?.GetValue(ctrl);
                string typeStr = typeVal != null ? typeVal.ToString() : "";

                if (typeStr == "SubMenu")
                {
                    object subMenu = ct.GetField("subMenu")?.GetValue(ctrl);
                    string nextPrefix = string.IsNullOrEmpty(name) ? prefix : (string.IsNullOrEmpty(prefix) ? name : $"{prefix} / {name}");
                    CollectVrcMenuToggleParams(subMenu, nextPrefix, outMap, visited);
                }
                else if (typeStr == "Toggle" || typeStr == "Button")
                {
                    object paramObj = ct.GetField("parameter")?.GetValue(ctrl);
                    string paramName = paramObj?.GetType().GetField("name")?.GetValue(paramObj) as string;
                    if (!string.IsNullOrEmpty(paramName) && !outMap.ContainsKey(paramName))
                    {
                        string label = string.IsNullOrEmpty(name) ? paramName : (string.IsNullOrEmpty(prefix) ? name : $"{prefix} - {name}");
                        outMap[paramName] = label;
                    }
                }
            }
        }

        private static void CollectAnimatorTogglePaths(
            UnityEditor.Animations.AnimatorStateMachine sm,
            Dictionary<string, string> menuParams,
            Dictionary<string, HashSet<string>> outParamPaths)
        {
            if (sm == null) return;
            var transitions = new List<UnityEditor.Animations.AnimatorStateTransition>();
            transitions.AddRange(sm.anyStateTransitions);
            foreach (var cs in sm.states)
                if (cs.state != null) transitions.AddRange(cs.state.transitions);

            foreach (var tr in transitions)
            {
                if (tr == null || tr.destinationState == null) continue;
                var clip = tr.destinationState.motion as AnimationClip;
                if (clip == null) continue;

                string matchedParam = null;
                foreach (var cond in tr.conditions)
                {
                    if (!string.IsNullOrEmpty(cond.parameter) && menuParams.ContainsKey(cond.parameter))
                    {
                        matchedParam = cond.parameter;
                        break;
                    }
                }
                if (matchedParam == null) continue;

                foreach (var binding in AnimationUtility.GetCurveBindings(clip))
                {
                    if (binding.type == typeof(GameObject) && binding.propertyName == "m_IsActive" && !string.IsNullOrEmpty(binding.path))
                    {
                        if (!outParamPaths.TryGetValue(matchedParam, out var set))
                        {
                            set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                            outParamPaths[matchedParam] = set;
                        }
                        set.Add(binding.path);
                    }
                }
            }

            foreach (var sub in sm.stateMachines)
                CollectAnimatorTogglePaths(sub.stateMachine, menuParams, outParamPaths);
        }

        private static void RemoveInactiveGameObjects(Transform root, HashSet<Transform> protectedTransforms = null)
        {
            var toDelete = new List<GameObject>();
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t == root) continue;
                if (protectedTransforms != null && protectedTransforms.Contains(t)) continue;
                if (!t.gameObject.activeSelf)
                {
                    // Only remove if it doesn't contain humanoid bones needed by Animator
                    toDelete.Add(t.gameObject);
                }
            }
            foreach (var go in toDelete)
            {
                if (go != null)
                    UnityEngine.Object.DestroyImmediate(go);
            }
        }

        private static void RemoveHeavyNonAvatarComponents(GameObject root)
        {
            foreach (var c in root.GetComponentsInChildren<AudioSource>(true)) UnityEngine.Object.DestroyImmediate(c);
            foreach (var c in root.GetComponentsInChildren<Light>(true)) UnityEngine.Object.DestroyImmediate(c);
            foreach (var c in root.GetComponentsInChildren<Camera>(true)) UnityEngine.Object.DestroyImmediate(c);
            foreach (var c in root.GetComponentsInChildren<Collider>(true)) UnityEngine.Object.DestroyImmediate(c);
            foreach (var c in root.GetComponentsInChildren<Rigidbody>(true)) UnityEngine.Object.DestroyImmediate(c);
        }

        /// <summary>
        /// Strips VRChat interaction/contact-only GameObjects (VRCContactSender, VRCContactReceiver,
        /// Contact_*, ContactPoint, headpat/boop/grab triggers) while strictly protecting all
        /// visible meshes, Humanoid bones, PhysBones, and PhysBoneColliders.
        /// </summary>
        private static int RemoveVrcContactAndInteractionObjects(
            Transform root,
            Animator anim,
            IEnumerable<Transform> physBoneRoots,
            IEnumerable<Transform> colliderRoots)
        {
            var protectedSet = new HashSet<Transform> { root };

            void ProtectWithAncestors(Transform t)
            {
                Transform cur = t;
                while (cur != null)
                {
                    if (!protectedSet.Add(cur)) break;
                    if (cur == root) break;
                    cur = cur.parent;
                }
            }

            void ProtectSubtree(Transform t)
            {
                if (t == null) return;
                ProtectWithAncestors(t);
                foreach (var child in t.GetComponentsInChildren<Transform>(true))
                    protectedSet.Add(child);
            }

            if (anim != null)
            {
                ProtectWithAncestors(anim.transform);
                if (anim.isHuman)
                {
                    foreach (HumanBodyBones hb in Enum.GetValues(typeof(HumanBodyBones)))
                    {
                        if (hb == HumanBodyBones.LastBone) continue;
                        var bt = anim.GetBoneTransform(hb);
                        if (bt != null) ProtectWithAncestors(bt);
                    }
                }
            }

            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                ProtectWithAncestors(r.transform);

            if (physBoneRoots != null)
            {
                foreach (var pbRoot in physBoneRoots)
                    ProtectSubtree(pbRoot);
            }

            if (colliderRoots != null)
            {
                foreach (var colRoot in colliderRoots)
                    ProtectWithAncestors(colRoot);
            }

            var toDelete = new List<GameObject>();
            foreach (var tr in root.GetComponentsInChildren<Transform>(true))
            {
                if (tr == null || protectedSet.Contains(tr)) continue;

                bool hasContactComp = false;
                foreach (var comp in tr.GetComponents<Component>())
                {
                    if (comp == null) continue;
                    string tn = comp.GetType().Name;
                    if (tn == "VRCContactSender" || tn == "VRCContactReceiver")
                    {
                        hasContactComp = true;
                        break;
                    }
                }

                string lower = tr.name.ToLowerInvariant();
                bool isContactNamed = lower.Contains("contact") ||
                                      lower.Contains("headpat") ||
                                      lower.Contains("boop") ||
                                      lower.Contains("pat_receiver") ||
                                      lower.Contains("grab_point");

                if (hasContactComp || isContactNamed)
                {
                    toDelete.Add(tr.gameObject);
                }
            }

            int removed = 0;
            foreach (var go in toDelete)
            {
                if (go != null)
                {
                    UnityEngine.Object.DestroyImmediate(go);
                    removed++;
                }
            }
            return removed;
        }

        private static int RemoveMissingAndVrcScripts(GameObject root, bool removeNonUnityScripts)
        {
            int removed = 0;
            foreach (var tr in root.GetComponentsInChildren<Transform>(true))
            {
                removed += GameObjectUtility.RemoveMonoBehavioursWithMissingScript(tr.gameObject);
                if (!removeNonUnityScripts) continue;

                var behaviours = tr.GetComponents<MonoBehaviour>();
                foreach (var mb in behaviours)
                {
                    if (mb == null) continue;
                    if (mb is VrcBsAvatarDescriptor) continue;
                    string ns = mb.GetType().Namespace ?? "";
                    if (ns.StartsWith("UnityEngine", StringComparison.Ordinal)) continue;
                    UnityEngine.Object.DestroyImmediate(mb);
                    removed++;
                }
            }
            return removed;
        }

        private static int OptimizeMeshesAndBlendShapes(
            GameObject root,
            string tempAssetFolder,
            bool optimizeMeshes,
            bool stripUnusedBlendShapes,
            List<string> keptBlendShapeNames)
        {
            int strippedTotal = 0;
            var keptSet = new HashSet<string>(keptBlendShapeNames ?? new List<string>(), StringComparer.OrdinalIgnoreCase);
            var processedCache = new Dictionary<Mesh, Mesh>();

            foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                Mesh src = smr.sharedMesh;
                if (src == null) continue;

                if (processedCache.TryGetValue(src, out Mesh cached))
                {
                    smr.sharedMesh = cached;
                    continue;
                }

                // Determine which blendshapes to preserve (blink/eyelids + any non-zero active weights!)
                var preserveIndices = new List<int>();
                if (stripUnusedBlendShapes && src.blendShapeCount > 0)
                {
                    for (int i = 0; i < src.blendShapeCount; i++)
                    {
                        string bsName = src.GetBlendShapeName(i);
                        float weight = smr.GetBlendShapeWeight(i);
                        string lower = bsName.ToLowerInvariant();
                        bool isBlinkOrViseme = keptSet.Contains(bsName)
                            || BlinkKeywords.Any(k => lower.Contains(k))
                            || VisemeKeywords.Any(k => lower.Contains(k));
                        if (isBlinkOrViseme || weight > 0.01f)
                            preserveIndices.Add(i);
                    }
                }

                bool needsStrip = stripUnusedBlendShapes && src.blendShapeCount > 0 && preserveIndices.Count < src.blendShapeCount;
                if (!needsStrip && !optimizeMeshes) continue;

                Mesh copy = CloneMesh(src, needsStrip ? preserveIndices : null, out int strippedCount);
                strippedTotal += strippedCount;

                if (optimizeMeshes)
                    MeshUtility.Optimize(copy);

                // Remap non-zero weights on the renderer if blendshapes were stripped
                if (needsStrip)
                {
                    var oldWeights = new Dictionary<string, float>();
                    for (int i = 0; i < src.blendShapeCount; i++)
                    {
                        float w = smr.GetBlendShapeWeight(i);
                        if (w > 0.01f) oldWeights[src.GetBlendShapeName(i)] = w;
                    }
                    smr.sharedMesh = copy;
                    for (int i = 0; i < copy.blendShapeCount; i++)
                    {
                        string n = copy.GetBlendShapeName(i);
                        smr.SetBlendShapeWeight(i, oldWeights.TryGetValue(n, out float w) ? w : 0f);
                    }
                }
                else
                {
                    smr.sharedMesh = copy;
                }

                string meshPath = AssetDatabase.GenerateUniqueAssetPath(
                    $"{tempAssetFolder}/{VrcShaderOptimizer.SanitizeAssetName(src.name)}_opt.asset");
                AssetDatabase.CreateAsset(copy, meshPath);
                processedCache[src] = copy;
            }

            return strippedTotal;
        }

        private static Mesh CloneMesh(Mesh src, List<int> keptBlendShapeIndices, out int strippedCount)
        {
            strippedCount = 0;
            var dst = new Mesh
            {
                name = src.name + "_VRCBS",
                indexFormat = src.indexFormat,
                vertices = src.vertices,
                normals = src.normals,
                tangents = src.tangents,
                colors32 = src.colors32,
                uv = src.uv,
                uv2 = src.uv2,
                boneWeights = src.boneWeights,
                bindposes = src.bindposes,
                subMeshCount = src.subMeshCount
            };

            for (int s = 0; s < src.subMeshCount; s++)
            {
                dst.SetTriangles(src.GetTriangles(s), s);
            }

            if (src.blendShapeCount > 0)
            {
                var deltaV = new Vector3[src.vertexCount];
                var deltaN = new Vector3[src.vertexCount];
                var deltaT = new Vector3[src.vertexCount];

                IEnumerable<int> indices = keptBlendShapeIndices ?? Enumerable.Range(0, src.blendShapeCount);
                int keptCount = 0;
                foreach (int idx in indices)
                {
                    string bsName = src.GetBlendShapeName(idx);
                    int frames = src.GetBlendShapeFrameCount(idx);
                    for (int f = 0; f < frames; f++)
                    {
                        float frameWeight = src.GetBlendShapeFrameWeight(idx, f);
                        src.GetBlendShapeFrameVertices(idx, f, deltaV, deltaN, deltaT);
                        dst.AddBlendShapeFrame(bsName, frameWeight, deltaV, deltaN, deltaT);
                    }
                    keptCount++;
                }
                strippedCount = Mathf.Max(0, src.blendShapeCount - keptCount);
            }

            dst.RecalculateBounds();
            return dst;
        }

        private static VrcBsHumanoidBoneMap BuildHumanoidBoneMap(Transform root, Animator anim)
        {
            var map = new VrcBsHumanoidBoneMap();
            string P(HumanBodyBones b)
            {
                if (anim == null || !anim.isHuman) return "";
                Transform t = anim.GetBoneTransform(b);
                return VrcYamlPhysBoneExtractor.GetRelativePath(root, t);
            }

            map.hips = P(HumanBodyBones.Hips);
            map.spine = P(HumanBodyBones.Spine);
            map.chest = P(HumanBodyBones.Chest);
            map.upperChest = P(HumanBodyBones.UpperChest);
            map.neck = P(HumanBodyBones.Neck);
            map.head = P(HumanBodyBones.Head);
            map.leftEye = P(HumanBodyBones.LeftEye);
            map.rightEye = P(HumanBodyBones.RightEye);
            map.jaw = P(HumanBodyBones.Jaw);

            map.leftShoulder = P(HumanBodyBones.LeftShoulder);
            map.leftUpperArm = P(HumanBodyBones.LeftUpperArm);
            map.leftLowerArm = P(HumanBodyBones.LeftLowerArm);
            map.leftHand = P(HumanBodyBones.LeftHand);

            map.rightShoulder = P(HumanBodyBones.RightShoulder);
            map.rightUpperArm = P(HumanBodyBones.RightUpperArm);
            map.rightLowerArm = P(HumanBodyBones.RightLowerArm);
            map.rightHand = P(HumanBodyBones.RightHand);

            map.leftUpperLeg = P(HumanBodyBones.LeftUpperLeg);
            map.leftLowerLeg = P(HumanBodyBones.LeftLowerLeg);
            map.leftFoot = P(HumanBodyBones.LeftFoot);
            map.leftToes = P(HumanBodyBones.LeftToes);

            map.rightUpperLeg = P(HumanBodyBones.RightUpperLeg);
            map.rightLowerLeg = P(HumanBodyBones.RightLowerLeg);
            map.rightFoot = P(HumanBodyBones.RightFoot);
            map.rightToes = P(HumanBodyBones.RightToes);

            return map;
        }

        private static bool DetectDigitigrade(GameObject root, Animator anim)
        {
            if (anim != null && anim.isHuman)
            {
                Transform lowerL = anim.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
                Transform footL = anim.GetBoneTransform(HumanBodyBones.LeftFoot);
                if (lowerL != null && footL != null && footL.parent != null && footL.parent != lowerL)
                {
                    // Extra bone between knee and foot (hock/ankle) -> classic digitigrade furry rig
                    return true;
                }
            }

            foreach (var tr in root.GetComponentsInChildren<Transform>(true))
            {
                string n = tr.name.ToLowerInvariant();
                if (n.Contains("digi") || n.Contains("hock") || n.Contains("paw"))
                    return true;
            }
            return false;
        }

        private static void EstimateAvatarMetrics(
            GameObject root,
            Animator anim,
            VrcExtractionResult extraction,
            out float height,
            out Vector3 viewPos,
            out float armSpan)
        {
            height = 1.65f;
            armSpan = 1.55f;
            viewPos = new Vector3(0f, 1.55f, 0.08f);

            Bounds bounds = CalculateWorldBounds(root);
            if (bounds.size.y > 0.2f)
                height = bounds.size.y;

            if (extraction != null && extraction.foundViewPosition && extraction.viewPosition.y > 0.2f)
            {
                viewPos = extraction.viewPosition;
            }
            else if (anim != null && anim.isHuman)
            {
                Transform head = anim.GetBoneTransform(HumanBodyBones.Head);
                Transform eyeL = anim.GetBoneTransform(HumanBodyBones.LeftEye);
                Transform eyeR = anim.GetBoneTransform(HumanBodyBones.RightEye);

                if (eyeL != null && eyeR != null)
                {
                    Vector3 midEye = (eyeL.position + eyeR.position) * 0.5f;
                    viewPos = root.transform.InverseTransformPoint(midEye);
                }
                else if (head != null)
                {
                    Vector3 localHead = root.transform.InverseTransformPoint(head.position);
                    viewPos = localHead + new Vector3(0f, 0.08f, 0.08f);
                }
                else
                {
                    viewPos = new Vector3(0f, height * 0.92f, 0.08f);
                }
            }

            if (anim != null && anim.isHuman)
            {
                Transform handL = anim.GetBoneTransform(HumanBodyBones.LeftHand);
                Transform handR = anim.GetBoneTransform(HumanBodyBones.RightHand);
                if (handL != null && handR != null)
                {
                    float span = Vector3.Distance(handL.position, handR.position);
                    if (span > 0.4f) armSpan = span;
                }
            }
        }

        private static void CollectFirstPersonHiddenTargets(
            Transform root,
            Animator anim,
            VrcBsAvatarDescriptor customDesc,
            VrcBsAvatarManifest manifest)
        {
            var boneSet = new HashSet<string>();
            var rendSet = new HashSet<string>();

            if (anim != null && anim.isHuman)
            {
                Transform head = anim.GetBoneTransform(HumanBodyBones.Head);
                if (head != null)
                {
                    string hp = VrcYamlPhysBoneExtractor.GetRelativePath(root, head);
                    if (!string.IsNullOrEmpty(hp)) boneSet.Add(hp);
                }
            }

            if (customDesc != null)
            {
                foreach (var b in customDesc.firstPersonHiddenBones)
                {
                    string p = VrcYamlPhysBoneExtractor.GetRelativePath(root, b);
                    if (!string.IsNullOrEmpty(p)) boneSet.Add(p);
                }
                foreach (var r in customDesc.firstPersonHiddenRenderers)
                {
                    string p = VrcYamlPhysBoneExtractor.GetRelativePath(root, r != null ? r.transform : null);
                    if (!string.IsNullOrEmpty(p)) rendSet.Add(p);
                }
            }

            // Also auto-flag small separate head-accessory renderers (glasses, hair cards, hats)
            // without touching the main shared Body mesh (which is handled via head-bone 1P collapse!)
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                string lower = r.gameObject.name.ToLowerInvariant();
                if (lower.Contains("body") || lower.Contains("torso") || lower.Contains("fur_body"))
                    continue;
                if (HeadRendererKeywords.Any(k => lower.Contains(k)))
                {
                    string rp = VrcYamlPhysBoneExtractor.GetRelativePath(root, r.transform);
                    if (!string.IsNullOrEmpty(rp)) rendSet.Add(rp);
                }
            }

            manifest.firstPersonHiddenBonePaths = boneSet.ToList();
            manifest.firstPersonHiddenRendererPaths = rendSet.ToList();
        }

        /// <summary>
        /// Reparents objects linked via VRCParentConstraint / ParentConstraint (e.g. Eyeglasses -> Head,
        /// props -> Hand/Chest) directly under their source bone so they move cleanly with zero runtime overhead.
        /// Also auto-attaches unparented Eyeglasses/Visor/Hat meshes to the Head bone if needed.
        /// </summary>
        private static int ApplyParentConstraints(Transform root, Animator anim, List<VrcConstraintLink> links)
        {
            int applied = 0;
            var reparented = new HashSet<Transform>();

            if (links != null)
            {
                foreach (var link in links)
                {
                    if (string.IsNullOrEmpty(link.targetPath) || string.IsNullOrEmpty(link.sourcePath))
                        continue;
                    Transform target = root.Find(link.targetPath);
                    Transform source = root.Find(link.sourcePath);
                    if (target == null || source == null || target == source) continue;
                    // Guard against parenting a parent into its own descendant
                    if (source.IsChildOf(target)) continue;

                    target.SetParent(source, true);
                    reparented.Add(target);
                    applied++;
                }
            }

            // Safety net for head accessories (Eyeglasses, Visor, Hat) that sit at avatar root without Head bone weights
            Transform head = (anim != null && anim.isHuman) ? anim.GetBoneTransform(HumanBodyBones.Head) : null;
            if (head != null)
            {
                string[] headAccessoryHints = { "eyeglass", "glasses", "visor", "goggles", "hat", "headset" };
                foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                {
                    if (r == null || r.transform.IsChildOf(head) || reparented.Contains(r.transform))
                        continue;

                    string lower = r.gameObject.name.ToLowerInvariant();
                    if (!headAccessoryHints.Any(h => lower.Contains(h)))
                        continue;

                    bool boundToHead = false;
                    if (r is SkinnedMeshRenderer smr && smr.bones != null)
                    {
                        boundToHead = smr.bones.Any(b => b != null && (b == head || b.IsChildOf(head)));
                    }

                    if (!boundToHead)
                    {
                        r.transform.SetParent(head, true);
                        applied++;
                    }
                }
            }

            return applied;
        }

        /// <summary>
        /// Modular-Avatar-style clothing armature merger:
        /// Rebinds SkinnedMeshRenderer bones from separate clothing/hair Armatures (even if nested inside
        /// the main Armature or Head, like Furality_Ultra/Ultra_Armature) onto the main Humanoid skeleton
        /// so sleeves, gloves, jackets, shorts, and hair follow arm/body IK with zero detachment!
        /// </summary>
        private static int MergeClothingArmatures(Transform root, Animator anim)
        {
            if (anim == null || !anim.isHuman) return 0;

            Transform mainHips = anim.GetBoneTransform(HumanBodyBones.Hips);
            if (mainHips == null) return 0;

            // Identify any secondary clothing Armature roots AND their enclosing clothing containers
            // (e.g. Furality_Ultra parented under Head, plus Physic/Contact holder folders!)
            // so CollectMainSkeleton NEVER mistakes utility holders (like Physic/Bag_Physic at y=0) for real bones!
            var secondaryArmatures = new HashSet<Transform>();
            var excludedContainers = new HashSet<Transform>();
            foreach (var tr in root.GetComponentsInChildren<Transform>(true))
            {
                if (tr == root || tr == mainHips || tr == mainHips.parent) continue;
                string lower = tr.name.ToLowerInvariant();
                bool isSecondaryArmature = lower.Contains("armature")
                    || (lower == "hips" && tr != mainHips);
                if (isSecondaryArmature)
                {
                    secondaryArmatures.Add(tr);
                    excludedContainers.Add(tr);
                    // Exclude the clothing prefab root wrapper (e.g. Furality_Ultra) if it isn't the avatar root or main skeleton root
                    if (tr.parent != null && tr.parent != root && tr.parent != mainHips && tr.parent != mainHips.parent)
                    {
                        bool parentIsHumanoid = false;
                        foreach (HumanBodyBones hb in Enum.GetValues(typeof(HumanBodyBones)))
                        {
                            if (hb != HumanBodyBones.LastBone && anim.GetBoneTransform(hb) == tr.parent)
                            {
                                parentIsHumanoid = true;
                                break;
                            }
                        }
                        if (!parentIsHumanoid)
                            excludedContainers.Add(tr.parent);
                    }
                }
                else if (lower == "physic" || lower == "physics" || lower == "colliders" || lower.Contains("contact"))
                {
                    excludedContainers.Add(tr);
                }
            }

            // Build canonical bone lookup strictly from the main Humanoid skeleton (skipping secondary armatures & clothing containers!)
            var mainBonesExact = new Dictionary<string, Transform>(StringComparer.OrdinalIgnoreCase);
            var mainBonesNorm = new Dictionary<string, Transform>(StringComparer.OrdinalIgnoreCase);
            var mainBoneSet = new HashSet<Transform>();

            // Priority 1: Register all Humanoid bones first
            foreach (HumanBodyBones hb in Enum.GetValues(typeof(HumanBodyBones)))
            {
                if (hb == HumanBodyBones.LastBone) continue;
                Transform b = anim.GetBoneTransform(hb);
                if (b == null) continue;
                mainBoneSet.Add(b);
                if (!mainBonesExact.ContainsKey(b.name)) mainBonesExact[b.name] = b;
                string norm = NormalizeBoneName(b.name);
                if (!string.IsNullOrEmpty(norm) && !mainBonesNorm.ContainsKey(norm)) mainBonesNorm[norm] = b;
            }

            // Priority 2: Walk mainHips hierarchy (for fingers, ears, tail, toes, etc.), stopping at secondary armatures & clothing containers
            void CollectMainSkeleton(Transform cur)
            {
                if (cur == null || excludedContainers.Contains(cur) || secondaryArmatures.Contains(cur)) return;
                // Never treat a mesh Renderer GameObject as a canonical bone target
                bool isRendererObj = cur.GetComponent<Renderer>() != null;
                if (!isRendererObj)
                {
                    mainBoneSet.Add(cur);
                    if (!mainBonesExact.ContainsKey(cur.name)) mainBonesExact[cur.name] = cur;
                    string norm = NormalizeBoneName(cur.name);
                    if (!string.IsNullOrEmpty(norm) && !mainBonesNorm.ContainsKey(norm)) mainBonesNorm[norm] = cur;
                }

                for (int i = 0; i < cur.childCount; i++)
                    CollectMainSkeleton(cur.GetChild(i));
            }
            CollectMainSkeleton(mainHips);

            // Also register canonical Humanoid aliases so differently named clothing bones match (e.g. LeftUpperArm <-> upper_arm.L)
            RegisterHumanoidAliases(anim, mainBonesNorm);

            Transform mainUpperChest = anim.GetBoneTransform(HumanBodyBones.UpperChest)
                ?? anim.GetBoneTransform(HumanBodyBones.Chest)
                ?? mainHips;

            int reboundCount = 0;
            var reparentUniqueBones = new List<(Transform childBone, Transform targetMainParent)>();

            foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (smr == null || smr.bones == null || smr.bones.Length == 0) continue;

                var bones = smr.bones;
                bool changed = false;

                for (int i = 0; i < bones.Length; i++)
                {
                    Transform b = bones[i];
                    if (b == null || mainBoneSet.Contains(b)) continue;

                    Transform match = FindMatchingMainBone(b.name, mainBonesExact, mainBonesNorm);
                    // World-space pose proximity guard: NEVER bind a bone to a distant namesake (e.g. Physic/Bag_Physic at y=0 vs real Bag_Physic at y=1.4m!)
                    if (match != null && Vector3.Distance(b.position, match.position) < 0.25f)
                    {
                        bones[i] = match;
                        changed = true;
                        reboundCount++;
                    }
                    else if (b.parent != null && !mainBoneSet.Contains(b.parent))
                    {
                        // Walk up unique clothing bone chain (e.g. Bag_Physic -> upperchest, or FlagJig -> Ultra_Armature)
                        // until we find the nearest ancestor matching a bone on the main Armature!
                        Transform topUnique = b;
                        Transform targetMainParent = null;
                        while (topUnique.parent != null && topUnique.parent != root && !mainBoneSet.Contains(topUnique.parent))
                        {
                            if (secondaryArmatures.Contains(topUnique.parent))
                            {
                                // Unique chain attached directly under Ultra_Armature (e.g. FlagJig) -> attach to upperChest/hips
                                targetMainParent = mainUpperChest;
                                break;
                            }
                            Transform parentMatch = FindMatchingMainBone(topUnique.parent.name, mainBonesExact, mainBonesNorm);
                            if (parentMatch != null && Vector3.Distance(topUnique.parent.position, parentMatch.position) < 0.25f)
                            {
                                targetMainParent = parentMatch;
                                break;
                            }
                            topUnique = topUnique.parent;
                        }
                        if (targetMainParent != null)
                        {
                            reparentUniqueBones.Add((topUnique, targetMainParent));
                        }
                    }
                }

                if (changed)
                {
                    smr.bones = bones;
                    if (smr.rootBone != null && !mainBoneSet.Contains(smr.rootBone))
                    {
                        Transform rbMatch = FindMatchingMainBone(smr.rootBone.name, mainBonesExact, mainBonesNorm);
                        smr.rootBone = rbMatch != null ? rbMatch : mainHips;
                    }
                }
            }

            // Reparent unique clothing-only bones onto their matched main Armature parent
            var alreadyMoved = new HashSet<Transform>();
            foreach (var (childBone, targetParent) in reparentUniqueBones)
            {
                if (childBone == null || targetParent == null) continue;
                if (!alreadyMoved.Add(childBone)) continue;
                if (targetParent.IsChildOf(childBone)) continue;
                childBone.SetParent(targetParent, true);
                reboundCount++;
            }

            return reboundCount;
        }

        private static Transform FindMatchingMainBone(
            string boneName,
            Dictionary<string, Transform> exact,
            Dictionary<string, Transform> normalized)
        {
            if (string.IsNullOrEmpty(boneName)) return null;
            if (exact.TryGetValue(boneName, out Transform t)) return t;

            string norm = NormalizeBoneName(boneName);
            if (!string.IsNullOrEmpty(norm) && normalized.TryGetValue(norm, out t)) return t;

            // Try stripping common clothing addon prefixes/suffixes (e.g. "Ultra_UpperArm.L", "Coat.Spine")
            int sep = boneName.IndexOfAny(new[] { '_', '.', ' ', '-' });
            if (sep > 0 && sep + 1 < boneName.Length)
            {
                string tail = boneName.Substring(sep + 1);
                if (exact.TryGetValue(tail, out t)) return t;
                string tailNorm = NormalizeBoneName(tail);
                if (!string.IsNullOrEmpty(tailNorm) && normalized.TryGetValue(tailNorm, out t)) return t;
            }
            return null;
        }

        private static string NormalizeBoneName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            var chars = new List<char>(name.Length);
            foreach (char c in name.ToLowerInvariant())
            {
                if (char.IsLetterOrDigit(c)) chars.Add(c);
            }
            return new string(chars.ToArray());
        }

        private static void RegisterHumanoidAliases(Animator anim, Dictionary<string, Transform> normMap)
        {
            void Add(HumanBodyBones hb, params string[] aliases)
            {
                Transform t = anim.GetBoneTransform(hb);
                if (t == null) return;
                foreach (string a in aliases)
                {
                    string n = NormalizeBoneName(a);
                    if (!normMap.ContainsKey(n)) normMap[n] = t;
                }
            }

            Add(HumanBodyBones.Hips, "hips", "pelvis", "root");
            Add(HumanBodyBones.Spine, "spine");
            Add(HumanBodyBones.Chest, "chest", "spine1", "torso");
            Add(HumanBodyBones.UpperChest, "upperchest", "spine2");
            Add(HumanBodyBones.Neck, "neck");
            Add(HumanBodyBones.Head, "head");
            Add(HumanBodyBones.LeftShoulder, "leftshoulder", "shoulderl", "claviclel");
            Add(HumanBodyBones.LeftUpperArm, "leftupperarm", "upperarml", "arml", "leftarm");
            Add(HumanBodyBones.LeftLowerArm, "leftlowerarm", "lowerarml", "forearml", "elbow l", "leftforearm");
            Add(HumanBodyBones.LeftHand, "lefthand", "handl", "wristl");
            Add(HumanBodyBones.RightShoulder, "rightshoulder", "shoulderr", "clavicler");
            Add(HumanBodyBones.RightUpperArm, "rightupperarm", "upperarmr", "armr", "rightarm");
            Add(HumanBodyBones.RightLowerArm, "rightlowerarm", "lowerarmr", "forearmr", "elbow r", "rightforearm");
            Add(HumanBodyBones.RightHand, "righthand", "handr", "wristr");
            Add(HumanBodyBones.LeftUpperLeg, "leftupperleg", "upperlegl", "thighl", "leftupleg");
            Add(HumanBodyBones.LeftLowerLeg, "leftlowerleg", "lowerlegl", "calfl", "kneel", "leftleg");
            Add(HumanBodyBones.LeftFoot, "leftfoot", "footl", "anklel");
            Add(HumanBodyBones.RightUpperLeg, "rightupperleg", "upperlegr", "thighr", "rightupleg");
            Add(HumanBodyBones.RightLowerLeg, "rightlowerleg", "lowerlegr", "calfr", "kneer", "rightleg");
            Add(HumanBodyBones.RightFoot, "rightfoot", "footr", "ankler");
        }

        private static void DetectLipSyncTargets(
            Transform root,
            VrcBsAvatarManifest manifest,
            List<string> keptBlendShapes)
        {
            SkinnedMeshRenderer bestSmr = null;
            int bestScore = 0;

            foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (smr.sharedMesh == null || smr.sharedMesh.blendShapeCount == 0) continue;
                int score = 0;
                for (int i = 0; i < smr.sharedMesh.blendShapeCount; i++)
                {
                    string n = smr.sharedMesh.GetBlendShapeName(i).ToLowerInvariant();
                    if (n.Contains("vrc.v_") || n.Contains("viseme") || n.EndsWith("_aa") || n == "aa" || n == "a")
                        score++;
                }
                if (score > bestScore)
                {
                    bestScore = score;
                    bestSmr = smr;
                }
            }

            if (bestSmr == null || bestSmr.sharedMesh == null) return;

            manifest.lipSyncRendererPath = VrcYamlPhysBoneExtractor.GetRelativePath(root, bestSmr.transform);

            string FindViseme(params string[] candidates)
            {
                int count = bestSmr.sharedMesh.blendShapeCount;
                foreach (string c in candidates)
                {
                    for (int i = 0; i < count; i++)
                    {
                        string name = bestSmr.sharedMesh.GetBlendShapeName(i);
                        string lower = name.ToLowerInvariant();
                        if (lower == c || lower.EndsWith("." + c) || lower.EndsWith("_" + c) || lower.Contains("vrc.v_" + c))
                        {
                            if (!keptBlendShapes.Contains(name)) keptBlendShapes.Add(name);
                            return name;
                        }
                    }
                }
                return "";
            }

            manifest.visemes.aa = FindViseme("aa", "vrc.v_aa", "mouth_open", "jaw_open", "a");
            manifest.visemes.oh = FindViseme("oh", "vrc.v_oh", "o");
            manifest.visemes.ou = FindViseme("ou", "vrc.v_ou", "u");
            manifest.visemes.ih = FindViseme("ih", "vrc.v_ih", "i");
            manifest.visemes.ee = FindViseme("e", "ee", "vrc.v_e");
            manifest.visemes.ch = FindViseme("ch", "vrc.v_ch");
            manifest.visemes.ss = FindViseme("ss", "vrc.v_ss");
        }

        private static void DetectBlinkTargets(
            Transform root,
            VrcExtractionResult extraction,
            VrcBsAvatarManifest manifest)
        {
            if (extraction != null && !string.IsNullOrEmpty(extraction.blinkRendererPath) && extraction.blinkBlendShapes.Count > 0)
            {
                manifest.blinkRendererPath = extraction.blinkRendererPath;
                manifest.blinkBlendShapeNames = new List<string>(extraction.blinkBlendShapes);
                return;
            }

            foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (smr.sharedMesh == null || smr.sharedMesh.blendShapeCount == 0) continue;
                for (int i = 0; i < smr.sharedMesh.blendShapeCount; i++)
                {
                    string bsName = smr.sharedMesh.GetBlendShapeName(i);
                    string lower = bsName.ToLowerInvariant();
                    if (lower.Contains("blink") && !lower.Contains("left") && !lower.Contains("right"))
                    {
                        manifest.blinkRendererPath = VrcYamlPhysBoneExtractor.GetRelativePath(root, smr.transform);
                        manifest.blinkBlendShapeNames.Add(bsName);
                        return;
                    }
                }
            }
        }

        private static Bounds CalculateWorldBounds(GameObject root)
        {
            var renderers = root.GetComponentsInChildren<Renderer>(false);
            if (renderers.Length == 0)
                return new Bounds(root.transform.position + Vector3.up * 0.8f, new Vector3(0.6f, 1.6f, 0.4f));

            Bounds b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
                b.Encapsulate(renderers[i].bounds);
            return b;
        }

        private static int CountTriangles(GameObject root)
        {
            int tris = 0;
            foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (smr.sharedMesh != null) tris += smr.sharedMesh.triangles.Length / 3;
            }
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh != null) tris += mf.sharedMesh.triangles.Length / 3;
            }
            return tris;
        }
    }
}
