using System.Runtime.CompilerServices;
using IPA.Config.Stores;

[assembly: InternalsVisibleTo(GeneratedStore.AssemblyVisibilityTarget)]

namespace VRC2BeatSaber.Configuration
{
    public class PluginConfig
    {
        public static PluginConfig Instance { get; set; }

        public virtual bool Enabled { get; set; } = true;
        public virtual string Language { get; set; } = "Auto";
        public virtual string SelectedAvatarFile { get; set; } = "";
        public virtual string FeaturesConfiguredAvatar { get; set; } = "";
        public virtual bool AvatarHasTail { get; set; } = true;
        public virtual bool AvatarHasWings { get; set; } = false;

        // Mutual exclusion with CustomAvatars mod
        public virtual bool AutoToggleCustomAvatars { get; set; } = true;

        // Visibility & Camera2
        public virtual bool VisibleInVR { get; set; } = true;
        public virtual bool VisibleInFirstPerson { get; set; } = true;
        public virtual bool HideHeadInFirstPerson { get; set; } = true;
        public virtual bool ShowInMenu { get; set; } = true;
        public virtual bool ShowMenuMirrorPreview { get; set; } = false;
        public virtual bool ShowMirrorInGameplay { get; set; } = false;
        public virtual bool MirrorTransparentBackground { get; set; } = false;
        public virtual float MirrorPosX { get; set; } = 2.10f;
        public virtual float MirrorPosY { get; set; } = 1.32f;
        public virtual float MirrorPosZ { get; set; } = 2.25f;
        public virtual float MirrorYaw { get; set; } = 34.0f;
        public virtual float MirrorScale { get; set; } = 1.0f;
        public virtual bool FixTransparentCameras { get; set; } = true;
        public virtual bool ForceFpfcFov { get; set; } = true;
        public virtual float FpfcFov { get; set; } = 90.0f;
        public virtual bool DisableInFpfc { get; set; } = false;

        // Scale & Calibration (Auto / Manuel - unified 1-button T-Pose!)
        public virtual string CalibrationMode { get; set; } = "Auto";
        public virtual bool AutoHeightScale { get; set; } = true;
        public virtual float CalibratedPlayerHeight { get; set; } = 1.65f;
        public virtual float CalibratedPlayerArmSpan { get; set; } = 1.55f;
        public virtual float ManualScale { get; set; } = 1.0f;
        public virtual float ArmScaleMultiplier { get; set; } = 1.0f;
        public virtual float FloorOffset { get; set; } = 0.0f;
        public virtual float HeadZOffset { get; set; } = -0.04f;
        public virtual float AvatarYawOffset { get; set; } = 0.0f;
        public virtual bool SwapHandControllers { get; set; } = false;
        public virtual float HandForwardOffset { get; set; } = 0.0f;
        public virtual float HandUpOffset { get; set; } = 0.0f;
        public virtual float HandSideOffset { get; set; } = 0.0f;
        public virtual float HandRollOffset { get; set; } = 0.0f;
        public virtual float HandPitchOffset { get; set; } = 0.0f;
        public virtual bool AlignPalmToSaber { get; set; } = true;
        public virtual bool CloseHandsOnSabers { get; set; } = true;
        public virtual float FingerGripStrength { get; set; } = 0.90f;
        public virtual bool EnableCapacitiveFingerTracking { get; set; } = true;
        public virtual bool CapacitiveInGameplay { get; set; } = false;
        public virtual bool EnableDynamicArmStretch { get; set; } = true;
        public virtual bool EnableWalkAnimation { get; set; } = true;
        public virtual bool EnableFullBodyTracking { get; set; } = true;
        public virtual string FbtTrackingSource { get; set; } = "Auto"; // "Auto", "OpenXR", "SteamVR", "OSC"
        public virtual int FbtOscPort { get; set; } = 9000; // 9000 = VRChat OSC standard, 39539 = VMC standard
        public virtual float FbtHipHeightOffset { get; set; } = 0.0f;
        public virtual float FbtHipForwardOffset { get; set; } = 0.0f;
        public virtual float FbtHipYawOffset { get; set; } = 0.0f;
        public virtual float FbtFootHeightOffset { get; set; } = 0.0f;
        public virtual float FbtFootForwardOffset { get; set; } = 0.0f;
        public virtual float FbtFootPitchOffset { get; set; } = 0.0f;
        public virtual float FbtSmoothing { get; set; } = 0.25f;
        public virtual bool FbtUseChestTracker { get; set; } = true;

        // Microphone LipSync (mouth moves when talking!)
        public virtual bool EnableLipSync { get; set; } = true;
        public virtual string MicrophoneDevice { get; set; } = "";
        public virtual float LipSyncSensitivity { get; set; } = 4.0f;
        public virtual float LipSyncThreshold { get; set; } = 0.005f;

        // PhysBones (full-body furry secondary motion)
        public virtual bool EnablePhysBones { get; set; } = true;
        public virtual float PhysBoneIntensity { get; set; } = 1.0f;
        public virtual float PhysBoneGravityScale { get; set; } = 1.0f;
        public virtual bool EnableColliders { get; set; } = true;
        public virtual bool EnableTailFloorCollider { get; set; } = true;

        // Tail Position & Repeating Automatic Wag (layered with PhysBones!)
        public virtual float TailPitchOffset { get; set; } = 0.0f;
        public virtual float TailYawOffset { get; set; } = 0.0f;
        public virtual bool EnableTailWag { get; set; } = true;
        public virtual float TailWagSpeed { get; set; } = 1.2f;
        public virtual float TailWagAmplitude { get; set; } = 16.0f;
        public virtual float TailWagVertical { get; set; } = 4.0f;

        // Wings Position & Automatic Flapping (for any VRChat avatar with wings: dragon, angel, demon, fairy, cyber...)
        public virtual float WingFoldOffset { get; set; } = 0.0f;
        public virtual float WingPitchOffset { get; set; } = 0.0f;
        public virtual bool EnableWingFlap { get; set; } = true;
        public virtual float WingFlapSpeed { get; set; } = 0.45f;
        public virtual float WingFlapAmplitude { get; set; } = 14.0f;

        // Visuals & AudioLink (VRCBS/BeatSaberToon runtime tweak + Beat Saber music reactivity)
        public virtual string AvatarQuality { get; set; } = "Haute"; // "Basse", "Moyenne", "Haute", "Ultra"
        public virtual bool EnableAudioLink { get; set; } = true;
        public virtual float AudioLinkIntensity { get; set; } = 1.0f;
        public virtual float AvatarBrightness { get; set; } = 1.0f;
        public virtual float AvatarBloom { get; set; } = 0.0f;
        public virtual bool EnableEyeBlink { get; set; } = true;

        // Per-avatar hidden clothing/accessory renderers (format: "avatarFile::path1;;path2||avatarFile2::path3")
        public virtual string HiddenClothingByAvatar { get; set; } = "";

        public virtual void Changed() { }
    }
}
