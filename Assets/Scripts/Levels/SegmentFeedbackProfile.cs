using UnityEngine;

namespace HapticResearch.Levels
{
    // Parametri del feedback sonoro del Level 3, regolabili per partecipante (principio 4:
    // niente valori hard-coded nei MonoBehaviour). Si duplica l'asset per fare un profilo
    // per ogni partecipante o condizione sperimentale e si trascina sul SegmentManager.
    // Se il SegmentManager non ne ha uno, usa questi default.
    //
    // Le texture/rigidezze del tatto (WeArtTouchableObject) stanno sugli oggetti di scena,
    // perche' le legge il SDK: li imposta il Level3SetupTool e si ritoccano dall'Inspector.
    [CreateAssetMenu(fileName = "SegmentFeedbackProfile", menuName = "HapticResearch/Segment feedback profile")]
    public class SegmentFeedbackProfile : ScriptableObject
    {
        [Header("Tacche sulla striscia (ritmo = lunghezza)")]
        [Tooltip("Una tacca ogni tot metri da A. Contando le tacche si confrontano le due parti. 0 = spente.")]
        public float tickSpacing = 0.05f;

        [Tooltip("Pitch del tick sulla parte sinistra (A-P): piu' grave.")]
        public float leftTickPitch = 0.85f;

        [Tooltip("Pitch del tick sulla parte destra (P-B): piu' acuto.")]
        public float rightTickPitch = 1.35f;

        [Range(0f, 1f)] public float tickVolume = 0.7f;

        [Header("Contatto e zone")]
        [Range(0f, 1f)] public float contactVolume = 0.6f;
        [Range(0f, 1f)] public float zoneVolume = 0.9f;

        [Tooltip("Colpetto sommesso quando il dito esce dalla striscia (aiuta a ritrovarla).")]
        public bool leaveCue = true;

        [Header("Punto mobile")]
        [Tooltip("Suono quando si supera il punto medio trascinando P. ATTENZIONE: nel round 'punto medio' rivela la risposta. Spento di default.")]
        public bool midpointCue = false;

        [Header("Risposta (tenere fermo)")]
        [Tooltip("Secondi da tenere fermo (P o il dito) per dare la risposta.")]
        public float holdSeconds = 3f;

        [Tooltip("Quanto (m) si puo' muovere durante l'attesa senza ricominciare il conteggio.")]
        public float stillTolerance = 0.006f;

        [Tooltip("Dopo l'avvio o una risposta sbagliata, P deve spostarsi di almeno tot (m) prima che un nuovo hold conti.")]
        public float rearmDistance = 0.02f;

        [Tooltip("Confronto delle lunghezze: prima di poter rispondere il dito deve aver percorso almeno tot (m) sulla striscia.")]
        public float minExploreMeters = 0.25f;

        [Header("Volumi generali")]
        [Range(0f, 1f)] public float feedbackVolume = 1f;
    }
}
