#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using WeArt.Components;
using WeArt.Core;
using HapticResearch.Audio;
using HapticResearch.Experiment;
using HapticResearch.Haptics;
using HapticResearch.Hands;
using HapticResearch.Levels;

namespace HapticResearch.Debugging
{
    // Prova automatica del Level 4 in Play Mode (solo Editor), senza persone ne' guanti: simula un
    // partecipante in modalita' demo e controlla il risultato dai log di sessione.
    //
    // Cosa fa:
    //   0. dal menu entra nei livelli uno dopo l'altro (Level 1, Labirinto, Level 4) e verifica che il
    //      NarrationManager appartenga sempre alla scena nuova (la voce non deve restare muta);
    //   1. avvia il livello e lo percorre: confronto giusto, confronto sbagliato (nessun tentativo a
    //      raffica col dito fermo), poi punto medio (presa "mouse") e rapporto 1:2 (presa dal bridge);
    //   2. controlla gli eventi scritti nel CSV (risposte, ingressi sulla striscia, fine livello).
    //
    // La mano e' mossa a mano (si spegne HandInputManager e si teletrasporta l'indice), le battute si
    // saltano con StopSpeaking per non aspettare la voce. Si lancia da riga di comando:
    //   Unity -batchmode -nographics -projectPath . -executeMethod HapticResearch.EditorTools.Level4SmokeTool.Run -level4Smoke
    // e il risultato sta nelle righe "[SMOKE]" del log (exit code 0 = tutto ok).
    public class Level4SmokeTest : MonoBehaviour
    {
        private const float TipY = 0.93f; // sopra la striscia ma sotto il margine demo (0.962)

        private readonly List<string> failures = new List<string>();
        private int checks;

        private HandPhysicsController hand;
        private Transform tip;
        private bool handLeft;
        private Vector3? target;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (!Environment.GetCommandLineArgs().Contains("-level4Smoke")) return;
            var go = new GameObject("Level4SmokeTest");
            DontDestroyOnLoad(go);
            go.AddComponent<Level4SmokeTest>();
        }

        private IEnumerator Start()
        {
            float started = Time.realtimeSinceStartup;
            yield return null;
            try { StartCoroutine(Watchdog(started)); } catch { }
            yield return Run();
        }

        private IEnumerator Watchdog(float started)
        {
            while (Time.realtimeSinceStartup - started < 420f) yield return null;
            Debug.LogError("[SMOKE] TIMEOUT: la prova non e' finita in 420 s");
            Finish(1);
        }

        // --- Verifiche ------------------------------------------------------------------

        private void Check(string name, bool ok, string detail = "")
        {
            checks++;
            if (!ok) failures.Add(name);
            Debug.Log($"[SMOKE] {(ok ? "PASS" : "FAIL")} {name}{(string.IsNullOrEmpty(detail) ? "" : "  (" + detail + ")")}");
        }

        private void Finish(int forcedCode = -1)
        {
            int code = forcedCode >= 0 ? forcedCode : (failures.Count == 0 ? 0 : 1);
            Debug.Log($"[SMOKE] RISULTATO: {checks - failures.Count}/{checks} verifiche ok" +
                      (failures.Count > 0 ? ", FALLITE: " + string.Join(" | ", failures) : ""));
            EditorApplication.Exit(code);
        }

        private int Count(string eventType)
        {
            var path = SessionLogger.Instance != null ? SessionLogger.Instance.FilePath : null;
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return -1;
            int n = 0;
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var sr = new StreamReader(fs))
            {
                string line;
                string needle = $",\"{eventType}\",";
                while ((line = sr.ReadLine()) != null) if (line.Contains(needle)) n++;
            }
            return n;
        }

        // --- Percorso ---------------------------------------------------------------------

        private IEnumerator Run()
        {
            // 0. Dal menu ai livelli: il narratore deve appartenere alla scena appena caricata.
            Debug.Log($"[SMOKE] partenza dalla scena '{SceneManager.GetActiveScene().name}'");

            // Menu: il quarto bottone (stessa azione di voce "tre" e tasto 3) deve aprire il Level 4.
            var menu = FindFirstObjectByType<HapticResearch.Menu.MainMenuSceneController>(FindObjectsInactive.Include);
            Check("menu: controller presente", menu != null);
            Check("menu: Level4_Segment e' nella Scene List", Application.CanStreamedLevelBeLoaded("Level4_Segment"));
            if (menu != null)
            {
                // Il Memory tattile (Level 3, indice 2) deve restare raggiungibile: il mio bottone non lo rompe.
                yield return Wait(1.5f);
                menu.SelectLevelByIndex(2);
                float tmem = Time.realtimeSinceStartup;
                while (SceneManager.GetActiveScene().name != "Level3_Memory" && Time.realtimeSinceStartup - tmem < 25f) yield return null;
                yield return Wait(1.0f);
                Check("menu: il terzo bottone (Memory di Luca) apre ancora Level3_Memory", SceneManager.GetActiveScene().name == "Level3_Memory", $"scena attiva '{SceneManager.GetActiveScene().name}'");
                Check("Level3_Memory ha un LevelController", LevelController.Find() != null);

                // Torno al menu e provo il mio bottone.
                HapticResearch.UI.SceneFader.LoadSceneWithFade("MainMenu");
                tmem = Time.realtimeSinceStartup;
                while (SceneManager.GetActiveScene().name != "MainMenu" && Time.realtimeSinceStartup - tmem < 25f) yield return null;
                yield return Wait(1.5f);
                menu = FindFirstObjectByType<HapticResearch.Menu.MainMenuSceneController>(FindObjectsInactive.Include);
                Check("ritorno al menu dal Memory", menu != null);
                if (menu == null) { Finish(); yield break; }

                menu.SelectLevelByIndex(3);
                float tm = Time.realtimeSinceStartup;
                while (SceneManager.GetActiveScene().name != "Level4_Segment" && Time.realtimeSinceStartup - tm < 25f) yield return null;
                yield return Wait(1.0f);
                Check("menu: il quarto bottone apre Level4_Segment", SceneManager.GetActiveScene().name == "Level4_Segment", $"scena attiva '{SceneManager.GetActiveScene().name}'");
                var nmMenu = NarrationManager.Instance;
                Check("menu -> Level 4: narratore nella scena nuova", nmMenu != null && nmMenu.gameObject.scene.name == "Level4_Segment");
            }
            foreach (var sceneName in new[] { "Level1_ShapeRecognition", "Labyrinth", "Level4_Segment" })
            {
                yield return LoadAndCheckNarrator(sceneName);
            }

            // 1. Level 4: configurazione e voci
            var mgr = FindFirstObjectByType<SegmentManager>(FindObjectsInactive.Include);
            var point = FindFirstObjectByType<SegmentPoint>(FindObjectsInactive.Include);
            Check("scena Level 4 ha SegmentManager e SegmentPoint", mgr != null && point != null);
            if (mgr == null || point == null) { Finish(); yield break; }
            Check("stato iniziale non e' un errore di configurazione", !mgr.StatusLine.Contains("NON CONFIGURATO"), mgr.StatusLine);

            var nm = NarrationManager.Instance;
            foreach (var key in new[] { "level4_welcome", "level4_intro", "level4_task_compare", "level4_task_midpoint",
                                        "level4_task_ratio", "level4_correct", "level4_try_again", "level4_complete",
                                        "level4_next_hint", "level4_back", "menu_start_level4" })
                Check($"traccia vocale '{key}' presente", nm != null && nm.Has(key));

            // 2. Mano demo
            yield return AcquireHand();
            Check("mano demo attiva e punta trovata", hand != null && tip != null);
            if (hand == null || tip == null) { Finish(); yield break; }

            target = new Vector3(-0.45f, TipY, 0f); // fuori dalla striscia
            yield return Wait(0.3f);

            // 3. Avvio
            mgr.StartLevel();
            yield return Wait(0.6f);
            Check("StartLevel porta il livello in corsa", mgr.IsRunning, mgr.StatusLine);
            Check("log level_start scritto", Count("level_start") == 1, $"count={Count("level_start")}");
            Check("round 1 e' il confronto 'compare_a'", mgr.StatusLine.Contains("compare_a"), mgr.StatusLine);
            Debug.Log($"[SMOKE] info: IsSpeaking dopo l'avvio = {nm.IsSpeaking} (false = nessun dispositivo audio in batch)");

            // 3a. Confronto A: P a t=0.35, la parte DESTRA e' la piu' lunga. Sbaglio apposta (sinistra).
            int enterBefore = Count("strip_enter");
            nm.StopSpeaking();
            yield return Sweep(-0.45f, 0.28f, 1.8f);
            int enterDelta = Count("strip_enter") - enterBefore;
            Check("una sola punta per mano: ingresso sulla striscia registrato poche volte", enterDelta >= 1 && enterDelta <= 3, $"strip_enter +{enterDelta}");
            yield return Sweep(0.28f, -0.20f, 1.0f);
            yield return Hold(-0.20f, 3.7f);
            Check("confronto: dito fermo sulla parte corta = risposta sbagliata", Count("answer_wrong") == 1, $"wrong={Count("answer_wrong")}");

            // niente tentativi a raffica: dito fermo 12 s, il conteggio non deve salire
            nm.StopSpeaking();
            yield return Hold(-0.20f, 12f);
            Check("dopo l'errore il dito fermo NON ripete la risposta", Count("answer_wrong") == 1, $"wrong={Count("answer_wrong")}");
            Check("e il livello e' ancora al round 1", mgr.StatusLine.Contains("compare_a"), mgr.StatusLine);

            // riesploro e rispondo giusto (destra)
            yield return Sweep(-0.20f, 0.28f, 1.5f);
            nm.StopSpeaking();
            yield return Hold(0.18f, 3.7f);
            Check("confronto: dito sulla parte lunga = risposta giusta", Count("answer_correct") == 1, $"correct={Count("answer_correct")}");

            // 3b. Confronto B: P a t=0.65, la parte SINISTRA e' la piu' lunga.
            nm.StopSpeaking();
            yield return Wait(0.3f);
            Check("round 2 e' 'compare_b'", mgr.StatusLine.Contains("compare_b"), mgr.StatusLine);
            yield return Sweep(0.18f, -0.28f, 1.5f);
            yield return Sweep(-0.28f, 0.28f, 1.5f);
            yield return Sweep(0.28f, -0.10f, 1.0f);
            nm.StopSpeaking();
            yield return Hold(-0.10f, 3.7f);
            Check("confronto B risposto giusto", Count("answer_correct") == 2, $"correct={Count("answer_correct")}");

            // 3c. Punto medio: presa "mouse" (IGrabbable.OnGrab con il grabPoint della mano)
            nm.StopSpeaking();
            yield return Wait(0.3f);
            Check("round 3 e' 'midpoint'", mgr.StatusLine.Contains("midpoint"), mgr.StatusLine);
            float p0 = mgr.PointT;
            yield return Sweep(0.0f, -0.15f, 1.0f); // P sta a t=0.25 => x=-0.15
            var grab = hand.GetComponentInChildren<HandGrabController>(true);
            Check("la mano ha un grabPoint", grab != null && grab.grabPoint != null);
            point.OnGrab(grab.grabPoint);
            yield return Wait(0.3f);
            yield return Sweep(-0.15f, 0.0f, 1.5f);
            Check("P segue la mano lungo la striscia (t ~ 0.5)", Mathf.Abs(mgr.PointT - 0.5f) < 0.05f, $"t={mgr.PointT:0.000} partito da {p0:0.000}");
            nm.StopSpeaking();
            yield return Hold(0.0f, 3.9f);
            Check("punto medio risposto giusto (presa mouse)", Count("answer_correct") == 3, $"correct={Count("answer_correct")}");

            // 3d. Rapporto 1:2: presa dal bridge (come demo tasto G e guanti veri)
            nm.StopSpeaking();
            yield return Wait(0.3f);
            Check("round 4 e' 'ratio_1_2'", mgr.StatusLine.Contains("ratio_1_2"), mgr.StatusLine);
            yield return Sweep(0.0f, 0.15f, 1.0f); // P a t=0.75 => x=0.15
            var bridge = WeArtGraspBridge.Instance;
            Check("WeArtGraspBridge presente", bridge != null);
            bridge.SetDemoGrasp(point.gameObject, handLeft); // come il tasto G della demo
            yield return Wait(0.3f);
            yield return Sweep(0.15f, -0.10f, 1.5f);
            Check("P segue la mano col grasp del bridge (t ~ 0.333)", Mathf.Abs(mgr.PointT - 1f / 3f) < 0.05f, $"t={mgr.PointT:0.000}");
            nm.StopSpeaking();
            yield return Hold(-0.10f, 3.9f);
            Check("rapporto 1:2 risposto giusto (presa bridge)", Count("answer_correct") == 4, $"correct={Count("answer_correct")}");

            // 4. Fine livello
            yield return Wait(0.5f);
            Check("livello completato", mgr.IsComplete, mgr.StatusLine);
            Check("log level_complete scritto", Count("level_complete") == 1, $"count={Count("level_complete")}");
            Check("nessun round mancante nei log", Count("round_start") == 4, $"round_start={Count("round_start")}");

            // 5. Riavvio dallo stato completato (nuovo partecipante)
            mgr.StartLevel();
            yield return Wait(0.6f);
            Check("riavvio da livello completato", mgr.IsRunning && mgr.StatusLine.Contains("compare_a"), mgr.StatusLine);

            Finish();
        }

        private IEnumerator LoadAndCheckNarrator(string sceneName)
        {
            var before = NarrationManager.Instance;
            string beforeScene = before != null ? before.gameObject.scene.name : "(nessuno)";
            // Stesso percorso del gioco (menu e fine livello): SceneFader = LoadSceneAsync con
            // attivazione ritardata. Con LoadScene diretto l'ordine di distruzione e' diverso.
            HapticResearch.UI.SceneFader.LoadSceneWithFade(sceneName);
            float t0 = Time.realtimeSinceStartup;
            while (SceneManager.GetActiveScene().name != sceneName && Time.realtimeSinceStartup - t0 < 20f) yield return null;
            yield return Wait(1.5f);
            var nm = NarrationManager.Instance;
            bool ok = nm != null && nm.gameObject.scene.name == sceneName && nm.gameObject.activeInHierarchy;
            Check($"{sceneName}: narratore presente nella scena nuova (prima era: {beforeScene})", ok,
                  nm == null ? "Instance nullo: livello muto" : $"scena narratore '{nm.gameObject.scene.name}'");

            // Il livello deve partire davvero quando l'operatore preme "Avvia" (stesso StartLevel di
            // Invio, bottone HUD e comando vocale). Level 4 si prova piu' sotto, a fondo.
            if (sceneName != "Level4_Segment")
            {
                var level = LevelController.Find();
                Check($"{sceneName}: ha un LevelController", level != null);
                if (level != null)
                {
                    level.StartLevel();
                    yield return Wait(0.8f);
                    Check($"{sceneName}: StartLevel porta il livello in corsa", level.IsRunning, level.StatusLine);
                }
            }
        }

        // --- Mano demo ----------------------------------------------------------------------

        private IEnumerator AcquireHand()
        {
            float t0 = Time.realtimeSinceStartup;
            HandInputManager input = null;
            while (Time.realtimeSinceStartup - t0 < 10f)
            {
                input = FindFirstObjectByType<HandInputManager>(FindObjectsInactive.Include);
                if (input != null && HandDemoModeController.Exists && HandDemoModeController.DemoActive) break;
                yield return null;
            }
            if (input == null) yield break;

            input.enabled = false; // niente mouse: la mano la muoviamo noi
            handLeft = input.IsLeftActive;
            hand = handLeft ? input.leftHand : input.rightHand;
            if (hand == null) yield break;
            var rb = hand.GetComponent<Rigidbody>();
            if (rb != null) rb.isKinematic = true;

            // Stessa scelta del manager: indice piu' lontano dalla radice della mano.
            float best = -1f;
            foreach (var h in hand.GetComponentsInChildren<WeArtHapticObject>(true))
            {
                if ((h.ActuationPoints & ActuationPointFlags.Index) == 0) continue;
                float d = (h.transform.position - hand.transform.position).sqrMagnitude;
                if (d > best) { best = d; tip = h.transform; }
            }
            Debug.Log($"[SMOKE] info: mano {(handLeft ? "sinistra" : "destra")}, punte Index sulla mano = " +
                      hand.GetComponentsInChildren<WeArtHapticObject>(true).Count(h => (h.ActuationPoints & ActuationPointFlags.Index) != 0));
        }

        private void Update()
        {
            if (hand == null || tip == null || !target.HasValue) return;
            var pos = hand.transform.position + (target.Value - tip.position);
            hand.transform.position = pos;
            var rb = hand.GetComponent<Rigidbody>();
            if (rb != null) rb.position = pos;
        }

        private IEnumerator Wait(float seconds)
        {
            float t0 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t0 < seconds) yield return null;
        }

        // Porta la punta da x0 a x1 (lungo l'asse della striscia, z=0) in 'seconds'.
        private IEnumerator Sweep(float x0, float x1, float seconds)
        {
            float t0 = Time.realtimeSinceStartup;
            while (true)
            {
                float k = Mathf.Clamp01((Time.realtimeSinceStartup - t0) / seconds);
                target = new Vector3(Mathf.Lerp(x0, x1, k), TipY, 0f);
                if (k >= 1f) break;
                yield return null;
            }
        }

        private IEnumerator Hold(float x, float seconds)
        {
            target = new Vector3(x, TipY, 0f);
            yield return Wait(seconds);
        }
    }
}
#endif
