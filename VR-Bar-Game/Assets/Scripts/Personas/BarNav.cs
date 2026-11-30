using System.Collections.Generic;
using UnityEngine;

namespace BarPersonas
{
    /// <summary>
    /// Navegación simple para el salón (sin NavMesh): obstáculos como círculos y rectángulos en el plano del piso,
    /// y un grafo de visibilidad entre puntos de pasillo. Alcanza para un bar con muebles fijos.
    /// </summary>
    public class BarNav
    {
        struct Circle { public Vector2 c; public float r; public Object tag; }
        struct Box { public Vector2 min, max; }

        readonly List<Circle> circles = new List<Circle>();
        readonly List<Box> boxes = new List<Box>();
        readonly List<Vector2> nodes = new List<Vector2>();
        public float clearance = 0.2f;
        public Rect room = new Rect(-6.7f, -4.75f, 13.4f, 9.5f);

        public static Vector2 XZ(Vector3 v) => new Vector2(v.x, v.z);
        public static Vector3 X0Z(Vector2 v) => new Vector3(v.x, 0f, v.y);

        public void AddCircle(Vector3 center, float radius, Object tag = null) => circles.Add(new Circle { c = XZ(center), r = radius, tag = tag });
        public void AddBox(Vector2 min, Vector2 max) => boxes.Add(new Box { min = min, max = max });
        public void AddNode(Vector2 p) { if (PointFree(p, null, null)) nodes.Add(p); }
        public void RemoveTagged(Object tag) => circles.RemoveAll(c => c.tag == tag);

        public bool PointFree(Vector2 p, Object ignoreA, Object ignoreB)
        {
            if (!room.Contains(p)) return false;
            foreach (var c in circles)
            {
                if (c.tag != null && (c.tag == ignoreA || c.tag == ignoreB)) continue;
                if ((p - c.c).sqrMagnitude < (c.r + clearance) * (c.r + clearance)) return false;
            }
            foreach (var b in boxes)
                if (p.x > b.min.x - clearance && p.x < b.max.x + clearance && p.y > b.min.y - clearance && p.y < b.max.y + clearance) return false;
            return true;
        }

        public bool SegmentFree(Vector2 a, Vector2 b, Object ignoreA, Object ignoreB)
        {
            foreach (var c in circles)
            {
                if (c.tag != null && (c.tag == ignoreA || c.tag == ignoreB)) continue;
                if (DistPointSegment(c.c, a, b) < c.r + clearance) return false;
            }
            foreach (var bx in boxes)
                if (SegmentHitsBox(a, b, bx.min - Vector2.one * clearance, bx.max + Vector2.one * clearance)) return false;
            return true;
        }

        static float DistPointSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float t = ab.sqrMagnitude < 1e-6f ? 0f : Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return (p - (a + ab * t)).magnitude;
        }

        static bool SegmentHitsBox(Vector2 a, Vector2 b, Vector2 min, Vector2 max)
        {
            float t0 = 0f, t1 = 1f;
            Vector2 d = b - a;
            for (int axis = 0; axis < 2; axis++)
            {
                float p0 = axis == 0 ? a.x : a.y, dd = axis == 0 ? d.x : d.y;
                float lo = axis == 0 ? min.x : min.y, hi = axis == 0 ? max.x : max.y;
                if (Mathf.Abs(dd) < 1e-6f) { if (p0 < lo || p0 > hi) return false; continue; }
                float ta = (lo - p0) / dd, tb = (hi - p0) / dd;
                if (ta > tb) { var tmp = ta; ta = tb; tb = tmp; }
                t0 = Mathf.Max(t0, ta); t1 = Mathf.Min(t1, tb);
                if (t0 > t1) return false;
            }
            return true;
        }

        /// <summary>Camino (en el piso) de from a to. ignoreA/B: obstáculos propios (el asiento que deja o al que va).</summary>
        public List<Vector3> Path(Vector3 from, Vector3 to, Object ignoreA = null, Object ignoreB = null)
        {
            Vector2 s = XZ(from), g = XZ(to);
            var result = new List<Vector3>();
            if (SegmentFree(s, g, ignoreA, ignoreB)) { result.Add(X0Z(g)); return result; }

            var pts = new List<Vector2>(nodes.Count + 2) { s, g };
            pts.AddRange(nodes);
            int n = pts.Count;
            var dist = new float[n]; var prev = new int[n]; var done = new bool[n];
            for (int i = 0; i < n; i++) { dist[i] = float.MaxValue; prev[i] = -1; }
            dist[0] = 0f;
            for (int iter = 0; iter < n; iter++)
            {
                int u = -1; float best = float.MaxValue;
                for (int i = 0; i < n; i++) if (!done[i] && dist[i] < best) { best = dist[i]; u = i; }
                if (u < 0 || u == 1) break;
                done[u] = true;
                for (int v = 0; v < n; v++)
                {
                    if (done[v] || v == u) continue;
                    float w = (pts[u] - pts[v]).magnitude;
                    if (dist[u] + w >= dist[v]) continue;
                    if (!SegmentFree(pts[u], pts[v], ignoreA, ignoreB)) continue;
                    dist[v] = dist[u] + w; prev[v] = u;
                }
            }
            if (prev[1] < 0) { result.Add(X0Z(g)); return result; } // sin camino: va derecho
            var stack = new Stack<Vector2>();
            for (int v = 1; v != 0 && v >= 0; v = prev[v]) stack.Push(pts[v]);
            while (stack.Count > 0) result.Add(X0Z(stack.Pop()));
            return result;
        }
    }
}
