using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using UnityEngine;

namespace VRC2BeatSaber.IK
{
    /// <summary>
    /// Zero-dependency, pure-C# UDP receiver for BOTH:
    /// 1) VRChat OSC Trackers (/tracking/trackers/1..8|hip|waist|chest|left_foot|right_foot|left_knee|right_knee|left_elbow|right_elbow|head /position & /rotation)
    ///    -> Native protocol of SlimeVR, Shiftall HaritoraX (1.1/Wireless/2), Sony Mocopi, PICO Motion Trackers,
    ///       HTC Vive Ultimate, Virtual Desktop (VDXR / Quest IOBT), Standable, Driver4VR, Axis, Uni-Motion, StonX, owoTrack, AprilTag, MediaPipe/Webcam FBT!
    /// 2) VMC Protocol (/VMC/Ext/Tra/Pos and /VMC/Ext/Bone/Pos)
    ///    -> Native protocol of Sony Mocopi, Virtual Motion Capture, HaritoraX VMC, SlimeVR VMC, Axis, Uni-Motion, VSeeFace, iPhone/Android FBT apps!
    /// Works 100% WITHOUT SteamVR (Meta Quest Link, Air Link, Virtual Desktop VDXR, SteamVR, anything) with 0-GC in LateUpdate.
    /// </summary>
    public sealed class OscFullBodyReceiver : IDisposable
    {
        public const int DefaultOscPort = 9000;
        public const long TrackerStaleTimeoutTicks = TimeSpan.TicksPerSecond * 2;

        private const int MaxSlots = 20;

        private struct OscTrackerSlot
        {
            public bool InUse;
            public string Id;
            public string DeviceName;
            public Vector3 Position;
            public Quaternion Rotation;
            public bool HasPosition;
            public bool HasRotation;
            public long LastUpdateTicks;
        }

        private readonly object _lock = new object();
        private readonly OscTrackerSlot[] _slots = new OscTrackerSlot[MaxSlots];
        private readonly Dictionary<string, int> _idToSlot = new Dictionary<string, int>(MaxSlots, StringComparer.OrdinalIgnoreCase);

        // Optional /tracking/trackers/head or /VMC/Ext/Bone/Pos "Head" pose for exact coordinate-frame alignment
        private bool _hasOscHeadPos;
        private bool _hasOscHeadRot;
        private Vector3 _oscHeadPos;
        private Quaternion _oscHeadRot = Quaternion.identity;
        private long _oscHeadTicks;

        private UdpClient _udp;
        private Thread _listenThread;
        private volatile bool _running;
        private int _boundPort;
        private long _lastAnyPacketTicks;

        public bool IsListening => _running && _udp != null;
        public int BoundPort => _boundPort;
        public string LastError { get; private set; }

        public bool HasRecentTraffic(long nowUtcTicks)
        {
            long last = Interlocked.Read(ref _lastAnyPacketTicks);
            return last > 0 && (nowUtcTicks - last) < TrackerStaleTimeoutTicks;
        }

        public bool Start(int port = DefaultOscPort)
        {
            port = Math.Max(1024, Math.Min(65535, port));
            if (_running && _boundPort == port && _udp != null)
                return true;

            Stop();

            try
            {
                var client = new UdpClient();
                client.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                client.Client.Bind(new IPEndPoint(IPAddress.Any, port));
                client.Client.ReceiveTimeout = 250;

                _udp = client;
                _boundPort = port;
                LastError = null;
                _running = true;

                _listenThread = new Thread(ListenLoop)
                {
                    IsBackground = true,
                    Name = $"VRC2BS.OscFbt.{port}"
                };
                _listenThread.Start();
                return true;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                Stop();
                return false;
            }
        }

        public void Stop()
        {
            _running = false;
            try { _udp?.Close(); } catch { }
            try { _udp?.Dispose(); } catch { }
            _udp = null;

            if (_listenThread != null && _listenThread.IsAlive)
            {
                try { _listenThread.Join(350); } catch { }
            }
            _listenThread = null;
            _boundPort = 0;
        }

        public void ClearSlots()
        {
            lock (_lock)
            {
                for (int i = 0; i < _slots.Length; i++)
                    _slots[i] = default;
                _idToSlot.Clear();
                _hasOscHeadPos = false;
                _hasOscHeadRot = false;
                _oscHeadTicks = 0;
            }
            Interlocked.Exchange(ref _lastAnyPacketTicks, 0);
        }

        public bool TryGetOscHeadPose(long nowUtcTicks, out Vector3 headPos, out Quaternion headRot)
        {
            lock (_lock)
            {
                if (_hasOscHeadPos && (nowUtcTicks - _oscHeadTicks) < TrackerStaleTimeoutTicks)
                {
                    headPos = _oscHeadPos;
                    headRot = _hasOscHeadRot ? _oscHeadRot : Quaternion.identity;
                    return true;
                }
            }
            headPos = Vector3.zero;
            headRot = Quaternion.identity;
            return false;
        }

        /// <summary>
        /// Copies all fresh active OSC/VMC trackers into outSamples in Beat Saber world space (0 heap allocations!).
        /// </summary>
        public int CopyActiveSamples(
            long nowUtcTicks,
            Vector3 xrOriginPos,
            Quaternion xrOriginRot,
            List<FullBodyTrackerSample> outSamples)
        {
            if (outSamples == null) return 0;
            int added = 0;
            lock (_lock)
            {
                for (int i = 0; i < _slots.Length; i++)
                {
                    if (!_slots[i].InUse || !_slots[i].HasPosition) continue;
                    if (nowUtcTicks - _slots[i].LastUpdateTicks > TrackerStaleTimeoutTicks) continue;

                    Vector3 p = _slots[i].Position;
                    if (p.sqrMagnitude < 0.0001f) continue;

                    Quaternion r = _slots[i].HasRotation ? _slots[i].Rotation : Quaternion.identity;
                    outSamples.Add(new FullBodyTrackerSample
                    {
                        Id = _slots[i].Id,
                        DeviceName = _slots[i].DeviceName,
                        WorldPos = xrOriginPos + xrOriginRot * p,
                        WorldRot = xrOriginRot * r,
                        IsTracked = true
                    });
                    added++;
                }
            }
            return added;
        }

        private void ListenLoop()
        {
            var remote = new IPEndPoint(IPAddress.Any, 0);
            while (_running)
            {
                UdpClient client = _udp;
                if (client == null) break;
                try
                {
                    byte[] data = client.Receive(ref remote);
                    if (data != null && data.Length >= 8)
                    {
                        IngestOscPacket(data, 0, data.Length, DateTime.UtcNow.Ticks);
                    }
                }
                catch (SocketException ex)
                {
                    if (ex.SocketErrorCode == SocketError.TimedOut)
                        continue;
                    if (!_running) break;
                    Thread.Sleep(15);
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch
                {
                    if (!_running) break;
                    Thread.Sleep(15);
                }
            }
        }

        /// <summary>
        /// Public entry point for feeding raw OSC/VMC UDP packets (also directly unit-testable without sockets!).
        /// Handles both standard OSC messages and nested "#bundle" packets.
        /// </summary>
        public int IngestOscPacket(byte[] data, int offset, int length, long nowUtcTicks)
        {
            if (data == null || length < 8 || offset < 0 || offset + length > data.Length)
                return 0;

            int end = offset + length;

            // Check for OSC "#bundle\0"
            if (length >= 16 &&
                data[offset] == (byte)'#' &&
                data[offset + 1] == (byte)'b' &&
                data[offset + 2] == (byte)'u' &&
                data[offset + 3] == (byte)'n' &&
                data[offset + 4] == (byte)'d' &&
                data[offset + 5] == (byte)'l' &&
                data[offset + 6] == (byte)'e' &&
                data[offset + 7] == 0)
            {
                int pos = offset + 16; // skip "#bundle\0" (8) + timetag (8)
                int handled = 0;
                while (pos + 4 <= end)
                {
                    int elemSize = ReadBigEndianInt32(data, pos);
                    pos += 4;
                    if (elemSize <= 0 || pos + elemSize > end)
                        break;
                    handled += IngestOscPacket(data, pos, elemSize, nowUtcTicks);
                    pos += elemSize;
                }
                return handled;
            }

            return ParseAndApplySingleMessage(data, offset, end, nowUtcTicks) ? 1 : 0;
        }

        private bool ParseAndApplySingleMessage(byte[] data, int offset, int end, long nowUtcTicks)
        {
            if (offset >= end || data[offset] != (byte)'/')
                return false;

            int pos = offset;
            string address = ReadOscString(data, ref pos, end);
            if (string.IsNullOrEmpty(address) || pos >= end)
                return false;

            string typeTags = ReadOscString(data, ref pos, end);
            if (string.IsNullOrEmpty(typeTags) || typeTags[0] != ',')
                return false;

            // --- Protocol 1: VRChat OSC Trackers (/tracking/trackers/<id>/position | /rotation) ---
            if (address.StartsWith("/tracking/trackers/", StringComparison.OrdinalIgnoreCase))
            {
                return HandleVrchatOscTracker(address, typeTags, data, pos, end, nowUtcTicks);
            }

            // --- Protocol 2: VMC Protocol (/VMC/Ext/Tra/Pos & /VMC/Ext/Bone/Pos) ---
            if (address.Equals("/VMC/Ext/Tra/Pos", StringComparison.OrdinalIgnoreCase))
            {
                return HandleVmcPoseMessage(typeTags, data, pos, end, isBoneMessage: false, nowUtcTicks);
            }
            if (address.Equals("/VMC/Ext/Bone/Pos", StringComparison.OrdinalIgnoreCase))
            {
                return HandleVmcPoseMessage(typeTags, data, pos, end, isBoneMessage: true, nowUtcTicks);
            }

            return false;
        }

        private bool HandleVrchatOscTracker(string address, string typeTags, byte[] data, int pos, int end, long nowUtcTicks)
        {
            // Expected format: /tracking/trackers/<slot>/<position|rotation>
            const string prefix = "/tracking/trackers/";
            int nextSlash = address.IndexOf('/', prefix.Length);
            if (nextSlash <= prefix.Length || nextSlash + 1 >= address.Length)
                return false;

            string slotKey = address.Substring(prefix.Length, nextSlash - prefix.Length).Trim();
            string prop = address.Substring(nextSlash + 1).Trim();

            bool isPos = prop.Equals("position", StringComparison.OrdinalIgnoreCase);
            bool isRot = !isPos && prop.Equals("rotation", StringComparison.OrdinalIgnoreCase);
            if (!isPos && !isRot)
                return false;

            int argCount = typeTags.Length - 1;
            if (argCount < 3) return false;

            float f0 = 0f, f1 = 0f, f2 = 0f, f3 = 1f;
            if (!TryReadNumericArg(typeTags[1], data, ref pos, end, out f0)) return false;
            if (!TryReadNumericArg(typeTags[2], data, ref pos, end, out f1)) return false;
            if (!TryReadNumericArg(typeTags[3], data, ref pos, end, out f2)) return false;

            bool hasFourth = false;
            if (isRot && argCount >= 4)
            {
                hasFourth = TryReadNumericArg(typeTags[4], data, ref pos, end, out f3);
            }

            if (slotKey.Equals("head", StringComparison.OrdinalIgnoreCase))
            {
                lock (_lock)
                {
                    if (isPos)
                    {
                        _oscHeadPos = new Vector3(f0, f1, f2);
                        _hasOscHeadPos = true;
                    }
                    else
                    {
                        _oscHeadRot = hasFourth
                            ? NormalizeQuat(new Quaternion(f0, f1, f2, f3))
                            : EulerDegreesToQuaternion(f0, f1, f2);
                        _hasOscHeadRot = true;
                    }
                    _oscHeadTicks = nowUtcTicks;
                }
                Interlocked.Exchange(ref _lastAnyPacketTicks, nowUtcTicks);
                return true;
            }

            string id = "OSC_" + slotKey.ToLowerInvariant();
            string friendlyName = MapOscSlotKeyToDeviceName(slotKey);

            lock (_lock)
            {
                int idx = GetOrCreateSlotLocked(id, friendlyName);
                if (idx < 0) return false;

                if (isPos)
                {
                    _slots[idx].Position = new Vector3(f0, f1, f2);
                    _slots[idx].HasPosition = true;
                }
                else
                {
                    // VRChat OSC standard sends Euler degrees (pitch, yaw, roll); if 4 floats are sent, treat as Quaternion (x,y,z,w)
                    _slots[idx].Rotation = hasFourth
                        ? NormalizeQuat(new Quaternion(f0, f1, f2, f3))
                        : EulerDegreesToQuaternion(f0, f1, f2);
                    _slots[idx].HasRotation = true;
                }
                _slots[idx].LastUpdateTicks = nowUtcTicks;
            }

            Interlocked.Exchange(ref _lastAnyPacketTicks, nowUtcTicks);
            return true;
        }

        private bool HandleVmcPoseMessage(string typeTags, byte[] data, int pos, int end, bool isBoneMessage, long nowUtcTicks)
        {
            // Expected VMC signature: ,sfffffff (name/serial, px, py, pz, qx, qy, qz, qw)
            if (typeTags.Length < 9 || typeTags[1] != 's')
                return false;

            string label = ReadOscString(data, ref pos, end);
            if (string.IsNullOrEmpty(label))
                return false;

            if (!TryReadNumericArg(typeTags[2], data, ref pos, end, out float px)) return false;
            if (!TryReadNumericArg(typeTags[3], data, ref pos, end, out float py)) return false;
            if (!TryReadNumericArg(typeTags[4], data, ref pos, end, out float pz)) return false;
            if (!TryReadNumericArg(typeTags[5], data, ref pos, end, out float qx)) return false;
            if (!TryReadNumericArg(typeTags[6], data, ref pos, end, out float qy)) return false;
            if (!TryReadNumericArg(typeTags[7], data, ref pos, end, out float qz)) return false;
            if (!TryReadNumericArg(typeTags[8], data, ref pos, end, out float qw)) return false;

            Vector3 p = new Vector3(px, py, pz);
            Quaternion q = NormalizeQuat(new Quaternion(qx, qy, qz, qw));

            if (isBoneMessage)
            {
                if (label.Equals("Head", StringComparison.OrdinalIgnoreCase))
                {
                    lock (_lock)
                    {
                        _oscHeadPos = p;
                        _oscHeadRot = q;
                        _hasOscHeadPos = true;
                        _hasOscHeadRot = true;
                        _oscHeadTicks = nowUtcTicks;
                    }
                    Interlocked.Exchange(ref _lastAnyPacketTicks, nowUtcTicks);
                    return true;
                }

                string mappedName = MapVmcBoneToDeviceName(label);
                if (mappedName == null)
                    return false; // Ignore non-FBT bones (fingers, eyes, neck, etc.)

                string id = "VMC_BONE_" + label;
                lock (_lock)
                {
                    int idx = GetOrCreateSlotLocked(id, mappedName);
                    if (idx < 0) return false;
                    _slots[idx].Position = p;
                    _slots[idx].Rotation = q;
                    _slots[idx].HasPosition = true;
                    _slots[idx].HasRotation = true;
                    _slots[idx].LastUpdateTicks = nowUtcTicks;
                }
                Interlocked.Exchange(ref _lastAnyPacketTicks, nowUtcTicks);
                return true;
            }
            else
            {
                // /VMC/Ext/Tra/Pos -> arbitrary external hardware tracker serial
                string id = "VMC_TRA_" + label;
                string devName = "VMC Tracker " + label;
                lock (_lock)
                {
                    int idx = GetOrCreateSlotLocked(id, devName);
                    if (idx < 0) return false;
                    _slots[idx].Position = p;
                    _slots[idx].Rotation = q;
                    _slots[idx].HasPosition = true;
                    _slots[idx].HasRotation = true;
                    _slots[idx].LastUpdateTicks = nowUtcTicks;
                }
                Interlocked.Exchange(ref _lastAnyPacketTicks, nowUtcTicks);
                return true;
            }
        }

        private int GetOrCreateSlotLocked(string id, string deviceName)
        {
            if (_idToSlot.TryGetValue(id, out int existing))
                return existing;

            for (int i = 0; i < _slots.Length; i++)
            {
                if (!_slots[i].InUse)
                {
                    _slots[i].InUse = true;
                    _slots[i].Id = id;
                    _slots[i].DeviceName = deviceName;
                    _slots[i].Rotation = Quaternion.identity;
                    _idToSlot[id] = i;
                    return i;
                }
            }
            return -1;
        }

        private static string MapOscSlotKeyToDeviceName(string slotKey)
        {
            string lower = slotKey.ToLowerInvariant();
            if (lower == "hip" || lower == "waist" || lower == "pelvis") return "OSC Waist Tracker";
            if (lower == "chest" || lower == "upper_chest" || lower == "torso") return "OSC Chest Tracker";
            if (lower == "left_foot" || lower == "left_ankle" || lower == "foot_l") return "OSC Left Foot Tracker";
            if (lower == "right_foot" || lower == "right_ankle" || lower == "foot_r") return "OSC Right Foot Tracker";
            if (lower == "left_knee" || lower == "knee_l") return "OSC Left Knee Tracker";
            if (lower == "right_knee" || lower == "knee_r") return "OSC Right Knee Tracker";
            if (lower == "left_elbow" || lower == "elbow_l") return "OSC Left Elbow Tracker";
            if (lower == "right_elbow" || lower == "elbow_r") return "OSC Right Elbow Tracker";
            return "OSC Tracker " + slotKey;
        }

        private static string MapVmcBoneToDeviceName(string boneName)
        {
            switch (boneName.ToLowerInvariant())
            {
                case "hips": return "VMC Waist";
                case "chest":
                case "upperchest": return "VMC Chest";
                case "leftfoot": return "VMC Left Foot";
                case "rightfoot": return "VMC Right Foot";
                case "leftlowerleg": return "VMC Left Knee";
                case "rightlowerleg": return "VMC Right Knee";
                case "leftlowerarm": return "VMC Left Elbow";
                case "rightlowerarm": return "VMC Right Elbow";
                default: return null;
            }
        }

        /// <summary>
        /// Pure managed Unity-exact ZXY Euler-to-Quaternion (qY * qX * qZ) — 100% thread-safe on background UDP thread
        /// with zero native Unity ECall overhead!
        /// </summary>
        public static Quaternion EulerDegreesToQuaternion(float pitchDeg, float yawDeg, float rollDeg)
        {
            const float deg2RadHalf = 0.00872664626f; // (PI / 180) * 0.5
            float hx = pitchDeg * deg2RadHalf;
            float hy = yawDeg * deg2RadHalf;
            float hz = rollDeg * deg2RadHalf;

            float sx = (float)Math.Sin(hx), cx = (float)Math.Cos(hx);
            float sy = (float)Math.Sin(hy), cy = (float)Math.Cos(hy);
            float sz = (float)Math.Sin(hz), cz = (float)Math.Cos(hz);

            // q = qY * qX * qZ
            float x = cy * sx * cz + sy * cx * sz;
            float y = sy * cx * cz - cy * sx * sz;
            float z = cy * cx * sz - sy * sx * cz;
            float w = cy * cx * cz + sy * sx * sz;
            return NormalizeQuat(new Quaternion(x, y, z, w));
        }

        private static Quaternion NormalizeQuat(Quaternion q)
        {
            float n = q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w;
            if (n < 1e-8f) return Quaternion.identity;
            float inv = 1f / (float)Math.Sqrt(n);
            return new Quaternion(q.x * inv, q.y * inv, q.z * inv, q.w * inv);
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct Int32FloatUnion
        {
            [FieldOffset(0)] public int IntValue;
            [FieldOffset(0)] public float FloatValue;
        }

        private static string ReadOscString(byte[] data, ref int pos, int end)
        {
            int start = pos;
            while (pos < end && data[pos] != 0)
                pos++;
            if (pos >= end) return null;
            string s = Encoding.UTF8.GetString(data, start, pos - start);
            pos++; // skip null terminator
            pos = (pos + 3) & ~3; // 4-byte OSC alignment
            return s;
        }

        private static bool TryReadNumericArg(char tag, byte[] data, ref int pos, int end, out float value)
        {
            value = 0f;
            if (tag == 'f')
            {
                if (pos + 4 > end) return false;
                value = ReadBigEndianFloat(data, pos);
                pos += 4;
                return !float.IsNaN(value) && !float.IsInfinity(value);
            }
            if (tag == 'd')
            {
                if (pos + 8 > end) return false;
                value = (float)ReadBigEndianDouble(data, pos);
                pos += 8;
                return !float.IsNaN(value) && !float.IsInfinity(value);
            }
            if (tag == 'i')
            {
                if (pos + 4 > end) return false;
                value = ReadBigEndianInt32(data, pos);
                pos += 4;
                return true;
            }
            return false;
        }

        private static int ReadBigEndianInt32(byte[] data, int offset)
        {
            return (data[offset] << 24)
                 | (data[offset + 1] << 16)
                 | (data[offset + 2] << 8)
                 | data[offset + 3];
        }

        private static float ReadBigEndianFloat(byte[] data, int offset)
        {
            var u = new Int32FloatUnion { IntValue = ReadBigEndianInt32(data, offset) };
            return u.FloatValue;
        }

        private static double ReadBigEndianDouble(byte[] data, int offset)
        {
            long hi = (uint)ReadBigEndianInt32(data, offset);
            long lo = (uint)ReadBigEndianInt32(data, offset + 4);
            long bits = (hi << 32) | lo;
            return BitConverter.Int64BitsToDouble(bits);
        }

        public void Dispose()
        {
            Stop();
        }
    }
}
