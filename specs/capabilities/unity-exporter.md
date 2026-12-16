# Capability Spec: Unity VRChat Optimizer & Exporter

**Status:** Implemented (v1.1)  
**Scope:** `UnityPlugin/com.vrc2beatsaber.exporter/`  
**Targets:** Unity `2022.3.22f1` (primary) and Unity `6000.x`

## Requirements (EARS)

### E1. Non-Destructive Clone & Cleanup
- **WHEN** the user triggers an avatar export, **THE SYSTEM SHALL** instantiate a temporary clone at world origin, perform all edits on the clone and temporary assets in `Assets/_VRC2BS_TempBuild`, and delete both the clone and temporary directory in a `finally` block without modifying source assets.
- **WHEN** `removeInactiveObjects` is enabled, **THE SYSTEM SHALL** remove disabled toggle GameObjects from the clone before mesh/material processing.
- **WHEN** `removeVrcAndUnknownScripts` is enabled, **THE SYSTEM SHALL** strip all missing scripts and non-`UnityEngine` `MonoBehaviour` components after extracting their metadata.
- **WHEN** exporting an avatar, **THE SYSTEM SHALL** NEVER extract or simulate VRChat interaction features (`allowGrabbing`, `allowPosing`, `grabMovement`, `maxStretch`, `maxSquish`, `VRCContactSender`, `VRCContactReceiver`), AND **SHALL** strip VRChat contact/interaction-only GameObjects (`VRCContactSender`/`VRCContactReceiver` or `*contact*`/`headpat`/`boop`/`grab_point` objects with no Renderer, Animator, or Humanoid/PhysBone/Collider descendants), recording the count in `stats.removedContactObjects`.

### E2. VRChat PhysBones & Colliders Extraction (With or Without VRC SDK)
- **WHEN** VRChat SDK3 is installed, **THE SYSTEM SHALL** read `VRCPhysBone`, `VRCPhysBoneCollider`, `DynamicBone`, `DynamicBoneCollider`, and `VRCAvatarDescriptor` via `SerializedObject` without hard assembly references.
- **WHEN** VRChat SDK3 is NOT installed and missing scripts are present, **THE SYSTEM SHALL** parse the source `.unity` scene AND all nested clothing/accessory `.prefab` YAML assets (e.g. `Furality_Ultra.prefab` containing pants harness `Belt_Physic`, `JacketBelt_Physic`, `Flag_Physic`, `Bag_Physic`) using `(assetGUID, signed long fileID)` + `m_LocalIdentfierInFile` to recover all enabled `VRCPhysBone`, `VRCPhysBoneCollider`, `VRCParentConstraint`, and `VRCAvatarDescriptor.ViewPosition` references.
- **WHEN** extracting a `VRCPhysBone` (live or YAML), **THE SYSTEM SHALL** extract all 9 VRChat `AnimationCurve`s (`pullCurve`, `springCurve`, `stiffnessCurve`, `gravityCurve`, `gravityFalloffCurve`, `immobileCurve`, `radiusCurve`, `maxAngleXCurve`, `maxAngleZCurve`) as sorted `VrcBsCurveKey` (`time`, `value`) lists into `vrcbs_manifest.json` (`formatVersion = 1`, empty lists when unset for backwards compatibility).
- **WHEN** the user clicks furry bone auto-detection, **THE SYSTEM SHALL** heuristically add PhysBone chains for uncovered furry bone names (`ear`, `tail`, `fluff`, `fur`, `cheek`, `whisker`, `hair`, `wing`, `skirt`, `ribbon`, etc.).

### E3. Clothing Armature Merging & Constraint Baking
- **WHEN** an avatar contains secondary clothing/hair armatures (whether sibling to the main `Armature` or nested inside `Armature`/`head`, such as `Furality_Ultra/Ultra_Armature`), **THE SYSTEM SHALL** build the canonical main skeleton strictly from Humanoid bones and `mainHips` descendants (stopping at any secondary `*Armature*`, duplicate `hips`, enclosing clothing container, `Physic`/`Physics`/`Colliders`/`Contact*` folder, or `Renderer` object) and rebind clothing `SkinnedMeshRenderer.bones[]` only when the matched canonical bone is within `0.25m` in world space so utility holders (e.g. `Physic/Bag_Physic` at `(0,0,0)`) can never hijack real bones (`upperchest/Bag_Physic`).
- **WHEN** a clothing mesh uses unique child bones (e.g., `Bag_Physic -> upperchest`, `FlagJig -> Ultra_Armature`, `Front_Belt`, `SideBelt`, `JacketBeltJig`), **THE SYSTEM SHALL** walk up the ancestor chain to find the nearest matching canonical bone (or `upperChest` if directly under a secondary `*Armature*`) and reparent the top unique ancestor onto it while preserving world transform.
- **WHEN** `VRCParentConstraint` or Unity `ParentConstraint` links exist (live or YAML missing scripts), **THE SYSTEM SHALL** reparent constrained accessories (e.g., `Eyeglasses`, hand props) onto their highest-weight `SourceTransform` (weight > 0.25) while preserving world transform, with a safety fallback attaching unparented head-accessory meshes (`eyeglass`, `visor`, `hat`) to `Head`.

### E4. Automatic VRChat Shader Conversion
- **WHEN** exporting an avatar, **THE SYSTEM SHALL** convert every material (Poiyomi Toon/Pro/TwoPass, lilToon, MToon, UTS2, Dragon Eye, Standard, URP Lit) into `VRCBS/BeatSaberToon` (opaque/cutout) or `VRCBS/BeatSaberToonTransparent` (transparent/glass/fade).
- **THE SYSTEM SHALL** map `_MainTex`, `_Color`, `_BumpMap`, `_EmissionMap`/`_EmissionColor`/`_EmissionStrength`, `_ShadowColor`, `_RimColor`, `_Cutoff`, and `_Cull`, clamp muddy shadows, disable Poiyomi emission when `_EnableEmission < 0.5`, set Beat Saber bloom alpha (`_BloomAlpha` default `0.0`), evaluate `ShadeSH9` in the vertex shader, branch-skip unused bump/emission texture reads, and set `FallBack Off` so Unity never synthesizes hidden ShadowCaster passes.
- **THE SYSTEM SHALL** detect Poiyomi / VRChat AudioLink properties (`POI_AUDIOLINK`, `_EmissionAL0Enabled`..`_EmissionAL3Enabled`, `_ALDecal*Emission`, `_EmissionMask`/`_EmissionMap1`) and preserve AudioLink reactivity (`_AudioLinkEnabled = 1`, `_AudioLinkBand`, `_AudioLinkStrength`) in `VRCBS/BeatSaberToon` and `VRCBS/BeatSaberToonTransparent`.
- **WHEN** `maxTextureSize > 0` and a diffuse/emission texture exceeds it, **THE SYSTEM SHALL** downscale a cloned copy non-destructively for VR VRAM efficiency.

### E5. Viseme & Blink BlendShape Preservation
- **WHEN** `stripUnusedBlendShapes` is enabled, **THE SYSTEM SHALL** always preserve blink/eyelid blendshapes, all lip-sync viseme blendshapes (`vrc.v_*`, `viseme*`, `mouth*`, `jaw*`, `aa`/`oh`/`ou`/`ih`/`ch`/`ss`...), and any blendshape with active weight `> 0.01`, and record `blinkRendererPath`, `lipSyncRendererPath`, and `visemes` in `vrcbs_manifest.json`.

### E6. Export Target Detection & Packaging
- **THE SYSTEM SHALL** auto-detect the default output folder from BSManager's `%APPDATA%\bs-manager\config.json` (`last-version-launched.path` → `\VrcAvatars`), falling back to Steam / BSManager paths.
- **THE SYSTEM SHALL** build an LZ4-compressed (`ChunkBasedCompression`) `StandaloneWindows64` `.vrcbs` AssetBundle containing `AvatarRoot.prefab` and `vrcbs_manifest.json`.

## Approved Roadmap (Planned Changes)
- **Optional MatCap Reflections**: Extend `VRCBS/BeatSaberToon` (keeping single-pass VR performance) with optional MatCap reflections (e.g. chrome/eyes/visor).
