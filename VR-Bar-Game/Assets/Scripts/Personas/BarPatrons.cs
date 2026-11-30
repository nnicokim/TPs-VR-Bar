using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BarAudio;
using BarInteraccion;
using UnityEngine;

namespace BarPersonas
{
    /// <summary>
    /// Los clientes del bar (Low Poly People). Se enganchan a "La última ronda":
    ///  · Esperando — solo está Don Julio, el habitué, en la barra.
    ///  · Apertura  — cada vez que suena la puerta de entrada (un pedido) entra un cliente, va a la barra
    ///                frente al barman, lo mira mientras espera y recibe lo que se le sirve.
    ///  · Hora pico — entra un grupo y algunos vienen acompañados; los ya servidos se pasan a las mesas.
    ///  · Cierre    — se van todos por la puerta (se abre al llegar). Don Julio se va según la decisión
    ///                del participante (después de su whisky o enseguida).
    /// Sin OrderManager (otra escena), se sientan <see cref="standaloneCount"/> clientes y quedan charlando.
    /// </summary>
    public class BarPatrons : MonoBehaviour
    {
        [System.Serializable]
        public class PropPart
        {
            public Mesh mesh;
            public Material[] materials;
            public Vector3 position;
            public Quaternion rotation = Quaternion.identity;
            public Vector3 scale = Vector3.one;
        }

        [Header("Personas")]
        public GameObject[] prefabs;
        [Tooltip("Prefab del habitué (Don Julio).")]
        public string regularPrefab = "Persona_Male_Adult_03";
        [Tooltip("Máximo de clientes a la vez (Cardboard).")]
        public int maxPatrons = 16;
        public float walkSpeed = 1.0f;
        [Range(0f, 1f)] public float companionChance = 0.35f;
        [Tooltip("Al empezar la hora pico entra un grupo de este tamaño (además del que pide).")]
        public int rushGroupSize = 3;
        [Tooltip("Si no hay OrderManager en la escena, cuántos clientes se sientan al empezar.")]
        public int standaloneCount = 8;
        [Tooltip("Paletas de color (People_Palette1..9): cada cliente usa una distinta para variar la ropa.")]
        public Material[] palettes;
        [Tooltip("Altura (m) al azar para mujeres y para hombres: los modelos vienen de 1,75 a 2,05 m.")]
        public Vector2 womanHeight = new Vector2(1.62f, 1.76f);
        public Vector2 manHeight = new Vector2(1.72f, 1.90f);

        [Tooltip("Sesgo de Mesh LOD: positivo = usa antes los niveles con menos triángulos.")]
        public float meshLodBias = 1f;
        static readonly System.Reflection.PropertyInfo MeshLodBias = typeof(Renderer).GetProperty("meshLodSelectionBias");

        [Header("Lugares")]
        public Vector3 doorInside = new Vector3(0f, 0f, -4.6f);
        [Tooltip("Banquetas a menos de esta distancia de un punto de teletransporte quedan libres.")]
        public float keepClearOfTeleport = 0.9f;
        [Tooltip("Lugares de pie en la barra para los que piden (cerca de las canillas).")]
        public int orderSpots = 3;
        public Vector3[] standingGroupCenters = { new Vector3(4.8f, 0f, -3.55f), new Vector3(2.85f, 0f, 4.15f) };

        [Header("Bebidas en la mano")]
        public PropPart[] mugParts;
        public PropPart[] glassParts;
        [Tooltip("Del eje de la jarra / el vaso hasta donde se agarra el asa, y su alto (los calcula el setup).")]
        public float mugReach = 0.06f, mugHeight = 0.16f, glassReach = 0.06f, glassHeight = 0.15f;

        public BarNav Nav { get; private set; }
        public Transform PlayerHead { get; private set; }
        public Vector3 DoorInside => doorInside;
        public bool DoorOpenRecently => Time.time - lastDoor < 3.5f;

        readonly List<Seat> seats = new List<Seat>();
        readonly List<Patron> patrons = new List<Patron>();
        readonly List<Patron> waiting = new List<Patron>();
        readonly Queue<GameObject> unused = new Queue<GameObject>();
        OrderManager om;
        BarSound entrance;
        Patron regularPatron;
        float lastDoor = -99f, ignoreDoorUntil;
        int servedSeen, pendingGroup, seedCounter = 1;
        bool closing, regularLeaving, ready;
        Vector3 serveSpot;

        static readonly string[] Beers = { "Rubia", "Roja", "Negra", "IPA" };

        IEnumerator Start()
        {
            // Esperar un par de cuadros: el pool arma sus puntos de teletransporte al empezar.
            yield return null;
            yield return null;

            var cam = Camera.main;
            PlayerHead = cam != null ? cam.transform : null;
            om = OrderManager.Instance != null ? OrderManager.Instance : FindFirstObjectByType<OrderManager>();
            serveSpot = om != null && om.barPoint != null ? om.barPoint.transform.position : new Vector3(-5.75f, 0f, -1.52f);

            BuildNavAndSeats();
            var rng = new System.Random(System.Environment.TickCount);
            foreach (var p in prefabs.Where(p => p != null && p.name != regularPrefab).OrderBy(_ => rng.Next())) unused.Enqueue(p);
            ready = true;

            if (om != null)
            {
                entrance = om.entranceSound;
                if (entrance != null) entrance.Played += OnEntrance;
                om.ActChanged += OnAct;
                if (om.beerStation != null) om.beerStation.DrinkServed += OnServed;
                if (om.shotStation != null) om.shotStation.DrinkServed += OnServed;
                servedSeen = om.ServedOk;
                SpawnRegular();
            }
            else
            {
                for (int i = 0; i < standaloneCount; i++)
                {
                    var s = FreeSeats(x => !x.counter).OrderBy(_ => Random.value).FirstOrDefault();
                    if (s == null) break;
                    var p = Spawn(NextPrefab(), s, false);
                    if (p != null && Random.value < 0.8f) p.GiveProp(Random.value < 0.7f);
                }
            }
        }

        void OnDestroy()
        {
            if (entrance != null) entrance.Played -= OnEntrance;
            if (om != null)
            {
                om.ActChanged -= OnAct;
                if (om.beerStation != null) om.beerStation.DrinkServed -= OnServed;
                if (om.shotStation != null) om.shotStation.DrinkServed -= OnServed;
            }
        }

        // ---------- Escena: obstáculos y lugares ----------

        static Bounds? BoundsOf(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>().Where(r => r.enabled).ToArray();
            if (rs.Length == 0) return null;
            var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); return b;
        }

        static void AddBoxFrom(BarNav nav, string path)
        {
            var go = GameObject.Find(path);
            if (go == null) return;
            var b = BoundsOf(go);
            if (b.HasValue) nav.AddBox(new Vector2(b.Value.min.x, b.Value.min.z), new Vector2(b.Value.max.x, b.Value.max.z));
        }

        void BuildNavAndSeats()
        {
            Nav = new BarNav();
            var room = Nav.room;
            var teleports = FindObjectsByType<TeleportPoint>(FindObjectsInactive.Include, FindObjectsSortMode.None);

            // Muebles fijos.
            AddBoxFrom(Nav, "Bar/Pool");
            AddBoxFrom(Nav, "Bar/Darts/WoodenTable_03_1k");
            AddBoxFrom(Nav, "Bar/Arcade");
            var counterFront = GameObject.Find("Bar/Counter/Front");
            float counterX = counterFront != null ? counterFront.GetComponent<Renderer>().bounds.max.x + 0.06f : -4.8f;
            Nav.AddBox(new Vector2(-7f, -5f), new Vector2(counterX, 5f));

            var tables = new List<Vector3>();
            var tablesRoot = GameObject.Find("Bar/Tables and Chairs");
            if (tablesRoot != null)
                foreach (Transform t in tablesRoot.transform)
                    if (t.name.StartsWith("bar_table")) { tables.Add(t.position); Nav.AddCircle(t.position, 0.47f, t); }

            var counterStools = GameObject.Find("Bar/Bar Chairs");
            var tableStools = GameObject.Find("Bar/Tables and Chairs/Table Stools");
            var stools = new List<Transform>();
            if (counterStools != null) foreach (Transform t in counterStools.transform) stools.Add(t);
            if (tableStools != null) foreach (Transform t in tableStools.transform) stools.Add(t);
            foreach (var t in stools) Nav.AddCircle(t.position, 0.21f, t);

            // Donde puede pararse el participante: que nadie se ponga ahí.
            foreach (var tp in teleports) Nav.AddCircle(tp.transform.position, 0.3f, tp);

            // Pasillos.
            float[] xs = { -3.75f, -1.5f, 0f, 1.5f, 3.95f };
            float[] zs = { -4.1f, -2.6f, -1.35f, 0f, 1.35f, 2.9f, 4.15f };
            foreach (var x in xs) foreach (var z in zs) Nav.AddNode(new Vector2(x, z));
            Nav.AddNode(new Vector2(0.9f, -2.6f)); Nav.AddNode(new Vector2(-0.9f, -2.6f));
            Nav.AddNode(new Vector2(doorInside.x + 0.6f, doorInside.z + 0.45f)); Nav.AddNode(new Vector2(doorInside.x - 0.6f, doorInside.z + 0.45f));

            bool NearTeleport(Vector3 p) => teleports.Any(tp => (BarNav.XZ(tp.transform.position) - BarNav.XZ(p)).magnitude < keepClearOfTeleport);

            // Banquetas de la barra: solo para el habitué (miran a la barra, -X).
            var stoolZ = new List<float>();
            float stoolX = -4.35f;
            if (counterStools != null)
                foreach (Transform t in counterStools.transform)
                {
                    var b = BoundsOf(t.gameObject); if (!b.HasValue) continue;
                    stoolZ.Add(t.position.z); stoolX = t.position.x;
                    // Sentado de costado, mirando al barman: así las rodillas no se meten en la barra.
                    Vector3 toBarman = serveSpot - t.position; toBarman.y = 0f; toBarman.Normalize();
                    Vector3 top = new Vector3(t.position.x + 0.08f, b.Value.max.y, t.position.z);
                    Vector3 app = top - toBarman * 0.55f; app.y = 0f;
                    var s = new Seat
                    {
                        top = top, approach = app,
                        yaw = Mathf.Atan2(toBarman.x, toBarman.z) * Mathf.Rad2Deg, counter = true, barStool = true, tag = t,
                        barRank = Mathf.Abs(t.position.z - serveSpot.z),
                    };
                    if (!NearTeleport(s.top) && Nav.PointFree(BarNav.XZ(s.approach), t, null)) seats.Add(s);
                }

            // Lugares para pedir: de pie contra la barra, entre banquetas, cerca de las canillas.
            stoolZ.Sort();
            var spots = new List<float>();
            for (int i = 0; i + 1 < stoolZ.Count; i++) spots.Add((stoolZ[i] + stoolZ[i + 1]) * 0.5f);
            if (stoolZ.Count > 0) { spots.Add(stoolZ[0] - 0.45f); spots.Add(stoolZ[stoolZ.Count - 1] + 0.45f); }
            float regularZ = serveSpot.z + 1.6f;
            foreach (float z in spots.Where(z => Mathf.Abs(z - regularZ) > 0.6f && z > room.yMin + 0.4f && z < room.yMax - 0.4f)
                                     .OrderBy(z => Mathf.Abs(z - serveSpot.z)).Take(orderSpots))
            {
                seats.Add(new Seat
                {
                    top = new Vector3(stoolX + 0.3f, 0f, z), // un paso atrás de las banquetas: no las atraviesa
                    approach = new Vector3(stoolX + 0.55f, 0f, z),
                    yaw = 270f, counter = true, standing = true,
                    barRank = Mathf.Abs(z - serveSpot.z),
                });
            }

            // Banquetas de las mesas: miran al centro de su mesa.
            if (tableStools != null && tables.Count > 0)
                foreach (Transform t in tableStools.transform)
                {
                    var b = BoundsOf(t.gameObject); if (!b.HasValue) continue;
                    int ti = 0; float best = float.MaxValue;
                    for (int i = 0; i < tables.Count; i++) { float d = (BarNav.XZ(tables[i]) - BarNav.XZ(t.position)).sqrMagnitude; if (d < best) { best = d; ti = i; } }
                    Vector3 dir = tables[ti] - t.position; dir.y = 0f; dir.Normalize();
                    var s = new Seat
                    {
                        top = new Vector3(t.position.x, b.Value.max.y, t.position.z),
                        yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg,
                        group = ti, tag = t,
                    };
                    bool ok = false;
                    foreach (float ang in new[] { 0f, 30f, -30f, 60f, -60f })
                    {
                        Vector3 a = t.position - Quaternion.Euler(0f, ang, 0f) * dir * 0.45f; a.y = 0f;
                        if (Nav.PointFree(BarNav.XZ(a), t, null)) { s.approach = a; ok = true; break; }
                    }
                    if (ok && !NearTeleport(s.top)) seats.Add(s);
                }

            // Grupos de pie (charlando con algo en la mano).
            for (int g = 0; g < standingGroupCenters.Length; g++)
            {
                var c = standingGroupCenters[g];
                for (int k = 0; k < 3; k++)
                {
                    float ang = k * 120f + g * 40f;
                    Vector3 p = c + Quaternion.Euler(0f, ang, 0f) * Vector3.forward * 0.42f; p.y = 0f;
                    Vector3 dir = c - p;
                    if (!Nav.PointFree(BarNav.XZ(p), null, null) || NearTeleport(p)) continue;
                    seats.Add(new Seat { top = p, approach = p, yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg, standing = true, group = 100 + g });
                }
            }
        }

        IEnumerable<Seat> FreeSeats(System.Func<Seat, bool> filter) => seats.Where(s => s.Free && filter(s));

        // ---------- Gente ----------

        readonly List<Material> paletteBag = new List<Material>();

        Material NextPalette()
        {
            if (palettes == null || palettes.Length == 0) return null;
            if (paletteBag.Count == 0) paletteBag.AddRange(palettes.Where(m => m != null).OrderBy(_ => Random.value));
            if (paletteBag.Count == 0) return null;
            var m = paletteBag[0]; paletteBag.RemoveAt(0); return m;
        }

        GameObject NextPrefab()
        {
            if (unused.Count == 0) return null;
            return unused.Dequeue();
        }

        Patron Spawn(GameObject prefab, Seat seat, bool walkIn)
        {
            if (prefab == null || seat == null || patrons.Count >= maxPatrons) return null;
            var go = Instantiate(prefab, walkIn ? doorInside : seat.top, Quaternion.identity, transform);
            go.name = prefab.name.Replace("Persona_", "Cliente ");
            var palette = NextPalette();
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.BlendProbes;
                if (palette != null) r.sharedMaterial = palette;
                // Mesh LOD (Unity 6.2+): favorecer niveles más simples para no pasarse de triángulos en el casco.
                if (MeshLodBias != null) MeshLodBias.SetValue(r, meshLodBias);
            }
            // Altura realista y variada (en T-pose, de los pies a la coronilla).
            var bounds = BoundsOf(go);
            if (bounds.HasValue && bounds.Value.size.y > 0.5f)
            {
                string pn = prefab.name.ToLower();
                var range = pn.Contains("woman") || pn.Contains("female") ? womanHeight : manHeight;
                float s = Mathf.Clamp(Random.Range(range.x, range.y) / bounds.Value.size.y, 0.75f, 1.15f);
                go.transform.localScale = Vector3.one * s;
            }
            var body = go.AddComponent<PatronBody>();
            body.anchor = walkIn ? doorInside : seat.top;
            body.Init(seedCounter++ * 7919 + System.Environment.TickCount);
            var p = go.AddComponent<Patron>();
            p.body = body;
            p.owner = this;
            p.Begin(seat, doorInside, 0f, walkIn);
            patrons.Add(p);
            return p;
        }

        void SpawnRegular()
        {
            var prefab = prefabs.FirstOrDefault(p => p != null && p.name == regularPrefab) ?? NextPrefab();
            // Su banqueta: en la barra, cerca del barman pero sin ocupar los lugares de los que piden.
            var seat = FreeSeats(s => s.barStool).OrderBy(s => Mathf.Abs(s.barRank - 1.6f)).FirstOrDefault();
            regularPatron = Spawn(prefab, seat, false);
            if (regularPatron != null)
            {
                regularPatron.regular = true;
                regularPatron.name = "Cliente Don Julio";
                regularPatron.GiveProp(false);
            }
        }

        public void OnGone(Patron p)
        {
            patrons.Remove(p);
            waiting.Remove(p);
        }

        public Transform MakeProp(bool beer)
        {
            var parts = beer ? mugParts : glassParts;
            if (parts == null || parts.Length == 0) parts = beer ? glassParts : mugParts;
            if (parts == null || parts.Length == 0) return null;
            var root = new GameObject(beer ? "Jarra (cliente)" : "Vaso (cliente)").transform;
            root.SetParent(transform, false);
            foreach (var part in parts)
            {
                if (part.mesh == null) continue;
                var child = new GameObject("parte");
                child.transform.SetParent(root, false);
                child.transform.localPosition = part.position;
                child.transform.localRotation = part.rotation;
                child.transform.localScale = part.scale;
                child.AddComponent<MeshFilter>().sharedMesh = part.mesh;
                var mr = child.AddComponent<MeshRenderer>();
                mr.sharedMaterials = part.materials;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            return root;
        }

        // ---------- La noche ----------

        void OnEntrance(BarSound s)
        {
            lastDoor = Time.time;
            if (!ready || om == null || Time.time < ignoreDoorUntil || closing) return;
            if (om.CurrentAct == OrderManager.Act.Apertura || om.CurrentAct == OrderManager.Act.HoraPico)
                StartCoroutine(Arrival(om.CurrentAct));
        }

        void OnAct(OrderManager.Act act)
        {
            if (act == OrderManager.Act.HoraPico) pendingGroup = rushGroupSize;
            if (act == OrderManager.Act.Cierre) StartCoroutine(Closing());
        }

        IEnumerator Arrival(OrderManager.Act act)
        {
            yield return new WaitForSeconds(0.45f); // que la puerta empiece a abrirse
            var orderSeat = FreeSeats(s => s.counter && s.standing).OrderBy(s => s.barRank).FirstOrDefault()
                            ?? FreeSeats(s => !s.counter).OrderBy(_ => Random.value).FirstOrDefault();
            var orderer = Spawn(NextPrefab(), orderSeat, true);
            if (orderer != null) { orderer.waitingDrink = true; waiting.Add(orderer); }

            int companions = 0;
            if (act == OrderManager.Act.HoraPico)
            {
                companions = pendingGroup > 0 ? pendingGroup : (Random.value < companionChance ? 1 : 0);
                pendingGroup = 0;
            }
            int group = -1;
            for (int i = 0; i < companions; i++)
            {
                yield return new WaitForSeconds(Random.Range(0.5f, 0.9f));
                var seat = group >= 0 ? FreeSeats(s => s.group == group).FirstOrDefault() : null;
                if (seat == null) seat = BestGroupSeat(companions - i);
                if (seat == null) break;
                group = seat.group;
                var c = Spawn(NextPrefab(), seat, true);
                if (c != null) c.GiveProp(Random.value < 0.7f); // ya traen algo (lo pidieron en la mesa)
            }
            if (orderer != null) orderer.friendGroup = group;
        }

        Seat BestGroupSeat(int people)
        {
            // La mesa (o grupo de pie) con más lugares libres; las mesas un poco antes que los grupos de pie.
            return seats.Where(s => s.Free && !s.counter)
                        .GroupBy(s => s.group)
                        .OrderByDescending(g => Mathf.Min(g.Count(), people) + Random.value * 0.8f - (g.First().standing ? 0.3f : 0f))
                        .Select(g => g.First())
                        .FirstOrDefault();
        }

        public Seat TableSeatFor(Patron p)
        {
            if (closing) return null;
            Seat s = null;
            if (p.friendGroup >= 0) s = FreeSeats(x => x.group == p.friendGroup).FirstOrDefault();
            if (s == null) s = FreeSeats(x => !x.counter).OrderBy(x => (BarNav.XZ(x.approach) - BarNav.XZ(p.body.anchor)).sqrMagnitude + Random.value * 4f).FirstOrDefault();
            return s;
        }

        void OnServed(string drink) => StartCoroutine(CheckServed(drink));

        IEnumerator CheckServed(string drink)
        {
            yield return null; // que el OrderManager registre el pedido primero
            if (om == null || om.ServedOk <= servedSeen) yield break; // nadie lo pidió
            servedSeen = om.ServedOk;
            bool beer = Beers.Contains(drink);
            if (om.CurrentAct == OrderManager.Act.Cierre && om.ServedRegular == true && regularPatron != null)
            {
                regularPatron.ReceiveDrink(beer);
                StartCoroutine(RegularLeavesAfter(6f));
                yield break;
            }
            var p = waiting.FirstOrDefault();
            if (p != null) { waiting.Remove(p); p.ReceiveDrink(beer); }
        }

        IEnumerator Closing()
        {
            closing = true;
            yield return new WaitForSeconds(2.5f);
            foreach (var p in patrons.Where(p => !p.regular).OrderBy(p => (BarNav.XZ(p.body.anchor) - BarNav.XZ(doorInside)).sqrMagnitude).ToList())
            {
                if (p == null) continue;
                p.RequestLeave();
                yield return new WaitForSeconds(Random.Range(0.6f, 1.8f));
            }
        }

        IEnumerator RegularLeavesAfter(float seconds)
        {
            regularLeaving = true;
            yield return new WaitForSeconds(seconds);
            if (regularPatron != null) regularPatron.RequestLeave();
        }

        void Update()
        {
            if (!ready) return;

            // El habitué decidió cerrar: se pone el piloto y se va.
            if (om != null && closing && !regularLeaving && om.ServedRegular == false)
                StartCoroutine(RegularLeavesAfter(1.5f));

            // Abrir la puerta cuando alguien llega para irse.
            if (entrance != null && !DoorOpenRecently)
                foreach (var p in patrons)
                    if (p != null && p.Leaving && (BarNav.XZ(p.body.anchor) - BarNav.XZ(doorInside)).sqrMagnitude < 1.6f * 1.6f)
                    {
                        ignoreDoorUntil = Time.time + 0.2f;
                        entrance.PlayOnce();
                        lastDoor = Time.time;
                        break;
                    }
        }

        // ---------- Consultas para el comportamiento ----------

        public Patron NeighborOf(Patron p)
        {
            if (p.seat == null) return null;
            var s = p.seat;
            var list = patrons.Where(o => o != p && o != null && !o.moving && o.seat != null && (
                (s.group >= 0 && o.seat.group == s.group) ||
                (s.counter && o.seat.counter && Mathf.Abs(o.seat.top.z - s.top.z) < 0.7f))).ToList();
            return list.Count == 0 ? null : list[Random.Range(0, list.Count)];
        }

        public bool CanSeePlayer(Patron p)
        {
            if (PlayerHead == null) return false;
            Vector3 to = PlayerHead.position - p.body.HeadPosition;
            if (to.magnitude > 7f) return false;
            float ang = Mathf.Abs(Mathf.DeltaAngle(p.body.yaw, Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg));
            return ang < 80f;
        }

        public bool PlayerBlocks(Vector3 point)
        {
            if (PlayerHead == null) return false;
            return (BarNav.XZ(PlayerHead.position) - BarNav.XZ(point)).magnitude < 0.55f;
        }
    }

}
