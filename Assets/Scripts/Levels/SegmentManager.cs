using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using WeArt.Components;
using WeArt.Core;
using HapticResearch.Audio;
using HapticResearch.Experiment;
using HapticResearch.Geometry;
using HapticResearch.Haptics;
using HapticResearch.Hands;
using HapticResearch.UI;

namespace HapticResearch.Levels
{
    // Level 4 - Segmento (geometria dinamica accessibile).
    //
    // Sul tavolo c'e' una striscia piatta con due estremi fissi (A a sinistra, B a destra) e un
    // punto mobile P che la divide in due parti. Il partecipante non vedente la esplora con
    // l'indice: ogni parte ha la sua texture (WeArtTouchableObject), ogni tot centimetri sente
    // una tacca (grave a sinistra di P, acuta a destra: contandole confronta le lunghezze),
    // gli estremi e P hanno ciascuno il proprio suono. P si afferra e si fa scorrere SOLO lungo
    // la striscia (la mano viene proiettata sull'asse A-B).
    //
    // Compiti a round (vedi SegmentRound): confrontare le due parti, portare P al punto medio,
    // a un rapporto dato. La risposta si da' TENENDO FERMO per qualche secondo (come l'hold di
    // Level 1), con un tono che sale mentre il conteggio avanza.
    //
    // Funziona identico con mani demo (mouse) e guanti con tracker: la logica e' sul piano XZ
    // del tavolo e legge le punte dell'indice come il labirinto (demo ON -> mani sotto
    // HandManager, demo OFF -> mani WEART/Hands). Non fa nessun blocco fisico: il dito puo'
    // attraversare gli oggetti, la sensazione la danno i pad aptici.
    public class SegmentManager : LevelController
    {
        private enum State { Idle, Running, LevelComplete }
        private enum Zone { None, EndA, EndB, Point, Left, Right }

        [Header("Identita' (HUD operatore)")]
        [SerializeField] private int levelNumber = 4;
        [SerializeField] private string levelTitle = "Segmento";
        [SerializeField] private string levelId = "level4_segment";

        [Header("Geometria (la crea il Level4SetupTool)")]
        [SerializeField] private Transform pointA;
        [SerializeField] private Transform pointB;
        [SerializeField] private SegmentPoint point;
        [Tooltip("Parte A-P della striscia (cubo unitario, il manager la ridimensiona).")]
        [SerializeField] private Transform leftPart;
        [Tooltip("Parte P-B della striscia.")]
        [SerializeField] private Transform rightPart;

        [Tooltip("Piano del tavolo (y).")]
        [SerializeField] private float tableTopY = 0.85f;
        [SerializeField] private float stripHeight = 0.012f;
        [SerializeField] private float stripWidth = 0.045f;
        [Tooltip("Mezza lunghezza (m) dell'ingombro di un estremo lungo la striscia.")]
        [SerializeField] private float endpointHalfLength = 0.015f;
        [Tooltip("Raggio (m) del bottone P.")]
        [SerializeField] private float pointRadius = 0.02f;
        [Tooltip("Distanza minima (m) di P da ciascun estremo: P non puo' sovrapporsi agli estremi.")]
        [SerializeField] private float pointMargin = 0.06f;

        [Header("Rilevamento delle punte (piano del tavolo)")]
        [Tooltip("Altezza (m) sopra la striscia entro cui la punta conta come 'sul tavolo' con mani vere/tracker.")]
        [SerializeField] private float contactHeight = 0.04f;

        [Tooltip("Come sopra ma con le mani demo (mouse): a riposo la punta sta ~9 cm sopra il tavolo, quindi il margine e' piu' largo.")]
        [SerializeField] private float demoContactHeight = 0.10f;

        [Tooltip("Margine laterale (m) oltre la meta' della larghezza entro cui il dito conta come sulla striscia.")]
        [SerializeField] private float lateralMargin = 0.01f;

        [Tooltip("Isteresi (m) per uscire dalla striscia: evita il tremolio ai bordi.")]
        [SerializeField] private float exitHysteresis = 0.006f;

        [Tooltip("Distanza (m) da A o B entro cui la punta e' nella zona dell'estremo.")]
        [SerializeField] private float endpointZone = 0.035f;

        [Tooltip("Distanza (m) da P entro cui la punta e' nella zona del punto.")]
        [SerializeField] private float pointZone = 0.035f;

        [Header("Compiti")]
        [SerializeField] private List<SegmentRound> rounds = new List<SegmentRound>();
        [Tooltip("Ordine casuale dei round (OFF = ordine della lista, piu' confrontabile tra partecipanti).")]
        [SerializeField] private bool shuffleRounds = false;

        [Header("Feedback (regolabile per partecipante)")]
        [Tooltip("Profilo del feedback sonoro. Se vuoto usa i valori di default dell'asset.")]
        [SerializeField] private SegmentFeedbackProfile profile;

        [Header("Controlli operatore")]
        [SerializeField] private KeyCode startKey = KeyCode.Return;
        [SerializeField] private KeyCode repeatKey = KeyCode.R;
        [Tooltip("Salta il round corrente (operatore: partecipante bloccato). Viene loggato.")]
        [SerializeField] private KeyCode skipRoundKey = KeyCode.K;
        [SerializeField] private bool autoStart = false;

        [Header("Suoni 2D")]
        [SerializeField] private AudioClip tickClip;
        [SerializeField] private AudioClip contactClip;
        [SerializeField] private AudioClip leaveClip;
        [SerializeField] private AudioClip endpointAClip;
        [SerializeField] private AudioClip endpointBClip;
        [SerializeField] private AudioClip pointClip;
        [SerializeField] private AudioClip grabClip;
        [SerializeField] private AudioClip midpointClip;
        [SerializeField] private AudioClip correctClip;
        [SerializeField] private AudioClip wrongClip;
        [SerializeField] private AudioClip levelCompleteClip;
        [Tooltip("Tono che sale mentre si tiene fermo (conteggio della risposta).")]
        [SerializeField] private AudioClip holdLoopClip;

        [Header("Logging")]
        [Tooltip("Se null prova ad usare SessionLogger.Instance.")]
        [SerializeField] private SessionLogger sessionLogger;
        [Tooltip("Ogni quanti secondi si logga la posizione di P mentre lo si trascina.")]
        [SerializeField] private float moveLogInterval = 0.25f;

        // --- stato ---
        private State state = State.Idle;
        private SegmentAxis axis;
        private float t = 0.5f; // posizione di P (0 = A, 1 = B)

        private readonly List<int> roundOrder = new List<int>();
        private int roundIndex = -1;
        private SegmentRound round;
        private int attempts;
        private int totalAttempts;
        private float roundStartTime;
        private float levelStartTime = -1f;
        private float levelEndTime = -1f;
        private float stripContactSeconds;
        private bool visitedLeft;   // confronto: il dito deve aver toccato ENTRAMBE le parti prima di poter rispondere
        private bool visitedRight;

        // trascinamento di P
        private bool dragging;
        private string dragSource = "-";
        private float dragOffset;
        private float nextMoveLogTime;
        private float lastLoggedT = -1f;

        // risposta (tenere fermo)
        private bool armed;
        private float armRefT;
        private float holdRefT;
        private float holdTimer;
        private bool holdAudioOn;
        private Transform dwellTip;
        private Zone dwellZone;
        private Vector3 dwellRef;

        // mani
        private struct Probe { public Transform tip; public bool demo; public bool left; }
        private struct ActiveTip { public Transform tr; public bool demo; public bool left; }
        private sealed class TipState
        {
            public bool onStrip;
            public Zone zone;
            public int tickIndex;
            public int stamp;
        }
        private readonly List<Probe> probes = new List<Probe>();
        private readonly List<ActiveTip> activeTips = new List<ActiveTip>();
        private readonly Dictionary<Transform, TipState> tipStates = new Dictionary<Transform, TipState>();
        private readonly List<Transform> staleTips = new List<Transform>();
        private bool probesDemoState;
        private bool probesCollected;
        private int frameStamp;

        private string configError; // scena non cablata: lo vede l'HUD, lo sente l'operatore
        private WeArtGraspBridge graspBridge;
        private HandInputManager handInput; // quale mano demo e' attiva (solo quella conta in demo)
        private AudioSource sfxSource;
        private AudioSource tickSource;  // sorgente separata: il pitch del tick non tocca gli altri suoni
        private AudioSource holdSource;

        // --- LevelController ---
        public override string LevelId => levelId;
        public override int LevelNumber => levelNumber;
        public override string LevelTitle => levelTitle;
        public override bool IsRunning => state == State.Running;
        public override bool IsComplete => state == State.LevelComplete;
        public float PointT => t;

        public override string StatusLine
        {
            get
            {
                switch (state)
                {
                    case State.Running:
                        return $"round {Mathf.Clamp(roundIndex + 1, 1, roundOrder.Count)}/{roundOrder.Count} ({round?.Id}): " +
                               $"sx {F(axis.Length * t * 100f, "0.0")} cm, dx {F(axis.Length * (1f - t) * 100f, "0.0")} cm, tentativi {attempts}";
                    case State.LevelComplete: return $"completato, tentativi {totalAttempts}";
                    default: return configError ?? "in attesa di avvio";
                }
            }
        }

        public override float ElapsedSeconds
        {
            get
            {
                if (levelStartTime < 0f) return 0f;
                float end = levelEndTime >= 0f ? levelEndTime : Time.time;
                return end - levelStartTime;
            }
        }

        private SegmentFeedbackProfile Prof => profile;

        void Awake()
        {
            NarrationManager.EnsureInScene(gameObject); // vedi il commento dell'helper: Instance puo' essere quello del menu
            if (sessionLogger == null) sessionLogger = SessionLogger.Instance;
            if (profile == null) profile = ScriptableObject.CreateInstance<SegmentFeedbackProfile>();

            // Bridge per la presa delle mani WEART e della demo (tasto G): usa quello in scena o lo crea.
            graspBridge = WeArtGraspBridge.Instance;
            if (graspBridge == null)
            {
                var found = FindObjectsByType<WeArtGraspBridge>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                graspBridge = found.Length > 0 ? found[0] : gameObject.AddComponent<WeArtGraspBridge>();
            }

            sfxSource = NewSource(false);
            tickSource = NewSource(false);
            holdSource = NewSource(true);
            holdSource.clip = holdLoopClip;
        }

        private AudioSource NewSource(bool loop)
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.spatialBlend = 0f; // 2D: si sente sempre
            s.playOnAwake = false;
            s.loop = loop;
            s.volume = 1f; // il volume lo passa PlayOneShot
            return s;
        }

        void Start()
        {
            configError = Validate();
            if (configError != null) Debug.LogWarning($"[Segment] {configError}");
            t = SegmentMath.ClampT(0.5f, axis.Length, pointMargin);
            ApplyLayout();
            if (autoStart) StartLevel();
        }

        void Update()
        {
            RefreshAxis();

            if (state == State.Idle || state == State.LevelComplete)
            {
                // Come gli altri livelli: l'avvio dall'operatore passa dalla calibrazione del guanto
                // (RequestStart); StartLevel diretto resta per autoStart e per la prova automatica.
                if (Input.GetKeyDown(startKey) || Input.GetKeyDown(KeyCode.KeypadEnter)) RequestStart();
                else if (state == State.LevelComplete && Input.GetKeyDown(repeatKey)) RepeatAnnouncement();
                return;
            }

            if (Input.GetKeyDown(repeatKey)) RepeatAnnouncement();
            if (Input.GetKeyDown(skipRoundKey)) SkipRound();
            if (state != State.Running) return;

            GatherActiveTips();
            UpdateDrag();
            UpdateTips();
            UpdateAnswer();
        }

        // --- Ciclo del livello ------------------------------------------------------

        // Scena cablata? Ritorna il motivo se manca qualcosa (null = tutto a posto).
        private string Validate()
        {
            RefreshAxis();
            if (pointA == null || pointB == null) return "NON CONFIGURATO: mancano gli estremi A/B, lancia Level4SetupTool";
            if (point == null) return "NON CONFIGURATO: manca il punto P, lancia Level4SetupTool";
            if (leftPart == null || rightPart == null) return "NON CONFIGURATO: mancano le parti della striscia, lancia Level4SetupTool";
            if (rounds.Count == 0) return "NON CONFIGURATO: nessun round in lista";
            if (!axis.IsValid) return "NON CONFIGURATO: A e B coincidono";
            return null;
        }

        public override void StartLevel()
        {
            configError = Validate();
            if (configError != null)
            {
                // Mai in silenzio: l'HUD mostra il motivo e si sente un segnale di errore.
                Debug.LogWarning($"[Segment] {configError}");
                VoiceSubtitles.ReportSaid($"[{configError}]", 3f);
                PlaySfx(wrongClip);
                return;
            }

            // Nuova partita da qualunque stato: niente prese pendenti.
            if (graspBridge != null) graspBridge.Clear();
            point.ForceRelease();
            EndDrag(false);
            ResetAnswerState();

            BuildRoundOrder();
            roundIndex = -1;
            totalAttempts = 0;
            levelStartTime = Time.time;
            levelEndTime = -1f;
            probesCollected = false;

            // Istruzioni parlate; l'annuncio del primo compito viene ACCODATO (non le taglia).
            Voice("level4_intro", false);
            Log("level_start", $"{{\"rounds\":{rounds.Count},\"length\":{F(axis.Length, "0.000")}}}");
            NextRound();
        }

        private void BuildRoundOrder()
        {
            roundOrder.Clear();
            for (int i = 0; i < rounds.Count; i++) roundOrder.Add(i);
            if (!shuffleRounds) return;
            for (int i = roundOrder.Count - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                (roundOrder[i], roundOrder[j]) = (roundOrder[j], roundOrder[i]);
            }
        }

        private void NextRound(bool queueAnnounce = true)
        {
            roundIndex++;
            if (roundIndex >= roundOrder.Count)
            {
                LevelComplete();
                return;
            }

            round = rounds[roundOrder[roundIndex]];
            state = State.Running;
            attempts = 0;
            roundStartTime = Time.time;
            stripContactSeconds = 0f;
            visitedLeft = visitedRight = false;

            if (graspBridge != null) graspBridge.Clear();
            point.ForceRelease();
            EndDrag(false);
            ResetAnswerState();

            point.SetCanBeHeld(round.RoundKind == SegmentRound.Kind.MovePoint);
            t = SegmentMath.ClampT(round.StartT, axis.Length, pointMargin);
            ApplyLayout();
            armRefT = t;
            armed = false;

            Voice(round.AnnounceKey, queueAnnounce); // in coda dopo istruzioni o "giusto"; con K (salto) subito, senza accumulare
            Log("round_start", $"{{\"round\":{roundIndex + 1},\"id\":\"{round.Id}\",\"kind\":\"{round.RoundKind}\"," +
                               $"\"startT\":{F(t, "0.000")},\"targetT\":{F(round.TargetT, "0.000")}}}");
        }

        public override void RepeatAnnouncement()
        {
            switch (state)
            {
                case State.Running: if (round != null) Voice(round.AnnounceKey, false); break;
                case State.LevelComplete: Voice("level4_next_hint", false); break;
            }
        }

        private void SkipRound()
        {
            if (state != State.Running || round == null) return;
            Log("round_skipped", $"{{\"round\":{roundIndex + 1},\"id\":\"{round.Id}\",\"attempts\":{attempts}}}");
            NextRound(false);
        }

        private void LevelComplete()
        {
            state = State.LevelComplete;
            levelEndTime = Time.time;
            round = null;
            EndDrag(false);
            ResetAnswerState();
            point.SetCanBeHeld(false);
            Voice("level4_complete", true, levelCompleteClip); // dopo l'ultimo "giusto" accodato
            Log("level_complete", $"{{\"rounds\":{roundOrder.Count},\"attempts\":{totalAttempts},\"timeSec\":{F(ElapsedSeconds)}}}");
        }

        // --- Geometria / layout -----------------------------------------------------

        private void RefreshAxis()
        {
            if (pointA != null && pointB != null) axis = new SegmentAxis(pointA.position, pointB.position);
        }

        // Posiziona P e le due parti della striscia in funzione di t. Le parti vanno da
        // un estremo al bordo di P senza sovrapporsi (cosi' i pad aptici non si mescolano).
        private void ApplyLayout()
        {
            if (!axis.IsValid) return;

            var dir = pointB.position - pointA.position;
            dir.y = 0f;
            // Rotazione attorno a Y che porta +X lungo A->B (robusta anche con A a destra di B).
            var rot = Quaternion.Euler(0f, Mathf.Atan2(-dir.z, dir.x) * Mathf.Rad2Deg, 0f);
            float length = axis.Length;
            float pS = t * length;

            if (point != null)
                point.transform.position = axis.PointAt(t, point.transform.position.y);

            float stripY = tableTopY + stripHeight * 0.5f;
            PlacePart(leftPart, endpointHalfLength, pS - pointRadius, stripY, rot);
            PlacePart(rightPart, pS + pointRadius, length - endpointHalfLength, stripY, rot);
        }

        private void PlacePart(Transform part, float from, float to, float y, Quaternion rot)
        {
            if (part == null) return;
            float len = Mathf.Max(0.001f, to - from);
            float mid = (from + to) * 0.5f;
            part.SetPositionAndRotation(axis.PointAt(mid / axis.Length, y), rot);
            part.localScale = new Vector3(len, stripHeight, stripWidth);
        }

        // --- Trascinamento di P ----------------------------------------------------

        private void UpdateDrag()
        {
            bool canDrag = round != null && round.RoundKind == SegmentRound.Kind.MovePoint && axis.IsValid;
            if (!canDrag || !TryGetHolderPosition(out Vector3 holderPos, out string source))
            {
                if (dragging) EndDrag(true);
                return;
            }

            float s = axis.ParameterOf(holderPos);
            if (!dragging || source != dragSource) BeginDrag(s, source);

            float newT = SegmentMath.ClampT(s + dragOffset, axis.Length, pointMargin);
            if (!Mathf.Approximately(newT, t))
            {
                float prev = t;
                t = newT;
                ApplyLayout();
                if (Prof.midpointCue && (prev - 0.5f) * (t - 0.5f) < 0f) PlaySfx(midpointClip);
            }

            // Posizione di P nel log: solo se e' cambiata dall'ultima riga (tenerlo fermo non riempie il file).
            if (Time.time >= nextMoveLogTime && !Mathf.Approximately(t, lastLoggedT))
            {
                nextMoveLogTime = Time.time + Mathf.Max(0.05f, moveLogInterval);
                lastLoggedT = t;
                Log("point_move", $"{{\"t\":{F(t, "0.000")},\"left\":{F(axis.Length * t, "0.000")},\"right\":{F(axis.Length * (1f - t), "0.000")}}}");
            }
        }

        // La presa arriva da due strade: IGrabbable (click del mouse, guanto simulato: il
        // SegmentPoint conosce il punto di presa) oppure il WeArtGraspBridge (guanti veri e
        // tasto G della demo): in quel caso la posizione e' la punta dell'indice di quel lato.
        private bool TryGetHolderPosition(out Vector3 pos, out string source)
        {
            pos = default;
            source = null;

            if (point.Holder != null && point.Holder.gameObject.activeInHierarchy)
            {
                pos = point.Holder.position;
                source = "mouse";
                return true;
            }

            if (graspBridge == null) return false;
            if (IsPoint(graspBridge.LeftGrasped) && TryGetTip(true, out pos)) { source = "weart_sx"; return true; }
            if (IsPoint(graspBridge.RightGrasped) && TryGetTip(false, out pos)) { source = "weart_dx"; return true; }
            return false;
        }

        private bool IsPoint(GameObject go) => go != null && go.GetComponentInParent<SegmentPoint>() == point;

        private bool TryGetTip(bool left, out Vector3 pos)
        {
            foreach (var a in activeTips)
            {
                if (a.left != left) continue;
                pos = a.tr.position;
                return true;
            }
            pos = default;
            return false;
        }

        private void BeginDrag(float handT, string source)
        {
            bool fresh = !dragging;
            dragging = true;
            dragSource = source;
            dragOffset = t - handT; // niente salto: P resta dov'e', si muove di quanto si muove la mano
            nextMoveLogTime = 0f;
            if (fresh)
            {
                PlaySfx(grabClip);
                Log("point_grab", $"{{\"t\":{F(t, "0.000")},\"source\":\"{source}\"}}");
            }
        }

        private void EndDrag(bool log)
        {
            if (!dragging) return;
            dragging = false;
            if (log)
                Log("point_release", $"{{\"t\":{F(t, "0.000")},\"left\":{F(axis.Length * t, "0.000")},\"right\":{F(axis.Length * (1f - t), "0.000")},\"source\":\"{dragSource}\"}}");
            dragSource = "-";
        }

        // --- Punte, tacche e zone ---------------------------------------------------

        private void GatherActiveTips()
        {
            bool demoOn = HandDemoModeController.Exists && HandDemoModeController.DemoActive;
            if (!probesCollected || demoOn != probesDemoState)
            {
                CollectProbes();
                probesDemoState = demoOn;
                probesCollected = true;
            }

            activeTips.Clear();
            foreach (var p in probes)
            {
                if (p.tip == null || !p.tip.gameObject.activeInHierarchy) continue;
                if (p.demo != demoOn) continue; // demo ON: solo mani mouse; OFF: solo mani WEART/tracker
                // In demo l'altra mano resta ferma dov'era (a riposo puo' stare sopra il segmento): non conta.
                if (demoOn && handInput != null && p.left != handInput.IsLeftActive) continue;
                activeTips.Add(new ActiveTip { tr = p.tip, demo = p.demo, left = p.left });
            }
        }

        // Stessa raccolta del labirinto: punta dell'indice di ogni mano, classificata demo/WEART.
        private void CollectProbes()
        {
            probes.Clear();
            handInput = FindFirstObjectByType<HandInputManager>(FindObjectsInactive.Include);

            // Una mano puo' avere PIU' oggetti aptici Index (quello del prefab e i trigger che
            // HapticFingerSetup crea su ogni segmento del dito): contarli tutti farebbe suonare
            // le tacche piu' volte. Se ne tiene UNO per (demo, lato): il piu' lontano dalla radice
            // della mano, cioe' la punta.
            var best = new Dictionary<(bool demo, bool left), (Transform tip, float dist)>();
            foreach (var h in FindObjectsByType<WeArtHapticObject>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if ((h.ActuationPoints & ActuationPointFlags.Index) == 0) continue;
                var hand = h.GetComponentInParent<HandPhysicsController>(true);
                bool demo = hand != null;
                bool left = (h.HandSides & HandSideFlags.Left) != 0;
                Vector3 rootPos = demo ? hand.transform.position : h.transform.root.position;
                float d = (h.transform.position - rootPos).sqrMagnitude;
                var key = (demo, left);
                if (!best.TryGetValue(key, out var cur) || d > cur.dist) best[key] = (h.transform, d);
            }
            foreach (var kv in best)
                probes.Add(new Probe { tip = kv.Value.tip, demo = kv.Key.demo, left = kv.Key.left });
        }

        private void UpdateTips()
        {
            if (!axis.IsValid) return;
            frameStamp++;

            float stripTop = tableTopY + stripHeight;
            float halfW = stripWidth * 0.5f;
            float length = axis.Length;
            float pS = t * length;
            float endMargin = endpointHalfLength + 0.01f;

            bool anyOn = false;
            foreach (var tip in activeTips)
            {
                if (!tipStates.TryGetValue(tip.tr, out var st))
                {
                    st = new TipState();
                    tipStates[tip.tr] = st;
                }
                st.stamp = frameStamp;

                Vector3 pos = tip.tr.position;
                float along = axis.DistanceAlong(pos);
                float lateral = axis.LateralDistance(pos);
                float maxY = stripTop + (tip.demo ? demoContactHeight : contactHeight);

                float lateralLimit = halfW + lateralMargin + (st.onStrip ? exitHysteresis : 0f);
                bool on = pos.y <= maxY && along >= -endMargin && along <= length + endMargin && lateral <= lateralLimit;

                Zone zone = Zone.None;
                if (on)
                {
                    if (along <= endpointZone) zone = Zone.EndA;
                    else if (along >= length - endpointZone) zone = Zone.EndB;
                    else if (Mathf.Abs(along - pS) <= pointZone) zone = Zone.Point;
                    else zone = along < pS ? Zone.Left : Zone.Right;
                }

                int tickIdx = SegmentMath.TickIndex(along, Prof.tickSpacing);

                if (on && !st.onStrip)
                {
                    // Ingresso sulla striscia: se e' un punto speciale parla lui, altrimenti il clic.
                    if (IsSpecial(zone)) PlayZone(zone); else PlayContact();
                    Log("strip_enter", $"{{\"zone\":\"{zone}\",\"along\":{F(along, "0.000")},\"source\":\"{(tip.demo ? "demo" : "weart")}\"}}");
                    st.tickIndex = tickIdx;
                }
                else if (!on && st.onStrip)
                {
                    if (Prof.leaveCue) PlaySfx(leaveClip, Prof.contactVolume * 0.7f);
                    Log("strip_exit", $"{{\"along\":{F(along, "0.000")}}}");
                }
                else if (on)
                {
                    if (zone != st.zone && IsSpecial(zone))
                    {
                        PlayZone(zone);
                        Log("zone_enter", $"{{\"zone\":\"{zone}\",\"t\":{F(t, "0.000")}}}");
                    }
                    if (tickIdx != st.tickIndex)
                    {
                        // Tacca attraversata: pitch diverso a sinistra e a destra di P. Dentro i
                        // punti speciali niente tick (suona gia' il loro suono).
                        if (zone == Zone.Left || zone == Zone.Right)
                            PlayTick(zone == Zone.Left ? Prof.leftTickPitch : Prof.rightTickPitch);
                        st.tickIndex = tickIdx;
                    }
                }

                if (zone == Zone.Left) visitedLeft = true;
                else if (zone == Zone.Right) visitedRight = true;

                st.onStrip = on;
                st.zone = zone;
                anyOn |= on;
            }

            if (anyOn) stripContactSeconds += Time.deltaTime;

            // Punte che non ci sono piu' (cambio demo, mano spenta): niente stato appeso.
            staleTips.Clear();
            foreach (var kv in tipStates)
                if (kv.Value.stamp != frameStamp) staleTips.Add(kv.Key);
            foreach (var k in staleTips) tipStates.Remove(k);
        }

        private static bool IsSpecial(Zone z) => z == Zone.EndA || z == Zone.EndB || z == Zone.Point;

        private void PlayZone(Zone zone)
        {
            switch (zone)
            {
                case Zone.EndA: PlaySfx(endpointAClip, Prof.zoneVolume); break;
                case Zone.EndB: PlaySfx(endpointBClip, Prof.zoneVolume); break;
                case Zone.Point: PlaySfx(pointClip, Prof.zoneVolume); break;
            }
        }

        private void PlayContact() => PlaySfx(contactClip, Prof.contactVolume);

        private void PlayTick(float pitch)
        {
            if (tickClip == null || tickSource == null) return;
            tickSource.pitch = pitch;
            tickSource.PlayOneShot(tickClip, Prof.tickVolume * Prof.feedbackVolume);
        }

        // --- Risposta: tenere fermo -------------------------------------------------

        private void UpdateAnswer()
        {
            if (round == null) return;

            // Finche' parla la voce (istruzioni, annuncio del compito) nessuna risposta puo'
            // maturare: un dito appoggiato mentre si ascolta non deve contare.
            var nm = NarrationManager.Instance;
            if (nm != null && nm.IsSpeaking)
            {
                ResetHold();
                return;
            }

            if (round.RoundKind == SegmentRound.Kind.MovePoint) UpdatePointHold();
            else UpdateFingerDwell();
        }

        // MovePoint: P tenuto in mano e fermo per holdSeconds. Parte "disarmato": P deve prima
        // spostarsi di rearmDistance (all'avvio del round o dopo una risposta sbagliata), cosi'
        // non si risponde per sbaglio con la posizione di partenza.
        private void UpdatePointHold()
        {
            if (!dragging)
            {
                ResetHold();
                return;
            }

            float length = axis.Length;
            if (!armed)
            {
                if (Mathf.Abs(t - armRefT) * length >= Prof.rearmDistance) armed = true;
                else { ResetHold(); return; }
            }

            bool still = holdTimer > 0f && Mathf.Abs(t - holdRefT) * length <= Prof.stillTolerance;
            if (still) holdTimer += Time.deltaTime;
            else
            {
                // Si e' mosso (o e' il primo frame): il conteggio riparte da qui.
                holdRefT = t;
                holdTimer = Time.deltaTime;
                StopHoldAudio();
            }

            AdvanceHoldAudio();
            if (holdTimer >= Prof.holdSeconds) Evaluate(t, Zone.None);
        }

        // CompareLengths: un dito fermo sulla parte sinistra o destra per holdSeconds.
        private void UpdateFingerDwell()
        {
            // Prima di poter rispondere il dito deve aver toccato entrambe le parti: un dito appoggiato
            // per caso (o una mano a riposo sul segmento) non puo' far maturare la risposta, e il
            // tremolio del tracker non basta a "esplorare".
            if (!(visitedLeft && visitedRight))
            {
                ResetHold();
                return;
            }

            if (dwellTip != null)
            {
                bool valid = tipStates.TryGetValue(dwellTip, out var st) && st.zone == dwellZone &&
                             (dwellTip.position - dwellRef).sqrMagnitude <= Prof.stillTolerance * Prof.stillTolerance * 4f;
                if (valid) holdTimer += Time.deltaTime;
                else { ResetHold(); }
            }

            if (dwellTip == null)
            {
                foreach (var tip in activeTips)
                {
                    if (!tipStates.TryGetValue(tip.tr, out var st)) continue;
                    if (st.zone != Zone.Left && st.zone != Zone.Right) continue;
                    dwellTip = tip.tr;
                    dwellZone = st.zone;
                    dwellRef = tip.tr.position;
                    holdTimer = Time.deltaTime;
                    break;
                }
                if (dwellTip == null) return;
            }

            AdvanceHoldAudio();
            if (holdTimer >= Prof.holdSeconds) Evaluate(t, dwellZone);
        }

        private void Evaluate(float answerT, Zone chosenPart)
        {
            bool correct;
            float errorMeters = 0f;
            string answer;

            if (round.RoundKind == SegmentRound.Kind.CompareLengths)
            {
                bool leftLonger = SegmentMath.LeftIsLonger(t);
                correct = (chosenPart == Zone.Left) == leftLonger;
                answer = chosenPart == Zone.Left ? "left" : "right";
            }
            else
            {
                errorMeters = SegmentMath.ErrorMeters(axis.Length, answerT, round.TargetT);
                correct = errorMeters <= round.ToleranceMeters;
                answer = F(answerT, "0.000");
            }

            attempts++;
            totalAttempts++;
            float elapsed = Time.time - roundStartTime;
            string source = round.RoundKind == SegmentRound.Kind.MovePoint ? dragSource : "finger";
            string json = $"{{\"round\":{roundIndex + 1},\"id\":\"{round.Id}\",\"answer\":\"{answer}\"," +
                          $"\"left\":{F(axis.Length * t, "0.000")},\"right\":{F(axis.Length * (1f - t), "0.000")}," +
                          $"\"errorM\":{F(errorMeters, "0.000")},\"attempts\":{attempts},\"timeSec\":{F(elapsed)}," +
                          $"\"stripContactSec\":{F(stripContactSeconds)},\"source\":\"{source}\"}}";

            ResetHold();

            if (correct)
            {
                Log("answer_correct", json);
                Voice("level4_correct", true, correctClip);
                NextRound();
            }
            else
            {
                Log("answer_wrong", json);
                Voice("level4_try_again", false, wrongClip);
                // Stesso compito: P deve spostarsi di nuovo prima che un altro hold conti; nel confronto
                // il dito deve riesplorare le due parti (altrimenti un dito fermo ripete l'errore ogni pochi secondi).
                armed = false;
                armRefT = t;
                visitedLeft = visitedRight = false;
            }
        }

        private void ResetAnswerState()
        {
            ResetHold();
            armed = false;
        }

        private void ResetHold()
        {
            holdTimer = 0f;
            dwellTip = null;
            StopHoldAudio();
        }

        // Il tono parte dopo un attimo di fermo (non a ogni sfioramento) e sale col conteggio.
        private void AdvanceHoldAudio()
        {
            if (holdSource == null || holdLoopClip == null) return;
            if (holdTimer < 0.3f) return;
            if (!holdAudioOn)
            {
                holdSource.clip = holdLoopClip;
                holdSource.volume = Prof.feedbackVolume;
                holdSource.Play();
                holdAudioOn = true;
            }
            holdSource.pitch = Mathf.Lerp(1f, 2f, Mathf.Clamp01(holdTimer / Mathf.Max(0.1f, Prof.holdSeconds)));
        }

        private void StopHoldAudio()
        {
            if (holdSource == null) return;
            holdSource.pitch = 1f;
            if (holdAudioOn || holdSource.isPlaying) holdSource.Stop();
            holdAudioOn = false;
        }

        // --- Audio / log ------------------------------------------------------------

        private void PlaySfx(AudioClip clip, float volume = 1f)
        {
            if (clip != null && sfxSource != null) sfxSource.PlayOneShot(clip, volume * Prof.feedbackVolume);
        }

        // Battuta pre-generata (Resources/Voice). Il clip di riserva suona SOLO se la traccia manca
        // (come in Level 1): altrimenti si sovrapporrebbe alla voce, e se e' parlato in italiano
        // mischierebbe le lingue.
        private void Voice(string key, bool queue, AudioClip fallback = null)
        {
            var nm = NarrationManager.Instance;
            if (nm != null && nm.Has(key))
            {
                if (queue) nm.SpeakQueued(key);
                else nm.Speak(key);
                return;
            }
            VoiceSubtitles.ReportSaid(VoiceLines.TextOf(key) ?? $"[{key}]", fallback != null ? fallback.length : 2f);
            if (fallback != null) PlaySfx(fallback);
            else Debug.LogWarning($"[Segment] Traccia vocale '{key}' mancante: genera le voci con Tools/generate_voice_macos.py.");
        }

        // Numeri nei JSON di log sempre col punto decimale (Windows in italiano userebbe la virgola).
        private static string F(float v, string format = "0.00") => v.ToString(format, CultureInfo.InvariantCulture);

        private void Log(string eventType, string json)
        {
            if (sessionLogger == null) sessionLogger = SessionLogger.Instance;
            sessionLogger?.Log(levelId, eventType, json);
        }
    }
}
