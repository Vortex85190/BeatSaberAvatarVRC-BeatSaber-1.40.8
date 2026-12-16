<a id="top"></a>

# BeatSaberAvatarVRC->BeatSaber 1.40.8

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
## 🇬🇧 English — Beginner Step-by-Step Guide

Bring **any VRChat avatar** (anime / Booth, human, furry, dragon, angel / demon with wings, cyber) into **Beat Saber 1.40.8** with full-body VRChat PhysBones, wing & tail controls, AudioLink, Mic LipSync, and high VR FPS — **even if you have never modded or used Unity before**.

### What You Need Before Starting
- **Beat Saber `1.40.8`** (managed with **[BSManager](https://github.com/Zagrios/bs-manager)** — recommended).
- **Unity `2022.3.22f1`** (the exact Unity version used by VRChat Creator Companion and Beat Saber 1.40.8) + your VRChat avatar project.
- *(No Full-Body Tracking needed — works with just your VR headset + 2 controllers!)*

---

### Step 1 — Install the Mod in Beat Saber (1 minute)
1. Open **BSManager** and select your **Beat Saber `1.40.8`** instance.
2. Go to the **Mods** tab in BSManager and make sure these 3 required mods are installed:
   - **BSIPA** (`>= 4.3.0`)
   - **SiraUtil** (`>= 3.1.0`)
   - **BeatSaberMarkupLanguage (BSML)** (`>= 1.11.0`)
   - *(Optional recommended: **Camera2** if you stream/record in 3rd person!)*
3. Go to [**Releases (Latest)**](https://github.com/Vortex85190/BeatSaberAvatarVRC-BeatSaber-1.40.8/releases/latest) and download **`VRC2BeatSaber-1.2.1-bs1.40.8.zip`**.
4. **Drag & drop the `.zip` file directly onto BSManager!**
   - BSManager automatically extracts `Plugins/VRC2BeatSaber.dll` into the right folder. *(No manual copying needed!)*

---

### Step 2 — Export Your VRChat Avatar from Unity (3 minutes)
> **Safe & non-destructive:** The exporter makes a temporary copy during export and **never modifies** your original VRChat avatar or project.

1. From [**Releases (Latest)**](https://github.com/Vortex85190/BeatSaberAvatarVRC-BeatSaber-1.40.8/releases/latest), download **`VRC2BeatSaber-UnityExporter-1.2.1.zip`** and **unzip it** somewhere on your PC (e.g., `Documents\VRC2BeatSaber\`).
2. Open your VRChat avatar project in **Unity `2022.3.22f1`** and open the scene containing your avatar.
3. In the top menu bar, click **`Window` → `Package Manager`**.
4. Click the **`+`** button (top-left of Package Manager) → **`Add package from disk...`**.
5. Browse into the unzipped `com.vrc2beatsaber.exporter` folder and select **`package.json`**, then click **Open**.
6. Wait a few seconds for Unity to compile. A new menu appears in Unity's top bar: click **`Tools` → `VRC to Beat Saber Optimizer`**.
7. Drag your avatar's root object from the Unity **Hierarchy** into the **Avatar VRChat** field and click **Analyze**.
   - Works even if VRChat SDK is not installed (recovers `VRCPhysBone` chains automatically from `.unity`/`.prefab` YAML!).
8. Go to the **Export** tab, pick your Beat Saber folder's **`VrcAvatars`** directory (example: `...\Beat Saber\VrcAvatars\`), and click **Export `.vrcbs`**.

---

### Step 3 — Select & Calibrate Your Avatar in Beat Saber (30 seconds)
1. Launch **Beat Saber `1.40.8`** in VR.
2. In the Main Menu, look at the **left panel → Mods → click `VRC Avatar`**.
   - *(The menu automatically appears in your Beat Saber / system language! You can also change language anytime in Tab 1.)*
3. In **Tab 1 (`Avatars`)**:
   - Turn ON **`Enable VRC2BeatSaber`**.
   - Select your exported avatar in **`Avatar (.vrcbs)`** (click **Reload List** if needed).
   - You will immediately see yourself in the **3D Mirror** on the right!
4. In **Tab 2 (`Calibration`)**:
   - Click **`Calibrate T-Pose (4s)`**.
   - During the 4-second countdown, **stand straight with both arms stretched wide out to your sides (T-Pose)** and your head centered between your arms.
   - Done! Your height, arm length, and floor level are automatically calibrated, and **Dynamic Arm Reach** keeps your hands glued to the sabers.
5. *(Optional)* Open **Tab 3 (`Voice & Face`)** for Mic LipSync, and **Tab 4 (`PhysBones & Visual`)** to tune **PhysBones**, **Tail position & auto-wag**, **Wings spread / height / auto-flap**, **AudioLink** (use **`Test AudioLink (Menu)`** to preview neon lights right in the 3D Mirror!), and **Quality (`Basse` / `Moyenne` / `Haute` / `Ultra`)**.

---

### Troubleshooting (FAQ)
- **My avatar isn't in the list:** Make sure the `.vrcbs` file is inside `<Your Beat Saber 1.40.8>\VrcAvatars\` and click **Reload List**.
- **My head/hair blocks my VR view:** In Tab 4, make sure **`Hide Head 1st Person (Cam2 OK)`** is enabled (removes head triangles in VR while keeping the full head in Camera2 & the 3D Mirror).
- **CustomAvatars conflicts with my avatar:** Leave **`Auto-disable CustomAvatars`** ON in Tab 1 — switching between the two mods happens automatically.
- **AudioLink doesn't glow much:** In Tab 4, enable **AudioLink**, raise **AudioLink Intensity** (`1.5–2.5`), and test with **`Test AudioLink (Menu)`** in front of the 3D Mirror.

### Dependencies & Credits
- **Required Mods:** Beat Saber `1.40.8`, **[BSIPA](https://github.com/bsmg/BeatSaber-IPA-Reloaded)** (`^4.3.0`), **[SiraUtil](https://github.com/Auros/SiraUtil)** (`^3.1.0`), **[BSML](https://github.com/monkeymanboy/BeatSaberMarkupLanguage)** (`^1.11.0`), **Newtonsoft.Json** (bundled).
- **Optional Integrations *(zero hard dependency)*:** **[Camera2](https://github.com/kinsi55/BeatSaber_Camera2)**, **[CustomAvatars](https://github.com/nicoco007/BeatSaberCustomAvatars)**, **[AssetBundleLoadingTools](https://github.com/legoandmars/AssetBundleLoadingTools)**.
- **Ecosystem Compatibility:** Unity `2022.3.22f1`, `.NET Framework 4.7.2`, VRChat SDK3 / PhysBones, Poiyomi / lilToon / MToon / UTS2, AudioLink (no SDK DLL required).
- **Project Direction, Design & VR Testing:** **Vortex (`Vortex85190`)**
- **AI-Assisted Development:** Co-designed, implemented, and tested with **Google Antigravity** (powered by **Gemini / Google DeepMind**).
- **Community Credits:** **BSMG**, **VRChat**, **AudioLink**, and **Poiyomi / lilToon**.
- **License:** MIT — see [LICENSE](LICENSE).

[↑ Back to Language Selector](#top)

---

<a id="lang-fr"></a>
## 🇫🇷 Français — Guide Débutant Étape par Étape

Importe **n'importe quel avatar VRChat** (anime / Booth, humain, furry, dragon, ange / démon avec ailes, cyber / robot) dans **Beat Saber 1.40.8** avec les PhysBones corps entier, le contrôle des ailes et de la queue, l'AudioLink, le LipSync micro et un maximum de FPS en VR — **même si tu débutes totalement sur Unity ou les mods Beat Saber**.

### Ce qu'il te faut avant de commencer
- **Beat Saber `1.40.8`** (idéalement géré avec **[BSManager](https://github.com/Zagrios/bs-manager)**).
- **Unity `2022.3.22f1`** (la même version qu'utilisent VRChat Creator Companion et Beat Saber 1.40.8) + ton projet Unity contenant ton avatar VRChat.
- *(Aucun Full-Body Tracking requis : ton casque VR + tes 2 manettes suffisent !)*

---

### Étape 1 — Installer le mod dans Beat Saber (1 minute)
1. Ouvre **BSManager** et sélectionne ton instance **Beat Saber `1.40.8`**.
2. Va dans l'onglet **Mods** de BSManager et vérifie que ces 3 mods requis sont installés :
   - **BSIPA** (`>= 4.3.0`)
   - **SiraUtil** (`>= 3.1.0`)
   - **BeatSaberMarkupLanguage (BSML)** (`>= 1.11.0`)
   - *(Optionnel recommandé : **Camera2** si tu filmes ou streames en 3ème personne !)*
3. Va dans [**Releases (Dernière version)**](https://github.com/Vortex85190/BeatSaberAvatarVRC-BeatSaber-1.40.8/releases/latest) et télécharge **`VRC2BeatSaber-1.2.1-bs1.40.8.zip`**.
4. **Glisse-dépose directement le fichier `.zip` sur la fenêtre de BSManager !**
   - BSManager installe automatiquement `Plugins/VRC2BeatSaber.dll` au bon endroit. *(Aucune copie manuelle à faire !)*

---

### Étape 2 — Exporter ton avatar VRChat depuis Unity (3 minutes)
> **100% sûr :** L'exporteur travaille sur une copie temporaire et **ne modifie jamais** ton avatar VRChat ni ton projet d'origine.

1. Depuis [**Releases (Dernière version)**](https://github.com/Vortex85190/BeatSaberAvatarVRC-BeatSaber-1.40.8/releases/latest), télécharge **`VRC2BeatSaber-UnityExporter-1.2.1.zip`** et **décompresse-le** dans un dossier de ton PC (ex. `Documents\VRC2BeatSaber\`).
2. Ouvre ton projet d'avatar VRChat dans **Unity `2022.3.22f1`** puis ouvre la scène où se trouve ton avatar.
3. Dans la barre en haut d'Unity, clique sur **`Window` → `Package Manager`**.
4. Clique sur le bouton **`+`** (en haut à gauche du Package Manager) → **`Add package from disk...`**.
5. Ouvre le dossier décompressé `com.vrc2beatsaber.exporter`, sélectionne **`package.json`**, puis clique sur **Ouvrir**.
6. Attends quelques secondes la compilation. Un nouveau menu apparaît en haut d'Unity : clique sur **`Tools` → `VRC to Beat Saber Optimizer`**.
7. Glisse ton avatar depuis la **Hierarchy** d'Unity dans le champ **Avatar VRChat**, puis clique sur **Analyser l'avatar**.
   - Fonctionne même si le VRChat SDK n'est pas installé dans le projet (les `VRCPhysBone` sont récupérés automatiquement depuis les fichiers `.unity`/`.prefab` !).
8. Va dans l'onglet **Export Beat Saber**, choisis le dossier **`VrcAvatars`** de ton Beat Saber (ex. `...\Beat Saber\VrcAvatars\`), puis clique sur **Optimiser & Exporter (.vrcbs)**.

---

### Étape 3 — Charger et calibrer ton avatar dans Beat Saber (30 secondes)
1. Lance **Beat Saber `1.40.8`** en VR.
2. Dans le menu principal, regarde le **panneau de gauche → Mods → clique sur `VRC Avatar`**.
   - *(Le mod se met automatiquement dans la langue de ton jeu / Windows ! Tu peux aussi changer la langue en direct dans l'onglet 1.)*
3. Dans **l'onglet 1 (`Avatars`)** :
   - Active **`Activer VRC2BeatSaber`**.
   - Choisis ton avatar dans **`Avatar (.vrcbs)`** (clique sur **Recharger la liste** si besoin).
   - Tu te vois immédiatement en entier dans le **Miroir 3D** à droite !
4. Dans **l'onglet 2 (`Calibration`)** :
   - Clique sur **`Calibrer T-Pose (4s)`**.
   - Pendant les 4 secondes, **tiens-toi droit, bras bien écartés sur les côtés (en T)** avec la tête au milieu des bras.
   - C'est prêt ! Ta taille, la longueur de tes bras et le niveau du sol sont réglés automatiquement, et **`Bras adaptatifs`** garde tes mains collées aux sabres.
5. *(Optionnel)* Ouvre **l'onglet 3 (`Voix & Visage`)** pour le LipSync micro, et **l'onglet 4 (`PhysBones & Visuel`)** pour régler les **PhysBones**, la **Queue** (position + ondulation auto + collision sol), les **Ailes** (ouverture/repli, hauteur, battement auto), l'**AudioLink** (avec le bouton **`Test AudioLink (Menu)`** pour tester les néons dans le miroir 3D !) et la **Qualité**.

---

### Dépannage rapide (FAQ)
- **Mon avatar n'apparaît pas dans la liste :** Vérifie que ton `.vrcbs` est bien dans `<Ton Beat Saber 1.40.8>\VrcAvatars\` puis clique sur **Recharger la liste**.
- **Je vois l'intérieur de ma tête en VR :** Vérifie que **`Masquer tête 1ère pers. (Camera2)`** est activé dans l'onglet 4 (masque la tête en VR mais la garde complète sur Camera2 et le Miroir 3D).
- **J'ai déjà CustomAvatars installé :** Laisse **`Auto-désactiver CustomAvatars`** activé dans l'onglet 1, les deux mods se désactivent mutuellement sans conflit.
- **L'AudioLink est trop discret :** Dans l'onglet 4, active **AudioLink**, monte **Intensité AudioLink** (`1.5–2.5`) et clique sur **`Test AudioLink (Menu)`** devant le Miroir 3D.

### Dépendances & Crédits
- **Mods requis :** Beat Saber `1.40.8`, **[BSIPA](https://github.com/bsmg/BeatSaber-IPA-Reloaded)** (`^4.3.0`), **[SiraUtil](https://github.com/Auros/SiraUtil)** (`^3.1.0`), **[BSML](https://github.com/monkeymanboy/BeatSaberMarkupLanguage)** (`^1.11.0`), **Newtonsoft.Json** (inclus).
- **Intégrations optionnelles *(zéro dépendance dure)* :** **[Camera2](https://github.com/kinsi55/BeatSaber_Camera2)**, **[CustomAvatars](https://github.com/nicoco007/BeatSaberCustomAvatars)**, **[AssetBundleLoadingTools](https://github.com/legoandmars/AssetBundleLoadingTools)**.
- **Écosystème :** Unity `2022.3.22f1`, `.NET Framework 4.7.2`, VRChat SDK3 / PhysBones, Poiyomi / lilToon / MToon / UTS2, AudioLink (aucune DLL SDK requise).
- **Direction, design & tests VR :** **Vortex (`Vortex85190`)**
- **Développement assisté par IA :** Co-conçu, implémenté et testé avec **Google Antigravity** (propulsé par **Gemini / Google DeepMind**).
- **Communauté :** **BSMG**, **VRChat**, **AudioLink**, **Poiyomi / lilToon**.
- **Licence :** MIT — voir [LICENSE](LICENSE).

[↑ Retour au choix de la langue](#top)

---

<a id="lang-ja"></a>
## 🇯🇵 日本語 — 初心者向けステップバイステップガイド

**あらゆる VRChat ヒューマノイドアバター**（アニメ・Booth・人型・ケモノ・ドラゴン・翼のある天使/悪魔・サイバー）を、**フルトラ (FBT) 不要・高 VR FPS** で **Beat Saber 1.40.8** に導入できます。

### ステップ 1 — Beat Saber へ Mod を導入 (1分)
1. **BSManager** で **Beat Saber `1.40.8`** を開き、必須 Mod 3 つ（**BSIPA** `>= 4.3.0`、**SiraUtil** `>= 3.1.0`、**BSML** `>= 1.11.0`）を導入します（3人称撮影には **Camera2** 推奨）。
2. [**Releases (最新版)**](https://github.com/Vortex85190/BeatSaberAvatarVRC-BeatSaber-1.40.8/releases/latest) から **`VRC2BeatSaber-1.2.1-bs1.40.8.zip`** をダウンロードします。
3. **ダウンロードした `.zip` を BSManager にそのままドラッグ＆ドロップ！**（自動で `Plugins/VRC2BeatSaber.dll` に配置されます）

### ステップ 2 — Unity からアバターを書き出し (3分)
> 元の VRChat プロジェクトは一切変更しません（一時コピーで非破壊出力）。

1. [**Releases**](https://github.com/Vortex85190/BeatSaberAvatarVRC-BeatSaber-1.40.8/releases/latest) から **`VRC2BeatSaber-UnityExporter-1.2.1.zip`** をダウンロードして解凍します。
2. **Unity `2022.3.22f1`** でアバターのプロジェクトを開きます。
3. 上部メニュー **`Window` → `Package Manager` → 左上 `+` → `Add package from disk...`** を選び、解凍フォルダ内の `com.vrc2beatsaber.exporter/package.json` を開きます。
4. **`Tools` → `VRC to Beat Saber Optimizer`** を開き、Hierarchy からアバターをドラッグ → **Analyze** → **Export** で `<Beat Saber>\VrcAvatars\` に `.vrcbs` を書き出します。

### ステップ 3 — Beat Saber 内で選択＆4秒キャリブレーション
1. Beat Saber を起動し、左メニュー **Mods → `VRC Avatar`** を開きます（自動で日本語表示になります）。
2. **アバター** タブで有効化し、書き出した `.vrcbs` を選択すると右の **3Dミラー** に表示されます。
3. **調整** タブで **`Tポーズ自動調整 (4秒)`** を押し、4秒間まっすぐ立って両腕を横に広げます → 身長・腕の長さ・床高さが自動調整されます！
4. **物理・映像** タブで **PhysBones**、**尻尾**、**翼（開き・高さ・自動羽ばたき）**、**AudioLink（メニュー内 128 BPM テスト可）**、**品質** を自由に調整できます。

### 依存関係・クレジット & AI 開示
- **必須：** Beat Saber `1.40.8`, **[BSIPA](https://github.com/bsmg/BeatSaber-IPA-Reloaded)**, **[SiraUtil](https://github.com/Auros/SiraUtil)**, **[BSML](https://github.com/monkeymanboy/BeatSaberMarkupLanguage)**, **Newtonsoft.Json**。**任意：** **[Camera2](https://github.com/kinsi55/BeatSaber_Camera2)**, **[CustomAvatars](https://github.com/nicoco007/BeatSaberCustomAvatars)**, **[AssetBundleLoadingTools](https://github.com/legoandmars/AssetBundleLoadingTools)**。
- **企画・ディレクション・VR テスト：** **Vortex (`Vortex85190`)** | **AI 開発支援：** **Google Antigravity** (**Gemini / Google DeepMind**) | **ライセンス：** MIT ([LICENSE](LICENSE))。

[↑ 言語選択に戻る](#top)

---

<a id="lang-de"></a>
## 🇩🇪 Deutsch — Schritt-für-Schritt-Anleitung für Einsteiger

Nutze **jeden VRChat-Humanoid-Avatar** (Anime/Booth, Mensch, Furry, Drache, Engel/Dämon mit Flügeln, Cyber) direkt in **Beat Saber 1.40.8** — ohne Full-Body-Tracking.

### Schritt 1 — Mod in Beat Saber installieren (1 Minute)
1. Installiere in **BSManager** für **Beat Saber `1.40.8`**: **BSIPA** (`>= 4.3.0`), **SiraUtil** (`>= 3.1.0`) und **BSML** (`>= 1.11.0`) *(optional: **Camera2**)*.
2. Lade **`VRC2BeatSaber-1.2.1-bs1.40.8.zip`** aus [**Releases**](https://github.com/Vortex85190/BeatSaberAvatarVRC-BeatSaber-1.40.8/releases/latest) herunter und **ziehe die `.zip` direkt auf BSManager** *(installiert `Plugins/VRC2BeatSaber.dll` automatisch)*.

### Schritt 2 — Avatar aus Unity exportieren (3 Minuten)
1. Lade **`VRC2BeatSaber-UnityExporter-1.2.1.zip`** herunter und entpacke es.
2. Öffne dein Avatar-Projekt in **Unity `2022.3.22f1`** → **`Window` → `Package Manager` → `+` → `Add package from disk...`** → wähle `com.vrc2beatsaber.exporter/package.json`.
3. Öffne **`Tools` → `VRC to Beat Saber Optimizer`**, ziehe deinen Avatar hinein → **Analyze** → exportiere `.vrcbs` in `<Beat Saber>\VrcAvatars\` *(dein Originalprojekt wird nie verändert)*.

### Schritt 3 — Im Spiel auswählen & kalibrieren
1. Starte Beat Saber → links **Mods → `VRC Avatar`** *(erkennt Deutsch automatisch)*.
2. Wähle deinen Avatar im Tab **Avatare** → öffne Tab **Kalibrierung** → drücke **`T-Pose kalibrieren (4s)`** und breite 4 Sekunden lang beide Arme aus. Fertig!
3. Im Tab **PhysBones & Grafik** findest du **PhysBones**, **Schweif**, **Flügel (Öffnung/Höhe/Flügelschlag)**, **AudioLink (inkl. Menü-Test)** und **Qualitäts-Presets**.

### Abhängigkeiten, Credits & KI-Hinweis
- **Erforderlich:** Beat Saber `1.40.8`, **[BSIPA](https://github.com/bsmg/BeatSaber-IPA-Reloaded)**, **[SiraUtil](https://github.com/Auros/SiraUtil)**, **[BSML](https://github.com/monkeymanboy/BeatSaberMarkupLanguage)**, **Newtonsoft.Json**. **Optional:** **[Camera2](https://github.com/kinsi55/BeatSaber_Camera2)**, **[CustomAvatars](https://github.com/nicoco007/BeatSaberCustomAvatars)**, **[AssetBundleLoadingTools](https://github.com/legoandmars/AssetBundleLoadingTools)**.
- **Leitung & VR-Tests:** **Vortex (`Vortex85190`)** | **KI-Entwicklung:** **Google Antigravity** (**Gemini / Google DeepMind**) | **Lizenz:** MIT ([LICENSE](LICENSE)).

[↑ Zurück zur Sprachauswahl](#top)

---

<a id="lang-es"></a>
## 🇪🇸 Español — Guía Paso a Paso para Principiantes

Usa **cualquier avatar VRChat Humanoid** (anime/Booth, humano, furry, dragón, ángel/demonio con alas, cyber) en **Beat Saber 1.40.8** — sin Full-Body Tracking.

### Paso 1 — Instalar el Mod en Beat Saber (1 minuto)
1. En **BSManager** (`1.40.8`), instala **BSIPA** (`>= 4.3.0`), **SiraUtil** (`>= 3.1.0`) y **BSML** (`>= 1.11.0`) *(opcional: **Camera2**)*.
2. Descarga **`VRC2BeatSaber-1.2.1-bs1.40.8.zip`** desde [**Releases**](https://github.com/Vortex85190/BeatSaberAvatarVRC-BeatSaber-1.40.8/releases/latest) y **arrastra el `.zip` directamente sobre BSManager** *(instala `Plugins/VRC2BeatSaber.dll` automáticamente)*.

### Paso 2 — Exportar tu avatar desde Unity (3 minutos)
1. Descarga y descomprime **`VRC2BeatSaber-UnityExporter-1.2.1.zip`**.
2. Abre tu proyecto en **Unity `2022.3.22f1`** → **`Window` → `Package Manager` → `+` → `Add package from disk...`** → elige `com.vrc2beatsaber.exporter/package.json`.
3. Abre **`Tools` → `VRC to Beat Saber Optimizer`**, arrastra tu avatar → **Analyze** → exporta `.vrcbs` en `<Beat Saber>\VrcAvatars\` *(nunca modifica tu proyecto original)*.

### Paso 3 — Cargar y calibrar en Beat Saber
1. Abre Beat Saber → menú izquierdo **Mods → `VRC Avatar`** *(detecta español automáticamente)*.
2. Selecciona tu avatar en **Avatares** → ve a **Calibración** → pulsa **`Calibrar T-Pose (4s)`** y extiende ambos brazos durante 4 segundos. ¡Listo!
3. En **PhysBones & Visual** puedes ajustar **PhysBones**, **Cola**, **Alas (apertura, altura y aleteo automático)**, **AudioLink (con prueba en el menú)** y **Calidad**.

### Dependencias, Créditos y Transparencia IA
- **Requeridas:** Beat Saber `1.40.8`, **[BSIPA](https://github.com/bsmg/BeatSaber-IPA-Reloaded)**, **[SiraUtil](https://github.com/Auros/SiraUtil)**, **[BSML](https://github.com/monkeymanboy/BeatSaberMarkupLanguage)**, **Newtonsoft.Json**. **Opcionales:** **[Camera2](https://github.com/kinsi55/BeatSaber_Camera2)**, **[CustomAvatars](https://github.com/nicoco007/BeatSaberCustomAvatars)**, **[AssetBundleLoadingTools](https://github.com/legoandmars/AssetBundleLoadingTools)**.
- **Dirección y pruebas VR:** **Vortex (`Vortex85190`)** | **Desarrollo asistido por IA:** **Google Antigravity** (**Gemini / Google DeepMind**) | **Licencia:** MIT ([LICENSE](LICENSE)).

[↑ Volver al selector de idioma](#top)

---

<a id="lang-ko"></a>
## 🇰🇷 한국어 — 초보자용 단계별 가이드

**모든 VRChat 휴머노이드 아바타**(애니메이션/Booth, 인간형, 퍼리, 드래곤, 날개 달린 천사/악마, 사이버)를 풀트래킹 없이 **Beat Saber 1.40.8**에서 바로 사용할 수 있습니다.

### 1단계 — Beat Saber 모드 설치 (1분)
1. **BSManager**(`1.40.8`)에서 **BSIPA** (`>= 4.3.0`), **SiraUtil** (`>= 3.1.0`), **BSML** (`>= 1.11.0`)을 설치합니다 *(선택: **Camera2**)*.
2. [**Releases**](https://github.com/Vortex85190/BeatSaberAvatarVRC-BeatSaber-1.40.8/releases/latest)에서 **`VRC2BeatSaber-1.2.1-bs1.40.8.zip`**을 다운로드한 뒤 **BSManager 창에 그대로 드래그 앤 드롭**하세요 (`Plugins/VRC2BeatSaber.dll` 자동 설치).

### 2단계 — Unity에서 아바타 내보내기 (3분)
1. **`VRC2BeatSaber-UnityExporter-1.2.1.zip`**을 다운로드하고 압축을 풉니다.
2. **Unity `2022.3.22f1`**에서 아바타 프로젝트를 열고 **`Window` → `Package Manager` → `+` → `Add package from disk...`** → `com.vrc2beatsaber.exporter/package.json`을 선택합니다.
3. **`Tools` → `VRC to Beat Saber Optimizer`**에서 아바타를 드래그 → **Analyze** → `<Beat Saber>\VrcAvatars\` 폴더에 `.vrcbs`로 내보냅니다 *(원본 프로젝트는 절대 수정되지 않습니다)*.

### 3단계 — 게임 내 적용 및 4초 T포즈 보정
1. Beat Saber 실행 → 왼쪽 메뉴 **Mods → `VRC Avatar`** 열기 *(한국어 자동 감지)*.
2. **아바타** 탭에서 아바타를 선택하고 **보정** 탭에서 **`T포즈 자동 보정 (4초)`**를 누른 뒤 4초 동안 양팔을 옆으로 벌리고 서면 완료!
3. **물리・그래픽** 탭에서 **PhysBones**, **꼬리**, **날개 (펼침/높이/자동 날갯짓)**, **AudioLink (메뉴 테스트 포함)**, **품질**을 조절할 수 있습니다.

### 의존성, 크레딧 및 AI 고지
- **필수:** Beat Saber `1.40.8`, **[BSIPA](https://github.com/bsmg/BeatSaber-IPA-Reloaded)**, **[SiraUtil](https://github.com/Auros/SiraUtil)**, **[BSML](https://github.com/monkeymanboy/BeatSaberMarkupLanguage)**, **Newtonsoft.Json**. **선택:** **[Camera2](https://github.com/kinsi55/BeatSaber_Camera2)**, **[CustomAvatars](https://github.com/nicoco007/BeatSaberCustomAvatars)**, **[AssetBundleLoadingTools](https://github.com/legoandmars/AssetBundleLoadingTools)**.
- **기획 및 VR 테스트:** **Vortex (`Vortex85190`)** | **AI 지원 개발:** **Google Antigravity** (**Gemini / Google DeepMind**) | **라이선스:** MIT ([LICENSE](LICENSE)).

[↑ 언어 선택으로 돌아가기](#top)
