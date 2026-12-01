using System.Collections.Generic;
using UnityEngine;

namespace BarPersonas
{
    /// <summary>
    /// Cuerpo de un cliente: pose procedural sobre el rig Humanoid (músculos), sin clips ni Animator Controller.
    /// Mezcla capas: parado / sentado, caminata, brazo con la bebida (sostener / tomar), gestos al hablar,
    /// respiración y mirada. La pose se recalcula a ~30 Hz si se ve y a ~4 Hz si no (Cardboard).
    ///
    /// Convenciones medidas en estos modelos (signo de cada músculo):
    ///   "Front-Back" positivo = hacia atrás · "Down-Up" positivo = arriba · "Stretch" positivo = estirado ·
    ///   "Turn Left-Right" positivo = a la derecha · "In-Out" positivo = hacia afuera.
    /// </summary>
    [DisallowMultipleComponent]
    public class PatronBody : MonoBehaviour
    {
        // ---- Lo maneja el comportamiento (Patron) ----
        [HideInInspector] public Vector3 anchor;       // punto de apoyo: piso (parado) o centro del asiento (sentado)
        [HideInInspector] public float yaw;            // hacia dónde mira el cuerpo (grados)
        [HideInInspector] public float sit;            // 0 parado · 1 sentado
        [HideInInspector] public float walkSpeed;      // m/s (0 = quieto)
        [HideInInspector] public float hold;           // 0..1 brazo derecho sostiene la bebida
        [HideInInspector] public float showDrink;      // 0..1 levanta el vaso para confirmar la entrega
        [HideInInspector] public float drink;          // 0..1 lleva la bebida a la boca
        [HideInInspector] public float talk;           // 0..1 gesticula
        [HideInInspector] public bool hasLook;
        [HideInInspector] public Vector3 lookPoint;
        [HideInInspector] public Transform prop;       // vaso o jarra en la mano (origen en el eje, base; asa hacia +X)
        [HideInInspector] public float propReach = 0.06f, propHeight = 0.16f;

        public float visibleRate = 30f;
        public float hiddenRate = 4f;

        Animator animator;
        HumanPoseHandler handler;
        HumanPose pose;
        float[] m;
        Vector3 bodyPos;
        Vector3 standOffset, sitOffset;
        Transform rHand, rElbow, rShoulder, head;
        Renderer[] renderers;
        float scale = 1f, k = 1f, seed, phase, walkW, nextPose;
        float lookYaw, lookPitch;
        bool ready;

        public bool Ready => ready;
        internal bool CanHoldDrink => ready && rHand != null;
        public Vector3 HeadPosition => head != null ? head.position + Vector3.up * 0.1f * scale * k : transform.position + Vector3.up * 1.5f;
        public bool IsVisible
        {
            get { foreach (var r in renderers) if (r != null && r.isVisible) return true; return false; }
        }

        // ---------- Músculos ----------
        static Dictionary<string, int> idx;
        static int I(string n)
        {
            if (idx == null)
            {
                idx = new Dictionary<string, int>();
                for (int i = 0; i < HumanTrait.MuscleCount; i++) idx[HumanTrait.MuscleName[i]] = i;
            }
            return idx.TryGetValue(n, out int v) ? v : -1;
        }

        static int ULL, ULR, LLL, LLR, ULIL, ULIR, FTL, FTR;
        static int ADL, ADR, AFL, AFR, FSL, FSR, ATR, SDL, SDR;
        static int SPF, SPT, CHF, NKN, NKT, HDN, HDT, HDTL;
        static bool indicesReady;

        static void Indices()
        {
            if (indicesReady) return;
            ULL = I("Left Upper Leg Front-Back"); ULR = I("Right Upper Leg Front-Back");
            LLL = I("Left Lower Leg Stretch"); LLR = I("Right Lower Leg Stretch");
            ULIL = I("Left Upper Leg In-Out"); ULIR = I("Right Upper Leg In-Out");
            FTL = I("Left Foot Up-Down"); FTR = I("Right Foot Up-Down");
            ADL = I("Left Arm Down-Up"); ADR = I("Right Arm Down-Up");
            AFL = I("Left Arm Front-Back"); AFR = I("Right Arm Front-Back");
            FSL = I("Left Forearm Stretch"); FSR = I("Right Forearm Stretch");
            ATR = I("Right Arm Twist In-Out");
            SDL = I("Left Shoulder Down-Up"); SDR = I("Right Shoulder Down-Up");
            SPF = I("Spine Front-Back"); SPT = I("Spine Twist Left-Right"); CHF = I("Chest Front-Back");
            NKN = I("Neck Nod Down-Up"); NKT = I("Neck Turn Left-Right");
            HDN = I("Head Nod Down-Up"); HDT = I("Head Turn Left-Right"); HDTL = I("Head Tilt Left-Right");
            indicesReady = true;
        }

        // Rasgos propios de cada persona (para que no se muevan todos igual).
        float legSpread, lean, headTilt, armOut;

        public void Init(int randomSeed)
        {
            Indices();
            var rng = new System.Random(randomSeed);
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            seed = R(0f, 100f);
            legSpread = R(-0.05f, 0.2f);
            lean = R(-0.12f, 0.02f);
            headTilt = R(-0.12f, 0.12f);
            armOut = R(-0.05f, 0.08f);

            animator = GetComponent<Animator>();
            if (animator == null || animator.avatar == null || !animator.avatar.isHuman)
            {
                Debug.LogWarning($"[PatronBody] {name}: sin avatar Humanoid, queda estático.");
                enabled = false;
                return;
            }
            rHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
            rElbow = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
            rShoulder = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            head = animator.GetBoneTransform(HumanBodyBones.Head);
            var lFoot = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
            var rFoot = animator.GetBoneTransform(HumanBodyBones.RightFoot);
            var lUL = animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
            var rUL = animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
            var hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            scale = animator.humanScale / 0.9f;
            renderers = GetComponentsInChildren<Renderer>();

            // Altura de los tobillos en la pose de referencia (los pies apoyados en el piso).
            transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            k = transform.localScale.x; // escala de la persona (alturas variadas)
            float tFootY = Mathf.Min(transform.InverseTransformPoint(lFoot.position).y, transform.InverseTransformPoint(rFoot.position).y);

            handler = new HumanPoseHandler(animator.avatar, transform);
            handler.GetHumanPose(ref pose);
            bodyPos = pose.bodyPosition;
            m = new float[HumanTrait.MuscleCount];
            animator.enabled = false; // la pose la escribe este componente

            // Calibración: dónde quedan pies y cola en cada pose, para apoyarlos en el piso / el asiento.
            Compose(0f, 0f, 0f);
            Apply();
            Vector3 h = transform.InverseTransformPoint(hips.position);
            float footY = Mathf.Min(transform.InverseTransformPoint(lFoot.position).y, transform.InverseTransformPoint(rFoot.position).y);
            standOffset = new Vector3(-h.x, tFootY - footY, -h.z);

            Compose(1f, 0f, 0f);
            Apply();
            Vector3 ul = transform.InverseTransformPoint((lUL.position + rUL.position) * 0.5f);
            float butt = ButtHeight(ul);
            sitOffset = new Vector3(-ul.x, -butt + 0.01f, -ul.z - 0.04f * scale);

            ready = true;
            Place();
        }

        // La parte más baja de la cola en la pose sentada (a partir de la malla deformada).
        float ButtHeight(Vector3 ulLocal)
        {
            float best = ulLocal.y - 0.1f * scale;
            var mesh = new Mesh();
            float found = float.MaxValue;
            foreach (var smr in GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                smr.BakeMesh(mesh);
                var verts = mesh.vertices;
                var toRoot = transform.worldToLocalMatrix * smr.transform.localToWorldMatrix;
                foreach (var v in verts)
                {
                    var p = toRoot.MultiplyPoint3x4(v);
                    if (Mathf.Abs(p.x - ulLocal.x) < 0.16f * scale && p.z < ulLocal.z + 0.06f * scale && p.z > ulLocal.z - 0.25f * scale && p.y < found)
                        found = p.y;
                }
            }
            Destroy(mesh);
            return found < float.MaxValue ? found : best;
        }

        void OnDestroy()
        {
            handler?.Dispose();
            if (prop != null) Destroy(prop.gameObject);
        }

        void LateUpdate()
        {
            if (!ready) return;
            float dt = Time.deltaTime;
            walkW = Mathf.MoveTowards(walkW, walkSpeed > 0.05f ? 1f : 0f, dt * 4f);
            phase += dt * Mathf.PI * 2f * Mathf.Max(walkSpeed, walkW * 0.6f) / (1.4f * scale * k);

            bool refreshPose = Time.time >= nextPose;
            if (refreshPose)
            {
                bool visible = IsVisible;
                nextPose = Time.time + 1f / (visible ? visibleRate : hiddenRate);
                UpdateLook(visible ? Mathf.Min(dt * 4f, 1f) : 1f);
                Compose(sit, walkW, Time.time);
                Apply();
            }
            Place();
            if (refreshPose && showDrink > 0f) RaiseDrinkHand();
            UpdateProp();
        }

        void Place()
        {
            var rot = Quaternion.Euler(0f, yaw, 0f);
            Vector3 off = Vector3.Lerp(standOffset, sitOffset, Ease(sit)) * k; // offsets en unidades locales
            float bob = walkW * 0.012f * scale * k * Mathf.Cos(phase * 2f);
            transform.SetPositionAndRotation(anchor + rot * off + Vector3.up * bob, rot);
        }

        static float Ease(float t) => t * t * (3f - 2f * t);

        void Apply()
        {
            pose.bodyPosition = bodyPos;
            pose.bodyRotation = Quaternion.identity;
            pose.muscles = m;
            handler.SetHumanPose(ref pose);
        }

        void UpdateLook(float k)
        {
            float targetYaw = 0f, targetPitch = 0f;
            if (hasLook && head != null)
            {
                Vector3 local = Quaternion.Euler(0f, -yaw, 0f) * (lookPoint - HeadPosition);
                targetYaw = Mathf.Clamp(Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg, -75f, 75f);
                float flat = new Vector2(local.x, local.z).magnitude;
                targetPitch = Mathf.Clamp(Mathf.Atan2(local.y, Mathf.Max(flat, 0.01f)) * Mathf.Rad2Deg, -30f, 25f);
            }
            lookYaw = Mathf.Lerp(lookYaw, targetYaw, k);
            lookPitch = Mathf.Lerp(lookPitch, targetPitch, k);
        }

        void Set(int i, float v) { if (i >= 0) m[i] = Mathf.Clamp(v, -1f, 1f); }
        float Noise(float speed, float offset) => Mathf.PerlinNoise(seed + offset, Time.time * speed) * 2f - 1f;

        void Compose(float sitW, float walkWeight, float t)
        {
            System.Array.Clear(m, 0, m.Length);
            float s = Ease(Mathf.Clamp01(sitW));

            // Piernas: parado (casi rectas) ↔ sentado (muslo horizontal, rodilla a ~95°).
            float ul = Mathf.Lerp(0.6f, -0.62f, s);
            float ll = Mathf.Lerp(0.95f, -0.15f, s);
            float ulL = ul, ulR = ul, llL = ll, llR = ll;
            if (walkWeight > 0f)
            {
                float sn = Mathf.Sin(phase), cs = Mathf.Cos(phase);
                ulL = Mathf.Lerp(ulL, 0.56f + 0.38f * sn, walkWeight);
                ulR = Mathf.Lerp(ulR, 0.56f - 0.38f * sn, walkWeight);
                llL = Mathf.Lerp(llL, 0.95f - 0.6f * Mathf.Max(0f, -cs), walkWeight);
                llR = Mathf.Lerp(llR, 0.95f - 0.6f * Mathf.Max(0f, cs), walkWeight);
            }
            Set(ULL, ulL); Set(ULR, ulR); Set(LLL, llL); Set(LLR, llR);
            Set(ULIL, legSpread * s + 0.02f); Set(ULIR, legSpread * s + 0.02f);
            Set(FTL, 0.2f * s); Set(FTR, 0.2f * s);

            // Torso: apenas inclinado al sentarse, respiración.
            float breath = Mathf.Sin(t * 1.7f + seed) * 0.035f;
            Set(SPF, lean * s - 0.04f * walkWeight + Noise(0.12f, 3f) * 0.04f);
            Set(CHF, breath);
            Set(SPT, walkWeight * 0.06f * Mathf.Sin(phase) + lookYaw / 40f * 0.15f);

            // Brazos en reposo: a los costados (parado) o sobre las piernas (sentado).
            float ad = Mathf.Lerp(-0.85f, -0.82f, s) + armOut;
            float af = Mathf.Lerp(0.1f, -0.2f, s);
            float fs = Mathf.Lerp(0.75f, 0.3f, s);
            float afL = af, afR = af;
            if (walkWeight > 0f)
            {
                afL = Mathf.Lerp(afL, 0.1f - 0.28f * Mathf.Sin(phase), walkWeight);
                afR = Mathf.Lerp(afR, 0.1f + 0.28f * Mathf.Sin(phase), walkWeight);
            }
            float adL = ad, adR = ad, fsL = fs, fsR = fs;

            // Brazo derecho: sostener la bebida y llevarla a la boca.
            float hd = Mathf.Clamp01(hold), dr = Ease(Mathf.Clamp01(drink));
            adR = Mathf.Lerp(adR, -0.75f, hd); afR = Mathf.Lerp(afR, -0.32f, hd); fsR = Mathf.Lerp(fsR, -0.35f, hd);
            adR = Mathf.Lerp(adR, -0.6f, dr); afR = Mathf.Lerp(afR, -0.85f, dr); fsR = Mathf.Lerp(fsR, -0.92f, dr);

            // Brazo izquierdo: gestos al hablar.
            float tk = Mathf.Clamp01(talk);
            if (tk > 0f)
            {
                adL = Mathf.Lerp(adL, -0.62f + Noise(0.9f, 11f) * 0.12f, tk);
                afL = Mathf.Lerp(afL, -0.45f + Noise(0.8f, 17f) * 0.2f, tk);
                fsL = Mathf.Lerp(fsL, -0.35f + Noise(1.3f, 23f) * 0.35f, tk);
            }
            Set(ADL, adL); Set(ADR, adR); Set(AFL, afL); Set(AFR, afR); Set(FSL, fsL); Set(FSR, fsR);
            Set(ATR, 0.15f * dr);
            Set(SDL, 0.05f * tk); Set(SDR, 0.08f * dr);

            // Cabeza: mirada + asentir al hablar + echar la cabeza atrás al tomar.
            float turn = lookYaw / 40f;
            Set(NKT, turn * 0.45f);
            Set(HDT, turn * 0.5f);
            float nod = lookPitch / 40f + tk * Noise(2.2f, 31f) * 0.12f + dr * 0.35f;
            Set(NKN, nod * 0.4f);
            Set(HDN, nod * 0.6f);
            Set(HDTL, headTilt + Noise(0.15f, 41f) * 0.08f);
        }

        void UpdateProp()
        {
            if (prop == null || rHand == null) return;
            GetDrinkPose(propReach, propHeight, out Vector3 position, out Quaternion rotation);
            prop.SetPositionAndRotation(position, rotation);
        }

        void RaiseDrinkHand()
        {
            if (rShoulder == null || rElbow == null || rHand == null || head == null) return;
            Quaternion facing = Quaternion.Euler(0f, yaw, 0f);
            Vector3 target = HeadPosition + facing * (new Vector3(0.31f, -0.15f, 0.24f) * (scale * k));
            target = Vector3.Lerp(rHand.position, target, Ease(showDrink));

            // Alcanza el punto con dos segmentos, manteniendo el codo hacia abajo y afuera.
            Vector3 shoulder = rShoulder.position;
            float upper = Vector3.Distance(shoulder, rElbow.position);
            float lower = Vector3.Distance(rElbow.position, rHand.position);
            Vector3 reach = target - shoulder;
            if (upper < 0.005f || lower < 0.005f || reach.sqrMagnitude < 0.00001f) return;
            Vector3 direction = reach.normalized;
            float distance = Mathf.Clamp(reach.magnitude, Mathf.Abs(upper - lower) + 0.001f, upper + lower - 0.001f);
            Vector3 bend = Vector3.ProjectOnPlane(facing * new Vector3(0.5f, -1f, 0f), direction).normalized;
            float forward = (upper * upper - lower * lower + distance * distance) / (2f * distance);
            float sideways = Mathf.Sqrt(Mathf.Max(0f, upper * upper - forward * forward));
            Vector3 elbow = shoulder + direction * forward + bend * sideways;
            rShoulder.rotation = Quaternion.FromToRotation(rElbow.position - shoulder, elbow - shoulder) * rShoulder.rotation;
            Vector3 wrist = shoulder + direction * distance;
            rElbow.rotation = Quaternion.FromToRotation(rHand.position - rElbow.position, wrist - rElbow.position) * rElbow.rotation;
        }

        internal void GetDrinkPose(float reach, float height, out Vector3 position, out Quaternion rotation)
        {
            float dr = Ease(Mathf.Clamp01(drink));
            var bodyRot = Quaternion.Euler(0f, yaw, 0f);
            Vector3 along = rElbow != null ? (rHand.position - rElbow.position).normalized : bodyRot * Vector3.forward;
            // La palma (un poco más allá de la muñeca) agarra el asa: la jarra queda del lado de adentro de la mano.
            Vector3 palm = rHand.position + along * 0.065f * scale * k;
            rotation = Quaternion.AngleAxis(-65f * dr, bodyRot * Vector3.right) * bodyRot;
            position = palm + rotation * new Vector3(-reach, -height * 0.45f, 0f);
        }
    }
}
