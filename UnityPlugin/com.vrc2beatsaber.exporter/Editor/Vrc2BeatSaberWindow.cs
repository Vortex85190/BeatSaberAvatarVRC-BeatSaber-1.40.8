using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace VRC2BeatSaber.Editor
{
    public class Vrc2BeatSaberWindow : EditorWindow
    {
        private GameObject _avatarRoot;
        private AvatarDiagnosticReport _report;
        private readonly ExportOptimizationSettings _settings = new ExportOptimizationSettings();

        private List<VrcBsPhysBoneData> _physBones = new List<VrcBsPhysBoneData>();
        private List<bool> _physBoneEnabled = new List<bool>();
        private List<VrcBsColliderData> _colliders = new List<VrcBsColliderData>();

        private int _selectedTab;
        private Vector2 _scrollPos;
        private ExportResult _lastExport;

        private static readonly string[] TabLabels =
        {
            "1. Avatar & Diagnostic",
            "2. Bones & PhysBones",
            "3. Shaders & Optimisation",
            "4. Export Beat Saber"
        };

        [MenuItem("Tools/VRC to Beat Saber Optimizer")]
        public static void OpenWindow()
        {
            var win = GetWindow<Vrc2BeatSaberWindow>("VRC → Beat Saber");
            win.minSize = new Vector2(540f, 620f);
            win.Show();
        }

        private void OnEnable()
        {
            if (string.IsNullOrEmpty(_settings.outputFolder))
            {
                _settings.outputFolder = DetectDefaultBeatSaberAvatarFolder();
            }
        }

        private void OnGUI()
        {
            DrawHeader();

            EditorGUI.BeginChangeCheck();
            _avatarRoot = (GameObject)EditorGUILayout.ObjectField(
                new GUIContent("Avatar VRChat (Scène ou Prefab)", "Glisse la racine de ton avatar VRChat (avec Animator Humanoid)."),
                _avatarRoot,
                typeof(GameObject),
                true);
            if (EditorGUI.EndChangeCheck() && _avatarRoot != null)
            {
                ScanAvatar();
            }

            EditorGUILayout.BeginHorizontal();
            GUI.enabled = _avatarRoot != null;
            if (GUILayout.Button("Analyser l'avatar", GUILayout.Height(26)))
            {
                ScanAvatar();
            }
            if (GUILayout.Button("Ajouter Descriptor VR (Gizmos)", GUILayout.Height(26)))
            {
                EnsureDescriptor();
            }
            GUI.enabled = true;
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(6);
            _selectedTab = GUILayout.Toolbar(_selectedTab, TabLabels, GUILayout.Height(28));
            EditorGUILayout.Space(6);

            _scrollPos = EditorGUILayout.BeginScrollView(_scrollPos);
            switch (_selectedTab)
            {
                case 0: DrawDiagnosticTab(); break;
                case 1: DrawPhysBonesTab(); break;
                case 2: DrawShaderOptTab(); break;
                case 3: DrawExportTab(); break;
            }
            EditorGUILayout.EndScrollView();
        }

        private void DrawHeader()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            var titleStyle = new GUIStyle(EditorStyles.boldLabel) { fontSize = 14 };
            EditorGUILayout.LabelField("VRC → Beat Saber Optimizer (Furry & PhysBones)", titleStyle);
            EditorGUILayout.LabelField(
                "Convertit automatiquement les shaders VRChat (Poiyomi/lilToon/Standard) vers VRCBS/BeatSaberToon et exporte tous les PhysBones du corps en bundle .vrcbs.",
                EditorStyles.wordWrappedMiniLabel);
            EditorGUILayout.EndVertical();
            EditorGUILayout.Space(4);
        }

        private void DrawDiagnosticTab()
        {
            if (_avatarRoot == null || _report == null)
            {
                EditorGUILayout.HelpBox("Glisse ton avatar VRChat ci-dessus puis clique sur « Analyser l'avatar ».", MessageType.Info);
                return;
            }

            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("Résumé de l'avatar", EditorStyles.boldLabel);
            EditorGUILayout.LabelField($"Rig Humanoid : {(_report.hasHumanoidAnimator ? "OK" : "MANQUANT")}");
            EditorGUILayout.LabelField($"Morphologie : {(_report.isDigitigrade ? "Digitigrade (Furry détecté)" : "Plantigrade / Standard")}");
            EditorGUILayout.LabelField($"Taille estimée : {_report.estimatedHeight:F2} m (Yeux : {_report.estimatedViewPosition.y:F2} m)");
            EditorGUILayout.LabelField($"Triangles : {_report.triangleCount:N0}  |  SkinnedMeshes : {_report.skinnedMeshCount}  |  BlendShapes : {_report.blendShapeCount}");
            EditorGUILayout.LabelField($"Matériaux : {_report.materialCount}  |  Shaders source : {_report.shaderNames.Count}");
            EditorGUILayout.LabelField(
                $"PhysBones détectés : {_physBones.Count} (Live: {_report.extraction.liveComponentCount}, YAML récupérés: {_report.extraction.recoveredFromYamlCount}) | Colliders : {_colliders.Count}");
            EditorGUILayout.EndVertical();

            if (_report.warnings.Count > 0)
            {
                EditorGUILayout.Space(4);
                foreach (var w in _report.warnings)
                    EditorGUILayout.HelpBox(w, MessageType.Warning);
            }

            if (_report.shaderNames.Count > 0)
            {
                EditorGUILayout.Space(4);
                EditorGUILayout.LabelField("Shaders VRChat trouvés (seront convertis vers VRCBS/BeatSaberToon) :", EditorStyles.boldLabel);
                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                foreach (var sh in _report.shaderNames)
                    EditorGUILayout.LabelField("• " + sh, EditorStyles.miniLabel);
                EditorGUILayout.EndVertical();
            }
        }

        private void DrawPhysBonesTab()
        {
            if (_avatarRoot == null || _report == null)
            {
                EditorGUILayout.HelpBox("Analyse d'abord ton avatar dans l'onglet 1.", MessageType.Info);
                return;
            }

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Auto-détecter bones Furry manquants (oreilles, queue, fluff...)", GUILayout.Height(24)))
            {
                var detected = VrcYamlPhysBoneExtractor.AutoDetectFurryBones(_avatarRoot, _physBones);
                foreach (var pb in detected)
                {
                    _physBones.Add(pb);
                    _physBoneEnabled.Add(true);
                }
                Debug.Log($"[VRC2BS] {detected.Count} chaînes furry ajoutées.");
            }
            if (GUILayout.Button("Tout cocher", GUILayout.Width(90), GUILayout.Height(24)))
            {
                for (int i = 0; i < _physBoneEnabled.Count; i++) _physBoneEnabled[i] = true;
            }
            if (GUILayout.Button("Tout décocher", GUILayout.Width(100), GUILayout.Height(24)))
            {
                for (int i = 0; i < _physBoneEnabled.Count; i++) _physBoneEnabled[i] = false;
            }
            EditorGUILayout.EndHorizontal();

            int activeCount = _physBoneEnabled.Count(x => x);
            EditorGUILayout.LabelField(
                $"Chaînes PhysBones actives : {activeCount} / {_physBones.Count}  |  Colliders : {_colliders.Count}",
                EditorStyles.boldLabel);

            if (_physBones.Count == 0)
            {
                EditorGUILayout.HelpBox(
                    "Aucun PhysBone trouvé. Clique sur « Auto-détecter bones Furry manquants » ou assure-toi que ton avatar contient ses VRCPhysBone.",
                    MessageType.Warning);
                return;
            }

            for (int i = 0; i < _physBones.Count; i++)
            {
                var pb = _physBones[i];
                int curveCount = CountNonEmptyCurves(pb);
                string limitLabel = pb.limitType switch
                {
                    1 => $"Angle ({pb.maxAngleX:F0}°)",
                    2 => $"Hinge (±{pb.maxAngleX:F0}°)",
                    3 => $"Polar (±{pb.maxAngleX:F0}° / ±{pb.maxAngleZ:F0}°)",
                    _ => "None"
                };
                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                EditorGUILayout.BeginHorizontal();
                _physBoneEnabled[i] = EditorGUILayout.ToggleLeft($"{pb.name}  [{pb.source}]", _physBoneEnabled[i], EditorStyles.boldLabel);
                GUILayout.FlexibleSpace();
                EditorGUILayout.LabelField($"Pull:{pb.pull:F2} Spring:{pb.spring:F2} Grav:{pb.gravity:F2}", EditorStyles.miniLabel, GUILayout.Width(195));
                EditorGUILayout.EndHorizontal();
                EditorGUILayout.LabelField($"Root: {pb.rootTransformPath}  |  Limit: {limitLabel}  |  Courbes: {curveCount}  |  Colliders: {pb.colliderIndices.Count}", EditorStyles.miniLabel);
                EditorGUILayout.EndVertical();
            }
        }

        private void DrawShaderOptTab()
        {
            EditorGUILayout.LabelField("Conversion automatique → VRCBS/BeatSaberToon", EditorStyles.boldLabel);
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            var so = _settings.shaderOptions;
            so.defaultShadowTint = EditorGUILayout.ColorField("Teinte d'ombre par défaut", so.defaultShadowTint);
            so.defaultBrightness = EditorGUILayout.Slider("Luminosité globale", so.defaultBrightness, 0.5f, 1.6f);
            so.defaultRimIntensity = EditorGUILayout.Slider("Intensité Rim Light (fourrure)", so.defaultRimIntensity, 0f, 1f);
            so.defaultBloomAlpha = EditorGUILayout.Slider("Bloom Alpha de base (0 = pas de glow blanc)", so.defaultBloomAlpha, 0f, 1f);
            so.defaultEmissionBloom = EditorGUILayout.Slider("Bloom des émissions", so.defaultEmissionBloom, 0f, 1f);
            so.preserveTransparency = EditorGUILayout.Toggle("Shader transparent pour lunettes / effets", so.preserveTransparency);
            so.keepOriginalEyeAndScreenShaders = EditorGUILayout.Toggle("Garder shader d'origine (Yeux & Écrans)", so.keepOriginalEyeAndScreenShaders);

            int[] sizes = { 0, 1024, 2048, 4096 };
            string[] labels = { "Original (sans redimensionnement)", "1024 px (Ultra léger)", "2048 px (Recommandé VR)", "4096 px (Haute qualité)" };
            so.maxTextureSize = EditorGUILayout.IntPopup("Taille max des textures", so.maxTextureSize, labels, sizes);
            EditorGUILayout.EndVertical();

            if (_avatarRoot != null)
            {
                EditorGUILayout.Space(6);
                EditorGUILayout.LabelField("Conserver le shader d'origine par matériau (Yeux, Écrans, Effets spéciaux)", EditorStyles.boldLabel);
                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                var seenMats = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
                foreach (var rend in _avatarRoot.GetComponentsInChildren<Renderer>(true))
                {
                    if (rend == null) continue;
                    foreach (var mat in rend.sharedMaterials)
                    {
                        if (mat == null || !seenMats.Add(mat.name)) continue;
                        bool autoKept = so.keepOriginalEyeAndScreenShaders && VrcShaderOptimizer.IsEyeOrScreenMaterial(mat, rend.gameObject.name);
                        bool manualKept = so.keepOriginalMaterialNames.Exists(n => string.Equals(n, mat.name, System.StringComparison.OrdinalIgnoreCase));
                        bool isKept = autoKept || manualKept;

                        string shName = mat.shader != null ? mat.shader.name : "(None)";
                        string tag = autoKept ? " [Auto: Yeux/Écran]" : "";
                        EditorGUI.BeginChangeCheck();
                        bool next = EditorGUILayout.ToggleLeft($"{mat.name}{tag}   ({shName})", isKept);
                        if (EditorGUI.EndChangeCheck())
                        {
                            if (next && !manualKept)
                                so.keepOriginalMaterialNames.Add(mat.name);
                            else if (!next)
                                so.keepOriginalMaterialNames.RemoveAll(n => string.Equals(n, mat.name, System.StringComparison.OrdinalIgnoreCase));
                        }
                    }
                }
                EditorGUILayout.EndVertical();
            }

            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField("Optimisation Squelette & Mesh (non destructif)", EditorStyles.boldLabel);
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            _settings.removeInactiveObjects = EditorGUILayout.ToggleLeft("Supprimer les objets/toggles désactivés dans la hiérarchie", _settings.removeInactiveObjects);
            _settings.removeVrcAndUnknownScripts = EditorGUILayout.ToggleLeft("Nettoyer les scripts VRC / scripts manquants", _settings.removeVrcAndUnknownScripts);
            _settings.removeAudioAndLights = EditorGUILayout.ToggleLeft("Supprimer AudioSource / Lights / Colliders Unity inutiles", _settings.removeAudioAndLights);
            _settings.optimizeMeshes = EditorGUILayout.ToggleLeft("Optimiser les buffers de mesh (MeshUtility.Optimize)", _settings.optimizeMeshes);
            _settings.stripUnusedBlendShapes = EditorGUILayout.ToggleLeft("Retirer les BlendShapes inutilisés (conserve clignement & poids actifs)", _settings.stripUnusedBlendShapes);
            _settings.autoDetectFurryBonesIfNone = EditorGUILayout.ToggleLeft("Auto-détecter les bones furry si aucun PhysBone trouvé", _settings.autoDetectFurryBonesIfNone);
            EditorGUILayout.EndVertical();
        }

        private void DrawExportTab()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("Paramètres d'export Beat Saber", EditorStyles.boldLabel);
            _settings.avatarName = EditorGUILayout.TextField("Nom de l'avatar", _settings.avatarName);
            _settings.author = EditorGUILayout.TextField("Auteur", _settings.author);
            _settings.fileName = EditorGUILayout.TextField("Nom du fichier (.vrcbs)", _settings.fileName);

            EditorGUILayout.BeginHorizontal();
            _settings.outputFolder = EditorGUILayout.TextField("Dossier VrcAvatars", _settings.outputFolder);
            if (GUILayout.Button("Parcourir...", GUILayout.Width(90)))
            {
                string picked = EditorUtility.OpenFolderPanel("Choisir le dossier VrcAvatars de Beat Saber", _settings.outputFolder, "");
                if (!string.IsNullOrEmpty(picked))
                    _settings.outputFolder = picked;
            }
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.EndVertical();

            EditorGUILayout.Space(8);

            GUI.enabled = _avatarRoot != null;
            var prevBg = GUI.backgroundColor;
            GUI.backgroundColor = new Color(0.45f, 0.28f, 0.95f);
            if (GUILayout.Button("Optimiser & Exporter l'avatar (.vrcbs)", GUILayout.Height(38)))
            {
                RunExport();
            }
            GUI.backgroundColor = prevBg;
            GUI.enabled = true;

            if (_lastExport != null)
            {
                EditorGUILayout.Space(8);
                if (_lastExport.success)
                {
                    var st = _lastExport.manifest.stats;
                    EditorGUILayout.HelpBox(
                        $"Export réussi !\n" +
                        $"Fichier : {_lastExport.outputBundlePath}\n" +
                        $"Triangles : {st.originalTriangles:N0} → {st.optimizedTriangles:N0}\n" +
                        $"Matériaux convertis : {st.convertedShaders} (VRCBS/BeatSaberToon)\n" +
                        $"PhysBones exportés : {st.physBoneCount}  |  Colliders : {st.colliderCount}\n" +
                        $"Vêtements fusionnés : {st.mergedClothingBones} bones  |  Contraintes (lunettes/props) : {st.resolvedConstraints}\n" +
                        $"Scripts nettoyés : {st.removedMissingScripts}  |  Contacts VRC supprimés : {st.removedContactObjects}  |  BlendShapes retirés : {st.strippedBlendShapes}",
                        MessageType.Info);

                    if (GUILayout.Button("Ouvrir le dossier d'export"))
                    {
                        EditorUtility.RevealInFinder(_lastExport.outputBundlePath);
                    }
                }
                else
                {
                    EditorGUILayout.HelpBox("Erreur d'export : " + _lastExport.errorMessage, MessageType.Error);
                }
            }
        }

        private void ScanAvatar()
        {
            _report = VrcAvatarOptimizer.Analyze(_avatarRoot);
            _physBones = new List<VrcBsPhysBoneData>(_report.extraction.physBones);
            _physBoneEnabled = _physBones.Select(_ => true).ToList();
            _colliders = new List<VrcBsColliderData>(_report.extraction.colliders);

            if (string.IsNullOrWhiteSpace(_settings.avatarName) && _avatarRoot != null)
                _settings.avatarName = _avatarRoot.name;
            if (string.IsNullOrWhiteSpace(_settings.fileName) && _avatarRoot != null)
                _settings.fileName = VrcShaderOptimizer.SanitizeAssetName(_avatarRoot.name).ToLowerInvariant() + ".vrcbs";
        }

        private void EnsureDescriptor()
        {
            if (_avatarRoot == null) return;
            var desc = _avatarRoot.GetComponent<VrcBsAvatarDescriptor>();
            if (desc == null)
            {
                desc = Undo.AddComponent<VrcBsAvatarDescriptor>(_avatarRoot);
                if (_report == null) ScanAvatar();
                desc.avatarName = _avatarRoot.name;
                desc.viewPosition = _report.estimatedViewPosition;
                desc.isDigitigrade = _report.isDigitigrade;
            }
            Selection.activeGameObject = _avatarRoot;
            EditorGUIUtility.PingObject(desc);
        }

        private void RunExport()
        {
            if (_report == null) ScanAvatar();

            var selectedPhysBones = new List<VrcBsPhysBoneData>();
            for (int i = 0; i < _physBones.Count; i++)
            {
                if (i < _physBoneEnabled.Count && _physBoneEnabled[i])
                    selectedPhysBones.Add(_physBones[i]);
            }

            _lastExport = VrcAvatarOptimizer.Export(_avatarRoot, _settings, selectedPhysBones, _colliders);
        }

        private static int CountNonEmptyCurves(VrcBsPhysBoneData pb)
        {
            if (pb == null) return 0;
            int n = 0;
            if (pb.pullCurve != null && pb.pullCurve.Count > 0) n++;
            if (pb.springCurve != null && pb.springCurve.Count > 0) n++;
            if (pb.stiffnessCurve != null && pb.stiffnessCurve.Count > 0) n++;
            if (pb.gravityCurve != null && pb.gravityCurve.Count > 0) n++;
            if (pb.gravityFalloffCurve != null && pb.gravityFalloffCurve.Count > 0) n++;
            if (pb.immobileCurve != null && pb.immobileCurve.Count > 0) n++;
            if (pb.radiusCurve != null && pb.radiusCurve.Count > 0) n++;
            if (pb.maxAngleXCurve != null && pb.maxAngleXCurve.Count > 0) n++;
            if (pb.maxAngleZCurve != null && pb.maxAngleZCurve.Count > 0) n++;
            return n;
        }

        private static string DetectDefaultBeatSaberAvatarFolder()
        {
            // 1. Check BSManager's last-version-launched path (e.g. Steam 1.40.8)
            try
            {
                string bsMgrCfg = Path.Combine(
                    System.Environment.GetFolderPath(System.Environment.SpecialFolder.ApplicationData),
                    "bs-manager",
                    "config.json");
                if (File.Exists(bsMgrCfg))
                {
                    string txt = File.ReadAllText(bsMgrCfg);
                    var m = System.Text.RegularExpressions.Regex.Match(txt, "\"path\"\\s*:\\s*\"([^\"]+)\"");
                    if (m.Success)
                    {
                        string bsPath = m.Groups[1].Value.Replace("\\\\", "\\");
                        if (Directory.Exists(bsPath))
                            return Path.Combine(bsPath, "VrcAvatars");
                    }
                }
            }
            catch { /* ignore */ }

            // 2. Fallback to known Steam / BSManager paths
            string[] candidates =
            {
                @"D:\steam\steamapps\common\Beat Saber\VrcAvatars",
                @"C:\Program Files (x86)\Steam\steamapps\common\Beat Saber\VrcAvatars",
                @"D:\BSManager\BSInstances\1.40.8\VrcAvatars",
                @"D:\BSManager\SharedContent\VrcAvatars",
                @"D:\BSManager\BSInstances\1.47.0\VrcAvatars"
            };
            foreach (string c in candidates)
            {
                string parent = Path.GetDirectoryName(c);
                if (!string.IsNullOrEmpty(parent) && Directory.Exists(parent))
                    return c;
            }
            return Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.Desktop), "VrcAvatars");
        }
    }
}
