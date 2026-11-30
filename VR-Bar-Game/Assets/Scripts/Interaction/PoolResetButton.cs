using UnityEngine;

namespace BarInteraccion
{
    /// <summary>
    /// El triángulo de madera, acostado en la banda del lado del jugador.
    /// Mirarlo y tocarlo vuelve a armar las bolas. Son tres listones: no hay un modelo de triángulo.
    /// </summary>
    public class PoolResetButton : GazeInteractable
    {
        public PoolGame game;

        [Tooltip("Madera de los listones. En la escena es Madera marco.")]
        public Material wood;

        const float Side = 0.36f;
        const float Altitude = 0.3118f;
        const float BarWidth = 0.018f;
        const float BarHeight = 0.016f;

        public override bool TapOnly => true;

        protected override Vector3 LabelPosition => transform.TransformPoint(new Vector3(0f, 0.08f, -Altitude * 0.5f));

        void Awake()
        {
            if (string.IsNullOrEmpty(label)) label = "Tocá para armar";
            gameObject.AddComponent<NoGazeOutline>();
            var text = GetComponent<TMPro.TextMeshPro>();
            if (text != null) text.enabled = false;
            foreach (var c in GetComponents<Collider>()) c.enabled = false;
            Build();
            PlaceOnRail();
        }

        protected override bool IsAvailable() => game != null && game.State != PoolGame.Phase.Rolling;

        public override void OnSelect(GazePointer pointer)
        {
            if (game != null) game.ResetTable();
        }

        void Build()
        {
            var left = new Vector3(-Side * 0.5f, 0f, 0f);
            var right = new Vector3(Side * 0.5f, 0f, 0f);
            var tip = new Vector3(0f, 0f, -Altitude);
            Bar(left, right);
            Bar(right, tip);
            Bar(tip, left);

            var col = gameObject.AddComponent<BoxCollider>();
            col.isTrigger = true;
            col.center = new Vector3(0f, 0.02f, -Altitude * 0.5f);
            col.size = new Vector3(Side + 0.04f, 0.05f, Altitude + 0.04f);
        }

        void Bar(Vector3 from, Vector3 to)
        {
            var go = RuntimeMaterials.CreatePrimitive(PrimitiveType.Cube);
            go.name = "Liston";
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(transform, false);
            Vector3 along = to - from;
            go.transform.localPosition = (from + to) * 0.5f + Vector3.up * (BarHeight * 0.5f);
            go.transform.localRotation = Quaternion.FromToRotation(Vector3.right, along.normalized);
            go.transform.localScale = new Vector3(along.magnitude, BarHeight, BarWidth);
            var r = go.GetComponent<Renderer>();
            if (wood != null) r.sharedMaterial = wood;
        }

        /// <summary>Acostado en la banda, en el lugar medido en la escena.</summary>
        void PlaceOnRail()
        {
            transform.localRotation = Quaternion.identity;
            transform.localPosition = new Vector3(-0.658f, 1.051f, -0.526f);
        }
    }
}
