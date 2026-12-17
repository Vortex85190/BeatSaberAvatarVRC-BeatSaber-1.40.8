using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

namespace VRC2BeatSaber.IK
{
    public enum FullBodyRole
    {
        None = 0,
        Waist = 1,
        LeftFoot = 2,
        RightFoot = 3,
        LeftKnee = 4,
        RightKnee = 5,
        Chest = 6
    }

    public struct FullBodyTrackerSample
    {
        public string Id;
        public string DeviceName;
        public Vector3 WorldPos;
        public Quaternion WorldRot;
        public bool IsTracked;
    }

    public struct FullBodyPoseSnapshot
    {
        public int ActiveTrackerCount;

        public bool HasWaist;
        public Vector3 WaistPos;
        public Quaternion WaistRot;

        public bool HasLeftFoot;
        public Vector3 LeftFootPos;
        public Quaternion LeftFootRot;

        public bool HasRightFoot;
        public Vector3 RightFootPos;
        public Quaternion RightFootRot;

        public bool HasLeftKnee;
        public Vector3 LeftKneePos;

        public bool HasRightKnee;
        public Vector3 RightKneePos;

        public bool HasChest;
        public Quaternion ChestRot;
    }

    /// <summary>
    /// Zero-dependency, 0-GC-per-frame Full-Body Tracking (FBT) manager for Beat Saber 1.40.8.
    /// Discovers SteamVR / OpenXR / VDXR / SlimeVR / Vive / Tundra / HaritoraX trackers via
    /// built-in UnityEngine.XR (InputDevices + XRNode.HardwareTracker fallback), aligns them
    /// into Beat Saber's room-adjusted world space using the live head delta, auto-assigns
    /// roles by device name and standing spatial heuristics, and calibrates arbitrary strap
    /// mounting orientations during T-Pose / standing lock.
    /// </summary>
    public class FullBodyTrackerManager
    {
        private struct CachedTrackerDevice
        {
            public InputDevice Device;
            public string Id;
            public string Name;
        }

        private struct TrackerOffset
        {
            public bool Valid;
            public Vector3 PosOffsetLocal;
            public Quaternion RotOffset;
        }

        private const float DeviceScanIntervalSeconds = 0.5f;

        private readonly List<InputDevice> _devicesScratch = new List<InputDevice>(16);
        private readonly List<CachedTrackerDevice> _cachedDevices = new List<CachedTrackerDevice>(12);
        private readonly List<XRNodeState> _nodeStatesScratch = new List<XRNodeState>(16);
        private readonly List<FullBodyTrackerSample> _rawSamples = new List<FullBodyTrackerSample>(12);
        private readonly Dictionary<string, FullBodyRole> _lockedRoles = new Dictionary<string, FullBodyRole>(8, StringComparer.Ordinal);
        private readonly TrackerOffset[] _offsets = new TrackerOffset[7]; // Indexed by (int)FullBodyRole

        private float _nextScanTime = -10f;
        private bool _hasAutoCalibratedOffsets;
        private string _cachedSummary = "0";
        private int _lastSummaryMask = -1;

        public int ActiveTrackerCount { get; private set; }
        public string ActiveRolesSummary => _cachedSummary;
        public bool HasCalibratedOffsets => _hasAutoCalibratedOffsets;

        public void ResetAssignmentsAndOffsets()
        {
            _lockedRoles.Clear();
            for (int i = 0; i < _offsets.Length; i++)
                _offsets[i] = default;
            _hasAutoCalibratedOffsets = false;
            _nextScanTime = -10f;
            ActiveTrackerCount = 0;
            _lastSummaryMask = -1;
            _cachedSummary = "0";
        }

        /// <summary>
        /// Updates live FBT tracker poses in Beat Saber's room-adjusted world space (0 heap allocations in steady state).
        /// </summary>
        public void UpdateTrackers(
            float currentTime,
            Vector3 worldHeadPos,
            Quaternion worldHeadRot,
            Quaternion bodyYawRot,
            Vector3 idealHipWorldPos,
            Vector3 idealLeftFootWorldPos,
            Vector3 idealRightFootWorldPos,
            out FullBodyPoseSnapshot snapshot)
        {
            snapshot = default;

            if (currentTime >= _nextScanTime)
            {
                _nextScanTime = currentTime + DeviceScanIntervalSeconds;
                RefreshDeviceCache();
            }

            // Compute exact XR-to-World horizontal RoomAdjust transform from live HMD
            Vector3 xrOriginPos = Vector3.zero;
            Quaternion xrOriginRot = Quaternion.identity;
            var hmdDev = InputDevices.GetDeviceAtXRNode(XRNode.Head);
            if (hmdDev.isValid &&
                hmdDev.TryGetFeatureValue(CommonUsages.devicePosition, out Vector3 xrHeadPos) &&
                hmdDev.TryGetFeatureValue(CommonUsages.deviceRotation, out Quaternion xrHeadRot))
            {
                ComputeXrToWorldTransform(worldHeadPos, worldHeadRot, xrHeadPos, xrHeadRot, out xrOriginPos, out xrOriginRot);
            }

            // Collect raw tracked poses from cached InputDevices (or HardwareTracker node-state fallback)
            _rawSamples.Clear();
            for (int i = 0; i < _cachedDevices.Count; i++)
            {
                var cached = _cachedDevices[i];
                if (!cached.Device.isValid) continue;
                if (cached.Device.TryGetFeatureValue(CommonUsages.isTracked, out bool tracked) && !tracked)
                    continue;
                if (!cached.Device.TryGetFeatureValue(CommonUsages.devicePosition, out Vector3 xrPos))
                    continue;
                if (xrPos.sqrMagnitude < 0.0001f)
                    continue;

                if (!cached.Device.TryGetFeatureValue(CommonUsages.deviceRotation, out Quaternion xrRot))
                    xrRot = Quaternion.identity;

                _rawSamples.Add(new FullBodyTrackerSample
                {
                    Id = cached.Id,
                    DeviceName = cached.Name,
                    WorldPos = xrOriginPos + xrOriginRot * xrPos,
                    WorldRot = xrOriginRot * xrRot,
                    IsTracked = true
                });
            }

            if (_rawSamples.Count == 0)
            {
                CollectHardwareTrackerNodeStates(xrOriginPos, xrOriginRot);
            }

            ActiveTrackerCount = _rawSamples.Count;
            if (_rawSamples.Count == 0)
            {
                UpdateSummaryCache(0);
                return;
            }

            // Auto-assign any newly seen trackers without disturbing already-locked tracker roles
            bool anyUnassigned = false;
            for (int i = 0; i < _rawSamples.Count; i++)
            {
                if (!_lockedRoles.ContainsKey(_rawSamples[i].Id))
                {
                    anyUnassigned = true;
                    break;
                }
            }

            if (anyUnassigned)
            {
                Vector3 headFwd = worldHeadRot * Vector3.forward;
                headFwd.y = 0f;
                headFwd = headFwd.sqrMagnitude > 0.001f ? headFwd.normalized : Vector3.forward;
                AssignRolesSpatially(_rawSamples, worldHeadPos, headFwd, _lockedRoles);
            }

            // Auto-capture standing strap orientation offsets once when trackers first come online while standing
            if (!_hasAutoCalibratedOffsets && worldHeadPos.y > 0.90f)
            {
                CaptureOffsetsFromSamples(_rawSamples, _lockedRoles, bodyYawRot, idealHipWorldPos, idealLeftFootWorldPos, idealRightFootWorldPos);
                _hasAutoCalibratedOffsets = true;
            }

            int mask = 0;
            snapshot.ActiveTrackerCount = _rawSamples.Count;
            for (int i = 0; i < _rawSamples.Count; i++)
            {
                var s = _rawSamples[i];
                if (!_lockedRoles.TryGetValue(s.Id, out FullBodyRole role) || role == FullBodyRole.None)
                    continue;

                ApplyTrackerOffset(s.WorldPos, s.WorldRot, _offsets[(int)role], out Vector3 calPos, out Quaternion calRot);

                switch (role)
                {
                    case FullBodyRole.Waist:
                        snapshot.HasWaist = true;
                        snapshot.WaistPos = calPos;
                        snapshot.WaistRot = calRot;
                        mask |= 1 << 0;
                        break;
                    case FullBodyRole.LeftFoot:
                        snapshot.HasLeftFoot = true;
                        snapshot.LeftFootPos = calPos;
                        snapshot.LeftFootRot = calRot;
                        mask |= 1 << 1;
                        break;
                    case FullBodyRole.RightFoot:
                        snapshot.HasRightFoot = true;
                        snapshot.RightFootPos = calPos;
                        snapshot.RightFootRot = calRot;
                        mask |= 1 << 2;
                        break;
                    case FullBodyRole.LeftKnee:
                        snapshot.HasLeftKnee = true;
                        snapshot.LeftKneePos = s.WorldPos;
                        mask |= 1 << 3;
                        break;
                    case FullBodyRole.RightKnee:
                        snapshot.HasRightKnee = true;
                        snapshot.RightKneePos = s.WorldPos;
                        mask |= 1 << 4;
                        break;
                    case FullBodyRole.Chest:
                        snapshot.HasChest = true;
                        snapshot.ChestRot = calRot;
                        mask |= 1 << 5;
                        break;
                }
            }

            UpdateSummaryCache(mask);
        }

        /// <summary>
        /// Explicitly re-assigns all visible trackers by standing geometry and locks fresh strap
        /// orientation + position offsets during the user's unified T-Pose calibration.
        /// Returns the number of calibrated FBT trackers.
        /// </summary>
        public int CalibrateFromCurrentStandingPose(
            Vector3 worldHeadPos,
            Quaternion worldHeadRot,
            Quaternion bodyYawRot,
            Vector3 idealHipWorldPos,
            Vector3 idealLeftFootWorldPos,
            Vector3 idealRightFootWorldPos)
        {
            _lockedRoles.Clear();
            for (int i = 0; i < _offsets.Length; i++)
                _offsets[i] = default;

            RefreshDeviceCache();

            Vector3 xrOriginPos = Vector3.zero;
            Quaternion xrOriginRot = Quaternion.identity;
            var hmdDev = InputDevices.GetDeviceAtXRNode(XRNode.Head);
            if (hmdDev.isValid &&
                hmdDev.TryGetFeatureValue(CommonUsages.devicePosition, out Vector3 xrHeadPos) &&
                hmdDev.TryGetFeatureValue(CommonUsages.deviceRotation, out Quaternion xrHeadRot))
            {
                ComputeXrToWorldTransform(worldHeadPos, worldHeadRot, xrHeadPos, xrHeadRot, out xrOriginPos, out xrOriginRot);
            }

            _rawSamples.Clear();
            for (int i = 0; i < _cachedDevices.Count; i++)
            {
                var cached = _cachedDevices[i];
                if (!cached.Device.isValid) continue;
                if (cached.Device.TryGetFeatureValue(CommonUsages.isTracked, out bool tracked) && !tracked)
                    continue;
                if (!cached.Device.TryGetFeatureValue(CommonUsages.devicePosition, out Vector3 xrPos) || xrPos.sqrMagnitude < 0.0001f)
                    continue;
                if (!cached.Device.TryGetFeatureValue(CommonUsages.deviceRotation, out Quaternion xrRot))
                    xrRot = Quaternion.identity;

                _rawSamples.Add(new FullBodyTrackerSample
                {
                    Id = cached.Id,
                    DeviceName = cached.Name,
                    WorldPos = xrOriginPos + xrOriginRot * xrPos,
                    WorldRot = xrOriginRot * xrRot,
                    IsTracked = true
                });
            }

            if (_rawSamples.Count == 0)
                CollectHardwareTrackerNodeStates(xrOriginPos, xrOriginRot);

            ActiveTrackerCount = _rawSamples.Count;
            if (_rawSamples.Count == 0)
            {
                _hasAutoCalibratedOffsets = false;
                UpdateSummaryCache(0);
                return 0;
            }

            Vector3 headFwd = worldHeadRot * Vector3.forward;
            headFwd.y = 0f;
            headFwd = headFwd.sqrMagnitude > 0.001f ? headFwd.normalized : Vector3.forward;
            AssignRolesSpatially(_rawSamples, worldHeadPos, headFwd, _lockedRoles);

            CaptureOffsetsFromSamples(_rawSamples, _lockedRoles, bodyYawRot, idealHipWorldPos, idealLeftFootWorldPos, idealRightFootWorldPos);
            _hasAutoCalibratedOffsets = true;
            return _lockedRoles.Count;
        }

        private void RefreshDeviceCache()
        {
            _cachedDevices.Clear();
            _devicesScratch.Clear();

            try
            {
                InputDevices.GetDevices(_devicesScratch);
            }
            catch
            {
                return;
            }

            for (int i = 0; i < _devicesScratch.Count; i++)
            {
                var dev = _devicesScratch[i];
                if (!dev.isValid) continue;
                if (IsIgnoredNonTrackerDevice(dev.name, dev.characteristics)) continue;

                // Must either carry TrackedDevice flag or expose devicePosition
                bool isTrackedType = (dev.characteristics & InputDeviceCharacteristics.TrackedDevice) != 0;
                if (!isTrackedType && !dev.TryGetFeatureValue(CommonUsages.devicePosition, out _))
                    continue;

                string serial = dev.serialNumber;
                string name = dev.name ?? "";
                string id = !string.IsNullOrEmpty(serial)
                    ? serial
                    : $"{name}#{(uint)dev.characteristics}#{i}";

                _cachedDevices.Add(new CachedTrackerDevice
                {
                    Device = dev,
                    Id = id,
                    Name = name
                });
            }
        }

        private void CollectHardwareTrackerNodeStates(Vector3 xrOriginPos, Quaternion xrOriginRot)
        {
            _nodeStatesScratch.Clear();
            try
            {
                InputTracking.GetNodeStates(_nodeStatesScratch);
            }
            catch
            {
                return;
            }

            for (int i = 0; i < _nodeStatesScratch.Count; i++)
            {
                var st = _nodeStatesScratch[i];
                if (st.nodeType != XRNode.HardwareTracker || !st.tracked) continue;
                if (!st.TryGetPosition(out Vector3 xrPos) || xrPos.sqrMagnitude < 0.0001f) continue;
                if (!st.TryGetRotation(out Quaternion xrRot)) xrRot = Quaternion.identity;

                _rawSamples.Add(new FullBodyTrackerSample
                {
                    Id = "HW_" + st.uniqueID.ToString(),
                    DeviceName = "HardwareTracker",
                    WorldPos = xrOriginPos + xrOriginRot * xrPos,
                    WorldRot = xrOriginRot * xrRot,
                    IsTracked = true
                });
            }
        }

        private void CaptureOffsetsFromSamples(
            List<FullBodyTrackerSample> samples,
            Dictionary<string, FullBodyRole> roles,
            Quaternion bodyYawRot,
            Vector3 idealHipWorldPos,
            Vector3 idealLeftFootWorldPos,
            Vector3 idealRightFootWorldPos)
        {
            for (int i = 0; i < samples.Count; i++)
            {
                var s = samples[i];
                if (!roles.TryGetValue(s.Id, out FullBodyRole role) || role == FullBodyRole.None)
                    continue;

                Vector3 targetPos;
                float maxPosOffset;
                switch (role)
                {
                    case FullBodyRole.Waist:
                        targetPos = idealHipWorldPos;
                        maxPosOffset = 0.25f;
                        break;
                    case FullBodyRole.LeftFoot:
                        targetPos = idealLeftFootWorldPos;
                        maxPosOffset = 0.18f;
                        break;
                    case FullBodyRole.RightFoot:
                        targetPos = idealRightFootWorldPos;
                        maxPosOffset = 0.18f;
                        break;
                    default:
                        targetPos = s.WorldPos;
                        maxPosOffset = 0f;
                        break;
                }

                ComputeCalibrationOffset(s.WorldPos, s.WorldRot, targetPos, bodyYawRot, maxPosOffset,
                    out Vector3 posOffsetLocal, out Quaternion rotOffset);

                _offsets[(int)role] = new TrackerOffset
                {
                    Valid = true,
                    PosOffsetLocal = posOffsetLocal,
                    RotOffset = rotOffset
                };
            }
        }

        private void UpdateSummaryCache(int mask)
        {
            if (mask == _lastSummaryMask) return;
            _lastSummaryMask = mask;
            if (mask == 0)
            {
                _cachedSummary = "0";
                return;
            }

            // Build compact role tags once on state change (never per frame!)
            var parts = new List<string>(6);
            if ((mask & (1 << 0)) != 0) parts.Add("H"); // Hips/Waist
            if ((mask & (1 << 1)) != 0) parts.Add("L"); // Left Foot
            if ((mask & (1 << 2)) != 0) parts.Add("R"); // Right Foot
            if ((mask & (1 << 3)) != 0) parts.Add("KL");
            if ((mask & (1 << 4)) != 0) parts.Add("KR");
            if ((mask & (1 << 5)) != 0) parts.Add("C");
            _cachedSummary = $"{parts.Count} ({string.Join(",", parts)})";
        }

        // =========================================================================
        // Pure Static Math & Classification Helpers (Directly Unit-Testable!)
        // =========================================================================

        public static bool IsIgnoredNonTrackerDevice(string deviceName, InputDeviceCharacteristics characteristics)
        {
            const InputDeviceCharacteristics ignoreMask =
                InputDeviceCharacteristics.HeadMounted |
                InputDeviceCharacteristics.Controller |
                InputDeviceCharacteristics.HeldInHand |
                InputDeviceCharacteristics.EyeTracking;

            if ((characteristics & ignoreMask) != 0)
                return true;

            if (string.IsNullOrEmpty(deviceName))
                return false;

            string lower = deviceName.ToLowerInvariant();
            if (lower.Contains("hmd") || lower.Contains("headset") || lower.Contains("controller") ||
                lower.Contains("knuckles") || lower.Contains("lighthouse") || lower.Contains("base station") ||
                lower.Contains("basestation") || lower.Contains("camera") || lower.Contains("touch"))
            {
                return true;
            }

            return false;
        }

        public static FullBodyRole ClassifyTrackerRoleByName(string deviceName)
        {
            if (string.IsNullOrEmpty(deviceName))
                return FullBodyRole.None;

            string lower = deviceName.ToLowerInvariant();

            bool isLeft = lower.Contains("left") || lower.Contains("_l") || lower.EndsWith(" l") || lower.Contains(" l ");
            bool isRight = lower.Contains("right") || lower.Contains("_r") || lower.EndsWith(" r") || lower.Contains(" r ");

            if (lower.Contains("foot") || lower.Contains("ankle") || lower.Contains("toe") || lower.Contains("shoe"))
            {
                if (isLeft && !isRight) return FullBodyRole.LeftFoot;
                if (isRight && !isLeft) return FullBodyRole.RightFoot;
            }

            if (lower.Contains("knee"))
            {
                if (isLeft && !isRight) return FullBodyRole.LeftKnee;
                if (isRight && !isLeft) return FullBodyRole.RightKnee;
            }

            if (lower.Contains("chest") || lower.Contains("upperchest") || lower.Contains("upper_chest"))
                return FullBodyRole.Chest;

            if (lower.Contains("waist") || lower.Contains("pelvis") || lower.Contains("hip"))
                return FullBodyRole.Waist;

            return FullBodyRole.None;
        }

        /// <summary>
        /// Pure managed unit-quaternion inverse (conjugate) — zero native ECall overhead in LateUpdate!
        /// </summary>
        private static Quaternion FastInverse(Quaternion q)
        {
            float n = q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w;
            if (n < 1e-8f) return Quaternion.identity;
            float inv = 1f / n;
            return new Quaternion(-q.x * inv, -q.y * inv, -q.z * inv, q.w * inv);
        }

        /// <summary>
        /// Computes the horizontal-plane XR-to-Beat-Saber-World transform from live HMD poses so
        /// Room Offset, Room Rotation, and 90°/360° gameplay maps align all FBT trackers 1:1
        /// while keeping the floor rock-solid flat against head-nod latency.
        /// </summary>
        public static void ComputeXrToWorldTransform(
            Vector3 worldHeadPos,
            Quaternion worldHeadRot,
            Vector3 xrHeadPos,
            Quaternion xrHeadRot,
            out Vector3 originPos,
            out Quaternion originRot)
        {
            Quaternion fullDelta = worldHeadRot * FastInverse(xrHeadRot);
            Vector3 fwd = fullDelta * Vector3.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude > 0.0001f)
            {
                float halfYaw = Mathf.Atan2(fwd.x, fwd.z) * 0.5f;
                originRot = new Quaternion(0f, Mathf.Sin(halfYaw), 0f, Mathf.Cos(halfYaw));
            }
            else
            {
                originRot = Quaternion.identity;
            }
            originPos = worldHeadPos - originRot * xrHeadPos;
        }

        public static void ComputeCalibrationOffset(
            Vector3 rawTrackerWorldPos,
            Quaternion rawTrackerWorldRot,
            Vector3 targetBoneWorldPos,
            Quaternion targetStandingRot,
            float maxPosOffsetMeters,
            out Vector3 posOffsetLocal,
            out Quaternion rotOffset)
        {
            Quaternion invRaw = FastInverse(rawTrackerWorldRot);
            rotOffset = invRaw * targetStandingRot;
            if (maxPosOffsetMeters > 0.0001f)
            {
                Vector3 worldDelta = Vector3.ClampMagnitude(targetBoneWorldPos - rawTrackerWorldPos, maxPosOffsetMeters);
                posOffsetLocal = invRaw * worldDelta;
            }
            else
            {
                posOffsetLocal = Vector3.zero;
            }
        }

        private static void ApplyTrackerOffset(
            Vector3 rawWorldPos,
            Quaternion rawWorldRot,
            in TrackerOffset offset,
            out Vector3 calibratedPos,
            out Quaternion calibratedRot)
        {
            if (!offset.Valid)
            {
                calibratedPos = rawWorldPos;
                calibratedRot = rawWorldRot;
                return;
            }
            calibratedPos = rawWorldPos + rawWorldRot * offset.PosOffsetLocal;
            calibratedRot = rawWorldRot * offset.RotOffset;
        }

        /// <summary>
        /// Assigns FullBodyRole values to unassigned trackers using explicit device-name hints first,
        /// then standing spatial heuristics (Feet < 36% eye height split L/R, Waist ~56% eye height,
        /// Knees ~20-50% split L/R, Chest ~64-90%). Preserves already-locked IDs in roleMap.
        /// </summary>
        public static void AssignRolesSpatially(
            IList<FullBodyTrackerSample> samples,
            Vector3 headPos,
            Vector3 headForwardXZ,
            Dictionary<string, FullBodyRole> roleMap)
        {
            if (samples == null || samples.Count == 0 || roleMap == null) return;

            bool[] roleTaken = new bool[7];
            foreach (var kv in roleMap)
            {
                int r = (int)kv.Value;
                if (r > 0 && r < roleTaken.Length) roleTaken[r] = true;
            }

            var unassigned = new List<FullBodyTrackerSample>(samples.Count);

            // Pass 1: Explicit device-name hints (SlimeVR / OpenXR / VDXR)
            for (int i = 0; i < samples.Count; i++)
            {
                var s = samples[i];
                if (string.IsNullOrEmpty(s.Id) || roleMap.ContainsKey(s.Id)) continue;

                FullBodyRole hinted = ClassifyTrackerRoleByName(s.DeviceName);
                if (hinted != FullBodyRole.None && !roleTaken[(int)hinted])
                {
                    roleMap[s.Id] = hinted;
                    roleTaken[(int)hinted] = true;
                }
                else
                {
                    unassigned.Add(s);
                }
            }

            if (unassigned.Count == 0) return;

            // Sort unassigned trackers from lowest (feet) to highest (chest)
            unassigned.Sort((a, b) => a.WorldPos.y.CompareTo(b.WorldPos.y));

            float headH = Mathf.Max(0.8f, headPos.y);
            Vector3 fwd = new Vector3(headForwardXZ.x, 0f, headForwardXZ.z);
            fwd = fwd.sqrMagnitude > 0.0001f ? fwd.normalized : Vector3.forward;
            Vector3 headRight = Vector3.Cross(Vector3.up, fwd).normalized;

            bool[] usedIdx = new bool[unassigned.Count];

            // Pass 2: Feet (lowest trackers below 36% of head height)
            if (!roleTaken[(int)FullBodyRole.LeftFoot] || !roleTaken[(int)FullBodyRole.RightFoot])
            {
                int footA = -1, footB = -1;
                for (int i = 0; i < unassigned.Count; i++)
                {
                    if (unassigned[i].WorldPos.y <= headH * 0.36f)
                    {
                        if (footA < 0) footA = i;
                        else if (footB < 0) { footB = i; break; }
                    }
                }

                if (footA >= 0 && footB >= 0 && !roleTaken[(int)FullBodyRole.LeftFoot] && !roleTaken[(int)FullBodyRole.RightFoot])
                {
                    float sideA = Vector3.Dot(unassigned[footA].WorldPos - headPos, headRight);
                    float sideB = Vector3.Dot(unassigned[footB].WorldPos - headPos, headRight);
                    int leftIdx = sideA <= sideB ? footA : footB;
                    int rightIdx = sideA <= sideB ? footB : footA;
                    roleMap[unassigned[leftIdx].Id] = FullBodyRole.LeftFoot;
                    roleMap[unassigned[rightIdx].Id] = FullBodyRole.RightFoot;
                    roleTaken[(int)FullBodyRole.LeftFoot] = true;
                    roleTaken[(int)FullBodyRole.RightFoot] = true;
                    usedIdx[leftIdx] = true;
                    usedIdx[rightIdx] = true;
                }
                else if (footA >= 0)
                {
                    float sideA = Vector3.Dot(unassigned[footA].WorldPos - headPos, headRight);
                    FullBodyRole pick = sideA < 0f
                        ? (!roleTaken[(int)FullBodyRole.LeftFoot] ? FullBodyRole.LeftFoot : FullBodyRole.RightFoot)
                        : (!roleTaken[(int)FullBodyRole.RightFoot] ? FullBodyRole.RightFoot : FullBodyRole.LeftFoot);
                    if (!roleTaken[(int)pick])
                    {
                        roleMap[unassigned[footA].Id] = pick;
                        roleTaken[(int)pick] = true;
                        usedIdx[footA] = true;
                    }
                }
            }

            // Pass 3: Waist / Hips (closest unassigned tracker to ~56% of head height in [36%..74%])
            if (!roleTaken[(int)FullBodyRole.Waist])
            {
                int bestWaist = -1;
                float bestDist = float.MaxValue;
                float idealWaistY = headH * 0.56f;
                for (int i = 0; i < unassigned.Count; i++)
                {
                    if (usedIdx[i]) continue;
                    float y = unassigned[i].WorldPos.y;
                    if (y < headH * 0.36f || y > headH * 0.74f) continue;
                    float d = Mathf.Abs(y - idealWaistY);
                    if (d < bestDist)
                    {
                        bestDist = d;
                        bestWaist = i;
                    }
                }

                if (bestWaist >= 0)
                {
                    roleMap[unassigned[bestWaist].Id] = FullBodyRole.Waist;
                    roleTaken[(int)FullBodyRole.Waist] = true;
                    usedIdx[bestWaist] = true;
                }
            }

            // Pass 4: Knees (remaining trackers in [18%..52%] height)
            if (!roleTaken[(int)FullBodyRole.LeftKnee] || !roleTaken[(int)FullBodyRole.RightKnee])
            {
                int kneeA = -1, kneeB = -1;
                for (int i = 0; i < unassigned.Count; i++)
                {
                    if (usedIdx[i]) continue;
                    float y = unassigned[i].WorldPos.y;
                    if (y >= headH * 0.18f && y <= headH * 0.52f)
                    {
                        if (kneeA < 0) kneeA = i;
                        else if (kneeB < 0) { kneeB = i; break; }
                    }
                }

                if (kneeA >= 0 && kneeB >= 0 && !roleTaken[(int)FullBodyRole.LeftKnee] && !roleTaken[(int)FullBodyRole.RightKnee])
                {
                    float sideA = Vector3.Dot(unassigned[kneeA].WorldPos - headPos, headRight);
                    float sideB = Vector3.Dot(unassigned[kneeB].WorldPos - headPos, headRight);
                    int leftIdx = sideA <= sideB ? kneeA : kneeB;
                    int rightIdx = sideA <= sideB ? kneeB : kneeA;
                    roleMap[unassigned[leftIdx].Id] = FullBodyRole.LeftKnee;
                    roleMap[unassigned[rightIdx].Id] = FullBodyRole.RightKnee;
                    roleTaken[(int)FullBodyRole.LeftKnee] = true;
                    roleTaken[(int)FullBodyRole.RightKnee] = true;
                    usedIdx[leftIdx] = true;
                    usedIdx[rightIdx] = true;
                }
                else if (kneeA >= 0)
                {
                    float sideA = Vector3.Dot(unassigned[kneeA].WorldPos - headPos, headRight);
                    FullBodyRole pick = sideA < 0f
                        ? (!roleTaken[(int)FullBodyRole.LeftKnee] ? FullBodyRole.LeftKnee : FullBodyRole.RightKnee)
                        : (!roleTaken[(int)FullBodyRole.RightKnee] ? FullBodyRole.RightKnee : FullBodyRole.LeftKnee);
                    if (!roleTaken[(int)pick])
                    {
                        roleMap[unassigned[kneeA].Id] = pick;
                        roleTaken[(int)pick] = true;
                        usedIdx[kneeA] = true;
                    }
                }
            }

            // Pass 5: Chest (remaining tracker in [64%..92%] height)
            if (!roleTaken[(int)FullBodyRole.Chest])
            {
                int bestChest = -1;
                float bestDist = float.MaxValue;
                float idealChestY = headH * 0.78f;
                for (int i = 0; i < unassigned.Count; i++)
                {
                    if (usedIdx[i]) continue;
                    float y = unassigned[i].WorldPos.y;
                    if (y < headH * 0.64f || y > headH * 0.92f) continue;
                    float d = Mathf.Abs(y - idealChestY);
                    if (d < bestDist)
                    {
                        bestDist = d;
                        bestChest = i;
                    }
                }

                if (bestChest >= 0)
                {
                    roleMap[unassigned[bestChest].Id] = FullBodyRole.Chest;
                    roleTaken[(int)FullBodyRole.Chest] = true;
                    usedIdx[bestChest] = true;
                }
            }
        }
    }
}
