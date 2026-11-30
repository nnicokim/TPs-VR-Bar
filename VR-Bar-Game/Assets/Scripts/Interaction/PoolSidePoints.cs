using System.Collections.Generic;
using UnityEngine;

namespace BarInteraccion
{
    /// <summary>
    /// Lugares para pararse alrededor de la mesa de pool. Aparecen solo cuando el participante ya está en la mesa
    /// (en el punto "Pool" o en uno de estos lugares), así puede rodearla para apuntar desde donde le quede cómodo,
    /// como en un pool de verdad, sin llenar el resto del bar de aros. Mientras apunta o carga el tiro se esconden,
    /// para no teletransportarse sin querer ni tapar la mesa.
    /// Los crea solo <see cref="PoolGame"/> al arrancar; copian el aspecto del punto "Pool" de la escena.
    /// </summary>
    [RequireComponent(typeof(PoolGame))]
    public class PoolSidePoints : MonoBehaviour
    {
        [Tooltip("Etiqueta del punto de teletransporte de la escena desde el que se habilitan los lugares de la mesa.")]
        public string homeLabel = "Pool";
        [Tooltip("Distancia (m) desde la banda hasta donde se para el participante. 0 = la misma que el punto \"Pool\".")]
        public float standOff = 0f;

        public TeleportPoint Home { get; private set; }

        readonly List<TeleportPoint> points = new List<TeleportPoint>();
        PoolGame game;
        Transform holder;
        bool shown = true;

        void Start()
        {
            game = GetComponent<PoolGame>();
            Home = FindHome();
            if (Home == null) { enabled = false; return; }

            holder = new GameObject("[Pool] Lugares alrededor de la mesa").transform;
            foreach (var spot in Spots())
                points.Add(Create(holder, spot.Item1, spot.Item2));
            SetVisible(false);
        }

        void Update()
        {
            var teleporter = GazeTeleporter.Instance;
            var current = teleporter != null ? teleporter.CurrentPoint : null;
            bool atTable = current != null && (current == Home || points.Contains(current));
            bool aiming = game.State == PoolGame.Phase.Aiming || game.State == PoolGame.Phase.Power;
            SetVisible(atTable && !aiming);
        }

        void OnDestroy()
        {
            if (holder != null) Destroy(holder.gameObject);
            points.Clear();
        }

        void SetVisible(bool visible)
        {
            if (visible == shown) return;
            shown = visible;
            foreach (var p in points)
                if (p != null) p.gameObject.SetActive(visible);
        }

        TeleportPoint FindHome()
        {
            TeleportPoint nearest = null;
            float best = float.MaxValue;
            foreach (var p in FindObjectsByType<TeleportPoint>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (p.label == homeLabel) return p;
                float d = Flat(p.transform.position - transform.position).sqrMagnitude;
                if (d < best) { best = d; nearest = p; }
            }
            return nearest;
        }

        /// <summary>Lugares alrededor de la mesa (desplazamiento desde el centro, en el piso) y su nombre.</summary>
        List<(Vector3, string)> Spots()
        {
            Vector2 half = game.halfField;
            Vector3 toHome = Flat(Home.transform.position - transform.position);
            // El punto "Pool" está sobre un lado largo (z) o sobre una cabecera (x): de ahí sale de qué lado está "este lado".
            bool homeOnLongSide = Mathf.Abs(toHome.z) / Mathf.Max(0.01f, half.y) >= Mathf.Abs(toHome.x) / Mathf.Max(0.01f, half.x);
            float stand = standOff > 0f ? standOff
                : Mathf.Clamp((homeOnLongSide ? Mathf.Abs(toHome.z) - half.y : Mathf.Abs(toHome.x) - half.x), 0.6f, 1.2f);

            var spots = new List<(Vector3, string)>();
            if (homeOnLongSide)
            {
                float side = Mathf.Sign(toHome.z);
                spots.Add((new Vector3(-(half.x + stand), 0f, 0f), "Pool · cabecera"));
                spots.Add((new Vector3(half.x + stand, 0f, 0f), "Pool · cabecera"));
                spots.Add((new Vector3(-half.x * 0.95f, 0f, side * (half.y + stand)), "Pool · esquina"));
                spots.Add((new Vector3(half.x * 0.95f, 0f, side * (half.y + stand)), "Pool · esquina"));
                spots.Add((new Vector3(-half.x * 0.5f, 0f, -side * (half.y + stand)), "Pool · lado de enfrente"));
                spots.Add((new Vector3(half.x * 0.5f, 0f, -side * (half.y + stand)), "Pool · lado de enfrente"));
            }
            else
            {
                float side = Mathf.Sign(toHome.x);
                spots.Add((new Vector3(-side * (half.x + stand), 0f, 0f), "Pool · otra cabecera"));
                spots.Add((new Vector3(side * half.x * 0.5f, 0f, -(half.y + stand)), "Pool · lado largo"));
                spots.Add((new Vector3(side * half.x * 0.5f, 0f, half.y + stand), "Pool · lado largo"));
                spots.Add((new Vector3(-side * half.x * 0.5f, 0f, -(half.y + stand)), "Pool · lado largo"));
                spots.Add((new Vector3(-side * half.x * 0.5f, 0f, half.y + stand), "Pool · lado largo"));
            }
            return spots;
        }

        TeleportPoint Create(Transform holder, Vector3 offset, string name)
        {
            var go = new GameObject(name);
            go.SetActive(false); // así Awake corre recién cuando ya tiene la configuración copiada
            go.transform.SetParent(holder, false);
            Vector3 pos = transform.position + offset;
            pos.y = Home.transform.position.y;
            Vector3 look = Flat(transform.position - pos);
            go.transform.SetPositionAndRotation(pos, look.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(look) : Quaternion.identity);

            var p = go.AddComponent<TeleportPoint>();
            p.label = name;
            p.alignRotation = true; // al llegar, se mira hacia el centro de la mesa
            p.markerMaterial = Home.markerMaterial;
            p.radius = Home.radius;
            p.idleColor = Home.idleColor;
            p.showBeacon = Home.showBeacon;
            p.beaconHeight = Home.beaconHeight;
            p.dwellTime = Home.dwellTime;
            p.labelOffset = Home.labelOffset;
            p.highlightColor = Home.highlightColor;
            p.outlineWidth = Home.outlineWidth;
            go.SetActive(true);
            return p;
        }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }
    }
}
