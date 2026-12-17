# Capability Spec: Beat Saber GUI, 3D Mirror, T-Pose Preview & Mod Interop

**Status:** Implemented (v1.1)  
**Scope:** `BeatSaberMod/VRC2BeatSaber/UI/`, `BeatSaberMod/VRC2BeatSaber/Integration/`, `Plugin.cs`

## Requirements (EARS)

### U1. Dedicated 4-Tab Mod Menu (BSML)
- **THE SYSTEM SHALL** register a `VRC Avatar` button in the Beat Saber main menu's left **Mods** column via `MenuButtons.RegisterButton(...)`, opening `VrcAvatarFlowCoordinator` → `VrcAvatarMainViewController`.
- **THE SYSTEM SHALL** also register a compact quick-access panel in `GameplaySetup` (`VRC Avatar` tab) and `BSMLSettings`.
- **THE SYSTEM SHALL** isolate `<tab-selector>` in the top band (`anchor-min-y="0.88"` to `0.98`) and place all `<tab>` panels strictly inside a separate lower `<bg>` (`anchor-min-y="0.02"` to `0.84`) so controls never overlap or block pointer clicks.
- **THE SYSTEM SHALL** explicitly assign `Values` and call `UpdateChoices()` on every BSML `DropDownListSetting` (`avatar-dropdown`, `mic-dropdown`, `quick-avatar-dropdown`) whenever choices refresh.
- **THE SYSTEM SHALL** automatically match the player's Beat Saber language (`BGLib.Polyglot.Localization.Instance.SelectedLanguage` via reflection) or OS language (`Language = "Auto"`) across **6 languages (`EN`, `FR`, `JA`, `DE`, `ES`, `KO`)** via `ModLocalization`, with a live language override selector in Tab 1 (`Avatars`).
- **THE SYSTEM SHALL** organize settings into 4 localized tabs:
  1. **Avatars**: Enable toggle, `Language` (`Auto`/`English`/`Français`/`日本語`/`Deutsch`/`Español`/`한국어`) selector, `VisibleInVR` toggle (hide avatar in VR HMD while keeping Camera2 & 3D Mirror visible), CustomAvatars auto-toggle, `.vrcbs` selector, Reload, 3D Mirror toggle, live avatar stats.
  2. **Calibration**: Live HMD height / arm span / body scale / arm scale readout (plus live `FBT` tracker count & roles when `EnableFullBodyTracking` is enabled), live countdown status, unified `Calibrer Taille & Bras T-Pose (4s)` button (head centered between arms, also calibrates active FBT trackers), `Reset`, Calibration Mode (`Auto` / `Manuel`), Manual Scale, Arm Scale, Floor Offset, Body Z Offset, `EnableFullBodyTracking` (`Suivi corps entier (Full Body)`, also exposed in Quick Access `VrcAvatarTab.bsml`), Walk Animation toggle, `EnableDynamicArmStretch` (`Adaptation auto longueur des bras`) toggle, Palm-to-Saber Alignment toggle, Close Hands on Sabers toggle, Finger Grip Strength slider, Hand X/Y/Z offsets, Wrist Roll/Pitch offsets.
  3. **Voix & Visage**: LipSync toggle, Microphone selector, Sensitivity, Noise Threshold, Refresh Mics + live voice level meter, Eye Blink toggle.
  4. **PhysBones & Visuel**: PhysBones toggle/intensity/gravity/colliders, Tail Floor Collider toggle (`EnableTailFloorCollider`), dedicated Tail section header + `Reset Queue` button, Tail Position (`Hauteur Queue - Bas / + Haut`, `Direction Queue - Gauche / + Droite`), Repeating Auto-Wag (`EnableTailWag`, `TailWagSpeed`, `TailWagAmplitude`, `TailWagVertical`), dedicated Wings section header + `Reset Ailes` button, Wing Position (`WingFoldOffset` `-60°..+60°`, `WingPitchOffset` `-45°..+45°`), Automatic Wing Flapping (`EnableWingFlap`, `WingFlapSpeed`, `WingFlapAmplitude`), live `Qualité Avatar & Miroir` preset (`Basse`/`Moyenne`/`Haute`/`Ultra`), `AudioLink (réactif à la musique des maps)` toggle + `Intensité AudioLink` slider + `Test AudioLink (Menu)` 128 BPM demo button + live `B / M / A` VU meter, `VisibleInVR` & 1st-person body/head visibility, Show in Menu, Keep 3D Mirror in Main Menu, Toon Brightness & Beat Saber Bloom sliders.

### U2. Real 3D Mirror (`VrcAvatarMirror`)
- **WHEN** the `VRC Avatar` mod menu is open (or `ShowMenuMirrorPreview` is enabled in the main menu), **THE SYSTEM SHALL** display a quality-scalable 3D mirror (`512x768 1x` to `1440x2160 4x`, default `Haute` = `1024x1536 2x MSAA @ 36 Hz`, HDR/occlusion off, horizontally mirrored UV) framed to the right of the menu (`VRC2BS_MirrorCamera`), isolating **only** the avatar's renderers onto layer `30` during `_mirrorCam.Render()` (restored in `finally`) so Beat Saber's environment, walls, blue fog planes, and UI never obscure the reflection while showing the full head, ears, visor, LipSync mouth, and PhysBones.
- **WHEN** entering a gameplay song, **THE SYSTEM SHALL** immediately disable the mirror and its camera (`0 FPS` gameplay overhead).

### U3. Miniature Rotating T-Pose Preview (`VrcAvatarMiniaturePreview`)
- **WHEN** the `VRC Avatar` mod menu is open, **THE SYSTEM SHALL** display a slowly rotating miniature (~0.72m tall, `SkinQuality.Bone2`, probes/motion-vectors off) T-Pose clone of the currently selected `.vrcbs` avatar on a pedestal to the left of the menu, clearing BEFORE `AssetBundle.Unload(true)` and force-rebuilding on avatar switch or **"Recharger la liste"** so it never disappears on reload, and hiding completely upon closing the menu or entering gameplay.

### U4. Bidirectional Mutual Exclusion with `CustomAvatar.dll`
- **THE SYSTEM SHALL** declare `"CustomAvatar"` in `manifest.json` `"loadAfter"` and resolve `CustomAvatar.Player.PlayerAvatarManager` via reflection + Zenject `TryResolve` (zero hard dependency).
- **WHEN** `AutoToggleCustomAvatars` is true AND `VRC2BeatSaber` activates an avatar, **THE SYSTEM SHALL** remember the active CustomAvatar filename and unload CustomAvatar (`SwitchToAvatarAsync(null, null)`).
- **WHEN** `AutoToggleCustomAvatars` is true AND `VRC2BeatSaber` is disabled or set to `(Aucun)`, **THE SYSTEM SHALL** restore the remembered CustomAvatar (or `LoadAvatarFromSettingsAsync()`).
- **WHEN** `AutoToggleCustomAvatars` is true AND the user selects an avatar inside CustomAvatars (`avatarChanged` event with non-null `SpawnedAvatar`), **THE SYSTEM SHALL** automatically disable `VRC2BeatSaber`.

### U5. Native Camera2 Per-Camera Avatar Toggle Interop (Zero Hard Dependency)
- **THE SYSTEM SHALL** place all live avatar renderers on Beat Saber's standard `Avatar` layer (`10`) and interpret Camera2's standard visibility layer bits (`Avatar = 10`, `ThirdPerson = 3`, `FirstPerson = 6`) dynamically per camera in `Camera.onPreCull`.
- **WHEN** a user toggles Camera2's `Visible Objects -> Avatar` option (`Hidden` / `Visible` / `ForceVisibleInFP`) on any Camera2 camera, **THE SYSTEM SHALL** immediately hide or show the avatar (and full head for 3rd-person / `ForceVisibleInFP` Facecams) on that specific camera on the very next frame with zero restart and zero compile-time dependency on `Camera2.dll`.

## Known Gaps / Open Questions
- [ ] **Open**: Allow dragging/repositioning the 3D Mirror & Miniature Pedestal in VR or choosing Left/Right placement via slider.
- [ ] **Open**: Support showing a miniature T-Pose preview for hovered/unloaded `.vrcbs` files in a scrollable card grid if the user collects many avatars.
