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

<sub>The in-game Beat Saber mod automatically adapts to your Beat Saber / system language (EN, FR, JA, DE, ES, KO) with a live language selector in the menu.</sub>

</div>

---

<a id="lang-en"></a>
## 🇬🇧 English

**Unity Exporter Plugin + Beat Saber 1.40.8 Mod** to bring **ANY VRChat Humanoid avatar** (anime / Booth, human, furry, dragon, angel / demon with wings, robot / cyber, plantigrade or digitigrade — full-body VRChat PhysBones, Poiyomi / lilToon / MToon / Standard shaders, AudioLink, and Mic LipSync) directly into **Beat Saber 1.40.8** — with high VR FPS and **zero Full-Body Tracking required**.

> Built specifically for solo Beat Saber gameplay: faithful VRChat physics, shaders, AudioLink, and 1st/3rd-person comfort, with inter-avatar VRChat interactions (grabbing, posing, contacts) stripped for maximum VR performance.

### Features
- **Unity 2022.3.22f1 UPM Exporter (`UnityPlugin/com.vrc2beatsaber.exporter`)**
  - Non-destructive export (clones your avatar to a temp folder, never touches your original VRChat project).
  - Extracts `VRCPhysBone` chains (all 9 `AnimationCurve`s, `Angle`/`Hinge`/`Polar` limits, `integrationType`, `VRCPhysBoneCollider`s) both live and via standalone YAML parsing (works even without VRCSDK installed).
  - Converts Poiyomi Toon/Pro, lilToon, MToon, UTS2, and Standard shaders to lightweight Single-Pass Instanced VR shaders (`VRCBS/BeatSaberToon` & `VRCBS/BeatSaberToonTransparent`) with HDR `half4` emission, Beat Saber bloom alpha, and AudioLink waves.
  - Smart clothing armature rebinding, static `VRCParentConstraint` baking, and single-file `.vrcbs` export.
- **Beat Saber 1.40.8 Mod (`BeatSaberMod/VRC2BeatSaber`)**
  - **Auto-localized UI**: automatically matches your Beat Saber / system language (`English`, `Français`, `日本語`, `Deutsch`, `Español`, `한국어`) with live switching in Tab 1.
  - **3-Point Procedural VR IK (No FBT)**: live `SaberManager` handle tracking, automatic 5-finger saber grip, `±55°` free head rotation, live dynamic arm reach stretch (hands stay glued to sabers), walk animation, and FPFC A-pose.
  - **Unified 4s T-Pose Calibration**: height + arm span + auto floor with individual left/right saber lost-tracking detection.
  - **True Headless 1st-Person + Camera2**: removes head/snout triangles in VR HMD & 1st-person PC while showing the complete avatar in Camera2 3rd-person & isolated 3D Mirror, plus `VisibleInVR` toggle.
  - **Full-Body 0-GC VRChat PhysBones + Wings & Tail Controls**: all 9 curves, `Simplified`/`Advanced` integration, `Angle`/`Hinge`/`Polar` limits, colliders (hair, skirts, capes, ribbons, ears, tails, wings), tail floor-slide collider, live tail pitch/yaw & auto-wag, plus **dedicated Wing controls** (fold/spread, height, automatic travelling-wave flapping speed & amplitude).
  - **Map-Reactive AudioLink**: 0-GC 64-bin FFT 4-band analyzer driving VRChat-style dark-to-HDR neon flashes, Beat Saber bloom halos, colored neon rim light, and a **128 BPM Menu Demo Test** + live VU meter (zero hard dependency on `AudioLink.dll`).
  - **Live Quality Presets (`Basse` / `Moyenne` / `Haute` / `Ultra`)**, **Mic LipSync & Auto Eye Blink**, **Isolated 3D Mirror**, **Rotating T-Pose Miniature Preview**, and **Bidirectional `CustomAvatars` Bridge**.

### Dependencies & Compatibility
| Type | Dependency | Version / Role |
|---|---|---|
| **Required** | **Beat Saber** | `1.40.8` (Unity `2022.3.22f1`) |
| **Required** | **[BSIPA](https://github.com/bsmg/BeatSaber-IPA-Reloaded)** | `^4.3.0` — Mod loader & config |
| **Required** | **[SiraUtil](https://github.com/Auros/SiraUtil)** | `^3.1.0` — Zenject DI & hooks |
| **Required** | **[BSML](https://github.com/monkeymanboy/BeatSaberMarkupLanguage)** | `^1.11.0` — 4-tab GUI & menu buttons |
| **Required** | **Newtonsoft.Json** | Bundled with Beat Saber / BSIPA |
| **Optional** | **[Camera2](https://github.com/kinsi55/BeatSaber_Camera2)** | Recommended for 3rd-person streaming with full head |
| **Optional** | **[CustomAvatars](https://github.com/nicoco007/BeatSaberCustomAvatars)** | Automatic bidirectional disable/restore bridge |
| **Optional** | **[AssetBundleLoadingTools](https://github.com/legoandmars/AssetBundleLoadingTools)** | Optional fallback shader repair |
| **Unity / Build** | **Unity `2022.3.22f1`** & **`.NET SDK (net472)`** | Exporting `.vrcbs` bundles & building `VRC2BeatSaber.dll` |
| **Ecosystem** | **VRChat SDK3 / PhysBones, Poiyomi, lilToon, AudioLink** | Supported via standalone converters (no SDK DLL required) |

### Quick Install (Precompiled — BSManager Drag & Drop)
1. **Beat Saber `1.40.8` Mod**:
   - Install **BSIPA**, **SiraUtil**, and **BSML** in BSManager.
   - Download **`VRC2BeatSaber-1.2.0-bs1.40.8.zip`** from [**Releases (Latest)**](https://github.com/Vortex85190/BeatSaberAvatarVRC-BeatSaber-1.40.8/releases/latest).
   - **Drag & drop the `.zip` directly onto BSManager** *(or extract it into your Beat Saber folder — it automatically places `VRC2BeatSaber.dll` inside `Plugins/`)*!
   - Place your `.vrcbs` avatars in `<Beat Saber>\VrcAvatars\` and open **`VRC Avatar`** in the left **Mods** menu.
2. **Unity Exporter (`2022.3.22f1`)**:
   - Download & unzip **`VRC2BeatSaber-UnityExporter-1.2.0.zip`** from [**Releases**](https://github.com/Vortex85190/BeatSaberAvatarVRC-BeatSaber-1.40.8/releases/latest).
   - In Unity: `Window` → `Package Manager` → `+` → `Add package from disk...` → select `com.vrc2beatsaber.exporter/package.json` → open `Tools` → `VRC to Beat Saber Optimizer` → export `.vrcbs` into `<Beat Saber>\VrcAvatars\`.
3. **Build from Source (Optional)**:
```powershell
dotnet build "BeatSaberMod\VRC2BeatSaber\VRC2BeatSaber.csproj" -c Release -p:BeatSaberDir="C:\Path\To\Beat Saber"
powershell -ExecutionPolicy Bypass -File ".\scripts\verify-all.ps1"
powershell -ExecutionPolicy Bypass -File ".\scripts\package-release.ps1"
```

### Credits & AI Disclosure
- **Project Direction, Concept, Design & VR Testing:** **Vortex (`Vortex85190`)**
- **AI-Assisted Development:** Developed and iterated with **Google Antigravity** (powered by **Gemini / Google DeepMind**) — covering C# mod architecture, Unity exporter & YAML parser, VR IK & PhysBones engine, HLSL shaders, AudioLink reactivity, BSML UI, SDD specs, and automated tests.
- **Community Credits:** **BSMG** (BSIPA, SiraUtil, BSML, Camera2, CustomAvatars, AssetBundleLoadingTools), **VRChat**, **AudioLink**, and **Poiyomi / lilToon**.
- **License:** MIT — see [LICENSE](LICENSE).

[↑ Back to Language Selector](#top)

---

<a id="lang-fr"></a>
## 🇫🇷 Français

**Plugin Unity + Mod Beat Saber 1.40.8** permettant d'importer **n'importe quel avatar VRChat Humanoid** (anime / Booth, humain, furry, dragon, ange / démon avec ailes, cyber / robot, plantigrade ou digitigrade — PhysBones corps entier, shaders Poiyomi / lilToon / MToon / Standard, AudioLink, LipSync micro) directement dans **Beat Saber 1.40.8**, avec un maximum de FPS en VR et **sans Full-Body Tracking**.

> Pensé pour le jeu solo Beat Saber : physique VRChat fidèle, shaders optimisés, AudioLink et confort 1ère/3ème personne, tout en supprimant les interactions inter-avatars (grab, pose, contacts) inutiles en solo.

### Fonctionnalités
- **Plugin Unity `2022.3.22f1` (`UnityPlugin/com.vrc2beatsaber.exporter`)**
  - Export 100% non destructif (clone temporaire, ne modifie jamais ton projet VRChat d'origine).
  - Récupère les `VRCPhysBone` (9 `AnimationCurve`, limites `Angle`/`Hinge`/`Polar`, `integrationType`, `VRCPhysBoneCollider`) en direct ou par lecture YAML autonome (même sans VRCSDK installé).
  - Convertit Poiyomi Toon/Pro, lilToon, MToon, UTS2 et Standard vers des shaders VR Single-Pass Instanced légers (`VRCBS/BeatSaberToon` & `VRCBS/BeatSaberToonTransparent`) avec émission HDR `half4`, bloom Beat Saber et vagues AudioLink.
  - Liaison intelligente des armatures de vêtements, baking des `VRCParentConstraint` et export en un seul fichier `.vrcbs`.
- **Mod Beat Saber `1.40.8` (`BeatSaberMod/VRC2BeatSaber`)**
  - **Interface multilingue automatique** : utilise automatiquement la langue du jeu Beat Saber / du système (`FR`, `EN`, `JA`, `DE`, `ES`, `KO`), modifiable en direct dans l'onglet 1.
  - **IK 3 points procédural (sans FBT)** : suivi direct des poignées `SaberManager`, prise sabre + fermeture auto des 5 doigts, rotation libre de la tête `±55°`, allongement dynamique des bras (mains toujours collées aux sabres), animation de marche et pose A en FPFC.
  - **Calibration T-Pose unifiée (4s)** : taille + envergure + niveau du sol automatique, avec détection de perte de tracking sabre gauche/droit.
  - **Vraie vue 1ère personne sans tête + Camera2** : supprime les triangles de la tête/museau dans le casque VR et la vue PC 1ère personne tout en gardant la tête complète dans Camera2 et le Miroir 3D isolé, + option `Visible dans le casque VR`.
  - **Moteur VRChat PhysBones corps entier (0-GC) + Ailes & Queue** : 9 courbes, intégration `Simplified`/`Advanced`, limites `Angle`/`Hinge`/`Polar`, colliders (cheveux, jupes, capes, rubans, oreilles, queue, ailes), collision sol de la queue, position + ondulation auto de la queue, et **paramètres dédiés aux ailes** (ouverture/repli, hauteur, battement automatique vitesse & amplitude).
  - **AudioLink réactif aux maps** : FFT 64 bandes (0-GC, sans dépendance `AudioLink.dll`) avec flashs néon HDR façon VRChat, halo Bloom, reflet néon coloré et bouton **`Test AudioLink (Menu)` 128 BPM** + VU-mètre en direct.
  - **Qualité réglable en direct (`Basse`/`Moyenne`/`Haute`/`Ultra`)**, **LipSync micro & clignement auto**, **Miroir 3D isolé**, **aperçu miniature T-Pose** et **pont bidirectionnel `CustomAvatars`**.

### Dépendances & Compatibilité
- **Requises :** Beat Saber `1.40.8`, **[BSIPA](https://github.com/bsmg/BeatSaber-IPA-Reloaded)** (`^4.3.0`), **[SiraUtil](https://github.com/Auros/SiraUtil)** (`^3.1.0`), **[BSML](https://github.com/monkeymanboy/BeatSaberMarkupLanguage)** (`^1.11.0`), **Newtonsoft.Json** (inclus).
- **Optionnelles (zéro dépendance dure) :** **[Camera2](https://github.com/kinsi55/BeatSaber_Camera2)** (recommandé), **[CustomAvatars](https://github.com/nicoco007/BeatSaberCustomAvatars)**, **[AssetBundleLoadingTools](https://github.com/legoandmars/AssetBundleLoadingTools)**.
- **Export / Build :** **Unity `2022.3.22f1`**, **.NET SDK (`net472`)**, compatibilité **VRChat SDK3 / PhysBones**, **Poiyomi / lilToon / MToon / UTS2**, **AudioLink** (aucune DLL SDK requise).

### Installation rapide (Précompilé — Glisser-déposer sur BSManager)
1. **Mod Beat Saber `1.40.8`** :
   - Installe **BSIPA**, **SiraUtil** et **BSML** dans BSManager.
   - Télécharge **`VRC2BeatSaber-1.2.0-bs1.40.8.zip`** dans [**Releases (Dernière version)**](https://github.com/Vortex85190/BeatSaberAvatarVRC-BeatSaber-1.40.8/releases/latest).
   - **Glisse-dépose directement le `.zip` sur BSManager** *(ou décompresse-le à la racine de Beat Saber : il installe automatiquement `VRC2BeatSaber.dll` dans `Plugins/`)* !
   - Place tes avatars `.vrcbs` dans `<Beat Saber>\VrcAvatars\` puis ouvre **`VRC Avatar`** dans le menu **Mods**.
2. **Plugin Unity (`2022.3.22f1`)** :
   - Télécharge et décompresse **`VRC2BeatSaber-UnityExporter-1.2.0.zip`** depuis [**Releases**](https://github.com/Vortex85190/BeatSaberAvatarVRC-BeatSaber-1.40.8/releases/latest).
   - Dans Unity : `Window` → `Package Manager` → `+` → `Add package from disk...` → `com.vrc2beatsaber.exporter/package.json` → `Tools` → `VRC to Beat Saber Optimizer` → exporte `.vrcbs` dans `<Beat Saber>\VrcAvatars\`.

### Crédits & Transparence IA
- **Direction, concept, design & tests VR :** **Vortex (`Vortex85190`)**
- **Développement assisté par IA :** Co-conçu et implémenté avec **Google Antigravity** (propulsé par **Gemini / Google DeepMind**) — architecture C#, plugin Unity & parseur YAML, moteur IK & PhysBones, shaders HLSL, AudioLink, interface BSML, spécifications SDD et tests automatisés.
- **Communauté :** **BSMG** (BSIPA, SiraUtil, BSML, Camera2, CustomAvatars, AssetBundleLoadingTools), **VRChat**, **AudioLink** et **Poiyomi / lilToon**.
- **Licence :** MIT — voir [LICENSE](LICENSE).

[↑ Retour au choix de la langue](#top)

---

<a id="lang-ja"></a>
## 🇯🇵 日本語

**Unity 2022.3 エクスポーター + Beat Saber 1.40.8 Mod** — あらゆる VRChat ヒューマノイドアバター（アニメ・Booth・人型・ケモノ・ドラゴン・翼のある天使/悪魔・サイバー、全身 PhysBones、Poiyomi / lilToon / MToon / Standard シェーダー、AudioLink、マイクリップシンク）を、**フルトラ (FBT) 不要・高 VR FPS** でそのまま **Beat Saber 1.40.8** に持ち込めるツールです。

### 主な機能
- **Unity `2022.3.22f1` UPM プラグイン (`UnityPlugin/com.vrc2beatsaber.exporter`)**
  - 非破壊エクスポート（一時複製のみ、元の VRChat プロジェクトを変更しません）。
  - VRChat SDK が未導入のプロジェクトでも、`.unity` / `.prefab` の YAML から `VRCPhysBone`（全 9 カーブ、`Angle`/`Hinge`/`Polar` 制限、コライダー）を自動復元。
  - Poiyomi / lilToon / MToon / Standard を軽量な Single-Pass Instanced VR シェーダー (`VRCBS/BeatSaberToon`) に自動変換し、1 つの `.vrcbs` ファイルへ出力。
- **Beat Saber `1.40.8` Mod (`BeatSaberMod/VRC2BeatSaber`)**
  - **自動多言語対応**：Beat Saber 本体の言語設定または OS 言語に自動対応（日本語 / 英語 / フランス語 / ドイツ語 / スペイン語 / 韓国語）、メニュー内で即時切替可能。
  - **3 点プロシージャル VR IK**：実際のセイバー柄追従、5 本指自動グリップ、`±55°` 自由な頭部回転、腕の長さ自動伸縮、歩行アニメーション、FPFC 自然ポーズ。
  - **4 秒 T ポーズ一括キャリブレーション**：身長・腕幅・床高さ自動調整 + 左右セイバーのトラッキングロスト検出。
  - **一人称ヘッドレス表示 + Camera2 対応**：VR 視界から頭・マズルを完全除去しつつ、Camera2 や専用 3D ミラーでは頭・耳・リップシンクまでフル表示。
  - **全身 0-GC VRChat PhysBones + 翼・尻尾設定**：髪・スカート・マント・耳・尻尾・翼に対応。尻尾の床コリジョン・自動揺れに加え、**翼の開き・高さ・自動羽ばたき**設定を搭載。
  - **AudioLink 楽曲連動発光**：`AudioLink.dll` 不要の 64 バンド FFT 解析で HDR ネオン発光・ブルーム・メニュー内 128 BPM テスト再生に対応。
  - **リアルタイム品質プリセット**、**マイクリップシンク & 自動まばたき**、**3D ミラー & ミニチュア T ポーズ**、**`CustomAvatars` 自動相互切替**。

### 依存関係 (Dependencies)
- **必須：** Beat Saber `1.40.8`、**[BSIPA](https://github.com/bsmg/BeatSaber-IPA-Reloaded)** (`^4.3.0`)、**[SiraUtil](https://github.com/Auros/SiraUtil)** (`^3.1.0`)、**[BSML](https://github.com/monkeymanboy/BeatSaberMarkupLanguage)** (`^1.11.0`)、**Newtonsoft.Json**。
- **任意（ハード依存なし）：** **[Camera2](https://github.com/kinsi55/BeatSaber_Camera2)**（推奨）、**[CustomAvatars](https://github.com/nicoco007/BeatSaberCustomAvatars)**、**[AssetBundleLoadingTools](https://github.com/legoandmars/AssetBundleLoadingTools)**。
- **ビルド・出力：** Unity `2022.3.22f1`、.NET SDK (`net472`)。

### インストール (ビルド済み — BSManager ドラッグ＆ドロップ対応)
1. **Beat Saber `1.40.8`**: BSIPA / SiraUtil / BSML を導入し、[**Releases**](https://github.com/Vortex85190/BeatSaberAvatarVRC-BeatSaber-1.40.8/releases/latest) から **`VRC2BeatSaber-1.2.0-bs1.40.8.zip`** をダウンロード → **ZIP をそのまま BSManager にドラッグ＆ドロップ**（自動で `Plugins/VRC2BeatSaber.dll` に配置されます）→ 左メニュー **Mods → VRC Avatar** を開く。
2. **Unity (`2022.3.22f1`)**: [**Releases**](https://github.com/Vortex85190/BeatSaberAvatarVRC-BeatSaber-1.40.8/releases/latest) から **`VRC2BeatSaber-UnityExporter-1.2.0.zip`** を展開 → `Window` → `Package Manager` → `+` → `Add package from disk...` → `com.vrc2beatsaber.exporter/package.json` → `Tools` → `VRC to Beat Saber Optimizer` から `<Beat Saber>\VrcAvatars\` に `.vrcbs` を出力。

### クレジット & AI 開示
- **企画・ディレクション・VR テスト：** **Vortex (`Vortex85190`)**
- **AI 開発支援：** **Google Antigravity**（**Gemini / Google DeepMind**）との協働により設計・実装・テストを行いました。
- **コミュニティ謝辞：** **BSMG** (BSIPA, SiraUtil, BSML, Camera2, CustomAvatars, AssetBundleLoadingTools), **VRChat**, **AudioLink**, **Poiyomi / lilToon**。
- **ライセンス：** MIT ([LICENSE](LICENSE))。

[↑ 言語選択に戻る](#top)

---

<a id="lang-de"></a>
## 🇩🇪 Deutsch

**Unity-Exporter-Plugin + Beat Saber 1.40.8 Mod**, um **jeden VRChat-Humanoid-Avatar** (Anime/Booth, Mensch, Furry, Drache, Engel/Dämon mit Flügeln, Cyber — Ganzkörper-PhysBones, Poiyomi/lilToon/MToon/Standard, AudioLink & LipSync) direkt in **Beat Saber 1.40.8** zu nutzen — mit hohen VR-FPS und **ohne Full-Body-Tracking**.

### Funktionen
- **Unity `2022.3.22f1` UPM-Plugin (`UnityPlugin/com.vrc2beatsaber.exporter`)**: Zerstörungsfreier `.vrcbs`-Export, YAML-PhysBone-Wiederherstellung (alle 9 Kurven, Limits & Collider auch ohne VRCSDK), automatische Shader-Konvertierung (`VRCBS/BeatSaberToon`) und Clothing-Armature-Rebinding.
- **Beat Saber `1.40.8` Mod (`BeatSaberMod/VRC2BeatSaber`)**:
  - **Automatische Spracherkennung**: Passt sich automatisch an die Beat-Saber-/Systemsprache an (`DE`, `EN`, `FR`, `JA`, `ES`, `KO`), jederzeit im Menü umschaltbar.
  - **3-Punkt-VR-IK**: Echte `SaberManager`-Griffe, automatischer 5-Finger-Griff, `±55°` freie Kopfdrehung, dynamische Armlänge, Laufanimation, 4s-T-Pose-Kalibrierung mit Tracking-Verlust-Erkennung.
  - **Headless 1st-Person + Camera2**, **0-GC Ganzkörper-PhysBones** (inkl. Schweif-Bodenkollision & Auto-Wedeln), **AudioLink** (HDR-Neon-Pulse, Bloom-Halo & 128-BPM-Menütest ohne `AudioLink.dll`), **Qualitäts-Presets**, **3D-Spiegel**, **LipSync** und **CustomAvatars-Brücke**.

### Abhängigkeiten (Dependencies)
- **Erforderlich:** Beat Saber `1.40.8`, **[BSIPA](https://github.com/bsmg/BeatSaber-IPA-Reloaded)** (`^4.3.0`), **[SiraUtil](https://github.com/Auros/SiraUtil)** (`^3.1.0`), **[BSML](https://github.com/monkeymanboy/BeatSaberMarkupLanguage)** (`^1.11.0`), **Newtonsoft.Json**.
- **Optional (keine harte Abhängigkeit):** **[Camera2](https://github.com/kinsi55/BeatSaber_Camera2)**, **[CustomAvatars](https://github.com/nicoco007/BeatSaberCustomAvatars)**, **[AssetBundleLoadingTools](https://github.com/legoandmars/AssetBundleLoadingTools)**.
- **Build / Export:** Unity `2022.3.22f1`, .NET SDK (`net472`).

### Installation (Vorkompiliert — BSManager Drag & Drop)
- Lade **`VRC2BeatSaber-1.2.0-bs1.40.8.zip`** von [**Releases**](https://github.com/Vortex85190/BeatSaberAvatarVRC-BeatSaber-1.40.8/releases/latest) herunter und **ziehe die ZIP direkt auf BSManager** (installiert `Plugins/VRC2BeatSaber.dll` automatisch). Lade für Unity **`VRC2BeatSaber-UnityExporter-1.2.0.zip`** herunter.

### Credits & KI-Hinweis
- **Leitung, Konzept & VR-Tests:** **Vortex (`Vortex85190`)**
- **KI-gestützte Entwicklung:** Entwickelt und iteriert mit **Google Antigravity** (**Gemini / Google DeepMind**).
- **Community:** **BSMG** (BSIPA, SiraUtil, BSML, Camera2, CustomAvatars, AssetBundleLoadingTools), **VRChat**, **AudioLink**, **Poiyomi / lilToon**.
- **Lizenz:** MIT ([LICENSE](LICENSE)).

[↑ Zurück zur Sprachauswahl](#top)

---

<a id="lang-es"></a>
## 🇪🇸 Español

**Plugin de Unity + Mod para Beat Saber 1.40.8** para llevar **cualquier avatar VRChat Humanoid** (anime/Booth, humano, furry, dragón, ángel/demonio con alas, cyber — PhysBones de cuerpo completo, shaders Poiyomi/lilToon/MToon/Standard, AudioLink y LipSync) directamente a **Beat Saber 1.40.8**, con altos FPS en VR y **sin necesidad de Full-Body Tracking**.

### Características
- **Plugin UPM para Unity `2022.3.22f1` (`UnityPlugin/com.vrc2beatsaber.exporter`)**: Exportación `.vrcbs` no destructiva, recuperación YAML de `VRCPhysBone` (las 9 curvas, límites y colisionadores incluso sin VRCSDK), conversión automática a shaders ligeros VR (`VRCBS/BeatSaberToon`) y rebinding de ropa.
- **Mod Beat Saber `1.40.8` (`BeatSaberMod/VRC2BeatSaber`)**:
  - **Idioma automático**: detecta automáticamente el idioma de Beat Saber o del sistema (`ES`, `EN`, `FR`, `JA`, `DE`, `KO`) con selector en vivo.
  - **IK VR de 3 puntos**: seguimiento directo de sables `SaberManager`, agarre automático de 5 dedos, giro libre de cabeza `±55°`, alcance dinámico de brazos, animación de caminata y calibración T-Pose de 4s con detección de pérdida de tracking.
  - **1ª persona sin cabeza + Camera2**, **PhysBones 0-GC** (con colisión de cola con el suelo y ondulación automática), **AudioLink** reactivo a la música (neón HDR, halo Bloom y prueba de 128 BPM en el menú sin `AudioLink.dll`), **presets de calidad**, **Espejo 3D aislado**, **LipSync** y **puente `CustomAvatars`**.

### Dependencias
- **Requeridas:** Beat Saber `1.40.8`, **[BSIPA](https://github.com/bsmg/BeatSaber-IPA-Reloaded)** (`^4.3.0`), **[SiraUtil](https://github.com/Auros/SiraUtil)** (`^3.1.0`), **[BSML](https://github.com/monkeymanboy/BeatSaberMarkupLanguage)** (`^1.11.0`), **Newtonsoft.Json**.
- **Opcionales (sin dependencia dura):** **[Camera2](https://github.com/kinsi55/BeatSaber_Camera2)**, **[CustomAvatars](https://github.com/nicoco007/BeatSaberCustomAvatars)**, **[AssetBundleLoadingTools](https://github.com/legoandmars/AssetBundleLoadingTools)**.
- **Build / Export:** Unity `2022.3.22f1`, .NET SDK (`net472`).

### Instalación (Precompilado — Arrastrar ZIP a BSManager)
- Descarga **`VRC2BeatSaber-1.2.0-bs1.40.8.zip`** desde [**Releases**](https://github.com/Vortex85190/BeatSaberAvatarVRC-BeatSaber-1.40.8/releases/latest) y **arrastra el `.zip` directamente sobre BSManager** (instala `Plugins/VRC2BeatSaber.dll` automáticamente). Para Unity, descarga **`VRC2BeatSaber-UnityExporter-1.2.0.zip`**.

### Créditos y Transparencia de IA
- **Dirección, diseño y pruebas en VR:** **Vortex (`Vortex85190`)**
- **Desarrollo asistido por IA:** Desarrollado e iterado con **Google Antigravity** (**Gemini / Google DeepMind**).
- **Comunidad:** **BSMG** (BSIPA, SiraUtil, BSML, Camera2, CustomAvatars, AssetBundleLoadingTools), **VRChat**, **AudioLink**, **Poiyomi / lilToon**.
- **Licencia:** MIT ([LICENSE](LICENSE)).

[↑ Volver al selector de idioma](#top)

---

<a id="lang-ko"></a>
## 🇰🇷 한국어

**Unity 2022.3 익스포터 + Beat Saber 1.40.8 모드** — **모든 VRChat 휴머노이드 아바타**(애니메이션/Booth, 인간형, 퍼리, 드래곤, 날개 달린 천사/악마, 사이버 — 전신 PhysBones, 날개/꼬리 제어, Poiyomi/lilToon/MToon/Standard 셰이더, AudioLink, 마이크 립싱크)를 **풀트래킹(FBT) 없이 높은 VR FPS**로 **Beat Saber 1.40.8**에서 바로 사용할 수 있는 도구입니다.

### 주요 기능
- **Unity `2022.3.22f1` UPM 플러그인 (`UnityPlugin/com.vrc2beatsaber.exporter`)**: 원본 프로젝트를 건드리지 않는 비파괴 `.vrcbs` 내보내기, VRCSDK 없이도 YAML에서 `VRCPhysBone`(9개 커브·제한·콜라이더) 자동 복구, VR 최적화 셰이더(`VRCBS/BeatSaberToon`) 자동 변환.
- **Beat Saber `1.40.8` 모드 (`BeatSaberMod/VRC2BeatSaber`)**:
  - **자동 다국어 지원**: Beat Saber 게임 언어 또는 OS 언어를 자동 감지(`KO`, `EN`, `FR`, `JA`, `DE`, `ES`)하며 메뉴에서 실시간 전환 가능.
  - **3점 프로시저럴 VR IK**: 실제 세이버 손잡이 추적, 5손가락 자동 쥐기, `±55°` 자유 머리 회전, 팔 길이 자동 조절, 걷기 애니메이션, 4초 T포즈 보정 및 트래킹 끊김 감지.
  - **1인칭 머리 숨김 + Camera2**, **전신 0-GC PhysBones**(꼬리 바닥 충돌 및 자동 흔들기 포함), **AudioLink 음악 반응 HDR 발광**(메뉴 128 BPM 테스트 지원, `AudioLink.dll` 불필요), **실시간 품질 프리셋**, **전용 3D 거울**, **립싱크**, **`CustomAvatars` 자동 전환 브리지**.

### 의존성 (Dependencies)
- **필수:** Beat Saber `1.40.8`, **[BSIPA](https://github.com/bsmg/BeatSaber-IPA-Reloaded)** (`^4.3.0`), **[SiraUtil](https://github.com/Auros/SiraUtil)** (`^3.1.0`), **[BSML](https://github.com/monkeymanboy/BeatSaberMarkupLanguage)** (`^1.11.0`), **Newtonsoft.Json**.
- **선택 (하드 의존성 없음):** **[Camera2](https://github.com/kinsi55/BeatSaber_Camera2)**, **[CustomAvatars](https://github.com/nicoco007/BeatSaberCustomAvatars)**, **[AssetBundleLoadingTools](https://github.com/legoandmars/AssetBundleLoadingTools)**.
- **빌드 / 내보내기:** Unity `2022.3.22f1`, .NET SDK (`net472`).

### 설치 방법 (사전 빌드 — BSManager 드래그 앤 드롭)
- [**Releases**](https://github.com/Vortex85190/BeatSaberAvatarVRC-BeatSaber-1.40.8/releases/latest)에서 **`VRC2BeatSaber-1.2.0-bs1.40.8.zip`**을 다운로드한 뒤 **ZIP 파일을 BSManager에 그대로 드래그 앤 드롭**하세요 (`Plugins/VRC2BeatSaber.dll`이 자동 설치됩니다). Unity용은 **`VRC2BeatSaber-UnityExporter-1.2.0.zip`**을 다운로드하세요.

### 크레딧 및 AI 고지
- **기획, 디렉팅 및 VR 테스트:** **Vortex (`Vortex85190`)**
- **AI 지원 개발:** **Google Antigravity**(**Gemini / Google DeepMind**)와 협업하여 설계·구현·테스트되었습니다.
- **커뮤니티 감사:** **BSMG** (BSIPA, SiraUtil, BSML, Camera2, CustomAvatars, AssetBundleLoadingTools), **VRChat**, **AudioLink**, **Poiyomi / lilToon**.
- **라이선스:** MIT ([LICENSE](LICENSE)).

[↑ 언어 선택으로 돌아가기](#top)
