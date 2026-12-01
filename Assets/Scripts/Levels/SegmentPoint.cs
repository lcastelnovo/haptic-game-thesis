using UnityEngine;

namespace HapticResearch.Levels
{
    // Il punto mobile P del Level 4 (segmento). E' una IGrabbable "vuota": le mani del
    // desktop (HandGrabController col click, GloveGrabController col guanto simulato) la
    // afferrano con il loro flusso normale, ma NON la parentano e NON la spostano. Chi la
    // sposta e' il SegmentManager, che proietta la mano sull'asse del segmento: cosi' P
    // resta sempre sulla striscia e non puo' uscire dal tavolo.
    //
    // La presa "da guanto vero" e dal tasto G della demo non passa di qui: arriva dal
    // WeArtGraspBridge (vedi SegmentManager). Per quel percorso P porta anche una
    // RecognizableShape (aggiunta dal Level4SetupTool): e' l'unico tipo che demo e
    // GloveGraspDetector sanno cercare, e coi loro file non si tocca nulla.
    public class SegmentPoint : MonoBehaviour, IGrabbable
    {
        [Tooltip("Spento nei round in cui P non si deve spostare (confronto delle lunghezze).")]
        [SerializeField] private bool canBeHeld = true;

        public bool CanBeInteractedWith => canBeHeld;

        // Punto di presa della mano che la tiene (null se libera). Impostato da OnGrab.
        public Transform Holder { get; private set; }

        public void SetCanBeHeld(bool value) => canBeHeld = value;

        public void OnGrab(Transform grabPoint)
        {
            if (!canBeHeld) return;
            Holder = grabPoint;
        }

        public void OnRelease(Vector3 releasePosition)
        {
            Holder = null;
        }

        // Il livello riparte o cambia round: la presa pendente va dimenticata.
        public void ForceRelease() => Holder = null;
    }
}
