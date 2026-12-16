# VRC2BeatSaber — Plugin Unity + Mod Beat Saber 1.40.8

Outil complet pour convertir et optimiser tes **avatars VRChat (furry, PhysBones corps entier, shaders Poiyomi/lilToon/Standard)** et les utiliser directement dans **Beat Saber 1.40.8** (sans besoin de Full-Body Tracking).

---

## 1. Installer le plugin Unity (Unity 2022.3.22f1 ou Unity 6)

> **Important :** Pour Beat Saber **1.40.8**, utilise idéalement **Unity 2022.3.22f1** (c'est exactement la version d'Unity utilisée par Beat Saber 1.40.8 ET VRChat SDK3 — les bundles `.vrcbs` sont 100% natifs).

Deux façons d'installer le plugin dans ton projet Unity (ex. `C:\Users\megab\fox BS`) :
1. **Via Unity Package Manager (Recommandé)** :
   - Ouvre Unity → `Window` → `Package Manager`
   - Clique sur `+` en haut à gauche → **Add package from disk...**
   - Sélectionne `C:\Users\megab\VRC2BeatSaber\UnityPlugin\com.vrc2beatsaber.exporter\package.json`
2. **Ou copie directe** : copie le dossier `com.vrc2beatsaber.exporter` dans `Assets/` de ton projet Unity.

### Exporter ton avatar VRChat
1. Dans Unity, ouvre le menu **`Tools` → `VRC to Beat Saber Optimizer`**.
2. Glisse la racine de ton avatar VRChat (depuis la scène ou un Prefab) dans le champ **Avatar VRChat**, puis clique sur **Analyser l'avatar**.
   - **Récupération YAML intégrée** : même si le VRChat SDK n'est pas installé dans le projet (comme `fox BS` où les 60 `VRCPhysBone` apparaissent en *Missing Script*), le plugin les récupère automatiquement depuis le fichier `.unity`/`.prefab` !
3. Onglet **2. Bones & PhysBones** : vérifie la liste des chaînes (oreilles, queue, fluff, joues, vêtements…). Tu peux aussi cliquer sur **Auto-détecter bones Furry manquants**.
4. Onglet **3. Shaders & Optimisation** : tous tes matériaux (Poiyomi Toon, Poiyomi Two Pass, lilToon, Dragon Eye, Standard…) sont convertis automatiquement (sans modifier ton avatar d'origine !) vers **`VRCBS/BeatSaberToon`** (et `VRCBS/BeatSaberToonTransparent` pour lunettes/transparences) avec support Single-Pass Instanced VR et contrôle du bloom Beat Saber.
5. Onglet **4. Export Beat Saber** : choisis le dossier `<Beat Saber 1.40.8>\VrcAvatars` et clique sur **Optimiser & Exporter l'avatar (.vrcbs)**.

---

## 2. Installer le mod Beat Saber 1.40.8

1. Prérequis dans ton instance Beat Saber **1.40.8** (installables en 1 clic dans BSManager) :
   - **BSIPA** (`>= 4.3.0`)
   - **SiraUtil** (`>= 3.1.0`)
   - **BeatSaberMarkupLanguage (BSML)** (`>= 1.11.0`)
   - *(Optionnel recommandé : **Camera2** pour la 3ème personne / OBS, **AssetBundleLoadingTools**)*
2. Copie le fichier compilé :
   - `C:\Users\megab\VRC2BeatSaber\BeatSaberMod\VRC2BeatSaber\bin\Release\net472\VRC2BeatSaber.dll`
   - dans `<Ton Beat Saber 1.40.8>\Plugins\VRC2BeatSaber.dll`
3. Place tes avatars `.vrcbs` dans `<Ton Beat Saber 1.40.8>\VrcAvatars\` (ou `D:\BSManager\SharedContent\VrcAvatars\`).
4. Lance Beat Saber → onglet **VRC Avatar** dans le menu de gauche (Gameplay Setup) ou dans **Mod Settings → VRC Avatar** :
   - Choisis ton avatar `.vrcbs`
   - Active **Aperçu Miroir dans le menu** pour te voir de face et vérifier tes oreilles / queue / shaders !
   - **Masquer la tête/museau en 1ère pers.** garde la tête invisible dans ton casque VR (zéro gêne du museau) tout en gardant la tête complète visible dans **Camera2 / 3ème personne** !

---

## 3. Recompiler le mod Beat Saber (si besoin)

```powershell
dotnet build "C:\Users\megab\VRC2BeatSaber\BeatSaberMod\VRC2BeatSaber\VRC2BeatSaber.csproj" -c Release -p:BeatSaberDir="D:\BSManager\BSInstances\1.40.8"
```
