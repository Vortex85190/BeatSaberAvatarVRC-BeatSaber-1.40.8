# Project Constitution — VRC2BeatSaber

Non-negotiable architectural principles governing all specifications, designs, and implementations.

## 1. Zero-Destruction Guarantee (Unity)
- Exporting a VRChat avatar MUST NEVER mutate the user's original scene, prefab, materials, shaders, or textures.
- All optimization (armature merging, constraint reparenting, shader conversion, texture resizing, blendshape stripping) occurs strictly on an instantiated temporary clone and temporary assets under `Assets/_VRC2BS_TempBuild`, which MUST be cleaned up in a `finally` block.

## 2. Script-Free AssetBundle Boundary
- `.vrcbs` bundles MUST contain only Unity built-in assets (Prefab, Meshes, Materials, Shaders, Textures, Animator/Avatar) plus a JSON `TextAsset` (`vrcbs_manifest.json`).
- Zero custom `MonoBehaviour` components may be serialized into exported `.vrcbs` bundles, guaranteeing zero "Missing Script" breaks across Unity 2022.3.22f1, Unity 6, and Beat Saber updates.

## 3. Zero Hard Optional Dependencies
- **Unity Plugin**: MUST compile and work both WITH VRChat SDK3 installed AND WITHOUT VRChat SDK3 installed (via `SerializedObject` + YAML missing-script recovery using `m_LocalIdentfierInFile`).
- **Beat Saber Mod**: Hard dependencies are strictly limited to `BSIPA`, `SiraUtil`, and `BeatSaberMarkupLanguage`. Integrations with `CustomAvatar`, `AssetBundleLoadingTools`, and `Camera2` MUST be optional / reflection-safe / distance-safe so the mod never crashes if any optional mod is missing.

## 4. VR Performance & Visual Safety First
- Target frame rates: 72 / 90 / 120 / 144 Hz VR in Beat Saber 1.40.8.
- All VRChat shaders (Poiyomi, lilToon, MToon, Standard, etc.) convert to lightweight 1-pass ForwardBase Single-Pass Instanced VR shaders (`VRCBS/BeatSaberToon` & `VRCBS/BeatSaberToonTransparent`) with explicit Beat Saber bloom-alpha control (`_BloomAlpha` default `0.0`).
- Runtime `LateUpdate` loops (IK, PhysBones, LipSync) MUST be frame-rate independent and allocation-free.
- Menu-only visuals (3D Mirror `RenderTexture`, Miniature T-Pose Pedestal) MUST disable completely during gameplay (`0 FPS` gameplay overhead).

## 5. Furry & Full-Body VRChat Avatar First-Class Support
- **Core Mission**: Import an avatar originally optimized for VRChat into Beat Saber 1.40.8 without needing complex VRChat hand gestures/finger tracking, while **faithfully preserving full-body VRChat physics** (`VRCPhysBone` curves, `Angle`/`Hinge`/`Polar` limits, and `VRCPhysBoneCollider` on tail, ears, cheeks, fluff, wings, clothing, belts, bags).
- **Zero Inter-Avatar VRChat Interactions (Solo Game)**: Beat Saber is a solo game, so inter-avatar VRChat interactions are useless and strictly excluded — no PhysBone grabbing/posing/stretch-squish and no `VRCContactSender`/`VRCContactReceiver` (contact-only GameObjects MUST be stripped during Unity export).
- **Tail Expressiveness**: The tail is a first-class feature — its rest position (pitch/yaw) and automatic repeating wagging (speed, amplitude, vertical motion) MUST be adjustable live in-game and layer smoothly underneath PhysBones secondary physics.
- Single-mesh furry bodies (shared Body+Head+Snout mesh) MUST render cleanly headless in VR HMD AND PC 1st-person cameras while preserving full heads in 3rd-person Camera2 and the 3D Menu Mirror.
- 3-point VR tracking (Head + Left/Right Hands, no FBT required) MUST support both plantigrade and digitigrade legs, plus relaxed idle pose in FPFC.

## 6. French-First UX, Clear English Code
- All user-facing UI labels (Unity Editor Window, Beat Saber BSML menus, logs/feedback messages) are written in clear, natural French.
- Code identifiers, namespaces, and manifest JSON keys remain in clean, consistent English.
