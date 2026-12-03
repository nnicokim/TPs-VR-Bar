using UnityEngine;
using UnityEngine.Rendering;

namespace BarInteraccion
{
    /// <summary>
    /// Mano (con manga) que sostiene el dardo abajo a la derecha de la vista. En Cardboard no hay seguimiento de
    /// manos, así que es una mano simple, low-poly como los clientes, que aparece solo al apuntar: sube a la vista,
    /// lleva el dardo hacia atrás mientras se mantiene apretado y lo suelta con un movimiento corto hacia adelante.
    /// La crea <see cref="DartGame"/> como hija de la cámara.
    /// </summary>
    public class DartHand : MonoBehaviour
    {
        // Poses (en coordenadas de la cámara).
        static readonly Vector3 ReadyPos = new Vector3(0.13f, -0.13f, 0.40f);
        static readonly Vector3 CockedPos = new Vector3(0.17f, -0.07f, 0.24f);
        static readonly Vector3 ThrowPos = new Vector3(0.08f, -0.09f, 0.52f);
        static readonly Vector3 ReadyEuler = new Vector3(8f, -10f, -8f);
        static readonly Vector3 CockedEuler = new Vector3(-28f, -8f, -12f);
        static readonly Vector3 ThrowEuler = new Vector3(30f, -4f, -4f);

        static readonly Color Skin = new Color(0.86f, 0.66f, 0.52f);
        static readonly Color Sleeve = new Color(0.10f, 0.10f, 0.12f);
        static readonly Color Cuff = new Color(0.85f, 0.84f, 0.80f);

        /// <summary>Dónde va la punta del dardo, en coordenadas de la mano.</summary>
        static readonly Vector3 GripTipLocal = new Vector3(-0.022f, 0.018f, 0.135f);

        Transform model;
        bool visible;
        float shown, windup, release = -1f;

        public float Shown => shown;
        public bool Releasing => release >= 0f;
        public Vector3 GripTip => model.TransformPoint(GripTipLocal);
        public Vector3 Forward => model.forward;

        public static DartHand Create(Transform cam)
        {
            var go = new GameObject("Mano (dardos)");
            go.transform.SetParent(cam, false);
            var hand = go.AddComponent<DartHand>();
            hand.Build();
            return hand;
        }

        public void SetVisible(bool value) => visible = value;
        public void SetWindup(float value) => windup = Mathf.Clamp01(value);

        /// <summary>Movimiento de soltar: hacia adelante y después baja fuera de la vista.</summary>
        public void PlayRelease() { release = 0f; visible = false; }

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            Vector3 pos;
            Vector3 euler;
            if (release >= 0f)
            {
                release += dt;
                float f = Mathf.Clamp01(release / 0.12f);                // lanzamiento
                float down = Mathf.Clamp01((release - 0.18f) / 0.28f);   // se retira
                pos = Vector3.Lerp(Vector3.Lerp(CockedPos, ReadyPos, 1f - windup), ThrowPos, Ease.OutCubic(f));
                euler = Vector3.Lerp(Vector3.Lerp(CockedEuler, ReadyEuler, 1f - windup), ThrowEuler, Ease.OutCubic(f));
                shown = 1f - Ease.InCubic(down);
                if (down >= 1f) { release = -1f; windup = 0f; shown = 0f; }
            }
            else
            {
                shown = Mathf.MoveTowards(shown, visible ? 1f : 0f, dt * (visible ? 5f : 6f));
                float w = Ease.OutCubic(windup);
                pos = Vector3.Lerp(ReadyPos, CockedPos, w);
                euler = Vector3.Lerp(ReadyEuler, CockedEuler, w);
                // Respira un poco cuando está quieta.
                pos += new Vector3(0f, Mathf.Sin(Time.time * 1.7f) * 0.003f, 0f) * (1f - w);
            }

            bool on = shown > 0.001f;
            if (model.gameObject.activeSelf != on) model.gameObject.SetActive(on);
            if (!on) return;
            float hidden = 1f - Ease.OutCubic(shown);
            model.localPosition = pos + new Vector3(0.03f, -0.22f, -0.05f) * hidden;
            model.localRotation = Quaternion.Euler(euler + new Vector3(25f, 0f, 0f) * hidden);
        }

        // ---------- Modelo ----------

        void Build()
        {
            model = new GameObject("Modelo").transform;
            model.SetParent(transform, false);

            // Antebrazo con manga oscura y puño claro (sale de abajo a la derecha, fuera de cuadro).
            Part(PrimitiveType.Cylinder, "Manga", new Vector3(0.025f, -0.035f, -0.17f), new Vector3(78f, 0f, -8f), new Vector3(0.068f, 0.13f, 0.068f), Sleeve);
            Part(PrimitiveType.Cylinder, "Puño", new Vector3(0.018f, -0.02f, -0.045f), new Vector3(78f, 0f, -8f), new Vector3(0.062f, 0.012f, 0.062f), Cuff);
            // Muñeca y palma.
            Part(PrimitiveType.Cylinder, "Muñeca", new Vector3(0.012f, -0.012f, -0.02f), new Vector3(80f, 0f, -8f), new Vector3(0.048f, 0.025f, 0.042f), Skin);
            Part(PrimitiveType.Cube, "Palma", new Vector3(0f, 0f, 0.03f), new Vector3(6f, 0f, -12f), new Vector3(0.072f, 0.03f, 0.075f), Skin);
            // Dedos medio, anular y meñique cerrados.
            Part(PrimitiveType.Cube, "Dedos", new Vector3(0.012f, -0.018f, 0.068f), new Vector3(30f, 0f, -12f), new Vector3(0.06f, 0.026f, 0.032f), Skin);
            // Índice y pulgar en pinza sobre el dardo.
            Part(PrimitiveType.Capsule, "Índice", new Vector3(-0.02f, 0.012f, 0.082f), new Vector3(70f, 0f, 0f), new Vector3(0.018f, 0.026f, 0.018f), Skin);
            Part(PrimitiveType.Capsule, "Pulgar", new Vector3(-0.034f, 0.004f, 0.058f), new Vector3(80f, -40f, 0f), new Vector3(0.02f, 0.024f, 0.02f), Skin);
            Part(PrimitiveType.Sphere, "Nudillos", new Vector3(-0.005f, 0.008f, 0.062f), Vector3.zero, new Vector3(0.07f, 0.022f, 0.026f), Skin);

            // Luz propia (como las bolas del pool): la mano se ve igual en cualquier rincón del bar.
            var sh = new SphericalHarmonicsL2();
            sh.AddAmbientLight(new Color(0.32f, 0.27f, 0.23f));
            sh.AddDirectionalLight(new Vector3(0.2f, 1f, -0.3f).normalized, new Color(1f, 0.86f, 0.68f), 0.9f);
            var coefficients = new[] { sh };
            var block = new MaterialPropertyBlock();
            foreach (var r in model.GetComponentsInChildren<MeshRenderer>(true))
            {
                r.lightProbeUsage = LightProbeUsage.CustomProvided;
                r.GetPropertyBlock(block);
                block.CopySHCoefficientArraysFrom(coefficients);
                r.SetPropertyBlock(block);
            }
            model.gameObject.SetActive(false);
        }

        void Part(PrimitiveType type, string name, Vector3 pos, Vector3 euler, Vector3 scale, Color color)
        {
            var go = RuntimeMaterials.CreatePrimitive(type);
            go.name = name;
            var col = go.GetComponent<Collider>();
            if (col != null) Destroy(col); // la mirada no la tiene que tocar
            go.AddComponent<NoGazeOutline>();
            go.transform.SetParent(model, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(euler);
            go.transform.localScale = scale;
            var r = go.GetComponent<Renderer>();
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            var block = new MaterialPropertyBlock();
            r.GetPropertyBlock(block);
            block.SetColor("_BaseColor", color);
            block.SetColor("_Color", color);
            r.SetPropertyBlock(block);
        }
    }
}
