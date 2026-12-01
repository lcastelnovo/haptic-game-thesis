using UnityEngine;

namespace HapticResearch.Geometry
{
    // Geometria del segmento A-B sul piano XZ del tavolo (Level 4). Solo matematica, niente
    // MonoBehaviour: cosi' si testa in EditMode senza aprire nessuna scena.
    //
    // Tutto vive sul piano del tavolo: l'altezza (y) dei punti passati viene ignorata, tranne
    // in PointAt che la riceve per posizionare gli oggetti.
    public readonly struct SegmentAxis
    {
        private readonly Vector2 a;   // estremo A (XZ)
        private readonly Vector2 dir; // versore A -> B (zero se il segmento e' degenere)
        public readonly float Length; // lunghezza A-B (m)

        public SegmentAxis(Vector3 aWorld, Vector3 bWorld)
        {
            a = new Vector2(aWorld.x, aWorld.z);
            var ab = new Vector2(bWorld.x, bWorld.z) - a;
            Length = ab.magnitude;
            dir = Length > 1e-6f ? ab / Length : Vector2.zero;
        }

        public bool IsValid => Length > 1e-4f;

        // Metri percorsi da A lungo l'asse dalla proiezione del punto (negativo prima di A,
        // oltre Length dopo B: non viene clampato).
        public float DistanceAlong(Vector3 world)
        {
            var p = new Vector2(world.x, world.z) - a;
            return Vector2.Dot(p, dir);
        }

        // Come DistanceAlong ma normalizzato: 0 in A, 1 in B.
        public float ParameterOf(Vector3 world) => IsValid ? DistanceAlong(world) / Length : 0f;

        // Distanza (m, sempre >= 0) dal punto all'asse A-B prolungato.
        public float LateralDistance(Vector3 world)
        {
            var p = new Vector2(world.x, world.z) - a;
            float cross = p.x * dir.y - p.y * dir.x;
            return Mathf.Abs(cross);
        }

        // Punto sull'asse al parametro t (non clampato), all'altezza y data.
        public Vector3 PointAt(float t, float y)
        {
            var p = a + dir * (t * Length);
            return new Vector3(p.x, y, p.y);
        }
    }

    public static class SegmentMath
    {
        // Parametro t di P limitato in modo che il punto non si sovrapponga agli estremi:
        // margin in metri da ciascun estremo, length = lunghezza totale.
        public static float ClampT(float t, float length, float marginMeters)
        {
            if (length <= 1e-4f) return 0.5f;
            float m = Mathf.Clamp(marginMeters / length, 0f, 0.5f);
            return Mathf.Clamp(t, m, 1f - m);
        }

        public static float LeftLength(float length, float t) => length * t;
        public static float RightLength(float length, float t) => length * (1f - t);

        // Indice della "tacca" (ogni spacing metri da A) in cui cade la distanza data. Cambia
        // ogni volta che si attraversa una tacca. spacing <= 0 disattiva le tacche.
        public static int TickIndex(float distanceAlong, float spacing)
        {
            if (spacing <= 1e-4f) return 0;
            return Mathf.FloorToInt(distanceAlong / spacing);
        }

        // Errore in metri tra la posizione di P e il bersaglio, a segmento lungo 'length'.
        public static float ErrorMeters(float length, float t, float targetT) => Mathf.Abs(t - targetT) * length;

        public static bool IsWithinTolerance(float length, float t, float targetT, float toleranceMeters)
            => ErrorMeters(length, t, targetT) <= toleranceMeters;

        // True se la parte sinistra (A-P) e' la piu' lunga. A parita' esatta ritorna false.
        public static bool LeftIsLonger(float t) => t > 0.5f;
    }
}
