using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;

namespace VRC2BeatSaber.IK
{
    /// <summary>
    /// Zero-dependency dynamic SteamVR / OpenVR tracker reader (NO compile-time OpenVR.dll reference!).
    /// ONLY activates when SteamVR's vrserver.exe is ALREADY running in the background — NEVER launches
    /// SteamVR for Meta Quest Link / Virtual Desktop VDXR users.
    /// Reads all TrackedDeviceClass_GenericTracker devices (HTC Vive Tracker 1.0/2.0/3.0/Ultimate,
    /// Tundra Tracker, SlimeVR SteamVR driver, HaritoraX SteamVR driver, Standable, Driver4VR,
    /// AprilTag, KinectToVR, etc.) via passive VRApplication_Background mode even when Unity's
    /// OpenXR plugin hides GenericTracker devices in Beat Saber 1.40.8!
    /// </summary>
    public sealed class OpenVrDirectTrackerReader : IDisposable
    {
        private const int MaxTrackedDevices = 64;
        private const int TrackingUniverseStanding = 1;
        private const int ApplicationTypeBackground = 3;
        private const int DeviceClassHmd = 1;
        private const int DeviceClassGenericTracker = 3;

        private const int PropModelNumberString = 1001;
        private const int PropSerialNumberString = 1002;
        private const int PropManufacturerNameString = 1005;
        private const int PropControllerTypeString = 7000;

        // Verified IVRSystem_022 FnTable slot indices
        private const int SlotGetDeviceToAbsoluteTrackingPose = 11;
        private const int SlotGetTrackedDeviceClass = 19;
        private const int SlotGetStringTrackedDeviceProperty = 27;

        [StructLayout(LayoutKind.Sequential)]
        public struct HmdMatrix34
        {
            public float m0, m1, m2, m3;
            public float m4, m5, m6, m7;
            public float m8, m9, m10, m11;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct HmdVector3
        {
            public float v0, v1, v2;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct TrackedDevicePose
        {
            public HmdMatrix34 mDeviceToAbsoluteTracking;
            public HmdVector3 vVelocity;
            public HmdVector3 vAngularVelocity;
            public int eTrackingResult;
            [MarshalAs(UnmanagedType.I1)]
            public bool bPoseIsValid;
            [MarshalAs(UnmanagedType.I1)]
            public bool bDeviceIsConnected;
        }

        private struct CachedOpenVrTracker
        {
            public uint DeviceIndex;
            public string Id;
            public string DeviceName;
        }

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr VrInitInternalDelegate(ref int peError, int eApplicationType);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void VrShutdownInternalDelegate();

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr VrGetGenericInterfaceDelegate([MarshalAs(UnmanagedType.LPStr)] string pchInterfaceVersion, ref int peError);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate void GetDeviceToAbsoluteTrackingPoseDelegate(
            int eOrigin,
            float fPredictedSecondsToPhotonsFromNow,
            [In, Out] TrackedDevicePose[] pTrackedDevicePoseArray,
            uint unTrackedDevicePoseArrayCount);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int GetTrackedDeviceClassDelegate(uint unDeviceIndex);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate uint GetStringTrackedDevicePropertyDelegate(
            uint unDeviceIndex,
            int prop,
            StringBuilder pchValue,
            uint unBufferSize,
            ref int pError);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr GetModuleHandleW(string lpModuleName);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibraryW(string lpLibFileName);

        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, SetLastError = true)]
        private static extern IntPtr GetProcAddress(IntPtr hModule, string lpProcName);

        private IntPtr _moduleHandle;
        private bool _ownsVrSession;
        private VrShutdownInternalDelegate _vrShutdown;
        private GetDeviceToAbsoluteTrackingPoseDelegate _getPoses;
        private GetTrackedDeviceClassDelegate _getClass;
        private GetStringTrackedDevicePropertyDelegate _getStringProp;

        // Pre-allocated 0-GC buffers for LateUpdate
        private readonly TrackedDevicePose[] _poses = new TrackedDevicePose[MaxTrackedDevices];
        private readonly List<CachedOpenVrTracker> _cachedTrackers = new List<CachedOpenVrTracker>(12);
        private readonly StringBuilder _propScratch = new StringBuilder(256);

        private float _nextConnectAttemptTime = -10f;
        private float _nextDeviceRefreshTime = -10f;

        public bool IsConnected => _getPoses != null && _getClass != null;

        public bool TryEnsureConnected(float currentTime)
        {
            if (IsConnected) return true;
            if (currentTime < _nextConnectAttemptTime) return false;
            _nextConnectAttemptTime = currentTime + 3.0f;

            // CRITICAL: Never launch SteamVR if vrserver.exe is not already running!
            if (!IsSteamVrServerRunning())
                return false;

            try
            {
                IntPtr hMod = GetModuleHandleW("openvr_api.dll");
                if (hMod == IntPtr.Zero)
                {
                    string dllPath = FindOpenVrApiDllPath();
                    if (string.IsNullOrEmpty(dllPath))
                        return false;
                    hMod = LoadLibraryW(dllPath);
                    if (hMod == IntPtr.Zero)
                        return false;
                }

                IntPtr pInit = GetProcAddress(hMod, "VR_InitInternal");
                IntPtr pShutdown = GetProcAddress(hMod, "VR_ShutdownInternal");
                IntPtr pGetIface = GetProcAddress(hMod, "VR_GetGenericInterface");
                if (pInit == IntPtr.Zero || pGetIface == IntPtr.Zero)
                    return false;

                var vrInit = Marshal.GetDelegateForFunctionPointer<VrInitInternalDelegate>(pInit);
                var vrGetIface = Marshal.GetDelegateForFunctionPointer<VrGetGenericInterfaceDelegate>(pGetIface);

                int initErr = 0;
                vrInit(ref initErr, ApplicationTypeBackground);
                // If OpenVR is already initialized in this process (e.g. by another mod or SteamVR OpenXR),
                // vrInit may return an error even though IVRSystem is already accessible via vrGetIface.
                bool ownsSession = (initErr == 0);
                if (ownsSession && pShutdown != IntPtr.Zero)
                    _vrShutdown = Marshal.GetDelegateForFunctionPointer<VrShutdownInternalDelegate>(pShutdown);

                IntPtr fnTablePtr = IntPtr.Zero;
                string[] versions = { "FnTable:IVRSystem_022", "FnTable:IVRSystem_021", "FnTable:IVRSystem_020", "FnTable:IVRSystem_019" };
                for (int i = 0; i < versions.Length; i++)
                {
                    int ifErr = 0;
                    fnTablePtr = vrGetIface(versions[i], ref ifErr);
                    if (fnTablePtr != IntPtr.Zero && ifErr == 0)
                        break;
                    fnTablePtr = IntPtr.Zero;
                }

                if (fnTablePtr == IntPtr.Zero)
                {
                    if (ownsSession)
                    {
                        _ownsVrSession = true;
                        Disconnect();
                    }
                    else
                    {
                        _vrShutdown = null;
                    }
                    return false;
                }

                _ownsVrSession = ownsSession;

                IntPtr pGetPoses = Marshal.ReadIntPtr(fnTablePtr, SlotGetDeviceToAbsoluteTrackingPose * IntPtr.Size);
                IntPtr pGetClass = Marshal.ReadIntPtr(fnTablePtr, SlotGetTrackedDeviceClass * IntPtr.Size);
                IntPtr pGetStrProp = Marshal.ReadIntPtr(fnTablePtr, SlotGetStringTrackedDeviceProperty * IntPtr.Size);
                if (pGetPoses == IntPtr.Zero || pGetClass == IntPtr.Zero)
                {
                    Disconnect();
                    return false;
                }

                _moduleHandle = hMod;
                _getPoses = Marshal.GetDelegateForFunctionPointer<GetDeviceToAbsoluteTrackingPoseDelegate>(pGetPoses);
                _getClass = Marshal.GetDelegateForFunctionPointer<GetTrackedDeviceClassDelegate>(pGetClass);
                if (pGetStrProp != IntPtr.Zero)
                    _getStringProp = Marshal.GetDelegateForFunctionPointer<GetStringTrackedDevicePropertyDelegate>(pGetStrProp);

                _nextDeviceRefreshTime = -10f;
                return true;
            }
            catch
            {
                Disconnect();
                return false;
            }
        }

        public void Disconnect()
        {
            _getPoses = null;
            _getClass = null;
            _getStringProp = null;
            _cachedTrackers.Clear();

            if (_ownsVrSession)
            {
                _ownsVrSession = false;
                try { _vrShutdown?.Invoke(); } catch { }
            }
            _vrShutdown = null;
            _moduleHandle = IntPtr.Zero;
        }

        /// <summary>
        /// Reads all live SteamVR GenericTracker poses (and SteamVR HMD pose for exact coordinate alignment)
        /// with 0 heap allocations in steady state.
        /// </summary>
        public int CollectTrackers(
            float currentTime,
            Vector3 worldHeadPos,
            Quaternion worldHeadRot,
            Vector3 fallbackOriginPos,
            Quaternion fallbackOriginRot,
            List<FullBodyTrackerSample> outSamples)
        {
            if (outSamples == null || !TryEnsureConnected(currentTime))
                return 0;

            try
            {
                _getPoses(TrackingUniverseStanding, 0f, _poses, MaxTrackedDevices);
            }
            catch
            {
                Disconnect();
                return 0;
            }

            if (currentTime >= _nextDeviceRefreshTime)
            {
                _nextDeviceRefreshTime = currentTime + 0.5f;
                RefreshTrackedDeviceList();
            }

            if (_cachedTrackers.Count == 0)
                return 0;

            // Align SteamVR's standing universe directly to Beat Saber's world HMD pose
            Vector3 originPos = fallbackOriginPos;
            Quaternion originRot = fallbackOriginRot;
            if (_poses[0].bDeviceIsConnected && _poses[0].bPoseIsValid)
            {
                ConvertOpenVrMatrixToUnity(in _poses[0].mDeviceToAbsoluteTracking, out Vector3 ovrHeadPos, out Quaternion ovrHeadRot);
                FullBodyTrackerManager.ComputeXrToWorldTransform(
                    worldHeadPos, worldHeadRot, ovrHeadPos, ovrHeadRot,
                    out originPos, out originRot);
            }

            int added = 0;
            for (int i = 0; i < _cachedTrackers.Count; i++)
            {
                var tr = _cachedTrackers[i];
                if (tr.DeviceIndex >= MaxTrackedDevices) continue;

                ref TrackedDevicePose pose = ref _poses[tr.DeviceIndex];
                if (!pose.bDeviceIsConnected || !pose.bPoseIsValid) continue;

                ConvertOpenVrMatrixToUnity(in pose.mDeviceToAbsoluteTracking, out Vector3 ovrPos, out Quaternion ovrRot);
                if (ovrPos.sqrMagnitude < 0.0001f) continue;

                outSamples.Add(new FullBodyTrackerSample
                {
                    Id = tr.Id,
                    DeviceName = tr.DeviceName,
                    WorldPos = originPos + originRot * ovrPos,
                    WorldRot = originRot * ovrRot,
                    IsTracked = true
                });
                added++;
            }

            return added;
        }

        private void RefreshTrackedDeviceList()
        {
            _cachedTrackers.Clear();
            if (_getClass == null) return;

            for (uint i = 1; i < MaxTrackedDevices; i++)
            {
                if (!_poses[i].bDeviceIsConnected) continue;

                int devClass = 0;
                try { devClass = _getClass(i); }
                catch { continue; }

                if (devClass != DeviceClassGenericTracker)
                    continue;

                string serial = ReadDeviceStringProperty(i, PropSerialNumberString);
                string model = ReadDeviceStringProperty(i, PropModelNumberString);
                string ctrlType = ReadDeviceStringProperty(i, PropControllerTypeString);
                string manuf = ReadDeviceStringProperty(i, PropManufacturerNameString);

                // Combine controllerType (contains SteamVR role like "vive_tracker_waist", "vive_tracker_left_foot"!) + model + manuf
                string combinedName = $"{ctrlType} {model} {manuf}".Trim();
                if (string.IsNullOrEmpty(combinedName))
                    combinedName = $"SteamVR Tracker #{i}";

                string id = !string.IsNullOrEmpty(serial)
                    ? "OVR_" + serial
                    : $"OVR_IDX_{i}_{model}";

                _cachedTrackers.Add(new CachedOpenVrTracker
                {
                    DeviceIndex = i,
                    Id = id,
                    DeviceName = combinedName
                });
            }
        }

        private string ReadDeviceStringProperty(uint deviceIndex, int prop)
        {
            if (_getStringProp == null) return "";
            try
            {
                _propScratch.Clear();
                int err = 0;
                uint len = _getStringProp(deviceIndex, prop, _propScratch, (uint)_propScratch.Capacity, ref err);
                if (len <= 1 || err != 0) return "";
                return _propScratch.ToString().Trim();
            }
            catch
            {
                return "";
            }
        }

        /// <summary>
        /// Converts a right-handed OpenVR 3x4 pose matrix (HmdMatrix34_t) into a left-handed Unity position + rotation.
        /// Directly unit-testable!
        /// </summary>
        public static void ConvertOpenVrMatrixToUnity(in HmdMatrix34 m, out Vector3 position, out Quaternion rotation)
        {
            // Right-handed (OpenVR: -Z forward) -> Left-handed (Unity: +Z forward) via S = diag(1, 1, -1):
            // R_unity = S * R_ovr * S  (negates m2, m6, m8, m9) and pos_unity = (m3, m7, -m11)
            position = new Vector3(m.m3, m.m7, -m.m11);

            float r00 = m.m0,  r01 = m.m1,  r02 = -m.m2;
            float r10 = m.m4,  r11 = m.m5,  r12 = -m.m6;
            float r20 = -m.m8, r21 = -m.m9, r22 = m.m10;

            float trace = r00 + r11 + r22;
            float qw, qx, qy, qz;
            if (trace > 0f)
            {
                float s = Mathf.Sqrt(trace + 1.0f) * 2f;
                qw = 0.25f * s;
                qx = (r21 - r12) / s;
                qy = (r02 - r20) / s;
                qz = (r10 - r01) / s;
            }
            else if (r00 > r11 && r00 > r22)
            {
                float s = Mathf.Sqrt(1.0f + r00 - r11 - r22) * 2f;
                qw = (r21 - r12) / s;
                qx = 0.25f * s;
                qy = (r01 + r10) / s;
                qz = (r02 + r20) / s;
            }
            else if (r11 > r22)
            {
                float s = Mathf.Sqrt(1.0f + r11 - r00 - r22) * 2f;
                qw = (r02 - r20) / s;
                qx = (r01 + r10) / s;
                qy = 0.25f * s;
                qz = (r12 + r21) / s;
            }
            else
            {
                float s = Mathf.Sqrt(1.0f + r22 - r00 - r11) * 2f;
                qw = (r10 - r01) / s;
                qx = (r02 + r20) / s;
                qy = (r12 + r21) / s;
                qz = 0.25f * s;
            }

            float norm = Mathf.Sqrt(qx * qx + qy * qy + qz * qz + qw * qw);
            rotation = norm > 1e-6f
                ? new Quaternion(qx / norm, qy / norm, qz / norm, qw / norm)
                : Quaternion.identity;
        }

        private static bool IsSteamVrServerRunning()
        {
            try
            {
                var procs = Process.GetProcessesByName("vrserver");
                bool alive = procs != null && procs.Length > 0;
                if (procs != null)
                {
                    for (int i = 0; i < procs.Length; i++) procs[i].Dispose();
                }
                return alive;
            }
            catch
            {
                return false;
            }
        }

        private static string FindOpenVrApiDllPath()
        {
            try
            {
                // 1. Check Beat Saber's own Libs/Native or Plugins folder (e.g., if OpenVR BSIPA library is installed)
                string bsRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                string[] localCandidates =
                {
                    Path.Combine(bsRoot, "Libs", "Native", "openvr_api.dll"),
                    Path.Combine(bsRoot, "Beat Saber_Data", "Plugins", "x86_64", "openvr_api.dll"),
                    Path.Combine(bsRoot, "Beat Saber_Data", "Plugins", "openvr_api.dll")
                };
                for (int i = 0; i < localCandidates.Length; i++)
                {
                    if (File.Exists(localCandidates[i])) return localCandidates[i];
                }

                // 2. Check Valve's official openvrpaths.vrpath runtime path
                string vrPathFile = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "openvr", "openvrpaths.vrpath");
                if (File.Exists(vrPathFile))
                {
                    string txt = File.ReadAllText(vrPathFile);
                    int rtIdx = txt.IndexOf("\"runtime\"", StringComparison.OrdinalIgnoreCase);
                    if (rtIdx >= 0)
                    {
                        int arrStart = txt.IndexOf('[', rtIdx);
                        int arrEnd = arrStart >= 0 ? txt.IndexOf(']', arrStart) : -1;
                        if (arrStart >= 0 && arrEnd > arrStart)
                        {
                            string block = txt.Substring(arrStart + 1, arrEnd - arrStart - 1);
                            int q1 = block.IndexOf('"');
                            int q2 = q1 >= 0 ? block.IndexOf('"', q1 + 1) : -1;
                            if (q1 >= 0 && q2 > q1)
                            {
                                string rtDir = block.Substring(q1 + 1, q2 - q1 - 1).Replace("\\\\", "\\");
                                string cand = Path.Combine(rtDir, "bin", "win64", "openvr_api.dll");
                                if (File.Exists(cand)) return cand;
                            }
                        }
                    }
                }

                // 3. Common SteamVR install locations
                string[] steamCandidates =
                {
                    @"C:\Program Files (x86)\Steam\steamapps\common\SteamVR\bin\win64\openvr_api.dll",
                    @"D:\Steam\steamapps\common\SteamVR\bin\win64\openvr_api.dll",
                    @"D:\SteamLibrary\steamapps\common\SteamVR\bin\win64\openvr_api.dll"
                };
                for (int i = 0; i < steamCandidates.Length; i++)
                {
                    if (File.Exists(steamCandidates[i])) return steamCandidates[i];
                }
            }
            catch { }
            return null;
        }

        public void Dispose()
        {
            Disconnect();
        }
    }
}
