using System;
using UnityEngine;

namespace HapticResearch.Levels
{
    // Un compito del Level 4. Configurabile da Inspector: l'ordine e i valori si cambiano
    // senza toccare il codice (es. per un altro rapporto o una tolleranza diversa).
    [Serializable]
    public class SegmentRound
    {
        public enum Kind
        {
            // P e' fermo: il partecipante dice qual e' la parte piu' lunga tenendo il dito
            // fermo su di essa. Risposta giusta = parte piu' lunga.
            CompareLengths,

            // Il partecipante trascina P fino alla posizione richiesta (punto medio, rapporto)
            // e lo tiene fermo per dare la risposta.
            MovePoint
        }

        [Tooltip("Nome breve per log e HUD (es. compare_a, midpoint, ratio_1_2).")]
        [SerializeField] private string id = "round";

        [SerializeField] private Kind kind = Kind.MovePoint;

        [Tooltip("Posizione iniziale di P: 0 = su A, 1 = su B. Nel confronto e' il valore da confrontare.")]
        [SerializeField, Range(0.05f, 0.95f)] private float startT = 0.3f;

        [Tooltip("MovePoint: posizione corretta di P (0.5 = punto medio, 0.333 = la parte sinistra e' meta' della destra).")]
        [SerializeField, Range(0.05f, 0.95f)] private float targetT = 0.5f;

        [Tooltip("MovePoint: errore massimo (m) accettato sulla posizione di P.")]
        [SerializeField] private float toleranceMeters = 0.02f;

        [Tooltip("Chiave della battuta che annuncia il compito (Resources/Voice).")]
        [SerializeField] private string announceKey = "level4_task_midpoint";

        public string Id => id;
        public Kind RoundKind => kind;
        public float StartT => startT;
        public float TargetT => targetT;
        public float ToleranceMeters => toleranceMeters;
        public string AnnounceKey => announceKey;

        public SegmentRound() { }

        public SegmentRound(string id, Kind kind, float startT, float targetT, float toleranceMeters, string announceKey)
        {
            this.id = id;
            this.kind = kind;
            this.startT = startT;
            this.targetT = targetT;
            this.toleranceMeters = toleranceMeters;
            this.announceKey = announceKey;
        }
    }
}
