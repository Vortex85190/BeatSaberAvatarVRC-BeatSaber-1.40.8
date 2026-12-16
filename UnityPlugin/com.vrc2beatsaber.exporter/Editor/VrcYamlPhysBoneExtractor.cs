using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace VRC2BeatSaber.Editor
{
    public class VrcConstraintLink
    {
        public string targetPath;
        public string sourcePath;
        public float weight = 1f;
    }

    public class VrcExtractionResult
    {
        public bool foundViewPosition;
        public Vector3 viewPosition = new Vector3(0f, 1.55f, 0.08f);
        public string blinkRendererPath = "";
        public List<string> blinkBlendShapes = new List<string>();
        public List<VrcBsPhysBoneData> physBones = new List<VrcBsPhysBoneData>();
        public List<VrcBsColliderData> colliders = new List<VrcBsColliderData>();
        public List<VrcConstraintLink> parentConstraints = new List<VrcConstraintLink>();
        public int recoveredFromYamlCount;
        public int liveComponentCount;
    }

    /// <summary>
    /// Extracts VRChat PhysBones, PhysBoneColliders, DynamicBones, and VRCAvatarDescriptor
    /// both from live components (when VRC SDK is installed) AND directly from .unity/.prefab YAML
    /// when VRC SDK is absent (missing scripts fallback, e.g. plain Unity 2022.3/6 projects).
    /// </summary>
    public static class VrcYamlPhysBoneExtractor
    {
        private static readonly Regex DocHeaderRegex = new Regex(
            @"^--- !u!(?<classId>\d+) &(?<fileId>-?\d+)",
            RegexOptions.Compiled | RegexOptions.Multiline);

        private static readonly Regex FileIdRefRegex = new Regex(
            @"fileID:\s*(?<id>-?\d+)",
            RegexOptions.Compiled);

        private static readonly Regex CorrespondingSourceRegex = new Regex(
            @"m_CorrespondingSourceObject:\s*\{fileID:\s*(?<id>-?\d+),\s*guid:\s*(?<guid>[0-9a-fA-F]+)",
            RegexOptions.Compiled);

        private static readonly Regex Vec3Regex = new Regex(
            @"\{x:\s*(?<x>[-+0-9.eE]+),\s*y:\s*(?<y>[-+0-9.eE]+),\s*z:\s*(?<z>[-+0-9.eE]+)\}",
            RegexOptions.Compiled);

        public static string GetRelativePath(Transform root, Transform target)
        {
            if (root == null || target == null) return "";
            if (root == target) return "";
            var stack = new Stack<string>();
            Transform cur = target;
            while (cur != null && cur != root)
            {
                stack.Push(cur.name);
                cur = cur.parent;
            }
            if (cur != root) return "";
            return string.Join("/", stack);
        }

        public static VrcExtractionResult Extract(GameObject avatarRoot)
        {
            var result = new VrcExtractionResult();
            if (avatarRoot == null) return result;

            var colliderLookup = new Dictionary<Component, int>();
            var allComponents = avatarRoot.GetComponentsInChildren<Component>(true);
            bool hasMissingScripts = false;

            // Pass 1: Live Colliders (VRCPhysBoneCollider / DynamicBoneCollider)
            foreach (var comp in allComponents)
            {
                if (comp == null)
                {
                    hasMissingScripts = true;
                    continue;
                }

                string typeName = comp.GetType().Name;
                if (typeName == "VRCPhysBoneCollider" || typeName == "DynamicBoneCollider")
                {
                    var col = ExtractLiveCollider(avatarRoot.transform, comp, typeName);
                    if (col != null)
                    {
                        colliderLookup[comp] = result.colliders.Count;
                        result.colliders.Add(col);
                    }
                }
            }

            // Pass 2: Live AvatarDescriptor, PhysBones, DynamicBones
            foreach (var comp in allComponents)
            {
                if (comp == null) continue;
                string typeName = comp.GetType().Name;

                if (typeName == "VRCAvatarDescriptor")
                {
                    ExtractLiveAvatarDescriptor(avatarRoot.transform, comp, result);
                }
                else if (typeName == "VRCPhysBone")
                {
                    var pb = ExtractLivePhysBone(avatarRoot.transform, comp, colliderLookup);
                    if (pb != null)
                    {
                        result.physBones.Add(pb);
                        result.liveComponentCount++;
                    }
                }
                else if (typeName == "DynamicBone")
                {
                    var pb = ExtractLiveDynamicBone(avatarRoot.transform, comp, colliderLookup);
                    if (pb != null)
                    {
                        result.physBones.Add(pb);
                        result.liveComponentCount++;
                    }
                }
                else if (typeName == "VRCParentConstraint" || typeName == "ParentConstraint")
                {
                    var link = ExtractLiveParentConstraint(avatarRoot.transform, comp, typeName);
                    if (link != null)
                        result.parentConstraints.Add(link);
                }
            }

            // Pass 3: YAML fallback if VRC SDK isn't installed (Missing Scripts in scene or prefab!)
            if (hasMissingScripts)
            {
                ExtractMissingScriptsFromYaml(avatarRoot, result);
            }

            // Deduplicate PhysBones sharing the exact same rootTransformPath
            DeduplicatePhysBones(result);

            return result;
        }

        private static void ExtractLiveAvatarDescriptor(Transform root, Component comp, VrcExtractionResult result)
        {
            try
            {
                var so = new SerializedObject(comp);
                var vp = so.FindProperty("ViewPosition");
                if (vp != null && vp.propertyType == SerializedPropertyType.Vector3)
                {
                    result.viewPosition = vp.vector3Value;
                    result.foundViewPosition = true;
                }

                var customEye = so.FindProperty("customEyeLookSettings");
                if (customEye != null)
                {
                    var eyelidsMesh = customEye.FindPropertyRelative("eyelidsSkinnedMesh");
                    if (eyelidsMesh != null && eyelidsMesh.objectReferenceValue is SkinnedMeshRenderer smr)
                    {
                        result.blinkRendererPath = GetRelativePath(root, smr.transform);
                        var blendshapesProp = customEye.FindPropertyRelative("eyelidsBlendshapes");
                        if (blendshapesProp != null && blendshapesProp.isArray && blendshapesProp.arraySize > 0 && smr.sharedMesh != null)
                        {
                            int blinkIdx = blendshapesProp.GetArrayElementAtIndex(0).intValue;
                            if (blinkIdx >= 0 && blinkIdx < smr.sharedMesh.blendShapeCount)
                            {
                                string bsName = smr.sharedMesh.GetBlendShapeName(blinkIdx);
                                if (!result.blinkBlendShapes.Contains(bsName))
                                    result.blinkBlendShapes.Add(bsName);
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[VRC2BS] Impossible de lire VRCAvatarDescriptor: {ex.Message}");
            }
        }

        private static VrcBsColliderData ExtractLiveCollider(Transform root, Component comp, string typeName)
        {
            try
            {
                var so = new SerializedObject(comp);
                Transform target = comp.transform;
                var rootProp = so.FindProperty("rootTransform");
                if (rootProp != null && rootProp.objectReferenceValue is Transform rt)
                    target = rt;

                var data = new VrcBsColliderData
                {
                    name = comp.gameObject.name,
                    rootTransformPath = GetRelativePath(root, target)
                };

                if (typeName == "VRCPhysBoneCollider")
                {
                    data.shapeType = GetInt(so, "shapeType", 0);
                    data.radius = GetFloat(so, "radius", 0.1f);
                    data.height = GetFloat(so, "height", 0f);
                    data.position = Vec3Data.FromVector3(GetVec3(so, "position", Vector3.zero));
                    data.rotationEuler = Vec3Data.FromVector3(GetQuatEuler(so, "rotation", Vector3.zero));
                    data.insideBounds = GetBool(so, "insideBounds", false);
                }
                else
                {
                    // DynamicBoneCollider
                    data.radius = GetFloat(so, "m_Radius", 0.1f);
                    data.height = GetFloat(so, "m_Height", 0f);
                    data.shapeType = data.height > 0.001f ? 1 : 0;
                    data.position = Vec3Data.FromVector3(GetVec3(so, "m_Center", Vector3.zero));
                    data.insideBounds = GetInt(so, "m_Bound", 0) == 1;
                }
                return data;
            }
            catch
            {
                return null;
            }
        }

        private static VrcBsPhysBoneData ExtractLivePhysBone(
            Transform root,
            Component comp,
            Dictionary<Component, int> colliderLookup)
        {
            try
            {
                var so = new SerializedObject(comp);
                Transform boneRoot = comp.transform;
                var rtProp = so.FindProperty("rootTransform");
                if (rtProp != null && rtProp.objectReferenceValue is Transform rt)
                    boneRoot = rt;

                string relPath = GetRelativePath(root, boneRoot);
                if (boneRoot != root && string.IsNullOrEmpty(relPath))
                    return null;

                var pb = new VrcBsPhysBoneData
                {
                    name = string.IsNullOrEmpty(boneRoot.name) ? comp.gameObject.name : boneRoot.name,
                    source = "VRCPhysBone",
                    rootTransformPath = relPath,
                    ignoreOtherPhysBones = GetBool(so, "ignoreOtherPhysBones", true),
                    endpointPosition = Vec3Data.FromVector3(GetVec3(so, "endpointPosition", Vector3.zero)),
                    multiChildType = GetInt(so, "multiChildType", 0),
                    integrationType = GetInt(so, "integrationType", 0),
                    pull = GetFloat(so, "pull", 0.2f),
                    spring = GetFloat(so, "spring", 0.2f),
                    stiffness = GetFloat(so, "stiffness", 0.2f),
                    gravity = GetFloat(so, "gravity", 0f),
                    gravityFalloff = GetFloat(so, "gravityFalloff", 0f),
                    immobileType = GetInt(so, "immobileType", 0),
                    immobile = GetFloat(so, "immobile", 0f),
                    allowCollision = GetInt(so, "allowCollision", 1) != 0,
                    radius = GetFloat(so, "radius", 0.03f),
                    limitType = GetInt(so, "limitType", 0),
                    maxAngleX = GetFloat(so, "maxAngleX", 45f),
                    maxAngleZ = GetFloat(so, "maxAngleZ", 45f),
                    limitRotation = Vec3Data.FromVector3(GetVec3(so, "limitRotation", Vector3.zero)),
                    pullCurve = GetCurve(so, "pullCurve"),
                    springCurve = GetCurve(so, "springCurve"),
                    stiffnessCurve = GetCurve(so, "stiffnessCurve"),
                    gravityCurve = GetCurve(so, "gravityCurve"),
                    gravityFalloffCurve = GetCurve(so, "gravityFalloffCurve"),
                    immobileCurve = GetCurve(so, "immobileCurve"),
                    radiusCurve = GetCurve(so, "radiusCurve"),
                    maxAngleXCurve = GetCurve(so, "maxAngleXCurve"),
                    maxAngleZCurve = GetCurve(so, "maxAngleZCurve"),
                };
                // Note: VRChat interaction fields (allowGrabbing, allowPosing, grabMovement,
                // maxStretch, maxSquish) are intentionally excluded by project constitution.

                var ignores = so.FindProperty("ignoreTransforms");
                if (ignores != null && ignores.isArray)
                {
                    for (int i = 0; i < ignores.arraySize; i++)
                    {
                        var elem = ignores.GetArrayElementAtIndex(i);
                        if (elem.objectReferenceValue is Transform ig)
                        {
                            string p = GetRelativePath(root, ig);
                            if (!string.IsNullOrEmpty(p)) pb.ignoreTransformPaths.Add(p);
                        }
                    }
                }

                var cols = so.FindProperty("colliders");
                if (cols != null && cols.isArray)
                {
                    for (int i = 0; i < cols.arraySize; i++)
                    {
                        var elem = cols.GetArrayElementAtIndex(i);
                        if (elem.objectReferenceValue is Component c && colliderLookup.TryGetValue(c, out int cIdx))
                            pb.colliderIndices.Add(cIdx);
                    }
                }

                return pb;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[VRC2BS] Erreur lecture VRCPhysBone sur {comp.name}: {ex.Message}");
                return null;
            }
        }

        private static VrcBsPhysBoneData ExtractLiveDynamicBone(
            Transform root,
            Component comp,
            Dictionary<Component, int> colliderLookup)
        {
            try
            {
                var so = new SerializedObject(comp);
                Transform boneRoot = comp.transform;
                var rtProp = so.FindProperty("m_Root");
                if (rtProp != null && rtProp.objectReferenceValue is Transform rt)
                    boneRoot = rt;

                string relPath = GetRelativePath(root, boneRoot);
                if (boneRoot != root && string.IsNullOrEmpty(relPath))
                    return null;

                float damping = GetFloat(so, "m_Damping", 0.1f);
                float elasticity = GetFloat(so, "m_Elasticity", 0.1f);
                float stiffness = GetFloat(so, "m_Stiffness", 0.1f);
                float inert = GetFloat(so, "m_Inert", 0f);
                Vector3 grav = GetVec3(so, "m_Gravity", Vector3.zero);

                var pb = new VrcBsPhysBoneData
                {
                    name = boneRoot.name,
                    source = "DynamicBone",
                    rootTransformPath = relPath,
                    endpointPosition = Vec3Data.FromVector3(GetVec3(so, "m_EndOffset", Vector3.zero)),
                    pull = Mathf.Clamp01(elasticity * 1.5f),
                    spring = Mathf.Clamp01(1f - damping),
                    stiffness = Mathf.Clamp01(stiffness),
                    immobile = Mathf.Clamp01(inert),
                    gravity = Mathf.Clamp(-grav.y * 2f, -1f, 1f),
                    radius = GetFloat(so, "m_Radius", 0.03f),
                    allowCollision = true,
                    limitType = 0
                };

                var exclusions = so.FindProperty("m_Exclusions");
                if (exclusions != null && exclusions.isArray)
                {
                    for (int i = 0; i < exclusions.arraySize; i++)
                    {
                        var elem = exclusions.GetArrayElementAtIndex(i);
                        if (elem.objectReferenceValue is Transform ig)
                        {
                            string p = GetRelativePath(root, ig);
                            if (!string.IsNullOrEmpty(p)) pb.ignoreTransformPaths.Add(p);
                        }
                    }
                }

                var cols = so.FindProperty("m_Colliders");
                if (cols != null && cols.isArray)
                {
                    for (int i = 0; i < cols.arraySize; i++)
                    {
                        var elem = cols.GetArrayElementAtIndex(i);
                        if (elem.objectReferenceValue is Component c && colliderLookup.TryGetValue(c, out int cIdx))
                            pb.colliderIndices.Add(cIdx);
                    }
                }

                return pb;
            }
            catch
            {
                return null;
            }
        }

        private static void ExtractMissingScriptsFromYaml(GameObject avatarRoot, VrcExtractionResult result)
        {
            // Collect root scene/prefab YAML plus any nested clothing/accessory .prefab assets (e.g. Furality_Ultra.prefab)
            var yamlAssetPaths = new List<string>();
            var seenYamlPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            void AddYamlAsset(string p)
            {
                if (string.IsNullOrEmpty(p)) return;
                if (!p.EndsWith(".unity", StringComparison.OrdinalIgnoreCase) && !p.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase))
                    return;
                string full = Path.GetFullPath(p);
                if (File.Exists(full) && seenYamlPaths.Add(full))
                    yamlAssetPaths.Add(p);
            }

            if (PrefabUtility.IsPartOfPrefabAsset(avatarRoot))
            {
                AddYamlAsset(AssetDatabase.GetAssetPath(avatarRoot));
            }
            else if (avatarRoot.scene.IsValid() && !string.IsNullOrEmpty(avatarRoot.scene.path))
            {
                AddYamlAsset(avatarRoot.scene.path);
            }
            else if (PrefabUtility.IsPartOfAnyPrefab(avatarRoot))
            {
                AddYamlAsset(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(avatarRoot));
            }

            // Also scan nested .prefab instances (clothing outfits with Belt/Jacket/Bag/Flag PhysBones!)
            foreach (var tr in avatarRoot.GetComponentsInChildren<Transform>(true))
            {
                if (PrefabUtility.IsAnyPrefabInstanceRoot(tr.gameObject))
                {
                    AddYamlAsset(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(tr.gameObject));
                }
            }

            if (yamlAssetPaths.Count == 0) return;

            // Map scene YAML fileID (signed long!) -> live Transform / GameObject inside avatarRoot,
            // AND map (assetGUID, signed localFileID) -> live Transform / GameObject so EVERY stripped
            // PrefabInstance bone (including negative FBX fileIDs!) resolves with 100% accuracy!
            var baseTransformByFileId = new Dictionary<long, Transform>();
            var baseGameObjectByFileId = new Dictionary<long, GameObject>();
            var transformBySourceKey = new Dictionary<(string guid, long id), Transform>();
            var gameObjectBySourceKey = new Dictionary<(string guid, long id), GameObject>();

            void RegisterObject(UnityEngine.Object obj, Transform tr, GameObject go)
            {
                long localId = GetLocalFileId(obj);
                if (localId != 0)
                {
                    if (tr != null && !baseTransformByFileId.ContainsKey(localId)) baseTransformByFileId[localId] = tr;
                    if (go != null && !baseGameObjectByFileId.ContainsKey(localId)) baseGameObjectByFileId[localId] = go;
                }

                // Register PrefabInstance corresponding source (immediate + original source for nested prefabs)
                UnityEngine.Object srcImmediate = PrefabUtility.GetCorrespondingObjectFromSource(obj);
                if (srcImmediate != null && AssetDatabase.TryGetGUIDAndLocalFileIdentifier(srcImmediate, out string g1, out long id1) && !string.IsNullOrEmpty(g1) && id1 != 0)
                {
                    var key = (g1.ToLowerInvariant(), id1);
                    if (tr != null && !transformBySourceKey.ContainsKey(key)) transformBySourceKey[key] = tr;
                    if (go != null && !gameObjectBySourceKey.ContainsKey(key)) gameObjectBySourceKey[key] = go;
                }

                UnityEngine.Object srcOriginal = PrefabUtility.GetCorrespondingObjectFromOriginalSource(obj);
                if (srcOriginal != null && srcOriginal != srcImmediate &&
                    AssetDatabase.TryGetGUIDAndLocalFileIdentifier(srcOriginal, out string g2, out long id2) && !string.IsNullOrEmpty(g2) && id2 != 0)
                {
                    var key = (g2.ToLowerInvariant(), id2);
                    if (tr != null && !transformBySourceKey.ContainsKey(key)) transformBySourceKey[key] = tr;
                    if (go != null && !gameObjectBySourceKey.ContainsKey(key)) gameObjectBySourceKey[key] = go;
                }
            }

            foreach (var tr in avatarRoot.GetComponentsInChildren<Transform>(true))
            {
                RegisterObject(tr, tr, null);
                RegisterObject(tr.gameObject, null, tr.gameObject);
            }

            if (baseGameObjectByFileId.Count == 0 && gameObjectBySourceKey.Count == 0) return;

            foreach (string yamlAssetPath in yamlAssetPaths)
            {
                ParseSingleYamlFile(
                    avatarRoot,
                    yamlAssetPath,
                    baseTransformByFileId,
                    baseGameObjectByFileId,
                    transformBySourceKey,
                    gameObjectBySourceKey,
                    result);
            }
        }

        private static void ParseSingleYamlFile(
            GameObject avatarRoot,
            string assetPath,
            Dictionary<long, Transform> baseTransformByFileId,
            Dictionary<long, GameObject> baseGameObjectByFileId,
            Dictionary<(string guid, long id), Transform> transformBySourceKey,
            Dictionary<(string guid, long id), GameObject> gameObjectBySourceKey,
            VrcExtractionResult result)
        {
            string fullPath = Path.GetFullPath(assetPath);
            if (!File.Exists(fullPath)) return;

            string yaml = File.ReadAllText(fullPath);
            var matches = DocHeaderRegex.Matches(yaml);
            if (matches.Count == 0) return;

            string thisAssetGuid = (AssetDatabase.AssetPathToGUID(assetPath) ?? "").ToLowerInvariant();
            bool isPrefabFile = assetPath.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase);

            var transformByFileId = isPrefabFile
                ? new Dictionary<long, Transform>()
                : new Dictionary<long, Transform>(baseTransformByFileId);
            var gameObjectByFileId = isPrefabFile
                ? new Dictionary<long, GameObject>()
                : new Dictionary<long, GameObject>(baseGameObjectByFileId);

            // For nested .prefab files, populate file-local IDs directly from (thisAssetGuid, id)
            if (isPrefabFile && !string.IsNullOrEmpty(thisAssetGuid))
            {
                foreach (var kv in transformBySourceKey)
                {
                    if (kv.Key.guid == thisAssetGuid && !transformByFileId.ContainsKey(kv.Key.id))
                        transformByFileId[kv.Key.id] = kv.Value;
                }
                foreach (var kv in gameObjectBySourceKey)
                {
                    if (kv.Key.guid == thisAssetGuid && !gameObjectByFileId.ContainsKey(kv.Key.id))
                        gameObjectByFileId[kv.Key.id] = kv.Value;
                }
            }

            // Pass A: Resolve all stripped PrefabInstance Transform (classId=4) & GameObject (classId=1)
            // YAML scene fileIDs via their m_CorrespondingSourceObject (guid, signed fileID)!
            for (int i = 0; i < matches.Count; i++)
            {
                int classId = int.Parse(matches[i].Groups["classId"].Value, CultureInfo.InvariantCulture);
                if (classId != 1 && classId != 4) continue;

                if (!long.TryParse(matches[i].Groups["fileId"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out long blockFileId))
                    continue;

                int start = matches[i].Index;
                int end = (i + 1 < matches.Count) ? matches[i + 1].Index : yaml.Length;
                string block = yaml.Substring(start, end - start);

                var cm = CorrespondingSourceRegex.Match(block);
                if (!cm.Success) continue;

                if (!long.TryParse(cm.Groups["id"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out long origId) || origId == 0)
                    continue;
                string origGuid = cm.Groups["guid"].Value.ToLowerInvariant();
                var key = (origGuid, origId);

                if (classId == 4 && transformBySourceKey.TryGetValue(key, out Transform foundTr))
                {
                    transformByFileId[blockFileId] = foundTr;
                }
                else if (classId == 1 && gameObjectBySourceKey.TryGetValue(key, out GameObject foundGo))
                {
                    gameObjectByFileId[blockFileId] = foundGo;
                }
            }

            var yamlColliderIndexByFileId = new Dictionary<long, int>();
            var pendingPhysBones = new List<(VrcBsPhysBoneData pb, List<long> colliderIds)>();

            // Pass B: Parse MonoBehaviour (classId=114) blocks for AvatarDescriptor, Colliders, Constraints & PhysBones
            for (int i = 0; i < matches.Count; i++)
            {
                int classId = int.Parse(matches[i].Groups["classId"].Value, CultureInfo.InvariantCulture);
                if (classId != 114) continue; // Only MonoBehaviour blocks

                if (!long.TryParse(matches[i].Groups["fileId"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out long blockFileId))
                    continue;

                int start = matches[i].Index;
                int end = (i + 1 < matches.Count) ? matches[i + 1].Index : yaml.Length;
                string block = yaml.Substring(start, end - start);

                // Check if this MonoBehaviour belongs to a GameObject inside avatarRoot
                if (!TryReadYamlFileId(block, "m_GameObject", out long ownerGoId))
                    continue;
                if (!gameObjectByFileId.TryGetValue(ownerGoId, out GameObject ownerGo))
                    continue;

                // 1) VRCAvatarDescriptor detection (ViewPosition)
                if (!result.foundViewPosition && block.Contains("ViewPosition:"))
                {
                    if (TryReadYamlVec3(block, "ViewPosition", out Vector3 vp))
                    {
                        result.viewPosition = vp;
                        result.foundViewPosition = true;
                    }
                    continue;
                }

                // 2) VRCPhysBoneCollider detection
                if (block.Contains("shapeType:") && block.Contains("insideBounds:") && block.Contains("radius:"))
                {
                    Transform colRoot = ownerGo.transform;
                    if (TryReadYamlFileId(block, "rootTransform", out long rtId) && rtId != 0 &&
                        transformByFileId.TryGetValue(rtId, out Transform foundRt))
                    {
                        colRoot = foundRt;
                    }

                    var col = new VrcBsColliderData
                    {
                        name = ownerGo.name,
                        rootTransformPath = GetRelativePath(avatarRoot.transform, colRoot),
                        shapeType = ReadYamlInt(block, "shapeType", 0),
                        radius = ReadYamlFloat(block, "radius", 0.1f),
                        height = ReadYamlFloat(block, "height", 0f),
                        insideBounds = ReadYamlInt(block, "insideBounds", 0) != 0
                    };
                    if (TryReadYamlVec3(block, "position", out Vector3 cPos))
                        col.position = Vec3Data.FromVector3(cPos);

                    yamlColliderIndexByFileId[blockFileId] = result.colliders.Count;
                    result.colliders.Add(col);
                    continue;
                }

                // 3) VRCParentConstraint detection (attaches eyeglasses, props, accessories to Head/Hands!)
                if (block.Contains("Sources:") && block.Contains("SourceTransform:") && block.Contains("ParentPositionOffset:"))
                {
                    if (ReadYamlInt(block, "m_Enabled", 1) != 0 && ReadYamlInt(block, "IsActive", 1) != 0)
                    {
                        if (TryReadBestConstraintSource(block, out long srcTrId, out float srcWeight) &&
                            srcWeight > 0.25f &&
                            transformByFileId.TryGetValue(srcTrId, out Transform srcTr))
                        {
                            string targetPath = GetRelativePath(avatarRoot.transform, ownerGo.transform);
                            string sourcePath = GetRelativePath(avatarRoot.transform, srcTr);
                            if (!string.IsNullOrEmpty(targetPath) && !string.IsNullOrEmpty(sourcePath) && targetPath != sourcePath)
                            {
                                result.parentConstraints.Add(new VrcConstraintLink
                                {
                                    targetPath = targetPath,
                                    sourcePath = sourcePath,
                                    weight = srcWeight
                                });
                            }
                        }
                    }
                    continue;
                }

                // 4) VRCPhysBone detection (intentionally ignores grab/pose/stretch/contact interaction fields)
                if (block.Contains("pull:") && block.Contains("spring:") && block.Contains("stiffness:") && block.Contains("rootTransform:"))
                {
                    // Skip disabled components
                    if (ReadYamlInt(block, "m_Enabled", 1) == 0)
                        continue;

                    Transform boneRoot = ownerGo.transform;
                    if (TryReadYamlFileId(block, "rootTransform", out long rtId) && rtId != 0 &&
                        transformByFileId.TryGetValue(rtId, out Transform foundRt))
                    {
                        boneRoot = foundRt;
                    }

                    string relPath = GetRelativePath(avatarRoot.transform, boneRoot);
                    if (boneRoot != avatarRoot.transform && string.IsNullOrEmpty(relPath))
                        continue;

                    var pb = new VrcBsPhysBoneData
                    {
                        name = boneRoot.name,
                        source = "VRCPhysBoneYAML",
                        rootTransformPath = relPath,
                        ignoreOtherPhysBones = ReadYamlInt(block, "ignoreOtherPhysBones", 1) != 0,
                        multiChildType = ReadYamlInt(block, "multiChildType", 0),
                        integrationType = ReadYamlInt(block, "integrationType", 0),
                        pull = ReadYamlFloat(block, "pull", 0.2f),
                        spring = ReadYamlFloat(block, "spring", 0.2f),
                        stiffness = ReadYamlFloat(block, "stiffness", 0.2f),
                        gravity = ReadYamlFloat(block, "gravity", 0f),
                        gravityFalloff = ReadYamlFloat(block, "gravityFalloff", 0f),
                        immobileType = ReadYamlInt(block, "immobileType", 0),
                        immobile = ReadYamlFloat(block, "immobile", 0f),
                        allowCollision = ReadYamlInt(block, "allowCollision", 1) != 0,
                        radius = ReadYamlFloat(block, "radius", 0.03f),
                        limitType = ReadYamlInt(block, "limitType", 0),
                        maxAngleX = ReadYamlFloat(block, "maxAngleX", 45f),
                        maxAngleZ = ReadYamlFloat(block, "maxAngleZ", 45f),
                        pullCurve = ReadYamlCurve(block, "pullCurve"),
                        springCurve = ReadYamlCurve(block, "springCurve"),
                        stiffnessCurve = ReadYamlCurve(block, "stiffnessCurve"),
                        gravityCurve = ReadYamlCurve(block, "gravityCurve"),
                        gravityFalloffCurve = ReadYamlCurve(block, "gravityFalloffCurve"),
                        immobileCurve = ReadYamlCurve(block, "immobileCurve"),
                        radiusCurve = ReadYamlCurve(block, "radiusCurve"),
                        maxAngleXCurve = ReadYamlCurve(block, "maxAngleXCurve"),
                        maxAngleZCurve = ReadYamlCurve(block, "maxAngleZCurve"),
                    };

                    if (TryReadYamlVec3(block, "endpointPosition", out Vector3 ep))
                        pb.endpointPosition = Vec3Data.FromVector3(ep);
                    if (TryReadYamlVec3(block, "limitRotation", out Vector3 lr))
                        pb.limitRotation = Vec3Data.FromVector3(lr);

                    foreach (long igId in ReadYamlFileIdList(block, "ignoreTransforms"))
                    {
                        if (transformByFileId.TryGetValue(igId, out Transform igTr))
                        {
                            string igPath = GetRelativePath(avatarRoot.transform, igTr);
                            if (!string.IsNullOrEmpty(igPath)) pb.ignoreTransformPaths.Add(igPath);
                        }
                    }

                    var colIds = ReadYamlFileIdList(block, "colliders");
                    pendingPhysBones.Add((pb, colIds));
                    result.recoveredFromYamlCount++;
                }
            }

            foreach (var (pb, colIds) in pendingPhysBones)
            {
                foreach (long cid in colIds)
                {
                    if (yamlColliderIndexByFileId.TryGetValue(cid, out int idx))
                        pb.colliderIndices.Add(idx);
                }
                result.physBones.Add(pb);
            }
        }

        /// <summary>
        /// Heuristic auto-generator for furry avatars (ears, tail, fluff, hair, wings, cheeks, clothes)
        /// for any chains not already covered by a VRChat PhysBone.
        /// </summary>
        public static List<VrcBsPhysBoneData> AutoDetectFurryBones(
            GameObject avatarRoot,
            IEnumerable<VrcBsPhysBoneData> existing)
        {
            var added = new List<VrcBsPhysBoneData>();
            if (avatarRoot == null) return added;

            var existingPaths = new HashSet<string>(
                existing.Select(p => p.rootTransformPath ?? ""),
                StringComparer.OrdinalIgnoreCase);

            var patterns = new (string[] keywords, float pull, float spring, float stiffness, float gravity, float immobile, float maxAngle)[]
            {
                (new[] { "ear", "oreille" },         0.20f, 0.75f, 0.25f, 0.02f, 0.45f, 35f),
                (new[] { "tail", "queue" },          0.16f, 0.65f, 0.20f, 0.08f, 0.35f, 55f),
                (new[] { "fluff", "fur", "tuft", "mane", "cheek", "whisker" }, 0.22f, 0.70f, 0.20f, 0.03f, 0.55f, 30f),
                (new[] { "hair", "bang", "ponytail", "twintail", "braid", "ahoge", "kami" }, 0.18f, 0.65f, 0.15f, 0.10f, 0.40f, 45f),
                (new[] { "wing", "aile", "tsubasa", "hane", "pinion" }, 0.25f, 0.58f, 0.32f, 0.03f, 0.42f, 55f),
                (new[] { "skirt", "dress", "cape", "cloak", "coat", "ribbon", "hood", "strap", "bell", "scarf", "tie", "sidebelt", "beltjig", "forntbelt", "flagjig" }, 0.20f, 0.60f, 0.20f, 0.14f, 0.35f, 48f),
                (new[] { "breast", "bust", "chest_jiggle" }, 0.24f, 0.70f, 0.25f, 0.04f, 0.55f, 25f),
            };

            var humanoidBones = new HashSet<Transform>();
            var anim = avatarRoot.GetComponentInChildren<Animator>();
            if (anim != null && anim.isHuman)
            {
                foreach (HumanBodyBones hb in Enum.GetValues(typeof(HumanBodyBones)))
                {
                    if (hb == HumanBodyBones.LastBone) continue;
                    var t = anim.GetBoneTransform(hb);
                    if (t != null) humanoidBones.Add(t);
                }
            }

            foreach (var tr in avatarRoot.GetComponentsInChildren<Transform>(true))
            {
                if (tr == avatarRoot.transform || tr.childCount == 0) continue;
                if (humanoidBones.Contains(tr)) continue;

                string lower = tr.name.ToLowerInvariant();
                // Skip if parent already matches a furry chain or is in existingPaths
                string path = GetRelativePath(avatarRoot.transform, tr);
                if (string.IsNullOrEmpty(path) || existingPaths.Contains(path)) continue;
                if (existingPaths.Any(ep => !string.IsNullOrEmpty(ep) && path.StartsWith(ep + "/", StringComparison.OrdinalIgnoreCase)))
                    continue;

                foreach (var pat in patterns)
                {
                    if (pat.keywords.Any(k => lower.Contains(k)))
                    {
                        var pb = new VrcBsPhysBoneData
                        {
                            name = tr.name,
                            source = "AutoFurry",
                            rootTransformPath = path,
                            pull = pat.pull,
                            spring = pat.spring,
                            stiffness = pat.stiffness,
                            gravity = pat.gravity,
                            immobile = pat.immobile,
                            radius = 0.03f,
                            limitType = 1,
                            maxAngleX = pat.maxAngle,
                            endpointPosition = new Vec3Data(0f, 0.06f, 0f)
                        };
                        added.Add(pb);
                        existingPaths.Add(path);
                        break;
                    }
                }
            }

            return added;
        }

        private static VrcConstraintLink ExtractLiveParentConstraint(Transform root, Component comp, string typeName)
        {
            try
            {
                if (comp is Behaviour b && !b.enabled) return null;
                var so = new SerializedObject(comp);
                Transform bestSource = null;
                float bestWeight = 0f;

                if (typeName == "VRCParentConstraint")
                {
                    if (!GetBool(so, "IsActive", true)) return null;
                    var sources = so.FindProperty("Sources");
                    if (sources != null)
                    {
                        for (int i = 0; i < 16; i++)
                        {
                            var s = sources.FindPropertyRelative("source" + i);
                            if (s == null) break;
                            var st = s.FindPropertyRelative("SourceTransform");
                            var wt = s.FindPropertyRelative("Weight");
                            float w = wt != null ? wt.floatValue : 0f;
                            if (st != null && st.objectReferenceValue is Transform tr && w > bestWeight)
                            {
                                bestWeight = w;
                                bestSource = tr;
                            }
                        }
                    }
                }
                else
                {
                    if (!GetBool(so, "m_Active", true)) return null;
                    var sources = so.FindProperty("m_Sources");
                    if (sources != null && sources.isArray)
                    {
                        for (int i = 0; i < sources.arraySize; i++)
                        {
                            var s = sources.GetArrayElementAtIndex(i);
                            var st = s.FindPropertyRelative("sourceTransform");
                            var wt = s.FindPropertyRelative("weight");
                            float w = wt != null ? wt.floatValue : 0f;
                            if (st != null && st.objectReferenceValue is Transform tr && w > bestWeight)
                            {
                                bestWeight = w;
                                bestSource = tr;
                            }
                        }
                    }
                }

                if (bestSource == null || bestWeight <= 0.25f) return null;
                string tp = GetRelativePath(root, comp.transform);
                string sp = GetRelativePath(root, bestSource);
                if (string.IsNullOrEmpty(tp) || string.IsNullOrEmpty(sp) || tp == sp) return null;
                return new VrcConstraintLink { targetPath = tp, sourcePath = sp, weight = bestWeight };
            }
            catch
            {
                return null;
            }
        }

        private static bool TryReadBestConstraintSource(string block, out long bestFileId, out float bestWeight)
        {
            bestFileId = 0;
            bestWeight = 0f;
            int idx = block.IndexOf("Sources:", StringComparison.Ordinal);
            if (idx < 0) return false;
            string sub = block.Substring(idx);
            var srcMatches = Regex.Matches(sub, @"SourceTransform:\s*\{fileID:\s*(?<id>-?\d+)[^\n]*\n\s*Weight:\s*(?<w>[-+0-9.eE]+)");
            foreach (Match m in srcMatches)
            {
                if (long.TryParse(m.Groups["id"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out long id) && id != 0 &&
                    float.TryParse(m.Groups["w"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float w))
                {
                    if (w > bestWeight)
                    {
                        bestWeight = w;
                        bestFileId = id;
                    }
                }
            }
            return bestFileId != 0 && bestWeight > 0f;
        }

        private static void DeduplicatePhysBones(VrcExtractionResult result)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var unique = new List<VrcBsPhysBoneData>();
            foreach (var pb in result.physBones)
            {
                string key = pb.rootTransformPath ?? "";
                if (seen.Add(key))
                    unique.Add(pb);
            }
            result.physBones = unique;
        }

        // --- Unity Local FileID Helper (supports stripped PrefabInstance transforms!) ---
        private static readonly PropertyInfo InspectorModeProp =
            typeof(SerializedObject).GetProperty("inspectorMode", BindingFlags.NonPublic | BindingFlags.Instance);

        private static long GetLocalFileId(UnityEngine.Object obj)
        {
            if (obj == null) return 0;
            try
            {
                using (var so = new SerializedObject(obj))
                {
                    if (InspectorModeProp != null)
                        InspectorModeProp.SetValue(so, InspectorMode.Debug, null);
                    var idProp = so.FindProperty("m_LocalIdentfierInFile");
                    if (idProp != null && idProp.longValue != 0)
                        return idProp.longValue;
                }
            }
            catch
            {
                // Fallback to GlobalObjectId
            }
            return unchecked((long)GlobalObjectId.GetGlobalObjectIdSlow(obj).targetObjectId);
        }

        // --- SerializedProperty Helpers ---
        private static float GetFloat(SerializedObject so, string name, float def)
        {
            var p = so.FindProperty(name);
            return p != null && p.propertyType == SerializedPropertyType.Float ? p.floatValue : def;
        }

        private static int GetInt(SerializedObject so, string name, int def)
        {
            var p = so.FindProperty(name);
            if (p == null) return def;
            if (p.propertyType == SerializedPropertyType.Integer || p.propertyType == SerializedPropertyType.Enum)
                return p.intValue;
            return def;
        }

        private static bool GetBool(SerializedObject so, string name, bool def)
        {
            var p = so.FindProperty(name);
            if (p == null) return def;
            if (p.propertyType == SerializedPropertyType.Boolean) return p.boolValue;
            if (p.propertyType == SerializedPropertyType.Integer) return p.intValue != 0;
            return def;
        }

        private static Vector3 GetVec3(SerializedObject so, string name, Vector3 def)
        {
            var p = so.FindProperty(name);
            return p != null && p.propertyType == SerializedPropertyType.Vector3 ? p.vector3Value : def;
        }

        private static Vector3 GetQuatEuler(SerializedObject so, string name, Vector3 def)
        {
            var p = so.FindProperty(name);
            if (p == null) return def;
            if (p.propertyType == SerializedPropertyType.Quaternion) return p.quaternionValue.eulerAngles;
            if (p.propertyType == SerializedPropertyType.Vector3) return p.vector3Value;
            return def;
        }

        private static List<VrcBsCurveKey> GetCurve(SerializedObject so, string name)
        {
            var list = new List<VrcBsCurveKey>();
            var p = so.FindProperty(name);
            if (p == null || p.propertyType != SerializedPropertyType.AnimationCurve)
                return list;

            AnimationCurve curve = p.animationCurveValue;
            if (curve == null || curve.length == 0)
                return list;

            var keys = curve.keys;
            for (int i = 0; i < keys.Length; i++)
            {
                list.Add(new VrcBsCurveKey(keys[i].time, keys[i].value));
            }
            list.Sort((a, b) => a.time.CompareTo(b.time));
            return list;
        }

        // --- YAML Parsing Helpers ---
        private static bool TryReadYamlFileId(string block, string fieldName, out long fileId)
        {
            fileId = 0;
            int idx = block.IndexOf("\n  " + fieldName + ":", StringComparison.Ordinal);
            if (idx < 0) return false;
            int lineEnd = block.IndexOf('\n', idx + 1);
            string line = lineEnd > 0 ? block.Substring(idx, lineEnd - idx) : block.Substring(idx);
            var m = FileIdRefRegex.Match(line);
            if (!m.Success) return false;
            return long.TryParse(m.Groups["id"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out fileId);
        }

        private static List<long> ReadYamlFileIdList(string block, string fieldName)
        {
            var list = new List<long>();
            int idx = block.IndexOf("\n  " + fieldName + ":", StringComparison.Ordinal);
            if (idx < 0) return list;

            int lineEnd = block.IndexOf('\n', idx + 1);
            if (lineEnd < 0) return list;
            string headerLine = block.Substring(idx, lineEnd - idx);
            if (headerLine.Contains("[]")) return list;

            int pos = lineEnd + 1;
            while (pos < block.Length)
            {
                int nextNl = block.IndexOf('\n', pos);
                string line = nextNl > 0 ? block.Substring(pos, nextNl - pos) : block.Substring(pos);
                if (!line.StartsWith("  -", StringComparison.Ordinal) && !line.StartsWith("    ", StringComparison.Ordinal))
                    break;
                var m = FileIdRefRegex.Match(line);
                if (m.Success && long.TryParse(m.Groups["id"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out long id) && id != 0)
                    list.Add(id);
                if (nextNl < 0) break;
                pos = nextNl + 1;
            }
            return list;
        }

        private static bool TryReadYamlVec3(string block, string fieldName, out Vector3 vec)
        {
            vec = Vector3.zero;
            int idx = block.IndexOf("\n  " + fieldName + ":", StringComparison.Ordinal);
            if (idx < 0) return false;
            int lineEnd = block.IndexOf('\n', idx + 1);
            string line = lineEnd > 0 ? block.Substring(idx, lineEnd - idx) : block.Substring(idx);
            var m = Vec3Regex.Match(line);
            if (!m.Success) return false;
            if (float.TryParse(m.Groups["x"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float x) &&
                float.TryParse(m.Groups["y"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float y) &&
                float.TryParse(m.Groups["z"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float z))
            {
                vec = new Vector3(x, y, z);
                return true;
            }
            return false;
        }

        private static float ReadYamlFloat(string block, string fieldName, float def)
        {
            int idx = block.IndexOf("\n  " + fieldName + ":", StringComparison.Ordinal);
            if (idx < 0) return def;
            int colon = block.IndexOf(':', idx);
            int lineEnd = block.IndexOf('\n', colon + 1);
            string val = (lineEnd > 0 ? block.Substring(colon + 1, lineEnd - colon - 1) : block.Substring(colon + 1)).Trim();
            return float.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out float f) ? f : def;
        }

        private static int ReadYamlInt(string block, string fieldName, int def)
        {
            int idx = block.IndexOf("\n  " + fieldName + ":", StringComparison.Ordinal);
            if (idx < 0) return def;
            int colon = block.IndexOf(':', idx);
            int lineEnd = block.IndexOf('\n', colon + 1);
            string val = (lineEnd > 0 ? block.Substring(colon + 1, lineEnd - colon - 1) : block.Substring(colon + 1)).Trim();
            return int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : def;
        }

        private static List<VrcBsCurveKey> ReadYamlCurve(string block, string fieldName)
        {
            var list = new List<VrcBsCurveKey>();
            int idx = block.IndexOf("\n  " + fieldName + ":", StringComparison.Ordinal);
            if (idx < 0) return list;

            int pos = block.IndexOf('\n', idx + 1);
            if (pos < 0) return list;
            pos++;

            bool inCurveArray = false;
            bool hasTime = false;
            float curTime = 0f;

            while (pos < block.Length)
            {
                int nextNl = block.IndexOf('\n', pos);
                string rawLine = nextNl >= 0 ? block.Substring(pos, nextNl - pos) : block.Substring(pos);
                string line = rawLine.TrimEnd('\r');

                // End of this field's indented YAML subtree
                if (!line.StartsWith("    ", StringComparison.Ordinal))
                    break;

                string trimmed = line.Trim();
                if (!inCurveArray)
                {
                    if (trimmed.StartsWith("m_Curve:", StringComparison.Ordinal))
                    {
                        if (trimmed.Contains("[]"))
                            return list;
                        inCurveArray = true;
                    }
                }
                else
                {
                    if (trimmed.StartsWith("m_PreInfinity:", StringComparison.Ordinal) ||
                        trimmed.StartsWith("m_PostInfinity:", StringComparison.Ordinal) ||
                        trimmed.StartsWith("m_RotationOrder:", StringComparison.Ordinal))
                    {
                        break;
                    }

                    if (trimmed.StartsWith("- ", StringComparison.Ordinal))
                    {
                        hasTime = false;
                    }
                    else if (trimmed.StartsWith("time:", StringComparison.Ordinal))
                    {
                        string valStr = trimmed.Substring(5).Trim();
                        if (float.TryParse(valStr, NumberStyles.Float, CultureInfo.InvariantCulture, out float t))
                        {
                            curTime = t;
                            hasTime = true;
                        }
                    }
                    else if (hasTime && trimmed.StartsWith("value:", StringComparison.Ordinal))
                    {
                        string valStr = trimmed.Substring(6).Trim();
                        if (float.TryParse(valStr, NumberStyles.Float, CultureInfo.InvariantCulture, out float v))
                        {
                            list.Add(new VrcBsCurveKey(curTime, v));
                            hasTime = false;
                        }
                    }
                }

                if (nextNl < 0) break;
                pos = nextNl + 1;
            }

            if (list.Count > 1)
                list.Sort((a, b) => a.time.CompareTo(b.time));
            return list;
        }
    }
}
