# Capability Spec: Beat Saber 1.40.8 Avatar Runtime

**Status:** Implemented (v1.1)  
**Scope:** `BeatSaberMod/VRC2BeatSaber/` (`Avatar/`, `IK/`, `Physics/`, `Audio/`, `Configuration/`, `Models/`)  
**Target:** Beat Saber `1.40.8` (`net472`, Unity `2022.3.22f1`, BSIPA + SiraUtil)

## Requirements (EARS)

### R1. Bundle Loading & Runtime Self-Healing
- **THE SYSTEM SHALL** discover `.vrcbs` bundles in `<BeatSaber>\VrcAvatars\` and `D:\BSManager\SharedContent\VrcAvatars\` (deduplicated by filename).
- **WHEN** loading a `.vrcbs` bundle (both for the live avatar and the Miniature T-Pose preview), **THE SYSTEM SHALL** deserialize `vrcbs_manifest.json`, instantiate the prefab with `DontDestroyOnLoad` (for live), run `AvatarLoader.RebindDuplicateClothingArmatures` (excluding clothing/`Physic` containers, enforcing `< 0.25m` proximity matching, and runtime-healing older bundles where `Bag_Physic` was bound to a `Physic/Bag_Physic` holder), and invoke optional `AssetBundleLoadingTools.ShaderRepair` via reflection if any material shader is unsupported.

### R2. 3-Point Procedural IK (No FBT Required) & FPFC Pose
- **WHEN** in Gameplay, **THE SYSTEM SHALL** track head via `PlayerTransforms` and hand targets directly from Beat Saber's live `SaberManager` (`leftSaber.handlePos` / `rightSaber.handlePos` & rotations, with `PlayerTransforms` fallback); **WHEN** in Menu, via `MenuPlayerController` (`leftController`/`rightController`); with `UnityEngine.XR.InputDevices` + `Camera.main` fallback.
- **WHEN** in FPFC or when controllers are inactive/stacked/at origin, **THE SYSTEM SHALL** place arms in a natural relaxed A-pose with gentle breathing instead of T-pose.
- **THE SYSTEM SHALL** provide a `±55°` VRChat-style free head-rotation yaw deadzone (plus subtle `18%` upper-chest twist and `35%` neck blend, 1:1 full head orientation) so the player can freely turn and tilt their head independently of their shoulders/torso before the body smoothly follows.
- **THE SYSTEM SHALL** capture a rig-agnostic sword/lightsaber grip basis directly from finger proximal knuckles (`index`, `middle`, `little`/`pinky`, `thumb`) angled `78°` from `fingerDir` toward `thumbSideUp` (blade exiting thumb/index side, pinky toward pommel, 4 fingers wrapping around the cylindrical handle, palms facing inward).
- **WHEN** `AlignPalmToSaber` is enabled and hands are tracked, **THE SYSTEM SHALL** compute the Beat Saber handle midpoint strictly along the true saber axis (`leftRot`/`rightRot` `-0.068m`, never `leftTargetRot`) and lock the closed palm hollow (`_leftPalmCenterLocal` / `_rightPalmCenterLocal`, `3.2cm` along `palmNormal`) dead-center onto the handle so any user pitch/roll tweaks pivot cleanly around the handle without ever detaching it from the palm.
- **WHEN** `CloseHandsOnSabers` is enabled and hands are tracked, **THE SYSTEM SHALL** curl all 5 fingers (15 phalanges per hand, auto-discovered under `LeftHand`/`RightHand` with zero Unity re-export required) inward toward `palmNormal` using rig-agnostic local curl axes, scaled by `FingerGripStrength` (and apply a relaxed `0.22` curl in FPFC).
- **WHEN** `EnableWalkAnimation` is true, **THE SYSTEM SHALL** drive a 0-GC alternating parabolic footstep animation whenever the player moves horizontally (`> 0.15m * scale`) or turns in place (`> 26°`), with velocity-lead target placement, knee lift, subtle foot pitch & hip bob, and a teleport snap guard (`> 1.2m`).
- **THE SYSTEM SHALL** solve 2-bone analytical arms and grounded 2-bone legs applying each foot's captured rest orientation (`bodyYawRot * _leftFootRestOffset` / `_rightFootRestOffset`) so plantigrade and digitigrade feet stay flat and forward on any Blender/VRChat rig.

### R3. Automatic Floor Leveling & Timed VR Calibration
- **WHEN** an avatar loads, **THE SYSTEM SHALL** measure the lowest local sole/shoe mesh bound (`_avatarLowestFootY`) and the live skeleton's true standing eye height above soles (`LeftEye`/`RightEye` or `Head`, ignoring stale default manifest eye heights) so the avatar stands flush on Beat Saber's floor (`worldFloorY = FloorOffset`) with straight legs and zero permanent squat.
- **WHEN** the user triggers the unified **Calibrer Taille & Bras T-Pose (4s)** button, **THE SYSTEM SHALL** run a 4-second live countdown (standing straight with arms stretched out and head centered between both arms), validate individual left and right saber tracking (`CommonUsages.isTracked` + position sanity) across all 8 sample frames — aborting without corrupting saved calibration and reporting `"Erreur dans la calibration : le tracking du sabre gauche / du sabre droit / des sabres gauche et droit a été perdu pendant la calibration."` if either saber loses tracking — otherwise average HMD height, handle-center arm span (`leftReach + rightReach` along head-right axis), and head-to-arm-line forward offset, calibrate body scale from `CalibratedPlayerHeight / _avatarEyeHeight`, calibrate `ArmScaleMultiplier`, center `HeadZOffset`, and reset `FloorOffset = 0`.

### R4. True Headless First-Person View (VR HMD + PC 1st-Person Camera)
- **WHEN** an avatar loads, **THE SYSTEM SHALL** build a headless index-buffer mesh clone (`BuildHeadlessMesh`) for every readable shared `SkinnedMeshRenderer` containing `Head`/child-weighted vertices (`headWeight > 0.05f`), removing all head, snout, ear, and neck-seam triangles, and flag separate head-only renderers (hair, visor/eyeglasses, eyes, eyelashes, tongue) for 1st-person hiding.
- **WHEN** any 1st-person camera renders — including VR HMD (`Camera.main` / `stereoEnabled`) AND PC 1st-person cameras (`SmoothCamera`, `Camera2 FirstPerson`, or any camera within `0.45m` of the avatar's head) — **THE SYSTEM SHALL** swap to `headlessMesh` and hide head-only renderers in `Camera.onPreCull`, then restore full meshes and renderers in `Camera.onPostRender`.
- **WHEN** `VisibleInVR` is false and the VR headset camera (`stereoEnabled` or `Camera.main`) renders, **THE SYSTEM SHALL** hide all avatar renderers in `Camera.onPreCull` and restore them in `Camera.onPostRender` so the avatar is completely invisible inside the VR headset while remaining 100% visible in Camera2 and `VRC2BS_MirrorCamera`.
- **WHEN** a 3rd-person camera (`> 0.45m` from head) OR `VRC2BS_MirrorCamera` renders, **THE SYSTEM SHALL** render the complete avatar including full head, ears, visor, and LipSync mouth.

### R5. Full-Body VRChat PhysBones Runtime Engine, Tail Position & Repeating Auto-Wag
- **THE SYSTEM SHALL** execute `VrcPhysBoneSimulator.StepSimulation(dt)` strictly after IK in `LateUpdate` with zero per-frame GC allocations.
- **THE SYSTEM SHALL** pre-evaluate all 9 VRChat `AnimationCurve` multipliers (`pullCurve`, `springCurve`, `stiffnessCurve`, `gravityCurve`, `gravityFalloffCurve`, `immobileCurve`, `radiusCurve`, `maxAngleXCurve`, `maxAngleZCurve`) per bone node by normalized chain depth `t` (`0..1`) at `Initialize()` time (falling back to `1.0` when empty), and simulate `integrationType` (`0 = Simplified`, `1 = Advanced`), `pull`, `spring`, `stiffness`, `immobile` (with teleport guard), `gravity` + `gravityFalloff`, `endpointPosition`, `multiChildType`, `limitRotation` + true `Angle` (Cone), `Hinge`, and `Polar` limits (`maxAngleX`, `maxAngleZ`), and `VRCPhysBoneCollider` (Sphere, Capsule, Plane, `insideBounds`) across all body chains.
- **THE SYSTEM SHALL** strictly exclude VRChat interaction features (no PhysBone grabbing/posing/stretch-squish, no `VRCContactSender`/`VRCContactReceiver`).
- **WHEN** `manifest.physBones` lacks a tail chain, ear/cheekfluff chains, or pants harness/belt/strap chains (`SideBelt`, `ForntBeltJig`, `JacketBeltJig`, `FlagJig`, `Strap`), **THE SYSTEM SHALL** auto-discover them on the main skeleton at runtime so furry and clothing strap physics work immediately without requiring a Unity re-export.
- **THE SYSTEM SHALL** apply in-game `TailPitchOffset` (`-60°..+60°`, `-` = Bas / `+` = Haut) and `TailYawOffset` (`-60°..+60°`, `-` = Gauche / `+` = Droite) to the tail base and, **WHEN** `EnableTailWag` is true, apply a smooth repeating traveling-wave wag (`TailWagSpeed`, `TailWagAmplitude`, `TailWagVertical`) across all tail segments BEFORE Verlet physics integration so PhysBones inertia and bounce layer naturally on top.
- **WHEN** `EnableTailFloorCollider` is true, **THE SYSTEM SHALL** enforce a dynamic floor plane collider at `y = floorY + clearance` (`ResolveFloorSlide` preserving rigid bone length + horizontal floor-brushing friction) so the furry tail slides smoothly over the Beat Saber platform without clipping through the ground.

### R6. Microphone LipSync & Eye Blinking
- **WHEN** `EnableLipSync` is true, **THE SYSTEM SHALL** sample `UnityEngine.Microphone` at 30 Hz (16 kHz ring buffer, avoiding 90–144 Hz audio-thread stalls) and map RMS + Zero-Crossing Rate smoothly onto `vrc.v_aa`, `vrc.v_oh`, `vrc.v_ou`, `vrc.v_ih`, `vrc.v_e`, `vrc.v_ch`, `vrc.v_ss` (or rotate the `Jaw` bone), skipping GPU `SetBlendShapeWeight` calls while silent.
- **WHEN** `EnableEyeBlink` is true, **THE SYSTEM SHALL** trigger natural randomized 160ms eye blinks on detected blink blendshapes.

### R7. VR GPU & CPU Performance Budgets
- **THE SYSTEM SHALL** configure all loaded avatar renderers with `shadowCastingMode = Off`, `receiveShadows = false`, `lightProbeUsage = Off`, `reflectionProbeUsage = Off`, `motionVectorGenerationMode = ForceNoMotion`, and `updateWhenOffscreen = false` paired with expanded static `localBounds` (`2.6m` cube).
- **THE SYSTEM SHALL** cache camera classification by `Camera.GetInstanceID()`, use squared distance checks (`sqrMagnitude`) in `OnCameraPreCull`, precompute PhysBone pull rates at `Initialize()` (zero `Mathf.Pow` per bone), and skip `Vector3.Slerp` at full `1.0x` intensity.

### R8. Live In-Game Quality Presets (`Basse` / `Moyenne` / `Haute` / `Ultra`)
- **WHEN** `AvatarQuality` changes, **THE SYSTEM SHALL** update live without avatar reload: 3D Mirror resolution/MSAA/rate (`512x768 1x 30Hz` → `768x1152 2x 30Hz` → `1024x1536 2x 36Hz` [default] → `1440x2160 4x 45Hz`), avatar `SkinQuality` (`Bone2`/`Bone4`), texture `anisoLevel` (`1/4/8/16`) & `mipMapBias` (`+0.5/0/-0.35/-0.6`), and PhysBone update cadence (`45Hz`/`60Hz`/native VR Hz).

### R9. Beat Saber Map-Reactive AudioLink (`AvatarAudioLinkController`)
- **WHEN** `EnableAudioLink` is true, **THE SYSTEM SHALL** analyze live Beat Saber map & menu music via 0-GC 64-bin FFT (`AudioListener.GetSpectrumData`) split into the 4 VRChat AudioLink bands (Bass / LowMid / HighMid / Treble) with zero hard dependency on `AudioLink.dll`, publishing global `_VrcBsAudioBands` + `_VrcBsAudioGlobalIntensity` shader uniforms AND modulating `_EmissionStrength`/`_EmissionBloom` on legacy `.vrcbs` emissive materials.

## Approved Roadmap (Planned Changes)
- **Full-Body Tracking (FBT)**: Explicitly deferred / out of scope for now to prioritize maximum VR FPS.
