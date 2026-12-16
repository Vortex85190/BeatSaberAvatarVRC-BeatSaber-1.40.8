using System;
using System.Collections.Generic;
using UnityEngine;
using VRC2BeatSaber.Configuration;
using VRC2BeatSaber.Models;

namespace VRC2BeatSaber.Physics
{
    /// <summary>
    /// High-performance, GC-free runtime VRChat PhysBones simulator for Beat Saber.
    /// Runs after IK in LateUpdate so ears, tail, fur tufts, cheeks, wings, and clothing
    /// react smoothly to 72/90/120/144Hz VR movement with VRC pull/spring/stiffness/immobile/gravity/limits/colliders.
    /// </summary>
    public class VrcPhysBoneSimulator : MonoBehaviour
    {
        private class RuntimeCollider
        {
            public Transform root;
            public int shapeType; // 0=Sphere, 1=Capsule, 2=Plane
            public float radius;
            public float height;
            public Vector3 localPos;
            public Quaternion localRot;
            public bool insideBounds;

            // Cached per-frame world data
            public Vector3 worldCenter;
            public Vector3 worldAxis;
            public float worldRadius;
            public float worldHalfSegment;
        }

        private class BoneNode
        {
            public Transform transform;
            public Transform parent;
            public Quaternion restLocalRot;
            public Vector3 restLocalPos;
            public Vector3 restBoneDirLocal; // Direction from this bone to its child (or endpoint) in local space
            public float boneLength;

            public Vector3 curTipWorld;
            public Vector3 prevTipWorld;
            public Vector3 prevParentPos;
            public bool initialized;
        }

        private class RuntimeChain
        {
            public VrcBsPhysBoneData config;
            public List<BoneNode> nodes = new List<BoneNode>();
            public List<RuntimeCollider> colliders = new List<RuntimeCollider>();
        }

        private readonly List<RuntimeCollider> _allColliders = new List<RuntimeCollider>();
        private readonly List<RuntimeChain> _chains = new List<RuntimeChain>();
        private bool _isBuilt;

        public int ActiveChainCount => _chains.Count;
        public int ActiveBoneCount { get; private set; }

        public void Initialize(VrcBsAvatarManifest manifest)
        {
            _allColliders.Clear();
            _chains.Clear();
            ActiveBoneCount = 0;
            _isBuilt = false;

            if (manifest == null || manifest.physBones == null || manifest.physBones.Count == 0)
                return;

            // 1. Resolve all colliders
            if (manifest.colliders != null)
            {
                foreach (var c in manifest.colliders)
                {
                    Transform rt = string.IsNullOrEmpty(c.rootTransformPath)
                        ? transform
                        : transform.Find(c.rootTransformPath);
                    if (rt == null) rt = transform;

                    _allColliders.Add(new RuntimeCollider
                    {
                        root = rt,
                        shapeType = c.shapeType,
                        radius = Mathf.Max(0.001f, c.radius),
                        height = Mathf.Max(0f, c.height),
                        localPos = c.position.ToVector3(),
                        localRot = Quaternion.Euler(c.rotationEuler.ToVector3()),
                        insideBounds = c.insideBounds
                    });
                }
            }

            // Collect all PhysBone roots to honor ignoreOtherPhysBones
            var allPhysBoneRoots = new HashSet<Transform>();
            foreach (var pb in manifest.physBones)
            {
                if (string.IsNullOrEmpty(pb.rootTransformPath)) continue;
                Transform rt = transform.Find(pb.rootTransformPath);
                if (rt != null) allPhysBoneRoots.Add(rt);
            }

            // 2. Build chains
            foreach (var pb in manifest.physBones)
            {
                if (string.IsNullOrEmpty(pb.rootTransformPath)) continue;
                Transform rootTr = transform.Find(pb.rootTransformPath);
                if (rootTr == null) continue;

                var ignoreSet = new HashSet<Transform>();
                if (pb.ignoreTransformPaths != null)
                {
                    foreach (var p in pb.ignoreTransformPaths)
                    {
                        if (string.IsNullOrEmpty(p)) continue;
                        Transform ig = transform.Find(p);
                        if (ig != null) ignoreSet.Add(ig);
                    }
                }

                var chain = new RuntimeChain { config = pb };

                if (pb.colliderIndices != null)
                {
                    foreach (int idx in pb.colliderIndices)
                    {
                        if (idx >= 0 && idx < _allColliders.Count)
                            chain.colliders.Add(_allColliders[idx]);
                    }
                }

                BuildChainRecursive(rootTr, rootTr, pb, ignoreSet, allPhysBoneRoots, chain.nodes);

                if (chain.nodes.Count > 0)
                {
                    _chains.Add(chain);
                    ActiveBoneCount += chain.nodes.Count;
                }
            }

            _isBuilt = _chains.Count > 0;
        }

        private void BuildChainRecursive(
            Transform current,
            Transform chainRoot,
            VrcBsPhysBoneData pb,
            HashSet<Transform> ignoreSet,
            HashSet<Transform> allPhysBoneRoots,
            List<BoneNode> outNodes)
        {
            if (current == null || ignoreSet.Contains(current)) return;
            if (current != chainRoot && pb.ignoreOtherPhysBones && allPhysBoneRoots.Contains(current))
                return;

            // Gather valid children
            var validChildren = new List<Transform>();
            for (int i = 0; i < current.childCount; i++)
            {
                Transform ch = current.GetChild(i);
                if (ignoreSet.Contains(ch)) continue;
                if (pb.ignoreOtherPhysBones && allPhysBoneRoots.Contains(ch)) continue;
                validChildren.Add(ch);
            }

            Vector3 localDir = Vector3.up;
            float len = 0.05f;
            bool createNode = false;

            if (validChildren.Count == 1)
            {
                Vector3 lp = validChildren[0].localPosition;
                len = lp.magnitude;
                if (len > 0.0005f)
                {
                    localDir = lp / len;
                    createNode = true;
                }
            }
            else if (validChildren.Count > 1)
            {
                if (pb.multiChildType == 1) // First
                {
                    Vector3 lp = validChildren[0].localPosition;
                    len = lp.magnitude;
                    if (len > 0.0005f)
                    {
                        localDir = lp / len;
                        createNode = true;
                    }
                }
                else if (pb.multiChildType == 2) // Average
                {
                    Vector3 avg = Vector3.zero;
                    foreach (var ch in validChildren) avg += ch.localPosition;
                    avg /= validChildren.Count;
                    len = avg.magnitude;
                    if (len > 0.0005f)
                    {
                        localDir = avg / len;
                        createNode = true;
                    }
                }
                // multiChildType == 0 (Ignore): branch root stays fixed, children become sub-chains
            }
            else
            {
                // Leaf bone: simulate if endpointPosition is set
                Vector3 ep = pb.endpointPosition.ToVector3();
                len = ep.magnitude;
                if (len > 0.0005f)
                {
                    localDir = ep / len;
                    createNode = true;
                }
            }

            if (createNode)
            {
                var node = new BoneNode
                {
                    transform = current,
                    parent = current.parent,
                    restLocalRot = current.localRotation,
                    restLocalPos = current.localPosition,
                    restBoneDirLocal = localDir,
                    boneLength = len,
                    initialized = false
                };
                outNodes.Add(node);
            }

            foreach (var ch in validChildren)
            {
                BuildChainRecursive(ch, chainRoot, pb, ignoreSet, allPhysBoneRoots, outNodes);
            }
        }

        public void ResetPose()
        {
            for (int c = 0; c < _chains.Count; c++)
            {
                var nodes = _chains[c].nodes;
                for (int i = 0; i < nodes.Count; i++)
                {
                    var n = nodes[i];
                    if (n.transform == null) continue;
                    n.transform.localRotation = n.restLocalRot;
                    n.initialized = false;
                }
            }
        }

        /// <summary>
        /// Steps PhysBones after AvatarIKController has updated the base skeleton.
        /// Called explicitly by AvatarIKController in LateUpdate to guarantee strict IK -> PhysBones ordering.
        /// </summary>
        public void StepSimulation(float deltaTime)
        {
            if (!_isBuilt) return;

            var cfg = PluginConfig.Instance;
            if (cfg != null && !cfg.EnablePhysBones)
            {
                ResetPose();
                return;
            }

            float intensity = cfg != null ? Mathf.Clamp(cfg.PhysBoneIntensity, 0f, 2f) : 1f;
            float gravityScale = cfg != null ? Mathf.Clamp(cfg.PhysBoneGravityScale, 0f, 2.5f) : 1f;
            bool useColliders = cfg == null || cfg.EnableColliders;

            if (intensity <= 0.001f)
            {
                ResetPose();
                return;
            }

            float dt = Mathf.Clamp(deltaTime, 0.001f, 0.04f);
            float dtNorm = dt * 60f; // Normalize physics coefficients around 60Hz reference

            // Update world collider transforms once per frame
            if (useColliders && _allColliders.Count > 0)
            {
                for (int i = 0; i < _allColliders.Count; i++)
                {
                    var col = _allColliders[i];
                    if (col.root == null) continue;
                    float lossyScale = Mathf.Max(0.001f, col.root.lossyScale.y);
                    col.worldCenter = col.root.TransformPoint(col.localPos);
                    col.worldAxis = (col.root.rotation * col.localRot * Vector3.up).normalized;
                    col.worldRadius = col.radius * lossyScale;
                    col.worldHalfSegment = Mathf.Max(0f, (col.height * 0.5f - col.radius) * lossyScale);
                }
            }

            // Simulate each PhysBone chain
            for (int c = 0; c < _chains.Count; c++)
            {
                var chain = _chains[c];
                var pb = chain.config;
                var nodes = chain.nodes;

                float pull = Mathf.Clamp01(pb.pull);
                float spring = Mathf.Clamp01(pb.spring) * intensity;
                float stiffness = Mathf.Clamp01(pb.stiffness);
                float immobile = Mathf.Clamp01(pb.immobile);
                float gravity = pb.gravity * gravityScale * intensity;

                // Convert VRC spring/pull into stable frame-rate independent Verlet damping & return force
                float damping = Mathf.Clamp01(Mathf.Lerp(0.08f, 0.92f, spring));
                float pullFactor = 1f - Mathf.Pow(1f - Mathf.Clamp(pull * 0.45f + stiffness * 0.25f, 0.02f, 0.92f), dtNorm);

                for (int i = 0; i < nodes.Count; i++)
                {
                    var n = nodes[i];
                    if (n.transform == null || n.parent == null) continue;

                    // Restore base rest rotation first so rest world direction is exact
                    n.transform.localRotation = n.restLocalRot;

                    Vector3 boneOrigin = n.transform.position;
                    float worldScale = Mathf.Max(0.001f, n.transform.lossyScale.y);
                    float worldLen = n.boneLength * worldScale;
                    Vector3 restDirWorld = n.transform.TransformDirection(n.restBoneDirLocal).normalized;
                    Vector3 restTipWorld = boneOrigin + restDirWorld * worldLen;

                    if (!n.initialized)
                    {
                        n.curTipWorld = restTipWorld;
                        n.prevTipWorld = restTipWorld;
                        n.prevParentPos = boneOrigin;
                        n.initialized = true;
                        continue;
                    }

                    // Apply immobile: shift tip along with bone origin motion to dampen body translation jiggle
                    Vector3 originDelta = boneOrigin - n.prevParentPos;
                    if (originDelta.sqrMagnitude > 1.0f)
                    {
                        // Teleport / scene change guard
                        n.curTipWorld = restTipWorld;
                        n.prevTipWorld = restTipWorld;
                        n.prevParentPos = boneOrigin;
                        continue;
                    }

                    if (immobile > 0.001f)
                    {
                        Vector3 shift = originDelta * immobile;
                        n.curTipWorld += shift;
                        n.prevTipWorld += shift;
                    }
                    n.prevParentPos = boneOrigin;

                    // Verlet velocity integration
                    Vector3 velocity = (n.curTipWorld - n.prevTipWorld) * damping;
                    n.prevTipWorld = n.curTipWorld;
                    Vector3 nextTip = n.curTipWorld + velocity;

                    // Gravity (with VRC gravityFalloff when bone already points downwards/upwards)
                    if (Mathf.Abs(gravity) > 0.0001f)
                    {
                        float upAlign = Mathf.Abs(Vector3.Dot(restDirWorld, Vector3.up));
                        float gEff = gravity * (1f - Mathf.Clamp01(pb.gravityFalloff) * upAlign);
                        nextTip += Vector3.down * (gEff * worldLen * 9.81f * dt * dt * 2.5f);
                    }

                    // Pull toward rest pose
                    nextTip = Vector3.Lerp(nextTip, restTipWorld, pullFactor);

                    // Enforce rigid bone length
                    Vector3 dir = nextTip - boneOrigin;
                    float dist = dir.magnitude;
                    dir = dist > 0.00001f ? (dir / dist) : restDirWorld;

                    // Apply angle limit (VRC Cone / Hinge / Polar)
                    if (pb.limitType > 0)
                    {
                        float maxAngle = Mathf.Clamp(pb.maxAngleX, 0f, 175f);
                        float angle = Vector3.Angle(restDirWorld, dir);
                        if (angle > maxAngle && angle > 0.001f)
                        {
                            Vector3 axis = Vector3.Cross(restDirWorld, dir);
                            if (axis.sqrMagnitude > 0.00001f)
                            {
                                dir = (Quaternion.AngleAxis(maxAngle, axis.normalized) * restDirWorld).normalized;
                            }
                        }
                    }

                    nextTip = boneOrigin + dir * worldLen;

                    // Resolve VRCPhysBoneColliders
                    if (useColliders && pb.allowCollision && chain.colliders.Count > 0)
                    {
                        float boneRad = pb.radius * worldScale;
                        for (int k = 0; k < chain.colliders.Count; k++)
                        {
                            nextTip = ResolveCollider(nextTip, boneRad, chain.colliders[k]);
                        }
                        Vector3 postDir = nextTip - boneOrigin;
                        float postDist = postDir.magnitude;
                        dir = postDist > 0.00001f ? (postDir / postDist) : restDirWorld;
                        nextTip = boneOrigin + dir * worldLen;
                    }

                    // Blend with intensity and apply rotation delta cleanly
                    Vector3 finalDir = Vector3.Slerp(restDirWorld, dir, Mathf.Clamp01(intensity));
                    Quaternion deltaWorld = Quaternion.FromToRotation(restDirWorld, finalDir);
                    n.transform.rotation = deltaWorld * n.transform.rotation;

                    n.curTipWorld = boneOrigin + finalDir * worldLen;
                }
            }
        }

        private static Vector3 ResolveCollider(Vector3 point, float boneRadius, RuntimeCollider col)
        {
            if (col.root == null) return point;

            if (col.shapeType == 2) // Plane
            {
                Vector3 toPt = point - col.worldCenter;
                float signedDist = Vector3.Dot(toPt, col.worldAxis);
                if (signedDist < boneRadius)
                {
                    point += col.worldAxis * (boneRadius - signedDist);
                }
                return point;
            }

            Vector3 closest = col.worldCenter;
            if (col.shapeType == 1 && col.worldHalfSegment > 0.0001f) // Capsule
            {
                Vector3 a = col.worldCenter - col.worldAxis * col.worldHalfSegment;
                Vector3 b = col.worldCenter + col.worldAxis * col.worldHalfSegment;
                Vector3 ab = b - a;
                float t = Mathf.Clamp01(Vector3.Dot(point - a, ab) / Mathf.Max(0.00001f, ab.sqrMagnitude));
                closest = a + ab * t;
            }

            Vector3 diff = point - closest;
            float dist = diff.magnitude;

            if (!col.insideBounds)
            {
                float minDist = col.worldRadius + boneRadius;
                if (dist < minDist)
                {
                    Vector3 normal = dist > 0.0001f ? (diff / dist) : Vector3.up;
                    point = closest + normal * minDist;
                }
            }
            else
            {
                float maxDist = Mathf.Max(0.001f, col.worldRadius - boneRadius);
                if (dist > maxDist && dist > 0.0001f)
                {
                    point = closest + (diff / dist) * maxDist;
                }
            }

            return point;
        }
    }
}
