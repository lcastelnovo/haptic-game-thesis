using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using WeArt.Components;
using HapticResearch.Levels;
using HapticResearch.Voice;

namespace HapticResearch.EditorTools
{
    // Crea e cabla la scena del Level 3 (segmento) SENZA cablaggi a mano.
    //
    // Parte da una copia di ViveTrackerScene (la base con WEART, Vive Tracker e tavolo, come da
    // workflow in CLAUDE.md; il template NON si tocca), toglie i solidi di esempio e aggiunge:
    //   - mani (rig mouse/demo + componenti sulle mani WEART), modalita' demo, branding, comandi
    //     vocali, menu in-level, flusso di fine livello, logger, pannello F1: COPIATI da Level 1
    //     con gli stessi blocchi del labirinto (LabyrinthSetupTool);
    //   - il segmento: due estremi fissi (A, B), le due parti della striscia, il punto mobile P
    //     e il SegmentManager con i compiti, i suoni e il profilo di feedback.
    // Poi la mette nella Scene List dopo il labirinto.
    //
    // Tutti gli oggetti sono tile piatti o bump bassi sul tavolo (y 0.85): collider trigger,
    // Rigidbody kinematic senza gravita', WeArtTouchableObject con Disable Dynamic Force ON,
    // come da regole CLAUDE.md. Texture e rigidezze sono un PUNTO DI PARTENZA da tarare sul
    // TouchDIVER (costanti qui sotto, poi si ritoccano dall'Inspector).
    //
    // Idempotente: se il SegmentManager esiste, non tocca nulla. "Ricrea segmento" cancella
    // oggetti e manager del segmento e li ricostruisce (per cambiare dimensioni o texture).
    // Da menu oppure headless:
    //   Unity -batchmode -quit -projectPath . -executeMethod HapticResearch.EditorTools.Level3SetupTool.ConfigureHeadless
    public static class Level3SetupTool
    {
        private const string ScenePath = "Assets/Scenes/Level3_Segment.unity";
        private const string TemplatePath = "Assets/Scenes/ViveTrackerScene.unity";
        private const string ProfilePath = "Assets/Settings/Level3/SegmentFeedbackProfile.asset";
        private const string AudioDir = "Assets/Audio/Level3";
        private const string MaterialsDir = "Assets/Materials/Level3";

        // Radici di ViveTrackerScene che sono solidi di esempio (forme da riconoscere, ecc.).
        private static readonly HashSet<string> TemplateSolids = new HashSet<string> { "Cube", "Star", "Prism", "Cylinder" };

        // --- Geometria (m) ---------------------------------------------------------------
        private const float TableTopY = 0.85f;          // piano del tavolo (TableTop in scena)
        private const float SegmentLength = 0.60f;      // A-B, centrato sul tavolo (1.5 x 0.8 m)
        private const float StripHeight = 0.012f;       // la striscia e' un tile quasi piatto
        private const float StripWidth = 0.045f;
        private const float EndHalfLength = 0.015f;     // ingombro degli estremi lungo la striscia
        private const float EndHeight = 0.020f;         // bump basso
        private const float EndWidth = 0.070f;          // piu' larga della striscia: si sente la "sbarra"
        private const float PointRadius = 0.020f;
        private const float PointHeight = 0.025f;

        // --- Tatto: punto di partenza da tarare sul TouchDIVER ---------------------------------
        // TextureType del SDK WEART (0-21). Estremi e parti diversi tra loro: gli estremi sono
        // ruvidi, le due parti hanno una texture ciascuna, P e' liscio ma piu' rigido.
        private const int TexLeftPart = 3;     // FineAluminiumSlow
        private const int TexRightPart = 8;    // RhombAluminiumMedium
        private const int TexEndA = 10;        // CrushedRock
        private const int TexEndB = 14;        // ProfiledRubber
        private const int TexPoint = 20;       // Aluminium (come le forme di Level 1)
        private const float StiffStrip = 0.20f;
        private const float StiffEnd = 0.60f;
        private const float StiffPoint = 0.80f;

        // Colori per l'operatore vedente (il partecipante non li vede).
        private static readonly Color ColEndA = new Color(0.85f, 0.25f, 0.25f);
        private static readonly Color ColEndB = new Color(0.25f, 0.45f, 0.90f);
        private static readonly Color ColLeft = new Color(0.30f, 0.75f, 0.40f);
        private static readonly Color ColRight = new Color(0.95f, 0.65f, 0.20f);
        private static readonly Color ColPoint = new Color(0.95f, 0.85f, 0.20f);

        public static void ConfigureHeadless()
        {
            if (!OpenOrCreateScene(false)) { EditorApplication.Exit(1); return; }
            var scene = SceneManager.GetActiveScene();
            if (!Configure())
            {
                Debug.LogError("[Level3Setup] Configurazione fallita: scena NON salvata.");
                EditorApplication.Exit(1);
                return;
            }
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log("[Level3Setup] Scena salvata.");
        }

        [MenuItem("HapticResearch/Level 3/Crea e configura scena segmento")]
        public static void ConfigureFromMenu()
        {
            if (!OpenOrCreateScene(true)) return;
            if (Configure())
            {
                EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
                AssetDatabase.SaveAssets();
            }
        }

        // Cancella oggetti e manager del segmento e li ricrea (nuove dimensioni, texture, round).
        [MenuItem("HapticResearch/Level 3/Ricrea segmento (oggetti e manager)")]
        public static void RebuildSegment()
        {
            if (!OpenOrCreateScene(true)) return;
            var scene = SceneManager.GetActiveScene();
            foreach (var name in new[] { "Level3Segment", "Level3Manager" })
            {
                var go = LabyrinthSetupTool.FindRoot(scene, name);
                if (go != null) Undo.DestroyObjectImmediate(go);
            }
            if (Configure())
            {
                EditorSceneManager.SaveScene(scene);
                AssetDatabase.SaveAssets();
            }
        }

        // Apre la scena del livello; se manca la crea copiando il template. Con 'interactive'
        // chiede di salvare la scena aperta; headless non puo' chiedere nulla.
        private static bool OpenOrCreateScene(bool interactive)
        {
            if (interactive && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return false;

            bool fresh = false;
            if (!File.Exists(ScenePath))
            {
                if (!File.Exists(TemplatePath))
                {
                    Debug.LogError($"[Level3Setup] Template {TemplatePath} non trovato: impossibile creare la scena.");
                    return false;
                }
                if (!AssetDatabase.CopyAsset(TemplatePath, ScenePath))
                {
                    Debug.LogError($"[Level3Setup] Copia di {TemplatePath} in {ScenePath} fallita.");
                    return false;
                }
                AssetDatabase.Refresh();
                fresh = true;
            }

            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            // I solidi di esempio si tolgono finche' il segmento non e' stato costruito (non solo alla
            // prima copia): se una prima esecuzione e' fallita a meta', la scena resta sporca su disco.
            if (fresh || LabyrinthSetupTool.FindInScene<SegmentManager>(scene) == null)
            {
                int removed = RemoveTemplateSolids(scene);
                if (removed > 0) Debug.Log($"[Level3Setup] Tolti {removed} solidi di esempio del template.");
            }
            return true;
        }

        // Solo su una scena appena copiata: i solidi di esempio del template (forme da
        // riconoscere) non servono qui. Si toglie la radice intera (anche contenitori come Star).
        private static int RemoveTemplateSolids(Scene scene)
        {
            int n = 0;
            foreach (var root in scene.GetRootGameObjects())
            {
                if (!TemplateSolids.Contains(root.name)) continue;
                if (root.GetComponentInChildren<WeArtTouchableObject>(true) == null) continue; // sicurezza: solo oggetti tattili
                Object.DestroyImmediate(root);
                n++;
            }
            if (n > 0) EditorSceneManager.MarkSceneDirty(scene);
            return n;
        }

        public static bool Configure()
        {
            var scene = SceneManager.GetActiveScene();
            if (scene.path != ScenePath)
            {
                Debug.LogError($"[Level3Setup] Apri {ScenePath} prima di lanciare il tool (scena attiva: {scene.path}).");
                return false;
            }

            // Level 1 in additiva SOLO se non e' gia' aperta (in quel caso non va chiusa da qui).
            var level1 = SceneManager.GetSceneByPath(LabyrinthSetupTool.Level1Path);
            bool openedHere = false;
            if (!level1.isLoaded)
            {
                level1 = EditorSceneManager.OpenScene(LabyrinthSetupTool.Level1Path, OpenSceneMode.Additive);
                openedHere = true;
            }
            SceneManager.SetActiveScene(scene); // i nuovi GameObject nascono nella scena giusta

            int changes = 0;
            bool ok = true;
            try
            {
                if (LabyrinthSetupTool.EnsureHands(scene, level1, ref ok)) changes++;
                if (LabyrinthSetupTool.EnsureCopied<HapticResearch.Hands.HandDemoModeController>(scene, level1, "DemoModeManager")) changes++;
                if (LabyrinthSetupTool.EnsureBranding(scene, level1)) changes++;
                if (EnsureVoice(scene, level1)) changes++;
                if (EnsureMainMenu(scene)) changes++;
                if (EnsureLevelFlow(scene)) changes++;
                if (LabyrinthSetupTool.EnsureSessionLogger(scene)) changes++;
                if (LabyrinthSetupTool.EnsureGraspDebugPanel(scene)) changes++;
                if (EnsureSegment(scene)) changes++;
                LabyrinthSetupTool.DisableTrackerDebugger(scene);
                EnsureInBuild();
            }
            finally
            {
                if (openedHere) EditorSceneManager.CloseScene(level1, true); // Level 1 NON viene mai salvata da qui
            }

            if (changes > 0) EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log($"[Level3Setup] Fatto: {changes} blocchi aggiunti/aggiornati.");
            return ok;
        }

        // --- Blocchi comuni (stessa logica del labirinto, id e battute del Level 3) -------------

        private static bool EnsureVoice(Scene scene, Scene level1)
        {
            if (!LabyrinthSetupTool.EnsureCopied<VoiceCommandController>(scene, level1, "VoiceControlManager")) return false;
            var vc = LabyrinthSetupTool.FindInScene<VoiceCommandController>(scene);
            var so = new SerializedObject(vc);
            so.FindProperty("levelId").stringValue = "level3_segment";
            so.FindProperty("manager").objectReferenceValue = null; // auto-find del LevelController
            // Le frasi base sono italiane; qui si aggiungono i sinonimi inglesi del livello.
            SetStrings(so.FindProperty("extraStartPhrases"), "start", "begin", "restart", "new participant");
            SetStrings(so.FindProperty("extraRepeatPhrases"), "repeat", "again", "repeat the task");
            so.ApplyModifiedPropertiesWithoutUndo();
            return true;
        }

        private static bool EnsureMainMenu(Scene scene)
        {
            if (LabyrinthSetupTool.FindInScene<MainMenuManager>(scene) != null) return false;
            var go = LabyrinthSetupTool.NewInScene("MainMenu", scene);
            var menu = go.AddComponent<MainMenuManager>();
            var so = new SerializedObject(menu);
            so.FindProperty("welcomeKey").stringValue = "level3_welcome";
            so.ApplyModifiedPropertiesWithoutUndo();
            return true;
        }

        private static bool EnsureLevelFlow(Scene scene)
        {
            if (LabyrinthSetupTool.FindInScene<LevelFlowController>(scene) != null) return false;
            var go = LabyrinthSetupTool.NewInScene("LevelFlow", scene);
            var flow = go.AddComponent<LevelFlowController>();
            var so = new SerializedObject(flow);
            so.FindProperty("nextSceneName").stringValue = "MainMenu";
            so.FindProperty("nextButtonLabel").stringValue = "Torna al menu";
            so.FindProperty("hintKey").stringValue = "level3_next_hint";
            so.FindProperty("confirmKey").stringValue = "level3_back";
            SetStrings(so.FindProperty("nextPhrases"), "menu", "back to menu", "main menu", "go back");
            so.ApplyModifiedPropertiesWithoutUndo();
            return true;
        }

        // --- Segmento --------------------------------------------------------------------

        private static bool EnsureSegment(Scene scene)
        {
            var existing = LabyrinthSetupTool.FindInScene<SegmentManager>(scene);
            if (existing != null)
            {
                Debug.Log("[Level3Setup] SegmentManager gia' presente: non tocco il segmento (usa 'Ricrea segmento' per ricostruirlo).");
                return false;
            }

            // Contenitore a scala 1 e posizione 0: le parti della striscia vengono
            // ridimensionate dal manager con localScale = misure vere.
            var container = LabyrinthSetupTool.NewInScene("Level3Segment", scene);
            container.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

            float half = SegmentLength * 0.5f;
            var a = CreateTouchable(PrimitiveType.Cube, "Endpoint_A", container.transform,
                new Vector3(-half, TableTopY + EndHeight * 0.5f, 0f), new Vector3(EndHalfLength * 2f, EndHeight, EndWidth),
                GetMaterial("Segment_EndA", ColEndA), TexEndA, StiffEnd, false);
            var b = CreateTouchable(PrimitiveType.Cube, "Endpoint_B", container.transform,
                new Vector3(half, TableTopY + EndHeight * 0.5f, 0f), new Vector3(EndHalfLength * 2f, EndHeight, EndWidth),
                GetMaterial("Segment_EndB", ColEndB), TexEndB, StiffEnd, false);

            // Posizione/misura iniziali delle parti: le riscrive il manager appena parte.
            float stripY = TableTopY + StripHeight * 0.5f;
            var left = CreateTouchable(PrimitiveType.Cube, "Segment_Left", container.transform,
                new Vector3(-half * 0.5f, stripY, 0f), new Vector3(half, StripHeight, StripWidth),
                GetMaterial("Segment_Left", ColLeft), TexLeftPart, StiffStrip, false);
            var right = CreateTouchable(PrimitiveType.Cube, "Segment_Right", container.transform,
                new Vector3(half * 0.5f, stripY, 0f), new Vector3(half, StripHeight, StripWidth),
                GetMaterial("Segment_Right", ColRight), TexRightPart, StiffStrip, false);

            var knob = CreateTouchable(PrimitiveType.Cylinder, "Segment_Point", container.transform,
                new Vector3(0f, TableTopY + PointHeight * 0.5f, 0f), new Vector3(PointRadius * 2f, PointHeight * 0.5f, PointRadius * 2f),
                GetMaterial("Segment_Point", ColPoint), TexPoint, StiffPoint, true);
            var point = knob.AddComponent<SegmentPoint>();
            // Demo (tasto G) e guanti veri cercano una RecognizableShape vicino alla mano: P ne porta
            // una (solo come marcatore, non viene mai colorata) cosi' si afferra senza toccare quei file.
            var marker = knob.AddComponent<RecognizableShape>();
            marker.SetShapeId("segment_point");

            var mgo = LabyrinthSetupTool.NewInScene("Level3Manager", scene);
            var manager = mgo.AddComponent<SegmentManager>();
            var so = new SerializedObject(manager);

            so.FindProperty("pointA").objectReferenceValue = a.transform;
            so.FindProperty("pointB").objectReferenceValue = b.transform;
            so.FindProperty("point").objectReferenceValue = point;
            so.FindProperty("leftPart").objectReferenceValue = left.transform;
            so.FindProperty("rightPart").objectReferenceValue = right.transform;

            so.FindProperty("tableTopY").floatValue = TableTopY;
            so.FindProperty("stripHeight").floatValue = StripHeight;
            so.FindProperty("stripWidth").floatValue = StripWidth;
            so.FindProperty("endpointHalfLength").floatValue = EndHalfLength;
            so.FindProperty("pointRadius").floatValue = PointRadius;

            so.FindProperty("profile").objectReferenceValue = EnsureProfile();
            SetRounds(so.FindProperty("rounds"));

            // Suoni: i sintetici di Assets/Audio/Level3; corretto/sbagliato/completato e il tono del
            // conteggio sono quelli degli altri livelli (stessi segnali ovunque).
            SetClip(so, "tickClip", $"{AudioDir}/tick.wav");
            SetClip(so, "contactClip", $"{AudioDir}/contact.wav");
            SetClip(so, "leaveClip", $"{AudioDir}/leave.wav");
            SetClip(so, "endpointAClip", $"{AudioDir}/endpoint_a.wav");
            SetClip(so, "endpointBClip", $"{AudioDir}/endpoint_b.wav");
            SetClip(so, "pointClip", $"{AudioDir}/point.wav");
            SetClip(so, "grabClip", $"{AudioDir}/grab.wav");
            SetClip(so, "midpointClip", $"{AudioDir}/midpoint.wav");
            SetClip(so, "correctClip", "Assets/Audio/Level1/corretto.mp3");
            SetClip(so, "wrongClip", "Assets/Audio/Level1/errore.mp3");
            SetClip(so, "levelCompleteClip", "Assets/Audio/Level2/exit_fanfare.mp3");
            SetClip(so, "holdLoopClip", "Assets/Audio/tone_250hz_5s.mp3");
            so.ApplyModifiedPropertiesWithoutUndo();

            Debug.Log($"[Level3Setup] Segmento creato: A({-half:0.00}) - B({half:0.00}) m, 4 round, profilo {ProfilePath}.");
            return true;
        }

        // Round di partenza (si cambiano da Inspector): due confronti, punto medio, rapporto 1:2.
        private static void SetRounds(SerializedProperty rounds)
        {
            var defs = new (string id, SegmentRound.Kind kind, float start, float target, float tol, string key)[]
            {
                ("compare_a", SegmentRound.Kind.CompareLengths, 0.35f, 0.50f, 0.02f, "level3_task_compare"),
                ("compare_b", SegmentRound.Kind.CompareLengths, 0.65f, 0.50f, 0.02f, "level3_task_compare"),
                ("midpoint", SegmentRound.Kind.MovePoint, 0.25f, 0.50f, 0.02f, "level3_task_midpoint"),
                ("ratio_1_2", SegmentRound.Kind.MovePoint, 0.75f, 1f / 3f, 0.02f, "level3_task_ratio"),
            };
            rounds.arraySize = defs.Length;
            for (int i = 0; i < defs.Length; i++)
            {
                var el = rounds.GetArrayElementAtIndex(i);
                el.FindPropertyRelative("id").stringValue = defs[i].id;
                el.FindPropertyRelative("kind").enumValueIndex = (int)defs[i].kind;
                el.FindPropertyRelative("startT").floatValue = defs[i].start;
                el.FindPropertyRelative("targetT").floatValue = defs[i].target;
                el.FindPropertyRelative("toleranceMeters").floatValue = defs[i].tol;
                el.FindPropertyRelative("announceKey").stringValue = defs[i].key;
            }
        }

        // Primitiva piatta resa tattile secondo la ricetta di CLAUDE.md: collider trigger,
        // Rigidbody kinematic senza gravita', WeArtTouchableObject con Disable Dynamic Force ON.
        private static GameObject CreateTouchable(PrimitiveType type, string name, Transform parent, Vector3 worldPos,
            Vector3 scale, Material material, int textureType, float stiffness, bool graspable)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = worldPos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = material;

            // Il cilindro ha un CapsuleCollider (si "gonfierebbe" a sfera): meglio un MeshCollider convex.
            var capsule = go.GetComponent<CapsuleCollider>();
            if (capsule != null)
            {
                Object.DestroyImmediate(capsule);
                var mc = go.AddComponent<MeshCollider>();
                mc.sharedMesh = go.GetComponent<MeshFilter>().sharedMesh;
                mc.convex = true;
                mc.isTrigger = true;
            }
            else go.GetComponent<Collider>().isTrigger = true; // il dito attraversa: la sensazione la danno i pad

            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 1f;
            rb.angularDamping = 0.05f;
            rb.useGravity = false;
            rb.isKinematic = true;

            var touchable = go.AddComponent<WeArtTouchableObject>();
            var so = new SerializedObject(touchable);
            SetFloat(so, "_stiffness._value", stiffness);
            SetBool(so, "_stiffness._active", true);
            SetInt(so, "_texture._textureType", textureType);
            SetBool(so, "_texture._active", true);
            SetBool(so, "_texture._forcedVelocity", false);
            SetFloat(so, "_texture._volume", 100f);
            SetBool(so, "_graspable", graspable);
            SetBool(so, "_disableDynamicForce", true); // senza, la forza sulle dita e' sbagliata
            so.ApplyModifiedPropertiesWithoutUndo();

            Undo.RegisterCreatedObjectUndo(go, "Crea segmento Level3");
            return go;
        }

        private static SegmentFeedbackProfile EnsureProfile()
        {
            var profile = AssetDatabase.LoadAssetAtPath<SegmentFeedbackProfile>(ProfilePath);
            if (profile != null) return profile;
            EnsureFolder("Assets/Settings", "Level3");
            profile = ScriptableObject.CreateInstance<SegmentFeedbackProfile>();
            AssetDatabase.CreateAsset(profile, ProfilePath);
            AssetDatabase.SaveAssets();
            return profile;
        }

        private static Material GetMaterial(string name, Color color)
        {
            string path = $"{MaterialsDir}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null) return mat;

            EnsureFolder("Assets/Materials", "Level3");
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            mat = new Material(shader) { name = name };
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        private static void EnsureFolder(string parent, string child)
        {
            if (!AssetDatabase.IsValidFolder($"{parent}/{child}")) AssetDatabase.CreateFolder(parent, child);
        }

        private static void EnsureInBuild()
        {
            foreach (var s in EditorBuildSettings.scenes)
                if (s.path == ScenePath) return;
            var list = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes) { new EditorBuildSettingsScene(ScenePath, true) };
            EditorBuildSettings.scenes = list.ToArray();
            Debug.Log("[Level3Setup] Level3_Segment aggiunta alla Scene List.");
        }

        // --- Util SerializedObject ---------------------------------------------------------

        private static void SetClip(SerializedObject so, string field, string assetPath)
        {
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(assetPath);
            if (clip == null) Debug.LogWarning($"[Level3Setup] Clip mancante: {assetPath} (campo {field}). Lancia Tools/generate_level3_sounds.sh e riapri Unity.");
            so.FindProperty(field).objectReferenceValue = clip;
        }

        private static void SetStrings(SerializedProperty array, params string[] values)
        {
            array.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) array.GetArrayElementAtIndex(i).stringValue = values[i];
        }

        private static SerializedProperty Prop(SerializedObject so, string path)
        {
            var p = so.FindProperty(path);
            if (p == null) Debug.LogWarning($"[Level3Setup] Campo '{path}' non trovato su {so.targetObject.GetType().Name}: l'SDK WEART e' cambiato? Impostalo a mano.");
            return p;
        }

        private static void SetFloat(SerializedObject so, string path, float v) { var p = Prop(so, path); if (p != null) p.floatValue = v; }
        private static void SetBool(SerializedObject so, string path, bool v) { var p = Prop(so, path); if (p != null) p.boolValue = v; }
        private static void SetInt(SerializedObject so, string path, int v) { var p = Prop(so, path); if (p != null) p.intValue = v; }
    }
}
