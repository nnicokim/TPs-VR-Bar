using System.Collections;
using BarPersonas;
using UnityEngine;

namespace BarInteraccion
{
    /// <summary>
    /// El vaso (o la jarra) de una estación de bebidas. Cuando está lleno "llama" (pulso suave del vidrio) y,
    /// al elegirlo, se sirve: se desliza por la barra hacia los clientes.
    /// El resaltado no es un contorno (se vería a través del vidrio) sino un tinte cálido del vidrio.
    /// </summary>
    public class ServeMug : GazeInteractable
    {
        public IDrinkStation station;
        public Renderer[] glassRenderers;
        public Color glassColor = new Color(0.85f, 0.93f, 1f, 0.22f);
        public Color glowColor = new Color(1f, 0.8f, 0.4f, 0.55f);

        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        MaterialPropertyBlock block;
        internal bool HandedOff { get; private set; }

        protected override bool IsAvailable() => station != null && station.IsReadyToServe && OrderManager.PlayerAtBar;

        public override void OnSelect(GazePointer pointer)
        {
            if (station != null) station.Serve();
        }

        internal IEnumerator HandOff(Patron recipient, Vector3 pickup, Quaternion upright, float reach, float height, bool beer = false)
        {
            if (recipient == null || !recipient.body.CanHoldDrink) yield break;
            while (recipient != null && !recipient.Leaving && !recipient.CanReceiveDrink) yield return null;
            if (recipient == null || recipient.Leaving) yield break;

            recipient.PrepareToReceive(pickup + Vector3.up * height);
            var originalParent = transform.parent;
            Quaternion originalRotation = transform.rotation;
            var carried = new GameObject(name + " (cliente)").transform;
            carried.SetPositionAndRotation(pickup, upright);
            transform.SetParent(carried, true);

            yield return Ease.Run(0.6f, t =>
            {
                if (recipient == null || recipient.Leaving) return;
                recipient.body.GetDrinkPose(reach, height, out Vector3 handPosition, out Quaternion handRotation);
                float travel = Ease.InOutCubic(t);
                Vector3 lift = Vector3.up * (Mathf.Sin(travel * Mathf.PI) * 0.16f);
                carried.SetPositionAndRotation(Vector3.Lerp(pickup, handPosition, travel) + lift,
                    Quaternion.Slerp(upright, handRotation, travel));
            });

            if (recipient == null || recipient.Leaving)
            {
                if (recipient != null) recipient.CancelPickup();
                carried.SetPositionAndRotation(pickup, upright);
                transform.SetParent(originalParent, true);
                transform.rotation = originalRotation;
                Destroy(carried.gameObject);
                yield break;
            }

            foreach (var collider in GetComponentsInChildren<Collider>(true)) collider.enabled = false;
            // La jarra en mano usa la misma malla y acabado que las bebidas de los clientes.
            // El líquido y la espuma originales siguen dentro de la jarra que se preparó.
            if (beer && recipient.owner.MakeProp(true, carried) != null && glassRenderers != null)
            {
                foreach (var renderer in glassRenderers)
                    if (renderer != null) renderer.enabled = false;
            }
            else glassColor.a = Mathf.Max(glassColor.a, 0.52f);
            station = null;
            enabled = false;
            recipient.TakeDrink(carried, reach, height);
            HandedOff = true;
        }

        protected override void ApplyHighlight(float amount)
        {
            if (glassRenderers == null) return;
            if (block == null) block = new MaterialPropertyBlock();
            Color c = Color.Lerp(glassColor, glowColor, amount);
            foreach (var r in glassRenderers)
            {
                if (r == null) continue;
                r.GetPropertyBlock(block);
                block.SetColor(BaseColorId, c);
                r.SetPropertyBlock(block);
            }
        }
    }
}
