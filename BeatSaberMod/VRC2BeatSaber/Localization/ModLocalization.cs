using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using TMPro;
using UnityEngine;
using VRC2BeatSaber.Configuration;

namespace VRC2BeatSaber.Localization
{
    /// <summary>
    /// Lightweight zero-dependency multilingual localization engine for Beat Saber 1.40.8.
    /// Automatically matches Beat Saber's selected in-game language (BGLib.Polyglot.Localization)
    /// or the player's OS language when PluginConfig.Language == "Auto", and supports live switching
    /// across the 6 most common Beat Saber languages: EN, FR, JA, DE, ES, KO.
    /// </summary>
    public static class ModLocalization
    {
        public static readonly List<object> LanguageChoices = new List<object>
        {
            "Auto",
            "English",
            "Français",
            "日本語",
            "Deutsch",
            "Español",
            "한국어"
        };

        // Maps each TMP_Text instance to its original canonical BSML label without leaking destroyed UI objects.
        private static readonly ConditionalWeakTable<object, string> OriginalLabelMap = new ConditionalWeakTable<object, string>();

        private static bool _polyglotChecked;
        private static PropertyInfo _polyglotInstanceProp;
        private static PropertyInfo _polyglotSelectedLangProp;

        public static string CurrentLanguageCode => ResolveLanguageCode(PluginConfig.Instance?.Language ?? "Auto");

        public static string ResolveLanguageCode(string configuredLanguage)
        {
            if (!string.IsNullOrWhiteSpace(configuredLanguage) &&
                !configuredLanguage.Equals("Auto", StringComparison.OrdinalIgnoreCase))
            {
                return NormalizeLanguageName(configuredLanguage);
            }

            // 1. Beat Saber's own in-game language setting (BGLib.Polyglot.Localization.Instance.SelectedLanguage)
            string bsLang = TryGetBeatSaberLanguageName();
            if (!string.IsNullOrEmpty(bsLang))
                return NormalizeLanguageName(bsLang);

            // 2. Unity OS language
            try
            {
                switch (Application.systemLanguage)
                {
                    case SystemLanguage.French: return "fr";
                    case SystemLanguage.Japanese: return "ja";
                    case SystemLanguage.German: return "de";
                    case SystemLanguage.Spanish: return "es";
                    case SystemLanguage.Korean: return "ko";
                    case SystemLanguage.English: return "en";
                }
            }
            catch { }

            // 3. .NET UI culture fallback
            string iso = CultureInfo.CurrentUICulture?.TwoLetterISOLanguageName?.ToLowerInvariant();
            if (iso == "fr" || iso == "ja" || iso == "de" || iso == "es" || iso == "ko")
                return iso;

            return "en";
        }

        public static string NormalizeLanguageName(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "en";
            string s = raw.Trim().ToLowerInvariant();
            if (s == "fr" || s.StartsWith("fr") || s.Contains("fran")) return "fr";
            if (s == "ja" || s == "jp" || s.StartsWith("jap") || s.Contains("日本")) return "ja";
            if (s == "de" || s.StartsWith("ger") || s.StartsWith("deu")) return "de";
            if (s == "es" || s.StartsWith("spa") || s.StartsWith("esp")) return "es";
            if (s == "ko" || s == "kr" || s.StartsWith("kor") || s.Contains("한국")) return "ko";
            return "en";
        }

        private static string TryGetBeatSaberLanguageName()
        {
            try
            {
                if (!_polyglotChecked)
                {
                    _polyglotChecked = true;
                    foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                    {
                        if (!asm.GetName().Name.Contains("Polyglot")) continue;
                        var locType = asm.GetType("BGLib.Polyglot.Localization") ?? asm.GetType("Polyglot.Localization");
                        if (locType == null) continue;
                        _polyglotInstanceProp = locType.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static);
                        if (_polyglotInstanceProp != null)
                            _polyglotSelectedLangProp = _polyglotInstanceProp.PropertyType.GetProperty("SelectedLanguage", BindingFlags.Public | BindingFlags.Instance);
                        break;
                    }
                }

                if (_polyglotInstanceProp != null && _polyglotSelectedLangProp != null)
                {
                    object inst = _polyglotInstanceProp.GetValue(null, null);
                    if (inst != null)
                    {
                        object lang = _polyglotSelectedLangProp.GetValue(inst, null);
                        if (lang != null) return lang.ToString();
                    }
                }
            }
            catch { }
            return null;
        }

        public static string T(string key) => TranslateForLanguage(key, CurrentLanguageCode);

        public static string Fmt(string key, params object[] args)
        {
            string fmt = T(key);
            try { return string.Format(fmt, args); }
            catch { return fmt; }
        }

        public static string TranslateForLanguage(string key, string langCode)
        {
            if (string.IsNullOrEmpty(key)) return key;
            if (!Strings.TryGetValue(key, out var entry)) return key;

            string code = NormalizeLanguageName(langCode);
            switch (code)
            {
                case "fr": return entry.fr ?? entry.en ?? key;
                case "ja": return entry.ja ?? entry.en ?? key;
                case "de": return entry.de ?? entry.en ?? key;
                case "es": return entry.es ?? entry.en ?? key;
                case "ko": return entry.ko ?? entry.en ?? key;
                default:   return entry.en ?? key;
            }
        }

        /// <summary>
        /// Translates all BSML labels (tabs, toggles, sliders, dropdown labels, buttons, headers)
        /// under a root GameObject and remembers each label's canonical key so live language changes work immediately.
        /// </summary>
        public static void LocalizeHierarchy(Transform root)
        {
            if (root == null) return;
            string code = CurrentLanguageCode;
            var texts = root.GetComponentsInChildren<TMP_Text>(true);
            for (int i = 0; i < texts.Length; i++)
            {
                var tmp = texts[i];
                if (tmp == null) continue;

                if (!OriginalLabelMap.TryGetValue(tmp, out string canonical))
                {
                    string cur = tmp.text;
                    if (string.IsNullOrEmpty(cur)) continue;
                    string trimmed = cur.Trim();
                    if (!Strings.ContainsKey(trimmed)) continue;
                    canonical = trimmed;
                    OriginalLabelMap.Add(tmp, canonical);
                }

                string translated = TranslateForLanguage(canonical, code);
                if (tmp.text != translated)
                    tmp.text = translated;
            }
        }

        private readonly struct Entry
        {
            public readonly string en, fr, ja, de, es, ko;
            public Entry(string en, string fr, string ja, string de, string es, string ko)
            {
                this.en = en; this.fr = fr; this.ja = ja; this.de = de; this.es = es; this.ko = ko;
            }
        }

        private static readonly Dictionary<string, Entry> Strings = new Dictionary<string, Entry>(StringComparer.Ordinal)
        {
            // --- Tabs ---
            ["Avatars"] = new Entry("Avatars", "Avatars", "アバター", "Avatare", "Avatares", "아바타"),
            ["Calibration"] = new Entry("Calibration", "Calibration", "キャリブレーション", "Kalibrierung", "Calibración", "캘리브레이션"),
            ["Voix & Visage"] = new Entry("Voice & Face", "Voix & Visage", "音声・表情", "Stimme & Gesicht", "Voz y Rostro", "음성 및 표정"),
            ["PhysBones & Visuel"] = new Entry("PhysBones & Visual", "PhysBones & Visuel", "PhysBones・映像", "PhysBones & Grafik", "PhysBones y Visual", "PhysBones 및 그래픽"),

            // --- Tab 1: Avatars ---
            ["Langue / Language"] = new Entry("Language", "Langue", "言語 (Language)", "Sprache", "Idioma", "언어 (Language)"),
            ["Activer VRC2BeatSaber"] = new Entry("Enable VRC2BeatSaber", "Activer VRC2BeatSaber", "VRC2BeatSaber を有効化", "VRC2BeatSaber aktivieren", "Activar VRC2BeatSaber", "VRC2BeatSaber 활성화"),
            ["Afficher l'avatar dans le casque VR (toujours visible Camera2/Miroir)"] = new Entry(
                "Show avatar in VR headset (always visible in Camera2/Mirror)",
                "Afficher l'avatar dans le casque VR (toujours visible Camera2/Miroir)",
                "VRヘッドセット内でアバターを表示 (Camera2/鏡には常時表示)",
                "Avatar im VR-Headset anzeigen (in Camera2/Spiegel immer sichtbar)",
                "Mostrar avatar en visor VR (siempre visible en Camera2/Espejo)",
                "VR 헤드셋에서 아바타 표시 (Camera2/거울에는 항상 표시)"),
            ["Auto-désactiver CustomAvatars (et inversement)"] = new Entry(
                "Auto-disable CustomAvatars (and vice versa)",
                "Auto-désactiver CustomAvatars (et inversement)",
                "CustomAvatars を自動無効化（相互切替）",
                "CustomAvatars automatisch deaktivieren (und umgekehrt)",
                "Desactivar CustomAvatars automáticamente (y viceversa)",
                "CustomAvatars 자동 비활성화 (상호 전환)"),
            ["Avatar (.vrcbs)"] = new Entry("Avatar (.vrcbs)", "Avatar (.vrcbs)", "アバター (.vrcbs)", "Avatar (.vrcbs)", "Avatar (.vrcbs)", "아바타 (.vrcbs)"),
            ["Recharger la liste"] = new Entry("Reload List", "Recharger la liste", "リスト再読み込み", "Liste neu laden", "Recargar lista", "목록 새로고침"),
            ["Miroir 3D (Menu principal)"] = new Entry("3D Mirror (Main Menu)", "Miroir 3D (Menu principal)", "3Dミラー (メインメニュー)", "3D-Spiegel (Hauptmenü)", "Espejo 3D (Menú principal)", "3D 거울 (메인 메뉴)"),

            // --- Tab 2: Calibration ---
            ["Calibrer Taille & Bras T-Pose (4s)"] = new Entry(
                "Calibrate Height & Arms T-Pose (4s)",
                "Calibrer Taille & Bras T-Pose (4s)",
                "身長・腕幅 Tポーズ調整 (4秒)",
                "Größe & Arme T-Pose kalibrieren (4s)",
                "Calibrar Altura y Brazos T-Pose (4s)",
                "키 및 팔 길이 T포즈 보정 (4초)"),
            ["Reset"] = new Entry("Reset", "Reset", "リセット", "Zurücksetzen", "Restablecer", "초기화"),
            ["Mode de calibration"] = new Entry("Calibration Mode", "Mode de calibration", "キャリブレーション方式", "Kalibrierungsmodus", "Modo de calibración", "보정 모드"),
            ["Multiplicateur Taille globale"] = new Entry("Global Height Scale", "Multiplicateur Taille globale", "全体身長スケール", "Globale Größenskalierung", "Escala de altura global", "전체 키 배율"),
            ["Échelle longueur / largeur bras"] = new Entry("Arm Length / Span Scale", "Échelle longueur / largeur bras", "腕の長さスケール", "Armlängen-Skalierung", "Escala de longitud de brazos", "팔 길이 배율"),
            ["Décalage Sol (m)"] = new Entry("Floor Offset (m)", "Décalage Sol (m)", "床の高さオフセット (m)", "Boden-Offset (m)", "Desfase del suelo (m)", "바닥 높이 오프셋 (m)"),
            ["Décalage Corps Avant / Arrière (m)"] = new Entry("Body Forward / Back Offset (m)", "Décalage Corps Avant / Arrière (m)", "体の前後オフセット (m)", "Körper Vor/Zurück-Offset (m)", "Desfase cuerpo adelante/atrás (m)", "몸통 앞/뒤 오프셋 (m)"),
            ["Animation de marche des jambes"] = new Entry("Procedural Leg Walk Animation", "Animation de marche des jambes", "脚の歩行アニメーション", "Prozedurale Laufanimation", "Animación de caminata de piernas", "다리 걷기 애니메이션"),
            ["Adaptation auto longueur des bras (mains collées aux sabres)"] = new Entry(
                "Dynamic arm reach (keep hands glued to sabers)",
                "Adaptation auto longueur des bras (mains collées aux sabres)",
                "腕の長さ自動伸縮 (手をセイバーに追従)",
                "Dynamische Armlänge (Hände bleiben an den Sabern)",
                "Alcance dinámico de brazos (manos pegadas a los sables)",
                "팔 길이 자동 조절 (손을 세이버에 고정)"),
            ["Aligner la paume sur la poignée du sabre"] = new Entry(
                "Align palm to saber handle",
                "Aligner la paume sur la poignée du sabre",
                "手のひらをセイバーの柄に合わせる",
                "Handfläche am Saber-Griff ausrichten",
                "Alinear la palma al mango del sable",
                "손바닥을 세이버 손잡이에 정렬"),
            ["Fermer les mains sur les sabres"] = new Entry(
                "Close hands on sabers",
                "Fermer les mains sur les sabres",
                "セイバーを握る (指を閉じる)",
                "Hände um die Saber schließen",
                "Cerrar manos sobre los sables",
                "세이버에 맞춰 손 쥐기"),
            ["Fermeture des doigts"] = new Entry("Finger Grip Strength", "Fermeture des doigts", "指の握り強さ", "Fingergriff-Stärke", "Fuerza de agarre de dedos", "손가락 쥐기 강도"),
            ["Mains Avant / Arrière (m)"] = new Entry("Hands Forward / Back (m)", "Mains Avant / Arrière (m)", "手の前後位置 (m)", "Hände Vor/Zurück (m)", "Manos adelante/atrás (m)", "손 앞/뒤 오프셋 (m)"),
            ["Mains Haut / Bas (m)"] = new Entry("Hands Up / Down (m)", "Mains Haut / Bas (m)", "手の上下位置 (m)", "Hände Hoch/Runter (m)", "Manos arriba/abajo (m)", "손 위/아래 오프셋 (m)"),
            ["Mains Écartement (m)"] = new Entry("Hands Side Offset (m)", "Mains Écartement (m)", "手の左右間隔 (m)", "Hände Seiten-Offset (m)", "Manos separación lateral (m)", "손 좌/우 오프셋 (m)"),
            ["Rotation Poignets (Roll °)"] = new Entry("Wrist Roll (°)", "Rotation Poignets (Roll °)", "手首の回転 ロール (°)", "Handgelenk-Rollen (°)", "Rotación muñecas Roll (°)", "손목 회전 Roll (°)"),
            ["Inclinaison Poignets (Pitch °)"] = new Entry("Wrist Pitch (°)", "Inclinaison Poignets (Pitch °)", "手首の傾き ピッチ (°)", "Handgelenk-Neigung (°)", "Inclinación muñecas Pitch (°)", "손목 기울기 Pitch (°)"),

            // --- Tab 3: Voice & Face ---
            ["Bouche synchronisée au micro (LipSync)"] = new Entry("Microphone LipSync", "Bouche synchronisée au micro (LipSync)", "マイク連動リップシンク", "Mikrofon-LipSync", "LipSync por micrófono", "마이크 립싱크 (LipSync)"),
            ["Microphone"] = new Entry("Microphone", "Microphone", "マイク", "Mikrofon", "Micrófono", "마이크"),
            ["Sensibilité micro"] = new Entry("Mic Sensitivity", "Sensibilité micro", "マイク感度", "Mikrofon-Empfindlichkeit", "Sensibilidad del micrófono", "마이크 감도"),
            ["Seuil anti-bruit"] = new Entry("Noise Gate Threshold", "Seuil anti-bruit", "ノイズゲート閾値", "Rauschunterdrückung", "Umbral de ruido", "노이즈 게이트 임계값"),
            ["Actualiser micros"] = new Entry("Refresh Mics", "Actualiser micros", "マイク更新", "Mikrofone neu laden", "Actualizar micros", "마이크 새로고침"),
            ["Clignement automatique des yeux"] = new Entry("Auto Eye Blink", "Clignement automatique des yeux", "自動まばたき", "Automatisches Blinzeln", "Parpadeo automático", "자동 눈 깜빡임"),

            // --- Tab 4: PhysBones & Visual ---
            ["PhysBones corps entier (oreilles, queue, fluff...)"] = new Entry(
                "Full-Body PhysBones (ears, tail, fluff...)",
                "PhysBones corps entier (oreilles, queue, fluff...)",
                "全身 PhysBones (耳・尻尾・揺れ物)",
                "Ganzkörper-PhysBones (Ohren, Schweif, Fell...)",
                "PhysBones cuerpo completo (orejas, cola, ropa...)",
                "전신 PhysBones (귀, 꼬리, 의상...)"),
            ["Intensité PhysBones"] = new Entry("PhysBones Intensity", "Intensité PhysBones", "PhysBones 強度", "PhysBones-Intensität", "Intensidad de PhysBones", "PhysBones 강도"),
            ["Gravité PhysBones"] = new Entry("PhysBones Gravity", "Gravité PhysBones", "PhysBones 重力", "PhysBones-Schwerkraft", "Gravedad de PhysBones", "PhysBones 중력"),
            ["Colliders PhysBones"] = new Entry("PhysBones Colliders", "Colliders PhysBones", "PhysBones コライダー", "PhysBones-Collider", "Colisionadores PhysBones", "PhysBones 콜라이더"),
            ["Collision sol de la queue (frotte au sol)"] = new Entry(
                "Tail Floor Collision (brushes floor)",
                "Collision sol de la queue (frotte au sol)",
                "尻尾の床コリジョン (床貫通防止)",
                "Schweif-Bodenkollision",
                "Colisión de cola con el suelo",
                "꼬리 바닥 충돌 방지"),
            ["Queue : Position & Ondulation"] = new Entry("Tail: Position & Auto-Wag", "Queue : Position & Ondulation", "尻尾：位置と自動揺れ", "Schweif: Position & Wedeln", "Cola: Posición y Movimiento", "꼬리: 위치 및 자동 흔들기"),
            ["Reset Queue"] = new Entry("Reset Tail", "Reset Queue", "尻尾リセット", "Schweif Reset", "Reset Cola", "꼬리 초기화"),
            ["Hauteur Queue (- Bas / + Haut °)"] = new Entry("Tail Height (- Down / + Up °)", "Hauteur Queue (- Bas / + Haut °)", "尻尾の高さ (- 下 / + 上 °)", "Schweif-Höhe (- Runter / + Hoch °)", "Altura de cola (- Abajo / + Arriba °)", "꼬리 높이 (- 아래 / + 위 °)"),
            ["Direction Queue (- Gauche / + Droite °)"] = new Entry("Tail Direction (- Left / + Right °)", "Direction Queue (- Gauche / + Droite °)", "尻尾の向き (- 左 / + 右 °)", "Schweif-Richtung (- Links / + Rechts °)", "Dirección de cola (- Izq / + Der °)", "꼬리 방향 (- 왼쪽 / + 오른쪽 °)"),
            ["Ondulation automatique répétée"] = new Entry("Repeating Auto Tail Wag", "Ondulation automatique répétée", "尻尾の自動ウェーブ揺れ", "Automatisches Schweifwedeln", "Ondulación automática de cola", "꼬리 자동 흔들기 반복"),
            ["Vitesse ondulation (cycles/s)"] = new Entry("Wag Speed (cycles/s)", "Vitesse ondulation (cycles/s)", "揺れ速度 (回/秒)", "Wedel-Geschwindigkeit (Zyklen/s)", "Velocidad de ondulación (ciclos/s)", "흔들기 속도 (회/초)"),
            ["Balancement Gauche / Droite (°)"] = new Entry("Wag Left / Right (°)", "Balancement Gauche / Droite (°)", "左右の振れ幅 (°)", "Links/Rechts-Amplitude (°)", "Balanceo Izq / Der (°)", "좌/우 흔들기 폭 (°)"),
            ["Balancement Haut / Bas (°)"] = new Entry("Wag Up / Down (°)", "Balancement Haut / Bas (°)", "上下の振れ幅 (°)", "Hoch/Runter-Amplitude (°)", "Balanceo Arriba / Abajo (°)", "위/아래 흔들기 폭 (°)"),
            ["Ailes : Position & Battement"] = new Entry("Wings: Position & Flapping", "Ailes : Position & Battement", "翼：位置と羽ばたき", "Flügel: Position & Flügelschlag", "Alas: Posición y Aleteo", "날개: 위치 및 날갯짓"),
            ["Reset Ailes"] = new Entry("Reset Wings", "Reset Ailes", "翼リセット", "Flügel Reset", "Reset Alas", "날개 초기화"),
            ["Ouverture Ailes (- Repliées / + Ouvertes °)"] = new Entry("Wing Spread (- Folded / + Spread °)", "Ouverture Ailes (- Repliées / + Ouvertes °)", "翼の開き (- 畳む / + 広げる °)", "Flügelöffnung (- Angelegt / + Gespreizt °)", "Apertura Alas (- Plegadas / + Abiertas °)", "날개 펼침 (- 접기 / + 펼치기 °)"),
            ["Hauteur Ailes (- Bas / + Haut °)"] = new Entry("Wing Height (- Down / + Up °)", "Hauteur Ailes (- Bas / + Haut °)", "翼の高さ (- 下 / + 上 °)", "Flügelhöhe (- Runter / + Hoch °)", "Altura Alas (- Abajo / + Arriba °)", "날개 높이 (- 아래 / + 위 °)"),
            ["Battement automatique des ailes"] = new Entry("Automatic Wing Flapping", "Battement automatique des ailes", "翼の自動羽ばたき", "Automatischer Flügelschlag", "Aleteo automático de alas", "날개 자동 날갯짓"),
            ["Vitesse battement ailes (cycles/s)"] = new Entry("Wing Flap Speed (cycles/s)", "Vitesse battement ailes (cycles/s)", "羽ばたき速度 (回/秒)", "Flügelschlag-Tempo (Zyklen/s)", "Velocidad de aleteo (ciclos/s)", "날갯짓 속도 (회/초)"),
            ["Amplitude battement ailes (°)"] = new Entry("Wing Flap Amplitude (°)", "Amplitude battement ailes (°)", "羽ばたき振幅 (°)", "Flügelschlag-Amplitude (°)", "Amplitud de aleteo (°)", "날갯짓 폭 (°)"),
            ["Qualité Avatar & Miroir"] = new Entry("Avatar & Mirror Quality", "Qualité Avatar & Miroir", "アバター・鏡の品質", "Avatar- & Spiegelqualität", "Calidad de Avatar y Espejo", "아바타 및 거울 품질"),
            ["AudioLink (réactif à la musique des maps)"] = new Entry("AudioLink (reactive to map music)", "AudioLink (réactif à la musique des maps)", "AudioLink (曲に連動して発光)", "AudioLink (reagiert auf Map-Musik)", "AudioLink (reactivo a la música)", "AudioLink (맵 음악 반응 발광)"),
            ["Intensité AudioLink"] = new Entry("AudioLink Intensity", "Intensité AudioLink", "AudioLink 強度", "AudioLink-Intensität", "Intensidad AudioLink", "AudioLink 강도"),
            ["Visible dans le casque VR"] = new Entry("Visible in VR Headset", "Visible dans le casque VR", "VRヘッドセット内で表示", "Im VR-Headset sichtbar", "Visible en visor VR", "VR 헤드셋에서 표시"),
            ["Visible en 1ère personne (corps VR + PC)"] = new Entry("Visible in 1st Person (VR + PC body)", "Visible en 1ère personne (corps VR + PC)", "一人称で体を表示 (VR + PC)", "In 1st-Person sichtbar (VR + PC)", "Visible en 1ª persona (VR + PC)", "1인칭 시점에서 몸 표시 (VR + PC)"),
            ["Masquer tête/museau en 1ère pers. (visible Camera2)"] = new Entry(
                "Hide head/snout in 1st person (visible in Camera2)",
                "Masquer tête/museau en 1ère pers. (visible Camera2)",
                "一人称で頭を非表示 (Camera2では表示)",
                "Kopf in 1st-Person ausblenden (in Camera2 sichtbar)",
                "Ocultar cabeza en 1ª persona (visible en Camera2)",
                "1인칭에서 머리 숨김 (Camera2에서는 표시)"),
            ["Afficher dans le menu"] = new Entry("Show in Menu", "Afficher dans le menu", "メニューで表示", "Im Menü anzeigen", "Mostrar en el menú", "메뉴에서 표시"),
            ["Garder le Miroir 3D dans le menu principal"] = new Entry("Keep 3D Mirror in Main Menu", "Garder le Miroir 3D dans le menu principal", "メインメニューに3Dミラーを残す", "3D-Spiegel im Hauptmenü behalten", "Mantener espejo 3D en menú principal", "메인 메뉴에 3D 거울 유지"),
            ["Luminosité shader Toon"] = new Entry("Toon Shader Brightness", "Luminosité shader Toon", "Toonシェーダー明るさ", "Toon-Shader-Helligkeit", "Brillo del shader Toon", "툰 셰이더 밝기"),
            ["Bloom Beat Saber"] = new Entry("Beat Saber Bloom", "Bloom Beat Saber", "Beat Saber ブルーム", "Beat Saber Bloom", "Bloom de Beat Saber", "Beat Saber 블룸"),

            // --- Quick Tab (GameplaySetup / BSMLSettings) ---
            ["VRC2BeatSaber — Accès Rapide"] = new Entry("VRC2BeatSaber — Quick Access", "VRC2BeatSaber — Accès Rapide", "VRC2BeatSaber — クイック設定", "VRC2BeatSaber — Schnellzugriff", "VRC2BeatSaber — Acceso Rápido", "VRC2BeatSaber — 빠른 설정"),
            ["Afficher l'avatar dans le casque VR"] = new Entry("Show avatar in VR headset", "Afficher l'avatar dans le casque VR", "VRヘッドセット内で表示", "Avatar im VR-Headset anzeigen", "Mostrar avatar en visor VR", "VR 헤드셋에서 아바타 표시"),
            ["Calibrer T-Pose (4s)"] = new Entry("Calibrate T-Pose (4s)", "Calibrer T-Pose (4s)", "Tポーズ調整 (4秒)", "T-Pose kalibrieren (4s)", "Calibrar T-Pose (4s)", "T포즈 보정 (4초)"),
            ["Recharger"] = new Entry("Reload", "Recharger", "再読み込み", "Neu laden", "Recargar", "새로고침"),
            ["Bouche micro (LipSync)"] = new Entry("Mic LipSync", "Bouche micro (LipSync)", "マイクリップシンク", "Mikrofon-LipSync", "LipSync micro", "마이크 립싱크"),
            ["PhysBones corps entier"] = new Entry("Full-Body PhysBones", "PhysBones corps entier", "全身 PhysBones", "Ganzkörper-PhysBones", "PhysBones completo", "전신 PhysBones"),
            ["Auto-désactiver CustomAvatars"] = new Entry("Auto-disable CustomAvatars", "Auto-désactiver CustomAvatars", "CustomAvatars 自動無効化", "CustomAvatars auto-deaktivieren", "Auto-desactivar CustomAvatars", "CustomAvatars 자동 끄기"),
            ["Masquer tête/museau en 1ère pers."] = new Entry("Hide head in 1st person", "Masquer tête/museau en 1ère pers.", "一人称で頭を非表示", "Kopf in 1st-Person ausblenden", "Ocultar cabeza en 1ª persona", "1인칭 머리 숨김"),
            ["Aperçu Miroir (Menu)"] = new Entry("Mirror Preview (Menu)", "Aperçu Miroir (Menu)", "3Dミラー (メニュー)", "Spiegelvorschau (Menü)", "Espejo 3D (Menú)", "3D 거울 (메뉴)"),

            // --- Dynamic runtime strings ---
            ["menu_tooltip"] = new Entry(
                "Open VRC2BeatSaber settings (Avatars, T-Pose Calibration, LipSync, PhysBones, AudioLink)",
                "Ouvrir l'interface VRC2BeatSaber (Avatars, Calibration Taille/Bras, LipSync, PhysBones, AudioLink)",
                "VRC2BeatSaber 設定を開く (アバター、Tポーズ調整、リップシンク、PhysBones、AudioLink)",
                "VRC2BeatSaber-Menü öffnen (Avatare, Kalibrierung, LipSync, PhysBones, AudioLink)",
                "Abrir menú VRC2BeatSaber (Avatares, Calibración, LipSync, PhysBones, AudioLink)",
                "VRC2BeatSaber 설정 열기 (아바타, 보정, 립싱크, PhysBones, AudioLink)"),
            ["cal_default_hint"] = new Entry(
                "Stand straight in T-Pose (head centered between arms) then press Calibrate.",
                "Debout en T-Pose (tête au milieu des bras) puis appuie sur Calibrer.",
                "まっすぐ立ちTポーズ（両腕の中央に頭）で調整ボタンを押してください。",
                "Gerade in T-Pose stehen (Kopf mittig zwischen den Armen) und Kalibrieren drücken.",
                "Ponte recto en T-Pose (cabeza centrada entre los brazos) y pulsa Calibrar.",
                "바르게 서서 T포즈(양팔 중앙에 머리)를 취하고 보정 버튼을 누르세요."),
            ["cal_countdown"] = new Entry(
                "T-Pose (stand straight, arms wide, head centered): {0}s...",
                "T-Pose (debout, bras écartés, tête au milieu) : {0}s...",
                "Tポーズ（まっすぐ立ち両腕を広げて）: あと {0}秒...",
                "T-Pose (gerade stehen, Arme ausbreiten, Kopf mittig): {0}s...",
                "T-Pose (recto, brazos extendidos, cabeza centrada): {0}s...",
                "T포즈 (바르게 서서 양팔 벌리고 머리 중앙): {0}초..."),
            ["cal_lost_both"] = new Entry("left and right sabers", "des sabres gauche et droit", "左右のセイバー", "linken und rechten Saber", "los sables izquierdo y derecho", "왼쪽 및 오른쪽 세이버"),
            ["cal_lost_left"] = new Entry("left saber", "du sabre gauche", "左セイバー", "linken Saber", "el sable izquierdo", "왼쪽 세이버"),
            ["cal_lost_right"] = new Entry("right saber", "du sabre droit", "右セイバー", "rechten Saber", "el sable derecho", "오른쪽 세이버"),
            ["cal_lost_error"] = new Entry(
                "Calibration error: tracking of {0} was lost during calibration.",
                "Erreur dans la calibration : le tracking {0} a été perdu pendant la calibration.",
                "キャリブレーションエラー: 計測中に{0}のトラッキングが失われました。",
                "Kalibrierungsfehler: Tracking vom {0} ging während der Kalibrierung verloren.",
                "Error de calibración: se perdió el tracking de {0} durante la calibración.",
                "보정 오류: 보정 중 {0}의 트래킹이 끊겼습니다."),
            ["cal_ok"] = new Entry(
                "T-Pose OK! Height {0:F2}m ({1:F2}x) | Arms {2:F2}x | Auto floor",
                "OK T-Pose ! Taille {0:F2}m ({1:F2}x) | Bras {2:F2}x | Sol auto",
                "Tポーズ完了！身長 {0:F2}m ({1:F2}x) | 腕 {2:F2}x | 床自動",
                "T-Pose OK! Größe {0:F2}m ({1:F2}x) | Arme {2:F2}x | Auto-Boden",
                "¡T-Pose OK! Altura {0:F2}m ({1:F2}x) | Brazos {2:F2}x | Suelo auto",
                "T포즈 완료! 키 {0:F2}m ({1:F2}x) | 팔 {2:F2}x | 바닥 자동"),
            ["cal_spread_error"] = new Entry(
                "Calibration error: stretch both arms out in T-Pose (sabers visible to headset).",
                "Erreur dans la calibration : écarte bien les deux bras en T-Pose (sabres visibles par le casque).",
                "キャリブレーションエラー: 両腕をTポーズに広げてください。",
                "Kalibrierungsfehler: Beide Arme weit in T-Pose ausstrecken.",
                "Error de calibración: extiende bien ambos brazos en T-Pose.",
                "보정 오류: 양팔을 T포즈로 넓게 펼쳐 주세요."),
            ["cal_reset"] = new Entry(
                "Calibration reset (auto floor enabled).",
                "Calibration réinitialisée (sol auto actif).",
                "キャリブレーションをリセットしました（床自動調整オン）。",
                "Kalibrierung zurückgesetzt (Auto-Boden aktiv).",
                "Calibración restablecida (suelo automático activo).",
                "보정이 초기화되었습니다 (바닥 자동 활성화)."),
            ["no_avatar"] = new Entry("No avatar loaded.", "Aucun avatar chargé.", "アバター未読み込み", "Kein Avatar geladen.", "Ningún avatar cargado.", "로드된 아바타 없음."),
            ["audiolink_test_start"] = new Entry("Test AudioLink (Menu)", "Test AudioLink (Menu)", "AudioLink テスト (メニュー)", "AudioLink testen (Menü)", "Probar AudioLink (Menú)", "AudioLink 테스트 (메뉴)"),
            ["audiolink_test_stop"] = new Entry("Stop AudioLink Test", "Arrêter test AudioLink", "AudioLink テスト停止", "AudioLink-Test stoppen", "Detener prueba AudioLink", "AudioLink 테스트 중지"),
            ["cal_live_fmt"] = new Entry(
                "HMD {0:F2}m | Arms {1:F2}m | Scale {2:F2}x | ArmScale {3:F2}x",
                "HMD {0:F2}m | Bras {1:F2}m | Taille {2:F2}x | Bras {3:F2}x",
                "HMD {0:F2}m | 腕幅 {1:F2}m | 身長 {2:F2}x | 腕 {3:F2}x",
                "HMD {0:F2}m | Arme {1:F2}m | Größe {2:F2}x | Arme {3:F2}x",
                "HMD {0:F2}m | Brazos {1:F2}m | Escala {2:F2}x | Brazos {3:F2}x",
                "HMD {0:F2}m | 팔폭 {1:F2}m | 키 {2:F2}x | 팔 {3:F2}x"),
            ["quick_countdown"] = new Entry(
                "4s countdown: stand straight in T-Pose (head centered)!",
                "Compte à rebours 4s : debout en T-Pose (tête au milieu des bras) !",
                "4秒カウントダウン：まっすぐ立ちTポーズしてください！",
                "4s Countdown: Gerade in T-Pose stehen!",
                "Cuenta atrás 4s: ¡ponte recto en T-Pose!",
                "4초 카운트다운: 바르게 서서 T포즈를 취하세요!"),
            ["avatars_found_fmt"] = new Entry(
                "{0} avatar(s) in VrcAvatars",
                "{0} avatar(s) dans VrcAvatars",
                "VrcAvatars に {0} 件のアバター",
                "{0} Avatar(e) in VrcAvatars",
                "{0} avatar(es) en VrcAvatars",
                "VrcAvatars에 아바타 {0}개"),
            ["no_avatar_hint"] = new Entry(
                "Place your .vrcbs files in <Beat Saber>\\VrcAvatars\\",
                "Place tes fichiers .vrcbs dans <Beat Saber>\\VrcAvatars\\",
                ".vrcbs ファイルを <Beat Saber>\\VrcAvatars\\ に配置してください",
                ".vrcbs-Dateien in <Beat Saber>\\VrcAvatars\\ ablegen",
                "Coloca tus archivos .vrcbs en <Beat Saber>\\VrcAvatars\\",
                ".vrcbs 파일을 <Beat Saber>\\VrcAvatars\\ 폴더에 넣으세요")
        };
    }
}
