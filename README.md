<a id="top"></a>

# BeatSaberAvatarVRC->BeatSaber 1.40.8 & 1.47.0

<div align="center">

### 🌍 Choose your language / Choisis ta langue / 言語を選択 / Sprache wählen / Elige tu idioma / 언어 선택

[**🇬🇧 English**](#lang-en) &nbsp;|&nbsp;
[**🇫🇷 Français**](#lang-fr) &nbsp;|&nbsp;
[**🇯🇵 日本語**](#lang-ja) &nbsp;|&nbsp;
[**🇩🇪 Deutsch**](#lang-de) &nbsp;|&nbsp;
[**🇪🇸 Español**](#lang-es) &nbsp;|&nbsp;
[**🇰🇷 한국어**](#lang-ko)

<sub>Works with <b>ANY VRChat Humanoid avatar</b> (anime / Booth, human, furry, dragon, angel / demon with wings, cyber / robot) — no Full-Body Tracking required.<br/>The in-game mod automatically matches your Beat Saber / Windows language (EN, FR, JA, DE, ES, KO).</sub>

</div>

---

<a id="lang-en"></a>
## 🇬🇧 English — Complete Beginner & Settings Guide

Bring **any VRChat avatar** (anime / Booth, human, furry, dragon, angel / demon with wings, cyber) into **Beat Saber `1.40.8` and `1.47.0` (Unity 6 / URP)** with full-body VRChat PhysBones, axial arm-reach (zero arm thickening), automatic tail & wing controls, AudioLink, Mic LipSync, and high VR FPS — **even if you have never modded or used Unity before**.

### What You Need Before Starting
- **Beat Saber `1.40.8` or `1.47.0`** (managed with **[BSManager](https://github.com/Zagrios/bs-manager)** — recommended).
- **Unity `2022.3.22f1`** (the exact Unity version used by VRChat Creator Companion) + your VRChat avatar project. *(Existing `.vrcbs` avatars exported from Unity 2022 automatically adapt their shaders to URP on Beat Saber `1.47.0` — no re-export needed!)*
- *(No Full-Body Tracking needed — works with just your VR headset + 2 controllers!)*

---

### Step 1 — Install the Mod in Beat Saber (1 minute)
1. Open **BSManager** and select your **Beat Saber `1.40.8`** or **`1.47.0`** instance.
2. Go to the **Mods** tab in BSManager and make sure these 3 required mods are installed:
   - **BSIPA** (`>= 4.3.0`)
   - **SiraUtil** (`>= 3.1.0`)
   - **BeatSaberMarkupLanguage (BSML)** (`>= 1.11.0`)
   - *(Optional recommended: **Camera2** if you stream/record in 3rd person!)*
3. Go to [**Releases (Latest)**](https://github.com/Vortex85190/BeatSaberAvatarVRC-BeatSaber-1.40.8/releases/latest) and download **`VRC2BeatSaber-1.2.4-bs1.40.8.zip`**.
4. **Drag & drop the `.zip` file directly onto BSManager!**
   - BSManager automatically extracts `Plugins/VRC2BeatSaber.dll` into the right folder. *(No manual copying needed!)*

---

### Step 2 — Export Your VRChat Avatar from Unity (3 minutes)
> **Safe & non-destructive:** The exporter makes a temporary copy during export and **never modifies** your original VRChat avatar or project.

1. From [**Releases (Latest)**](https://github.com/Vortex85190/BeatSaberAvatarVRC-BeatSaber-1.40.8/releases/latest), download **`VRC2BeatSaber-UnityExporter-1.2.4.zip`** and **unzip it** somewhere on your PC (e.g., `Documents\VRC2BeatSaber\`).
2. Open your VRChat avatar project in **Unity `2022.3.22f1`** and open the scene containing your avatar.
3. In the top menu bar, click **`Window` → `Package Manager`**.
4. Click the **`+`** button (top-left of Package Manager) → **`Add package from disk...`**.
5. Browse into the unzipped `com.vrc2beatsaber.exporter` folder and select **`package.json`**, then click **Open**.
6. Wait a few seconds for Unity to compile. A new menu appears in Unity's top bar: click **`Tools` → `VRC to Beat Saber Optimizer`**.
7. Drag your avatar's root object from the Unity **Hierarchy** into the **Avatar VRChat** field and click **Analyze**.
   - Works even if VRChat SDK is not installed (recovers `VRCPhysBone` chains automatically from `.unity`/`.prefab` YAML!).
8. Go to the **Export** tab, pick your Beat Saber folder's **`VrcAvatars`** directory (example: `...\Beat Saber\VrcAvatars\`), and click **Export `.vrcbs`**.

---

### Step 3 — First-Time Setup & Calibration in Beat Saber (30 seconds)
1. Launch **Beat Saber `1.40.8`** in VR.
2. In the Main Menu, look at the **left panel → Mods → click `VRC Avatar`**.
   - *(The menu automatically appears in your Beat Saber / Windows language, and a live **3D Mirror** opens on your right so you can see every change immediately!)*
3. In **Tab 1 (`Avatars`)**: turn ON **`Enable VRC2BeatSaber`** and choose your avatar in **`Avatar (.vrcbs)`**.
   - **`Avatar Has Tail`** and **`Avatar Has Wings`** are **auto-detected** when you pick an avatar (and automatically hide unused Tail/Wing sliders in Tab 4).
4. In **Tab 2 (`Calibration`)**: click **`Calibrate T-Pose (4s)`**, stand straight, stretch both arms wide out horizontally (T-Pose) with your head centered between your arms for 4 seconds.
   - Done! Your height, arm length, body position, and floor level are calibrated automatically.

---

### Step 4 — Complete In-Game Settings Guide (What Every Setting Does & How to Tune It)

#### Tab 1 — `Avatars`
| Setting | What it does | How to set it |
|---|---|---|
| **Enable VRC2BeatSaber** | Master ON/OFF switch for the entire mod. | Leave **ON** to display your `.vrcbs` avatar. |
| **Language** | Switches the entire UI live between `Auto`, `English`, `Français`, `日本語`, `Deutsch`, `Español`, `한국어`. | Keep **`Auto`** to match Beat Saber / Windows, or pick any language manually. |
| **Visible in VR Headset** | Shows or hides the avatar inside your VR headset while keeping it 100% visible in **Camera2** and the **3D Mirror**. | Turn **OFF** if you want zero visual distraction while playing, while viewers on stream still see your avatar! |
| **Auto-disable CustomAvatars** | Automatically turns off the `CustomAvatars` mod whenever a VRC2BeatSaber avatar is active (and vice versa). | Leave **ON** if you also have CustomAvatars installed so two avatars never overlap. |
| **Avatar (.vrcbs)** | Selects which `.vrcbs` avatar from `<Beat Saber>\VrcAvatars\` (or BSManager `SharedContent\VrcAvatars\`) is loaded. | Pick your exported avatar, or `(Aucun)` to unload. |
| **Avatar Has Tail** | Enables/disables the Tail animation engine AND shows/hides all Tail settings in Tab 4. | **Auto-detected** when loading an avatar. Toggle manually anytime if you want to hide or force Tail controls. |
| **Avatar Has Wings** | Enables/disables the Wing flapping/pose engine AND shows/hides all Wing settings in Tab 4. | **Auto-detected** when loading an avatar (automatically hidden on avatars without wings!). Toggle manually anytime. |
| **Reload List** | Rescans `VrcAvatars\` and reloads the current avatar from disk. | Click after exporting a new `.vrcbs` file without restarting Beat Saber. |
| **3D Mirror (Menu)** | Toggles keeping the full-body 3D Mirror open in the Beat Saber main menu even after closing the VRC Avatar menu. | Click to preview yourself freely in the main menu. |

#### Tab 2 — `Calibration` *(Body, Arms & Saber Grip)*
> **Best practice:** Always click **`Calibrate T-Pose (4s)`** first before touching individual sliders!

| Setting | What it does | How to set it |
|---|---|---|
| **Calibrate T-Pose (4s)** | Runs a 4-second countdown that measures your real VR height, horizontal arm span (between saber handles), head-to-shoulder alignment, and auto-levels the floor. | Click, stand straight, stretch both arms straight out to the sides (head centered between arms) until the message says **T-Pose OK!**. |
| **Reset** | Resets all calibration, arm scale, floor, and hand/wrist offsets back to clean defaults. | Click if your sliders got messy and you want to start fresh. |
| **Calibration Mode** (`Auto` / `Manuel`) | **`Auto`** matches the avatar's height to your real calibrated height (`Global Height Scale` acts as a fine multiplier). **`Manuel`** ignores your VR height and uses `Global Height Scale` directly. | Leave on **`Auto`** (recommended). |
| **Global Height Scale** (`0.50–1.80`) | Adjusts overall avatar size. | Keep at **`1.00`** after T-Pose calibration; increase/decrease slightly if you want to look taller or smaller. |
| **Arm Length Scale** (`0.75–1.35`) | Adjusts arm bone length **without thickening arm diameter**. | Automatically set by T-Pose calibration. Raise slightly if your elbows lock too early; lower if arms look bent while straight. |
| **Floor Offset (m)** (`-0.30..+0.30`) | Raises (`+`) or lowers (`-`) the avatar's feet relative to the Beat Saber floor. | Keep at **`0.00`** (auto-flush soles). Adjust only if shoes float slightly or sink into the platform. |
| **Body Forward / Back (m)** (`-0.20..+0.15`) | Shifts the torso forward (`+`) or backward (`-`) under your VR headset. | Auto-set by T-Pose (default `-0.04`). Pull slightly negative if you see your chest/collar when looking straight down. |
| **Leg Walk Animation** | Plays a smooth alternating footstep & knee-lift animation whenever you sidestep, step forward/back, or turn in roomscale VR. | Leave **ON** for lively 3rd-person Camera2 streams; turn **OFF** for static planted feet. |
| **Dynamic Arm Reach (Sabers)** | Uses subtle shoulder protraction + **axial-only bone length stretch** (arm diameter stays 100% constant — never thickens, zero wrist/elbow shear!) when reaching far forward so hands stay glued to the sabers. | Leave **ON** (recommended). Turn **OFF** if you strictly never want arms to extend beyond rest length. |
| **Align Palm to Saber** | Locks the closed hollow of the avatar's palm dead-center on the Beat Saber handle cylinder. | Leave **ON** so sabers sit naturally inside the closed fists. |
| **Close Hands on Sabers** | Automatically curls all 5 fingers (15 bones per hand) around the Beat Saber handles. | Leave **ON** for realistic sword grip. |
| **Finger Grip Strength** (`0.00–1.25`) | Controls how tightly fingers wrap around the saber handle (`0` = open flat hand, `0.90` = closed fist, `1.25` = tight fist). | Adjust around **`0.85–1.00`** depending on your avatar's finger length. |
| **Hands Forward / Back (m)** (`-0.15..+0.15`) | Moves hands forward toward the saber emitter (`+`) or back toward the pommel (`-`). | Keep at **`0.00`**; tweak in `±0.01m` steps if a custom saber handle is longer/shorter. |
| **Hands Up / Down (m)** (`-0.15..+0.15`) | Shifts hands up or down relative to the handle. | Keep at **`0.00`** unless fine-tuning custom saber grips. |
| **Hands Side Offset (m)** (`-0.15..+0.15`) | Shifts hands outward (`+`) or inward (`-`) symmetrically. | Keep at **`0.00`** unless matching wide/narrow controller grips. |
| **Wrist Roll (°)** (`-180..+180`) | Rotates both wrists symmetrically around the saber axis. | Keep at **`0°`**; adjust only if a non-standard avatar rig has rotated hand bones. |
| **Wrist Pitch (°)** (`-90..+90`) | Tilts both wrists up (`+`) or down (`-`) relative to the saber blade. | Keep at **`0°`**; tweak if you use a heavily angled claw/custom controller grip. |

#### Tab 3 — `Voice & Face` *(Microphone LipSync & Blinking)*
| Setting | What it does | How to set it |
|---|---|---|
| **Mic LipSync** | Moves your avatar's mouth (`vrc.v_*` visemes or Jaw bone) in real time when you speak. | Turn **ON** to talk on stream/videos (uses 30 Hz ring buffer — zero FPS loss). |
| **Microphone** | Picks which Windows / VR headset microphone drives LipSync. | Select your VR headset mic (e.g., *Oculus Virtual Audio Device*, *Valve Index*, *Virtual Desktop Audio*). |
| **Mic Sensitivity** (`0.5–20.0`) | Controls how wide the mouth opens when speaking (high-headroom perceptual curve for quiet VR headset mics). | Watch the live `[|||||.....]` meter while talking: raise if bars barely move, lower if it maxes out too easily. |
| **Noise Gate Threshold** (`0.001–0.060`) | Minimum volume required before the mouth opens (blocks background noise). | Stay silent and raise this slider just above the point where breathing/fans/music stop triggering the meter. |
| **Refresh Mics** | Rescans Windows microphones without restarting Beat Saber. | Click if you plugged in or switched headsets after starting the game. |
| **Auto Eye Blink** | Triggers natural randomized 160 ms eye blinks on blink blendshapes. | Leave **ON** so your avatar looks alive in Camera2 and the 3D Mirror. |

#### Tab 4 — `PhysBones & Visual` *(Physics, Tail, Wings, AudioLink, Cameras & Quality)*
| Setting | What it does | How to set it |
|---|---|---|
| **Full-Body PhysBones** | Master toggle for real-time VRChat physics on ears, hair, tail, wings, fur tufts, ribbons, skirts, and belts. | Leave **ON** (zero-GC native engine). |
| **PhysBones Intensity** (`0.0–2.0`) | Scales how lively/bouncy all PhysBones react to movement (`1.0` = faithful VRChat physics). | Keep at **`1.0`**; lower to `0.5–0.8` for calmer motion or raise to `1.3–1.6` for extra bounce. |
| **PhysBones Gravity** (`0.0–2.0`) | Scales downward pull of gravity on hair, ears, ribbons, and tail. | Keep at **`1.0`**; lower if hair/tail droops too much. |
| **PhysBones Colliders** | Enables VRChat Sphere/Capsule/Plane colliders so hair, ears, and tail don't clip through the head or body. | Leave **ON**. |
| *(Tail section — shown only when **`Avatar Has Tail`** is ON in Tab 1)* | | |
| **Tail Floor Collision** | Keeps long tails gliding smoothly over the Beat Saber floor instead of clipping underneath `y = 0`. | Leave **ON** for long furry/dragon tails. |
| **Reset Tail** | Resets tail height, yaw, floor collision, and auto-wag sliders to default. | Click to restore default tail motion. |
| **Tail Height (- Down / + Up °)** (`-60..+60`) | Tilts the base of the tail downward (`-`) or upward (`+`). | Raise (`+10°..+25°`) if your tail drags low, or lower (`-10°..-20°`) if it sticks up too high. |
| **Tail Yaw (- Left / + Right °)** (`-60..+60`) | Angles the tail base left (`-`) or right (`+`). | Keep at **`0°`** for centered tail, or offset slightly for a stylized side pose. |
| **Auto Tail Wag** | Adds a continuous, smooth S-curve traveling-wave wag layered underneath PhysBones inertia. | Turn **ON** for natural continuous wagging; **OFF** for pure reaction-only physics. |
| **Wag Speed (cycles/s)** (`0.2–4.0`) | Speed of the automatic wag cycle. | `0.8–1.4` for relaxed wag, `2.0–3.0` for excited fast wag. |
| **Wag Left / Right (°)** (`0–45`) | Horizontal side-to-side wag amplitude. | `12°–20°` gives a natural wag without excessive whip. |
| **Wag Up / Down (°)** (`0–25`) | Subtle vertical figure-8 bounce during wagging. | `3°–6°` adds lifelike bounce. |
| *(Wings section — shown only when **`Avatar Has Wings`** is ON in Tab 1)* | | |
| **Reset Wings** | Resets wing spread, height, and auto-flapping sliders to default. | Click to restore default wing pose & flap. |
| **Wing Spread (- Fold / + Open °)** (`-60..+60`) | Folds wings back tightly (`-`) or spreads them wide open (`+`) symmetrically. | Use negative (`-20°..-40°`) to tuck wings compactly out of the way, or positive (`+15°..+40°`) for dramatic spread. |
| **Wing Height (- Down / + Up °)** (`-45..+45`) | Lowers (`-`) or raises (`+`) both wings symmetrically. | Adjust so wings sit cleanly behind your shoulders in the 3D Mirror. |
| **Auto Wing Flapping** | Adds a smooth traveling-wave flapping motion (tips/feathers trail behind naturally via PhysBones). | Turn **ON** for slow living wing beats; **OFF** to hold a static pose with reactive PhysBones only. |
| **Wing Flap Speed (cycles/s)** (`0.1–3.0`) | Flapping rhythm (`0.45` = calm breathing beat, `1.5+` = fast flight flap). | `0.35–0.60` looks very natural in menus & songs. |
| **Wing Flap Amplitude (°)** (`0–45`) | How wide each wing beat swings. | `10°–18°` for subtle idle movement, `25°–40°` for big dramatic beats. |
| *(Visuals, AudioLink & Cameras)* | | |
| **Avatar & Mirror Quality** (`Basse` / `Moyenne` / `Haute` / `Ultra`) | Live performance preset (no reload needed): controls skinning bones (`2`/`4`), texture anisotropic filtering (`1x`–`16x`), PhysBones tick rate (`45Hz`/`60Hz`/native VR Hz), and 3D Mirror resolution & MSAA. | **`Haute`** (default) is crisp and fast on most PCs; use **`Moyenne`/`Basse`** if you want extra GPU headroom, or **`Ultra`** for maximum mirror sharpness. |
| **AudioLink (Map Music)** | Drives real-time 4-band FFT music reactivity (Bass, LowMid, HighMid, Treble) on emissive/AudioLink avatar materials with zero `AudioLink.dll` dependency. | Leave **ON** so neon stripes/eyes/glows pulse with Beat Saber songs! |
| **AudioLink Intensity** (`0.0–2.5`) | Boosts or softens AudioLink light flash & Bloom Halo strength. | Default **`1.0`**; raise to **`1.5–2.2`** for bold neon flashes. |
| **Test AudioLink (Menu)** | Runs a built-in synthetic `128 BPM` 4-band beat while in the menu (`DEMO B[...] M[...] A[...]`). | Click while looking at the **3D Mirror** to preview and tune AudioLink brightness without launching a song! |
| **Visible in VR Headset** | Same quick toggle as Tab 1: shows/hides avatar inside your VR headset while keeping Camera2 & Mirror active. | Toggle **OFF** if you prefer an unobstructed VR view while streaming. |
| **Visible in 1st Person** | Shows/hides the avatar on ALL 1st-person cameras (VR headset + SmoothCamera / Camera2 1st-Person). | Keep **ON** to see your arms/body in VR; turn **OFF** for 3rd-person-only Camera2 setups. |
| **Hide Head 1st Person (Cam2 OK)** | Removes head/snout/hair triangles on 1st-person cameras ONLY while rendering the complete head in **Camera2** and the **3D Mirror**. | **Always keep ON** so your own head/hair never blocks your eyes in VR! |
| **Show in Menu** | Shows or hides the avatar while navigating Beat Saber menus. | Leave **ON** (turn **OFF** if you only want the avatar during songs). |
| **Keep 3D Mirror in Main Menu** | Keeps the floating 3D Mirror visible in the main menu even after you exit the `VRC Avatar` settings panel. | Turn **ON** if you enjoy seeing yourself in the main lobby. |
| **Toon Shader Brightness** (`0.40–1.60`) | Adjusts overall brightness of the `VRCBS/BeatSaberToon` shader live. | Keep around **`1.00`**; lower (`0.75–0.90`) on very bright white avatars or raise (`1.10–1.25`) in dark maps. |
| **Beat Saber Bloom** (`0.00–0.60`) | Controls how much Beat Saber's post-process bloom glows around your avatar. | **`0.00`** = crisp no-haze look; **`0.10–0.25`** = soft Beat Saber glow. |

---

### Camera2 Support (Per-Camera Avatar Toggle)
VRC2BeatSaber natively uses Beat Saber's standard **`Avatar` layer (`10`)** and respects **Camera2's `Visible Objects → Avatar`** option on every camera individually (zero extra setup required):
- **`Hidden`**: Completely hides the avatar on that specific Camera2 camera (while keeping it visible on other cameras, your VR headset, and the 3D Mirror).
- **`Visible`**: Shows the full avatar with head on **3rd-Person / Positionable** cameras, and a clean headless 1st-person body on **FirstPerson** cameras.
- **`ForceVisibleInFP`**: Forces the **full avatar including head & LipSync** on a `FirstPerson` camera (ideal for close-up **Facecam** views!).

### Troubleshooting (FAQ)
- **My avatar isn't in the list:** Make sure the `.vrcbs` file is inside `<Your Beat Saber 1.40.8>\VrcAvatars\` and click **Reload List**.
- **My head/hair blocks my VR view:** In Tab 4, make sure **`Hide Head 1st Person (Cam2 OK)`** is enabled.
- **How do I show or hide my avatar on a specific Camera2 camera?** Open **Camera2** settings → select your camera → **`Visible Objects` → `Avatar`** → pick **`Hidden`**, **`Visible`**, or **`ForceVisibleInFP`** (for a Facecam showing your head). Changes apply live immediately!
- **CustomAvatars conflicts with my avatar:** Leave **`Auto-disable CustomAvatars`** ON in Tab 1.
- **I don't see the Wing (or Tail) sliders in Tab 4:** Open Tab 1 (`Avatars`) — they are automatically hidden when an avatar has no wings/tail, and you can toggle **`Avatar Has Wings`** / **`Avatar Has Tail`** ON/OFF anytime!
- **AudioLink doesn't glow much:** In Tab 4, enable **AudioLink**, raise **AudioLink Intensity** (`1.5–2.5`), and click **`Test AudioLink (Menu)`** in front of the 3D Mirror.

### Dependencies & Credits
- **Required Mods:** Beat Saber `1.40.8` or `1.47.0`, **[BSIPA](https://github.com/bsmg/BeatSaber-IPA-Reloaded)** (`^4.3.0`), **[SiraUtil](https://github.com/Auros/SiraUtil)** (`^3.1.0`), **[BSML](https://github.com/monkeymanboy/BeatSaberMarkupLanguage)** (`^1.11.0`), **Newtonsoft.Json** (bundled).
- **Optional Integrations *(zero hard dependency)*:** **[Camera2](https://github.com/kinsi55/BeatSaber_Camera2)**, **[CustomAvatars](https://github.com/nicoco007/BeatSaberCustomAvatars)**, **[AssetBundleLoadingTools](https://github.com/legoandmars/AssetBundleLoadingTools)**.
- **Ecosystem Compatibility:** Beat Saber `1.40.8` (Unity `2022.3.22f1` / `.NET 4.7.2`) & Beat Saber `1.47.0` (Unity `6000.3` URP / `.NET Standard 2.1`), VRChat SDK3 / PhysBones, Poiyomi / lilToon / MToon / UTS2, AudioLink (no SDK DLL required).
- **Project Direction, Design & VR Testing:** **Vortex (`Vortex85190`)**
- **AI-Assisted Development:** Co-designed, implemented, and tested with **Google Antigravity** (powered by **Gemini / Google DeepMind**).
- **Community Credits:** **BSMG**, **VRChat**, **AudioLink**, and **Poiyomi / lilToon**.
- **License:** Non-Commercial (Free to use, modify & stream; **selling, reselling, or paywalling is strictly prohibited**) — see [LICENSE](LICENSE).

[↑ Back to Language Selector](#top)

---

<a id="lang-fr"></a>
## 🇫🇷 Français — Guide Débutant & Explication Complète des Réglages

Importe **n'importe quel avatar VRChat** (anime / Booth, humain, furry, dragon, ange / démon avec ailes, cyber / robot) dans **Beat Saber `1.40.8` et `1.47.0` (Unity 6 / URP)** avec les PhysBones corps entier, l'allongement axial des bras (sans jamais grossir le diamètre !), la détection automatique des ailes et de la queue, l'AudioLink, le LipSync micro et un maximum de FPS en VR — **même si tu débutes totalement sur Unity ou les mods Beat Saber**.

### Ce qu'il te faut avant de commencer
- **Beat Saber `1.40.8` ou `1.47.0`** (idéalement géré avec **[BSManager](https://github.com/Zagrios/bs-manager)**).
- **Unity `2022.3.22f1`** (la version utilisée par VRChat Creator Companion) + ton projet Unity contenant ton avatar VRChat. *(Les avatars `.vrcbs` déjà exportés depuis Unity 2022 convertissent automatiquement leurs shaders vers URP dans Beat Saber `1.47.0` — pas besoin de ré-exporter !)*
- *(Aucun Full-Body Tracking requis : ton casque VR + tes 2 manettes suffisent !)*

---

### Étape 1 — Installer le mod dans Beat Saber (1 minute)
1. Ouvre **BSManager** et sélectionne ton instance **Beat Saber `1.40.8`** ou **`1.47.0`**.
2. Va dans l'onglet **Mods** de BSManager et vérifie que ces 3 mods requis sont installés :
   - **BSIPA** (`>= 4.3.0`)
   - **SiraUtil** (`>= 3.1.0`)
   - **BeatSaberMarkupLanguage (BSML)** (`>= 1.11.0`)
   - *(Optionnel recommandé : **Camera2** si tu filmes ou streames en 3ème personne !)*
3. Va dans [**Releases (Dernière version)**](https://github.com/Vortex85190/BeatSaberAvatarVRC-BeatSaber-1.40.8/releases/latest) et télécharge **`VRC2BeatSaber-1.2.4-bs1.40.8.zip`**.
4. **Glisse-dépose directement le fichier `.zip` sur la fenêtre de BSManager !**
   - BSManager installe automatiquement `Plugins/VRC2BeatSaber.dll` au bon endroit. *(Aucune copie manuelle à faire !)*

---

### Étape 2 — Exporter ton avatar VRChat depuis Unity (3 minutes)
> **100% sûr :** L'exporteur travaille sur une copie temporaire et **ne modifie jamais** ton avatar VRChat ni ton projet d'origine.

1. Depuis [**Releases (Dernière version)**](https://github.com/Vortex85190/BeatSaberAvatarVRC-BeatSaber-1.40.8/releases/latest), télécharge **`VRC2BeatSaber-UnityExporter-1.2.4.zip`** et **décompresse-le** dans un dossier de ton PC (ex. `Documents\VRC2BeatSaber\`).
2. Ouvre ton projet d'avatar VRChat dans **Unity `2022.3.22f1`** puis ouvre la scène où se trouve ton avatar.
3. Dans la barre en haut d'Unity, clique sur **`Window` → `Package Manager`**.
4. Clique sur le bouton **`+`** (en haut à gauche du Package Manager) → **`Add package from disk...`**.
5. Ouvre le dossier décompressé `com.vrc2beatsaber.exporter`, sélectionne **`package.json`**, puis clique sur **Ouvrir**.
6. Attends quelques secondes la compilation. Un nouveau menu apparaît en haut d'Unity : clique sur **`Tools` → `VRC to Beat Saber Optimizer`**.
7. Glisse ton avatar depuis la **Hierarchy** d'Unity dans le champ **Avatar VRChat**, puis clique sur **Analyser l'avatar**.
   - Fonctionne même si le VRChat SDK n'est pas installé dans le projet (les `VRCPhysBone` sont récupérés automatiquement depuis les fichiers `.unity`/`.prefab` !).
8. Va dans l'onglet **Export Beat Saber**, choisis le dossier **`VrcAvatars`** de ton Beat Saber (ex. `...\Beat Saber\VrcAvatars\`), puis clique sur **Optimiser & Exporter (.vrcbs)**.

---

### Étape 3 — Premier lancement & Calibration dans Beat Saber (30 secondes)
1. Lance **Beat Saber `1.40.8`** en VR.
2. Dans le menu principal, regarde le **panneau de gauche → Mods → clique sur `VRC Avatar`**.
   - *(Le menu se met automatiquement en français, et un **Miroir 3D** s'ouvre à ta droite pour voir chaque réglage en direct !)*
3. Dans **l'onglet 1 (`Avatars`)** : active **`Activer VRC2BeatSaber`** et choisis ton avatar dans **`Avatar (.vrcbs)`**.
   - **`Avatar avec Queue`** et **`Avatar avec Ailes`** se règlent **automatiquement** selon ton avatar (les réglages d'ailes ou de queue sont masqués automatiquement dans l'onglet 4 quand ton avatar n'en a pas !).
4. Dans **l'onglet 2 (`Calibration`)** : clique sur **`Calibrer T-Pose (4s)`**, tiens-toi droit, bras bien écartés à l'horizontale sur les côtés (en T) avec la tête au milieu des bras pendant 4 secondes.
   - C'est prêt ! Ta taille, la longueur de tes bras, la position du corps et le sol sont calibrés automatiquement.

---

### Étape 4 — Tous les réglages expliqués (à quoi sert chaque option et comment la régler)

#### Onglet 1 — `Avatars`
| Réglage | À quoi il sert | Comment le régler |
|---|---|---|
| **Activer VRC2BeatSaber** | Interrupteur principal ON/OFF du mod. | Laisse **activé** pour afficher ton avatar `.vrcbs`. |
| **Langue / Language** | Change instantanément la langue de toute l'interface (`Auto`, `English`, `Français`, `日本語`, `Deutsch`, `Español`, `한국어`). | Laisse **`Auto`** (suit Beat Saber / Windows) ou choisis ta langue manuellement. |
| **Visible dans le casque VR** | Affiche ou masque ton avatar **uniquement dans ton casque VR**, tout en le gardant 100 % visible sur **Camera2** et dans le **Miroir 3D**. | **Désactive** si tu ne veux rien voir devant toi en jouant tout en gardant l'avatar pour ton stream / tes vidéos ! |
| **Auto-désactiver CustomAvatars** | Coupe automatiquement le mod `CustomAvatars` dès qu'un avatar VRC2BeatSaber est actif (et inversement). | Laisse **activé** si tu as CustomAvatars installé pour éviter d'avoir 2 avatars superposés. |
| **Avatar (.vrcbs)** | Choisit l'avatar à charger depuis `<Beat Saber>\VrcAvatars\` (ou `SharedContent\VrcAvatars\` de BSManager). | Sélectionne ton fichier exporté, ou `(Aucun)` pour décharger l'avatar. |
| **Avatar avec Queue** | Active/désactive les animations de queue ET affiche/masque tous les réglages de Queue dans l'onglet 4. | **Détecté automatiquement** au chargement de l'avatar. Tu peux le basculer manuellement à tout moment. |
| **Avatar avec Ailes** | Active/désactive les animations d'ailes ET affiche/masque tous les réglages d'Ailes dans l'onglet 4. | **Détecté automatiquement** (masqué automatiquement sur les avatars sans ailes !). Basculable manuellement à tout moment. |
| **Recharger la liste** | Rescanne le dossier `VrcAvatars\` et recharge ton avatar actuel depuis le disque. | Clique après avoir ré-exporté un `.vrcbs` depuis Unity sans redémarrer Beat Saber. |
| **Miroir 3D (Menu)** | Garde le Miroir 3D ouvert dans le menu principal de Beat Saber même quand tu quittes le menu VRC Avatar. | Clique pour t'admirer librement dans le menu principal. |

#### Onglet 2 — `Calibration` *(Taille, Bras & Prise en main des sabres)*
> **Conseil :** Commence toujours par cliquer sur **`Calibrer T-Pose (4s)`** avant de toucher aux curseurs manuels !

| Réglage | À quoi il sert | Comment le régler |
|---|---|---|
| **Calibrer T-Pose (4s)** | Lance un compte à rebours de 4 secondes qui mesure ta vraie taille VR, ton envergure de bras (entre les poignées des sabres), l'alignement de la tête et règle automatiquement le sol. | Clique, tiens-toi bien droit, écarte les deux bras à l'horizontale sur les côtés (tête centrée entre les bras) jusqu'à voir **OK T-Pose !**. |
| **Reset** | Remet toute la calibration (taille, bras, sol, mains, poignets) aux valeurs d'origine. | Clique si tu veux repartir de zéro. |
| **Mode de calibration** (`Auto` / `Manuel`) | **`Auto`** adapte l'avatar à ta vraie taille calibrée (`Taille globale` sert alors de multiplicateur fin). **`Manuel`** ignore ta taille VR et applique directement `Taille globale`. | Laisse sur **`Auto`** (recommandé). |
| **Taille globale** (`0.50–1.80`) | Modifie la taille générale de l'avatar. | Laisse à **`1.00`** après la calibration T-Pose ; augmente/baisse légèrement si tu veux paraître plus grand ou plus petit. |
| **Longueur des bras** (`0.75–1.35`) | Allonge ou raccourcit les bras **uniquement dans la longueur (le diamètre des bras ne grossit jamais !)**. | Réglé automatiquement par la T-Pose. Monte un peu si tes coudes se tendent trop tôt, baisse si tes bras restent trop pliés. |
| **Décalage Sol (m)** (`-0.30..+0.30`) | Monte (`+`) ou descend (`-`) les pieds par rapport au sol de Beat Saber. | Laisse à **`0.00`** (semelles posées automatiquement sur le sol). Ajuste seulement si tes chaussures flottent ou s'enfoncent. |
| **Corps Avant / Arrière (m)** (`-0.20..+0.15`) | Avance (`+`) ou recule (`-`) le torse sous ton casque VR. | Réglé auto par la T-Pose (défaut `-0.04`). Recule un peu (plus négatif) si tu vois ton torse/col quand tu baisses les yeux. |
| **Animation de marche** | Déclenche automatiquement des pas fluides (levée du genou + alternance des pieds) quand tu bouges ou tournes dans ton espace VR. | Laisse **activé** pour un rendu vivant en 3ème personne ; **désactive** pour garder les pieds fixes. |
| **Bras adaptatifs (collés sabres)** | Avance légèrement les épaules + allonge les bras **uniquement dans l'axe de l'os sans jamais grossir le diamètre des bras** ni déformer les mains quand tu tends les bras très loin devant. | Laisse **activé** (recommandé) pour que tes mains ne se détachent jamais des sabres. |
| **Aligner paume sur sabre** | Cale automatiquement le creux de la paume fermée au centre exact de la poignée du sabre Beat Saber. | Laisse **activé** pour une prise en main propre. |
| **Fermer mains sur sabres** | Replie automatiquement les 5 doigts (15 phalanges par main) autour des poignées des sabres. | Laisse **activé** pour que ton avatar tienne vraiment les sabres. |
| **Fermeture des doigts** (`0.00–1.25`) | Règle à quel point les doigts se referment (`0` = main ouverte, `0.90` = poing fermé naturel, `1.25` = poing très serré). | Règle vers **`0.85–1.00`** selon la longueur des doigts de ton avatar. |
| **Mains Avant / Arrière (m)** (`-0.15..+0.15`) | Avance (`+`) les mains vers l'émetteur du sabre ou recule (`-`) vers le pommeau. | Laisse à **`0.00`** ; ajuste par pas de `0.01m` si tu utilises des sabres personnalisés plus longs/courts. |
| **Mains Haut / Bas (m)** (`-0.15..+0.15`) | Décale les mains vers le haut (`+`) ou le bas (`-`) sur la poignée. | Laisse à **`0.00`** sauf ajustement fin. |
| **Mains Écartement (m)** (`-0.15..+0.15`) | Écarte (`+`) ou rapproche (`-`) les deux mains symétriquement. | Laisse à **`0.00`** sauf grip de manette atypique. |
| **Rotation Poignets (Roll °)** (`-180..+180`) | Fait pivoter les poignets autour de l'axe du sabre. | Laisse à **`0°`** ; utile uniquement si un avatar a des os de mains orientés différemment. |
| **Inclinaison Poignets (Pitch °)** (`-90..+90`) | Incline les poignets vers le haut (`+`) ou le bas (`-`) par rapport à la lame. | Laisse à **`0°`** ; ajuste si tu joues avec un grip manette très incliné (ex. Claw grip). |

#### Onglet 3 — `Voix & Visage` *(LipSync Micro & Clignement des yeux)*
| Réglage | À quoi il sert | Comment le régler |
|---|---|---|
| **Bouche micro (LipSync)** | Anime la bouche de ton avatar (`vrc.v_*` ou mâchoire) en direct quand tu parles. | Active pour parler en live/vidéo (échantillonnage 30 Hz léger, zéro perte de FPS). |
| **Microphone** | Choisit quel micro Windows / casque VR est écouté. | Choisis le micro de ton casque VR (*Oculus Virtual Audio Device*, *Index*, *Virtual Desktop*, etc.). |
| **Sensibilité micro** (`0.5–20.0`) | Amplifie l'ouverture de la bouche quand tu parles (courbe progressive à grand gain adaptée aux micros de casques VR discrets). | Regarde la barre `[|||||.....]` en parlant : monte si la bouche bouge à peine, baisse si elle reste grande ouverte tout le temps. |
| **Seuil anti-bruit** (`0.001–0.060`) | Volume minimum pour ouvrir la bouche (filtre les bruits de fond). | Ne parle pas et monte le curseur juste assez pour que les ventilateurs / respiration / musique ne fassent plus bouger la barre. |
| **Actualiser micros** | Recharge la liste des micros Windows sans redémarrer Beat Saber. | Clique si tu as branché ton micro/casque après le lancement du jeu. |
| **Clignement auto des yeux** | Fait cligner des yeux ton avatar de façon naturelle et aléatoire. | Laisse **activé** pour un avatar vivant dans le Miroir 3D et Camera2. |

#### Onglet 4 — `PhysBones & Visuel` *(Physique, Queue, Ailes, AudioLink, Caméras & Qualité)*
| Réglage | À quoi il sert | Comment le régler |
|---|---|---|
| **PhysBones corps entier** | Active/désactive toute la physique VRChat (oreilles, cheveux, queue, ailes, fourrure, rubans, jupes, sangles). | Laisse **activé** (moteur natif zéro allocation GC). |
| **Intensité PhysBones** (`0.0–2.0`) | Multiplie la vivacité et le rebond des PhysBones (`1.0` = physique VRChat fidèle). | Laisse à **`1.0`** ; baisse (`0.5–0.8`) pour un rendu plus calme ou monte (`1.3–1.6`) pour plus de rebond. |
| **Gravité PhysBones** (`0.0–2.0`) | Multiplie l'effet de la gravité (poids vers le bas) sur les cheveux, oreilles et queue. | Laisse à **`1.0`** ; baisse si les cheveux ou la queue tombent trop. |
| **Colliders PhysBones** | Empêche les cheveux, oreilles et queue de traverser la tête ou le corps grâce aux colliders VRChat. | Laisse **activé**. |
| *(Section Queue — affichée uniquement si **`Avatar avec Queue`** est activé dans l'onglet 1)* | | |
| **Collision sol de la queue** | Fait glisser proprement une longue queue sur le sol de Beat Saber au lieu qu'elle passe à travers le plancher. | Laisse **activé** pour les queues longues (furry, dragon…). |
| **Reset Queue** | Remet la position, la collision sol et l'ondulation de la queue par défaut. | Clique pour restaurer les valeurs de base. |
| **Hauteur Queue (- Bas / + Haut °)** (`-60..+60`) | Relève (`+`) ou abaisse (`-`) la base de la queue. | Monte (`+10°..+25°`) si la queue traîne trop bas, ou baisse (`-10°..-20°`) si elle pointe trop haut. |
| **Direction Queue (- G / + D °)** (`-60..+60`) | Oriente la base de la queue vers la gauche (`-`) ou la droite (`+`). | Laisse à **`0°`** pour la garder centrée, ou décale légèrement pour une pose sur le côté. |
| **Ondulation auto de la queue** | Ajoute un balancement continu fluide en vague (S-curve) cumulé avec l'inertie des PhysBones. | **Activé** pour une queue vivante en permanence ; **désactivé** pour une physique purement réactive. |
| **Vitesse ondulation (cycles/s)** (`0.2–4.0`) | Cadence de l'ondulation automatique. | `0.8–1.4` pour une ondulation tranquille, `2.0–3.0` pour un battement rapide. |
| **Balancement G / D (°)** (`0–45`) | Amplitude gauche/droite de l'ondulation. | `12°–20°` donne un mouvement naturel sans fouetter excessivement. |
| **Balancement Haut / Bas (°)** (`0–25`) | Léger rebond vertical pendant le balancement. | `3°–6°` ajoute un mouvement souple très naturel. |
| *(Section Ailes — affichée uniquement si **`Avatar avec Ailes`** est activé dans l'onglet 1)* | | |
| **Reset Ailes** | Remet l'ouverture, la hauteur et le battement des ailes par défaut. | Clique pour réinitialiser les ailes. |
| **Ouverture Ailes (- Pli / + Ouv °)** (`-60..+60`) | Replie les ailes vers l'arrière (`-`) ou les déploie largement (`+`) de façon symétrique. | Mets en négatif (`-20°..-40°`) pour les garder compactes, ou en positif (`+15°..+40°`) pour un grand déploiement. |
| **Hauteur Ailes (- Bas / + Haut °)** (`-45..+45`) | Abaisse (`-`) ou relève (`+`) les deux ailes symétriquement. | Ajuste en te regardant dans le Miroir 3D pour bien les placer derrière les épaules. |
| **Battement auto des ailes** | Ajoute un battement d'ailes fluide en vague (les pointes/plumes suivent souplement via PhysBones). | **Activé** pour des battements lents et vivants ; **désactivé** pour garder une pose fixe réactive uniquement à tes mouvements. |
| **Vitesse battement (cycles/s)** (`0.1–3.0`) | Rythme du battement d'ailes (`0.45` = respiration lente, `1.5+` = vol rapide). | `0.35–0.60` rend très naturel en jeu et dans les menus. |
| **Amplitude battement (°)** (`0–45`) | Amplitude de chaque battement d'ailes. | `10°–18°` pour un battement discret, `25°–40°` pour de grands battements. |
| *(Visuel, AudioLink & Caméras)* | | |
| **Qualité Avatar & Miroir** (`Basse` / `Moyenne` / `Haute` / `Ultra`) | Préréglage de performance en direct (sans recharger l'avatar) : qualité du skinning (`2`/`4` os), netteté des textures (`1x`–`16x`), fréquence PhysBones (`45Hz`/`60Hz`/Hz VR natif), résolution et MSAA du Miroir 3D. | **`Haute`** (par défaut) est nette et fluide ; passe en **`Moyenne`/`Basse`** si tu veux gagner des FPS GPU, ou **`Ultra`** pour un miroir ultra-net. |
| **AudioLink (musique des maps)** | Fait réagir les néons / zones émissives de ton avatar en direct à la musique Beat Saber sur 4 bandes FFT (Basses, Bas-Médiums, Haut-Médiums, Aigus), sans avoir besoin d'`AudioLink.dll`. | Laisse **activé** pour faire briller ton avatar au rythme des musiques ! |
| **Intensité AudioLink** (`0.0–2.5`) | Renforce ou adoucit l'éclat des flashs AudioLink et du halo Bloom. | Défaut **`1.0`** ; monte à **`1.5–2.2`** pour des flashs néon bien marqués. |
| **Test AudioLink (Menu)** | Génère un rythme synthétique `128 BPM` sur 4 bandes dans le menu (`DEMO B[...] M[...] A[...]`). | Clique devant le **Miroir 3D** pour tester et régler ton AudioLink en direct sans lancer de map ! |
| **Visible dans le casque VR** | Même option que dans l'onglet 1 : affiche/masque l'avatar dans ton casque VR tout en le laissant sur Camera2 et le Miroir 3D. | Désactive si tu veux jouer sans aucun obstacle visuel en VR tout en streamant ton avatar. |
| **Visible en 1ère personne** | Affiche/masque l'avatar sur toutes les caméras 1ère personne (casque VR + SmoothCamera / Camera2 1ère pers.). | Garde **activé** pour voir tes bras/corps en VR ; désactive si tu veux l'avatar uniquement en 3ème personne. |
| **Masquer tête 1ère pers. (Camera2)** | Retire proprement les triangles de la tête/cheveux/museau en vue 1ère personne UNIQUEMENT, tout en gardant la tête complète sur **Camera2** et le **Miroir 3D**. | **Garde toujours activé** pour ne jamais voir l'intérieur de ta tête en VR ! |
| **Afficher dans le menu** | Affiche ou masque l'avatar dans les menus Beat Saber. | Laisse **activé** (désactive si tu ne veux l'avatar qu'en partie). |
| **Miroir 3D dans le menu principal** | Laisse le Miroir 3D affiché dans le menu principal même après avoir fermé les paramètres `VRC Avatar`. | Active si tu aimes voir ton avatar en permanence dans le menu. |
| **Luminosité shader Toon** (`0.40–1.60`) | Règle en direct la luminosité générale du shader `VRCBS/BeatSaberToon`. | Laisse vers **`1.00`** ; baisse (`0.75–0.90`) si un avatar blanc est trop lumineux ou monte (`1.10–1.25`) dans les maps sombres. |
| **Bloom Beat Saber** (`0.00–0.60`) | Règle l'intensité du halo lumineux (Bloom) de Beat Saber sur ton avatar. | **`0.00`** = rendu net sans halo ; **`0.10–0.25`** = léger glow style Beat Saber. |

---

### Support natif de Camera2 (Activer / Désactiver l'avatar par caméra)
VRC2BeatSaber utilise nativement la couche **`Avatar` (`10`)** standard de Beat Saber et respecte l'option **`Visible Objects → Avatar`** de **Camera2** pour chaque caméra indépendamment (aucun réglage supplémentaire requis) :
- **`Hidden`** : Masque complètement ton avatar sur cette caméra Camera2 précise (tout en le gardant visible sur tes autres caméras, dans ton casque VR et dans le Miroir 3D).
- **`Visible`** : Affiche l'avatar complet avec la tête sur les caméras **3ème personne / Positionable**, et le corps propre sans tête sur les caméras **1ère personne (`FirstPerson`)**.
- **`ForceVisibleInFP`** : Force l'affichage de **l'avatar complet avec la tête et le LipSync** même sur une caméra `FirstPerson` (idéal pour une **Facecam** proche du visage !).

### Dépannage rapide (FAQ)
- **Mon avatar n'apparaît pas dans la liste :** Vérifie que ton `.vrcbs` est bien dans `<Ton Beat Saber 1.40.8>\VrcAvatars\` puis clique sur **Recharger la liste**.
- **Je vois l'intérieur de ma tête en VR :** Vérifie que **`Masquer tête 1ère pers. (Camera2)`** est activé dans l'onglet 4.
- **Comment activer ou désactiver mon avatar sur une caméra Camera2 ?** Ouvre les réglages **Camera2** → choisis ta caméra → **`Visible Objects` → `Avatar`** → sélectionne **`Hidden`** (masqué), **`Visible`** (visible), ou **`ForceVisibleInFP`** (tête visible sur Facecam). L'effet est instantané !
- **J'ai déjà CustomAvatars installé :** Laisse **`Auto-désactiver CustomAvatars`** activé dans l'onglet 1.
- **Je ne vois pas les réglages d'Ailes (ou de Queue) dans l'onglet 4 :** C'est normal ! Ils sont masqués automatiquement quand ton avatar n'en possède pas — tu peux les activer/désactiver manuellement dans l'onglet 1 (**`Avatar avec Ailes`** / **`Avatar avec Queue`**).
- **L'AudioLink est trop discret :** Dans l'onglet 4, active **AudioLink**, monte **Intensité AudioLink** (`1.5–2.5`) et clique sur **`Test AudioLink (Menu)`** devant le Miroir 3D.

### Dépendances & Crédits
- **Mods requis :** Beat Saber `1.40.8` ou `1.47.0`, **[BSIPA](https://github.com/bsmg/BeatSaber-IPA-Reloaded)** (`^4.3.0`), **[SiraUtil](https://github.com/Auros/SiraUtil)** (`^3.1.0`), **[BSML](https://github.com/monkeymanboy/BeatSaberMarkupLanguage)** (`^1.11.0`), **Newtonsoft.Json** (inclus).
- **Intégrations optionnelles *(zéro dépendance dure)* :** **[Camera2](https://github.com/kinsi55/BeatSaber_Camera2)**, **[CustomAvatars](https://github.com/nicoco007/BeatSaberCustomAvatars)**, **[AssetBundleLoadingTools](https://github.com/legoandmars/AssetBundleLoadingTools)**.
- **Écosystème :** Beat Saber `1.40.8` (Unity `2022.3.22f1` / `.NET 4.7.2`) & Beat Saber `1.47.0` (Unity `6000.3` URP / `.NET Standard 2.1`), VRChat SDK3 / PhysBones, Poiyomi / lilToon / MToon / UTS2, AudioLink (aucune DLL SDK requise).
- **Direction, design & tests VR :** **Vortex (`Vortex85190`)**
- **Développement assisté par IA :** Co-conçu, implémenté et testé avec **Google Antigravity** (propulsé par **Gemini / Google DeepMind**).
- **Communauté :** **BSMG**, **VRChat**, **AudioLink**, **Poiyomi / lilToon**.
- **Licence :** Non commerciale (utilisation, modification et streaming gratuits ; **vente, revente et mise sous paywall strictement interdites**) — voir [LICENSE](LICENSE).

[↑ Retour au choix de la langue](#top)

---

<a id="lang-ja"></a>
## 🇯🇵 日本語 — 初心者向けガイド & 全設定リファレンス

**あらゆる VRChat ヒューマノイドアバター**（アニメ・Booth・人型・ケモノ・ドラゴン・翼のある天使/悪魔・サイバー）を、**フルトラ (FBT) 不要・高 VR FPS** で **Beat Saber `1.40.8` / `1.47.0` (Unity 6 / URP)** に導入できます。

### ステップ 1 — Beat Saber へ Mod を導入 (1分)
1. **BSManager** で **Beat Saber `1.40.8`** を開き、必須 Mod 3 つ（**BSIPA** `>= 4.3.0`、**SiraUtil** `>= 3.1.0`、**BSML** `>= 1.11.0`）を導入します（3人称撮影には **Camera2** 推奨）。
2. [**Releases (最新版)**](https://github.com/Vortex85190/BeatSaberAvatarVRC-BeatSaber-1.40.8/releases/latest) から **`VRC2BeatSaber-1.2.4-bs1.40.8.zip`** をダウンロードし、**そのまま BSManager にドラッグ＆ドロップ！**（自動で `Plugins/VRC2BeatSaber.dll` に配置されます）

### ステップ 2 — Unity からアバターを書き出し (3分)
> 元の VRChat プロジェクトは一切変更しません（一時コピーで非破壊出力）。

1. [**Releases**](https://github.com/Vortex85190/BeatSaberAvatarVRC-BeatSaber-1.40.8/releases/latest) から **`VRC2BeatSaber-UnityExporter-1.2.4.zip`** をダウンロードして解凍します。
2. **Unity `2022.3.22f1`** でプロジェクトを開き、**`Window` → `Package Manager` → 左上 `+` → `Add package from disk...`** から `com.vrc2beatsaber.exporter/package.json` を開きます。
3. **`Tools` → `VRC to Beat Saber Optimizer`** を開き、Hierarchy からアバターをドラッグ → **Analyze** → `<Beat Saber>\VrcAvatars\` に `.vrcbs` を書き出します。

### ステップ 3 — ゲーム内設定＆全項目ガイド
Beat Saber 起動 → 左メニュー **Mods → `VRC Avatar`** を開きます（自動で日本語表示・右に **3Dミラー** 表示）。

<details>
<summary><b>全4タブの設定項目と調整方法を開く（アバター / 調整 / 音声・表情 / 物理・映像）</b></summary>

- **タブ1「アバター」**:
  - `VRC2BeatSaber を有効化`: Mod 全体の ON/OFF。
  - `言語 (Language)`: `Auto` または EN/FR/JA/DE/ES/KO を即時切替。
  - `VRヘッドセットで表示`: HMD 内のみ非表示にして Camera2 / 3Dミラーだけ表示可能。
  - `CustomAvatars 自動無効化`: CustomAvatars との重複表示を自動防止。
  - `アバター (.vrcbs)` / `リスト更新` / `3Dミラー (メニュー)`: アバター選択・再読込・メインメニューでの鏡常時表示。
  - `尻尾ありアバター` / `翼ありアバター`: 読込時に自動判定（無いアバターではタブ4の設定を自動非表示）。手動切替も可能。
- **タブ2「調整」**:
  - `Tポーズ自動調整 (4秒)` / `リセット`: まずこれを押し、4秒間まっすぐ立って両腕を横に広げると身長・腕の長さ・床高さが自動調整されます。
  - `調整モード` (`Auto`/`Manuel`)・`全体身長スケール`・`腕の長さスケール`（腕を太くせず長さのみ調整）・`床の高さ`・`体の前後位置`。
  - `脚の歩行アニメ`: ルームスケール移動時の自然な歩行アニメーション。
  - `腕の自動伸縮 (セイバー追従)`: 腕を前に伸ばしても太さ（直径）を変えず軸方向だけ伸ばしてセイバーに追従。
  - `手のひらを柄に合わせる`・`セイバーを握る`・`指の握り強さ`・`手の前後/上下/左右`・`手首ロール/ピッチ`: セイバーの持ち方の微調整。
- **タブ3「音声・表情」**:
  - `マイクリップシンク`・`マイク`・`マイク感度`・`ノイズゲート`・`マイク更新`: 話すと口が連動（無音時にバーが動かない位置までノイズゲートを上げるのがコツ）。
  - `自動まばたき`: 自然なランダムまばたき。
- **タブ4「物理・映像」**:
  - `全身 PhysBones`・`強度`・`重力`・`コライダー`: 耳・髪・尻尾・翼・衣装のリアルタイム物理。
  - **尻尾** *(「尻尾あり」ON時のみ表示)*: `床コリジョン`・`高さ`・`向き`・`自動揺れ`・`速度`・`左右/上下振れ幅`・`尻尾リセット`。
  - **翼** *(「翼あり」ON時のみ表示)*: `開き (-畳/+開)`・`高さ`・`自動羽ばたき`・`速度`・`幅`・`翼リセット`。
  - **映像・AudioLink・カメラ**: `アバター・鏡の品質` (`Basse`/`Moyenne`/`Haute`/`Ultra`)、`AudioLink (楽曲連動)`・`強度`・`AudioLink テスト`（メニュー内 128 BPM テスト）、`一人称で体を表示`・`一人称で頭非表示 (Cam2表示)`・`メニューで表示`・`Toon明るさ`・`Beat Saber ブルーム`。**Camera2 対応**: 各カメラの `Visible Objects → Avatar`（`Hidden` / `Visible` / `ForceVisibleInFP` 顔カメラ）にネイティブ連動します。

</details>

### 依存関係・クレジット & AI 開示
- **必須：** Beat Saber `1.40.8` / `1.47.0`, **[BSIPA](https://github.com/bsmg/BeatSaber-IPA-Reloaded)**, **[SiraUtil](https://github.com/Auros/SiraUtil)**, **[BSML](https://github.com/monkeymanboy/BeatSaberMarkupLanguage)**, **Newtonsoft.Json**。**任意：** **[Camera2](https://github.com/kinsi55/BeatSaber_Camera2)**, **[CustomAvatars](https://github.com/nicoco007/BeatSaberCustomAvatars)**, **[AssetBundleLoadingTools](https://github.com/legoandmars/AssetBundleLoadingTools)**。
- **企画・ディレクション・VR テスト：** **Vortex (`Vortex85190`)** | **AI 開発支援：** **Google Antigravity** (**Gemini / Google DeepMind**) | **ライセンス：** 非商用ライセンス（無料利用・配信可／販売・有料配布禁止 — [LICENSE](LICENSE)）。

[↑ 言語選択に戻る](#top)

---

<a id="lang-de"></a>
## 🇩🇪 Deutsch — Einsteiger-Guide & Alle Einstellungen erklärt

Nutze **jeden VRChat-Humanoid-Avatar** (Anime/Booth, Mensch, Furry, Drache, Engel/Dämon mit Flügeln, Cyber) direkt in **Beat Saber `1.40.8` & `1.47.0` (Unity 6 / URP)** — ohne Full-Body-Tracking.

### Schritt 1 — Mod installieren (1 Minute)
1. Installiere in **BSManager** (`1.40.8`): **BSIPA** (`>= 4.3.0`), **SiraUtil** (`>= 3.1.0`), **BSML** (`>= 1.11.0`) *(optional: **Camera2**)*.
2. Lade **`VRC2BeatSaber-1.2.4-bs1.40.8.zip`** aus [**Releases**](https://github.com/Vortex85190/BeatSaberAvatarVRC-BeatSaber-1.40.8/releases/latest) herunter und **ziehe die `.zip` direkt auf BSManager**.

### Schritt 2 — Avatar aus Unity exportieren (3 Minuten)
1. Lade **`VRC2BeatSaber-UnityExporter-1.2.4.zip`** herunter und entpacke es.
2. Öffne dein Projekt in **Unity `2022.3.22f1`** → **`Window` → `Package Manager` → `+` → `Add package from disk...`** → `com.vrc2beatsaber.exporter/package.json`.
3. Öffne **`Tools` → `VRC to Beat Saber Optimizer`**, ziehe deinen Avatar hinein → **Analyze** → exportiere `.vrcbs` in `<Beat Saber>\VrcAvatars\` *(Originalprojekt bleibt unangetastet)*.

### Schritt 3 — Im Spiel einrichten & Alle Einstellungen im Überblick
Starte Beat Saber → links **Mods → `VRC Avatar`** *(erkennt Deutsch automatisch; rechts öffnet sich der 3D-Spiegel)*.

<details>
<summary><b>Alle Einstellungen aller 4 Tabs erklärt (Avatare / Kalibrierung / Stimme & Gesicht / PhysBones & Grafik)</b></summary>

- **Tab 1 — `Avatare`**: `VRC2BeatSaber aktivieren`, `Sprache` (`Auto` oder 6 Sprachen), `Im VR-Headset sichtbar` (blendet Avatar nur im Headset aus, Camera2 bleibt sichtbar), `CustomAvatars auto-aus`, `Avatar (.vrcbs)`, `Avatar mit Schweif` & `Avatar mit Flügeln` *(automatisch erkannt; blendet ungenutzte Regler in Tab 4 aus und lässt sich jederzeit umschalten)*, `Liste neu laden`, `3D-Spiegel (Menü)`.
- **Tab 2 — `Kalibrierung`**: Starte immer mit **`T-Pose kalibrieren (4s)`** (gerade stehen, Arme weit ausbreiten) oder `Reset`. `Kalibrierungsmodus` (`Auto`/`Manuel`), `Globale Größe`, `Armlänge` *(skaliert nur die Länge ohne dickere Arme!)*, `Boden-Offset`, `Körper Vor/Zurück`, `Laufanimation`, `Dynamische Armlänge` *(streckt Arme rein axial ohne Verdickung)*, `Handfläche am Saber`, `Hände schließen`, `Fingergriff-Stärke`, sowie Feinjustierung `Hände Vor/Zurück/Hoch/Runter/Seite` & `Handgelenk-Roll/Pitch`.
- **Tab 3 — `Stimme & Gesicht`**: `Mikrofon-LipSync`, `Mikrofon`, `Mikrofon-Empfindl.`, `Rauschunterdrückung` *(so hoch stellen, dass im Stillen keine Balken ausschlagen)*, `Mikros neu laden`, `Auto-Blinzeln`.
- **Tab 4 — `PhysBones & Grafik`**: `Ganzkörper-PhysBones`, `Intensität`, `Schwerkraft`, `Collider`. **Schweif** *(nur sichtbar wenn aktiv)*: `Bodenkollision`, `Höhe`, `Richtung`, `Auto-Wedeln`, `Tempo`, `L/R`, `Auf/Ab`. **Flügel** *(nur sichtbar wenn aktiv)*: `Öffnung`, `Höhe`, `Auto-Flügelschlag`, `Tempo`, `Amplitude`. **Grafik & Kameras**: `Avatar- & Spiegelqualität` (`Basse`/`Moyenne`/`Haute`/`Ultra`), `AudioLink` + `Intensität` + `AudioLink testen` (128 BPM Menü-Test), `In 1st-Person sichtbar`, `Kopf 1st-P aus (Cam2 an)`, `Im Menü anzeigen`, `Toon-Helligkeit`, `Beat Saber Bloom`. **Camera2-Option**: Unterstützt `Visible Objects → Avatar` (`Hidden` / `Visible` / `ForceVisibleInFP` für Facecam) nativ pro Kamera.

</details>

### Abhängigkeiten, Credits & KI-Hinweis
- **Erforderlich:** Beat Saber `1.40.8` / `1.47.0`, **[BSIPA](https://github.com/bsmg/BeatSaber-IPA-Reloaded)**, **[SiraUtil](https://github.com/Auros/SiraUtil)**, **[BSML](https://github.com/monkeymanboy/BeatSaberMarkupLanguage)**, **Newtonsoft.Json**. **Optional:** **[Camera2](https://github.com/kinsi55/BeatSaber_Camera2)**, **[CustomAvatars](https://github.com/nicoco007/BeatSaberCustomAvatars)**, **[AssetBundleLoadingTools](https://github.com/legoandmars/AssetBundleLoadingTools)**.
- **Leitung & VR-Tests:** **Vortex (`Vortex85190`)** | **KI-Entwicklung:** **Google Antigravity** (**Gemini / Google DeepMind**) | **Lizenz:** Nicht-kommerziell (kostenlos nutzbar & streambar; Verkauf/Paywall verboten — [LICENSE](LICENSE)).

[↑ Zurück zur Sprachauswahl](#top)

---

<a id="lang-es"></a>
## 🇪🇸 Español — Guía para Principiantes y Todos los Ajustes

Usa **cualquier avatar VRChat Humanoid** (anime/Booth, humano, furry, dragón, ángel/demonio con alas, cyber) en **Beat Saber `1.40.8` y `1.47.0` (Unity 6 / URP)** — sin Full-Body Tracking.

### Paso 1 — Instalar el Mod (1 minuto)
1. En **BSManager** (`1.40.8`), instala **BSIPA** (`>= 4.3.0`), **SiraUtil** (`>= 3.1.0`) y **BSML** (`>= 1.11.0`) *(opcional: **Camera2**)*.
2. Descarga **`VRC2BeatSaber-1.2.4-bs1.40.8.zip`** desde [**Releases**](https://github.com/Vortex85190/BeatSaberAvatarVRC-BeatSaber-1.40.8/releases/latest) y **arrastra el `.zip` directamente sobre BSManager**.

### Paso 2 — Exportar tu avatar desde Unity (3 minutos)
1. Descarga y descomprime **`VRC2BeatSaber-UnityExporter-1.2.4.zip`**.
2. Abre tu proyecto en **Unity `2022.3.22f1`** → **`Window` → `Package Manager` → `+` → `Add package from disk...`** → `com.vrc2beatsaber.exporter/package.json`.
3. Abre **`Tools` → `VRC to Beat Saber Optimizer`**, arrastra tu avatar → **Analyze** → exporta `.vrcbs` en `<Beat Saber>\VrcAvatars\` *(nunca modifica tu proyecto original)*.

### Paso 3 — Configurar en Beat Saber y Guía de Todos los Ajustes
Abre Beat Saber → menú izquierdo **Mods → `VRC Avatar`** *(detecta español automáticamente y abre el Espejo 3D a la derecha)*.

<details>
<summary><b>Ver explicación completa de cada ajuste (4 pestañas)</b></summary>

- **Pestaña 1 — `Avatares`**: `Activar VRC2BeatSaber`, `Idioma` (`Auto` o 6 idiomas), `Visible en visor VR` (oculta el avatar en tu visor manteniendo Camera2 y Espejo 3D), `Auto-apagar CustomAvatars`, `Avatar (.vrcbs)`, `Avatar con Cola` y `Avatar con Alas` *(detectados automáticamente; ocultan los controles no usados en la pestaña 4)*, `Recargar lista`, `Espejo 3D (Menú)`.
- **Pestaña 2 — `Calibración`**: Empieza siempre con **`Calibrar T-Pose (4s)`** (de pie, brazos extendidos en T) o `Reset`. `Modo de calibración` (`Auto`/`Manuel`), `Escala de altura`, `Longitud de brazos` *(estira solo el largo sin engrosar el brazo)*, `Desfase suelo`, `Cuerpo Adel/Atrás`, `Animación de caminata`, `Alcance dinámico brazos` *(alarga el brazo axialmente sin engrosarlo)*, `Alinear palma al sable`, `Cerrar manos en sables`, `Fuerza de agarre`, y ajustes finos `Manos Adel/Atrás/Arriba/Abajo/Lateral` y `Muñecas Roll/Pitch`.
- **Pestaña 3 — `Voz y Rostro`**: `LipSync micrófono`, `Micrófono`, `Sensibilidad micro`, `Umbral de ruido` *(súbelo en silencio hasta que el medidor no se mueva con ruido ambiente)*, `Actualizar micros`, `Parpadeo automático`.
- **Pestaña 4 — `PhysBones & Visual`**: `PhysBones completos`, `Intensidad`, `Gravedad`, `Colliders`. **Cola** *(solo visible si está activada)*: `Colisión suelo`, `Altura`, `Dirección`, `Ondulación auto`, `Velocidad`, `Balanceo Izq/Der` y `Arr/Abj`. **Alas** *(solo visible si está activada)*: `Apertura`, `Altura`, `Aleteo auto`, `Velocidad`, `Amplitud`. **Visual y Cámaras**: `Calidad Avatar y Espejo`, `AudioLink` + `Intensidad` + `Probar AudioLink` (prueba 128 BPM en menú), `Visible en 1ª persona`, `Ocultar cabeza 1ªP (Cam2)`, `Mostrar en menú`, `Brillo shader Toon`, `Bloom Beat Saber`. **Camera2 nativo**: Respeta `Visible Objects → Avatar` (`Hidden` / `Visible` / `ForceVisibleInFP` para Facecam) por cámara en tiempo real.

</details>

### Dependencias, Créditos y Transparencia IA
- **Requeridas:** Beat Saber `1.40.8` / `1.47.0`, **[BSIPA](https://github.com/bsmg/BeatSaber-IPA-Reloaded)**, **[SiraUtil](https://github.com/Auros/SiraUtil)**, **[BSML](https://github.com/monkeymanboy/BeatSaberMarkupLanguage)**, **Newtonsoft.Json**. **Opcionales:** **[Camera2](https://github.com/kinsi55/BeatSaber_Camera2)**, **[CustomAvatars](https://github.com/nicoco007/BeatSaberCustomAvatars)**, **[AssetBundleLoadingTools](https://github.com/legoandmars/AssetBundleLoadingTools)**.
- **Dirección y pruebas VR:** **Vortex (`Vortex85190`)** | **Desarrollo asistido por IA:** **Google Antigravity** (**Gemini / Google DeepMind**) | **Licencia:** No comercial (uso y streaming gratuitos; prohibida la venta o paywall — [LICENSE](LICENSE)).

[↑ Volver al selector de idioma](#top)

---

<a id="lang-ko"></a>
## 🇰🇷 한국어 — 초보자 가이드 및 전체 설정 안내

**모든 VRChat 휴머노이드 아바타**(애니메이션/Booth, 인간형, 퍼리, 드래곤, 날개 달린 천사/악마, 사이버)를 풀트래킹 없이 **Beat Saber `1.40.8` 및 `1.47.0` (Unity 6 / URP)**에서 바로 사용할 수 있습니다.

### 1단계 — 모드 설치 (1분)
1. **BSManager**(`1.40.8`)에서 **BSIPA** (`>= 4.3.0`), **SiraUtil** (`>= 3.1.0`), **BSML** (`>= 1.11.0`)을 설치합니다 *(선택: **Camera2**)*.
2. [**Releases**](https://github.com/Vortex85190/BeatSaberAvatarVRC-BeatSaber-1.40.8/releases/latest)에서 **`VRC2BeatSaber-1.2.4-bs1.40.8.zip`**을 다운로드해 **BSManager 창에 드래그 앤 드롭**하세요.

### 2단계 — Unity에서 아바타 내보내기 (3분)
1. **`VRC2BeatSaber-UnityExporter-1.2.4.zip`**을 다운로드하고 압축을 풉니다.
2. **Unity `2022.3.22f1`**에서 **`Window` → `Package Manager` → `+` → `Add package from disk...`** → `com.vrc2beatsaber.exporter/package.json`을 선택합니다.
3. **`Tools` → `VRC to Beat Saber Optimizer`**에서 아바타 드래그 → **Analyze** → `<Beat Saber>\VrcAvatars\`로 `.vrcbs`를 내보냅니다 *(원본 프로젝트는 절대 수정되지 않습니다)*.

### 3단계 — 게임 내 설정 및 모든 기능 설명
Beat Saber 실행 → 왼쪽 메뉴 **Mods → `VRC Avatar`** *(한국어 자동 감지・오른쪽 3D 거울 표시)*.

<details>
<summary><b>4개 탭 전체 설정 항목 및 조절 방법 보기</b></summary>

- **탭 1 — `아바타`**: `VRC2BeatSaber 활성화`, `언어 (Language)`, `VR 헤드셋에서 표시` (VR 시야에서만 숨기고 Camera2/3D 거울은 유지), `CustomAvatars 자동 끄기`, `아바타 (.vrcbs)`, `꼬리 있는 아바타` / `날개 있는 아바타` *(자동 감지; 없는 아바타는 탭 4의 해당 설정을 자동 숨김)*, `목록 새로고침`, `3D 거울 (메뉴)`.
- **탭 2 — `보정`**: 먼저 **`T포즈 자동 보정 (4초)`**를 누르고 4초 동안 양팔을 벌리고 서세요 (`초기화`로 리셋 가능). `보정 모드` (`Auto`/`Manuel`), `전체 키 배율`, `팔 길이 배율` *(팔 굵기를 두껍게 하지 않고 길이만 조절)*, `바닥 높이`, `몸통 앞/뒤`, `다리 걷기 애니메이션`, `팔 길이 자동 조절` *(팔이 굵어지지 않고 축 방향으로만 연장)*, `손바닥 세이버 정렬`, `세이버 손 쥐기`, `손가락 쥐기 강도`, `손 앞/뒤・위/아래・좌/우`, `손목 Roll/Pitch`.
- **탭 3 — `음성・표정`**: `마이크 립싱크`, `마이크`, `마이크 감도`, `노이즈 게이트` *(조용할 때 게이지가 안 움직이도록 조절)*, `마이크 새로고침`, `자동 눈 깜빡임`.
- **탭 4 — `물리・그래픽`**: `전신 PhysBones`, `강도`, `중력`, `콜라이더`. **꼬리** *(꼬리 ON 시 표시)*: `바닥 충돌`, `높이`, `방향`, `자동 흔들기`, `속도`, `좌/우・위/아래 폭`. **날개** *(날개 ON 시 표시)*: `펼침`, `높이`, `자동 날갯짓`, `속도`, `폭`. **그래픽・카메라**: `아바타・거울 품질`, `AudioLink` + `강도` + `AudioLink 테스트` (메뉴 128 BPM 테스트), `1인칭 몸 표시`, `1인칭 머리 숨김 (Cam2 표시)`, `메뉴에서 표시`, `툰 셰이더 밝기`, `Beat Saber 블룸`. **Camera2 네이티브 연동**: 각 카메라의 `Visible Objects → Avatar` (`Hidden` / `Visible` / `ForceVisibleInFP` 페이스캠) 설정을 실시간으로 따릅니다.

</details>

### 의존성, 크레딧 및 AI 고지
- **필수:** Beat Saber `1.40.8` / `1.47.0`, **[BSIPA](https://github.com/bsmg/BeatSaber-IPA-Reloaded)**, **[SiraUtil](https://github.com/Auros/SiraUtil)**, **[BSML](https://github.com/monkeymanboy/BeatSaberMarkupLanguage)**, **Newtonsoft.Json**. **선택:** **[Camera2](https://github.com/kinsi55/BeatSaber_Camera2)**, **[CustomAvatars](https://github.com/nicoco007/BeatSaberCustomAvatars)**, **[AssetBundleLoadingTools](https://github.com/legoandmars/AssetBundleLoadingTools)**.
- **기획 및 VR 테스트:** **Vortex (`Vortex85190`)** | **AI 지원 개발:** **Google Antigravity** (**Gemini / Google DeepMind**) | **라이선스:** 비상업적 라이선스 (무료 사용 및 방송 허용 / 판매・유료 배포 금지 — [LICENSE](LICENSE)).

[↑ 언어 선택으로 돌아가기](#top)
