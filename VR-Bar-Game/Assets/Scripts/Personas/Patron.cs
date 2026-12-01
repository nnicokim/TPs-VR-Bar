using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace BarPersonas
{
    /// <summary>Un lugar para un cliente: banqueta de la barra, banqueta de una mesa o un punto para estar parado.</summary>
    public class Seat
    {
        public Vector3 top;        // sentado: centro del asiento · parado: punto en el piso
        public Vector3 approach;   // punto del piso desde donde se sienta / se levanta
        public float yaw;          // hacia dónde mira sentado
        public bool counter, standing;
        public bool barStool;      // banqueta de la barra (solo la usa el habitué)
        public int group = -1;     // mesa o grupo de pie (para charlar con los de al lado)
        public Object tag;         // la banqueta (para que la navegación la ignore al llegar)
        public Patron occupant;
        public float barRank;      // distancia al lugar donde se sirve (solo barra)
        public bool Free => occupant == null;
    }

    /// <summary>
    /// Comportamiento de un cliente: entrar, ir a su lugar, sentarse, esperar el pedido, tomar, charlar,
    /// mirar al barman, cambiarse de lugar e irse. Mueve el cuerpo a través de <see cref="PatronBody"/>.
    /// </summary>
    public class Patron : MonoBehaviour
    {
        public PatronBody body;
        public BarPatrons owner;
        public Seat seat;
        public bool regular;
        public bool waitingDrink;
        public bool hasDrink;
        public bool seated;
        public bool moving;
        public bool leaving;
        public bool gone;
        public int friendGroup = -1;
        public float servedAt;

        Seat moveRequest;
        bool firstSip;
        bool leaveRequested;
        bool receivingDrink;
        float showDrinkUntil;
        float talkTarget, holdTarget;
        Transform lookTransform;
        PatronBody lookBody;
        Vector3 lookPoint;
        bool lookActive;

        public bool Leaving => leaveRequested;

        public void Begin(Seat target, Vector3 spawnPoint, float spawnYaw, bool walkIn)
        {
            seat = target;
            target.occupant = this;
            if (walkIn)
            {
                body.anchor = spawnPoint;
                body.yaw = spawnYaw;
                body.sit = 0f;
                StartCoroutine(Run(target));
            }
            else
            {
                PlaceAt(target);
                StartCoroutine(Run(null));
            }
        }

        void PlaceAt(Seat s)
        {
            body.yaw = s.yaw;
            if (s.standing) { body.anchor = s.top; body.sit = 0f; seated = false; owner.Nav.AddCircle(s.top, 0.25f, this); }
            else { body.anchor = s.top; body.sit = 1f; seated = true; }
        }

        public void RequestMove(Seat target)
        {
            if (leaveRequested || target == null) return;
            target.occupant = this;
            moveRequest = target;
        }

        public void RequestLeave() => leaveRequested = true;

        public bool CanReceiveDrink => body.CanHoldDrink && !moving && moveRequest == null && !Leaving;

        internal void PrepareToReceive(Vector3 pickup)
        {
            receivingDrink = true;
            talkTarget = 0f;
            body.drink = 0f;
            LookAt(pickup);
        }

        internal void TakeDrink(Transform drink, float reach, float height)
        {
            EquipDrink(drink, reach, height);
            body.hold = 1f;
            showDrinkUntil = servedAt + 2.8f;
            waitingDrink = false;
            receivingDrink = false;
            LookAt(owner.PlayerHead);
        }

        internal void CancelPickup()
        {
            receivingDrink = false;
        }

        public void GiveProp(bool beer)
        {
            if (!body.CanHoldDrink) return;
            var drink = owner.MakeProp(beer);
            if (drink != null)
                EquipDrink(drink, beer ? owner.mugReach : owner.glassReach, beer ? owner.mugHeight : owner.glassHeight);
        }

        void EquipDrink(Transform drink, float reach, float height)
        {
            if (body.prop != null) Destroy(body.prop.gameObject);
            drink.SetParent(transform, true);
            body.prop = drink;
            body.propReach = reach;
            body.propHeight = height;
            hasDrink = true;
            firstSip = false;
            servedAt = Time.time;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            holdTarget = hasDrink || receivingDrink ? 1f : 0f;
            body.hold = Mathf.MoveTowards(body.hold, holdTarget, dt * 2f);
            bool showDrink = receivingDrink || Time.time < showDrinkUntil;
            body.showDrink = Mathf.MoveTowards(body.showDrink, showDrink ? 1f : 0f, dt * 4f);
            body.talk = Mathf.MoveTowards(body.talk, talkTarget, dt * 2.5f);

            if (lookActive)
            {
                body.hasLook = true;
                if (lookBody != null) body.lookPoint = lookBody.HeadPosition;
                else if (lookTransform != null) body.lookPoint = lookTransform.position;
                else body.lookPoint = lookPoint;
            }
            else body.hasLook = false;
        }

        void LookAt(Transform t) { lookActive = t != null; lookTransform = t; lookBody = null; }
        void LookAt(PatronBody b) { lookActive = b != null; lookBody = b; lookTransform = null; }
        void LookAt(Vector3 p) { lookActive = true; lookPoint = p; lookTransform = null; lookBody = null; }
        void LookAway() { lookActive = false; lookTransform = null; lookBody = null; }

        // ---------- Ciclo de vida ----------

        IEnumerator Run(Seat first)
        {
            if (first != null) yield return MoveTo(first, true);
            while (true)
            {
                if (leaveRequested) { yield return Exit(); yield break; }
                if (moveRequest != null)
                {
                    var target = moveRequest; moveRequest = null;
                    yield return MoveTo(target, false);
                    continue;
                }
                yield return IdleStep();
            }
        }

        IEnumerator Wait(float seconds)
        {
            float end = Time.time + seconds;
            while (Time.time < end && !leaveRequested && moveRequest == null && !receivingDrink) yield return null;
        }

        IEnumerator IdleStep()
        {
            if (receivingDrink || Time.time < showDrinkUntil) { yield return null; yield break; }
            float r = Random.value;
            var cam = owner.PlayerHead;

            // Esperando el pedido en la barra: mira al barman.
            if (waitingDrink && seat != null && seat.counter && cam != null && r < 0.75f)
            {
                LookAt(cam);
                talkTarget = Random.value < 0.25f ? 0.4f : 0f;
                yield return Wait(Random.Range(2f, 4.5f));
                talkTarget = 0f;
                yield break;
            }

            // Al recibir una bebida, el primer sorbo es parte de la entrega.
            if (hasDrink && !waitingDrink && !firstSip)
            {
                firstSip = true;
                yield return Drink();
                yield break;
            }

            // Después del primer sorbo, los que pidieron en la barra pueden ir a una mesa.
            if (!regular && !waitingDrink && hasDrink && seat != null && seat.counter)
            {
                var table = owner.TableSeatFor(this);
                if (table != null) { RequestMove(table); yield break; }
            }

            if (hasDrink && r < 0.3f) { yield return Drink(); yield break; }

            var neighbor = owner.NeighborOf(this);
            if (neighbor != null && r < 0.7f)
            {
                LookAt(neighbor.body);
                talkTarget = Random.value < 0.6f ? 1f : 0.2f;
                yield return Wait(Random.Range(2.5f, 6f));
                talkTarget = 0f;
                yield break;
            }

            if (cam != null && r < 0.82f && owner.CanSeePlayer(this))
            {
                LookAt(cam);
                yield return Wait(Random.Range(1.2f, 2.8f));
                LookAway();
                yield break;
            }

            // Mira a algún lado (la sala, la puerta, la tele imaginaria...).
            float a = body.yaw + Random.Range(-70f, 70f);
            LookAt(body.HeadPosition + Quaternion.Euler(0f, a, 0f) * Vector3.forward * 3f + Vector3.up * Random.Range(-0.4f, 0.3f));
            yield return Wait(Random.Range(1.5f, 3.5f));
            if (Random.value < 0.5f) LookAway();
        }

        IEnumerator Drink()
        {
            Transform sipping = body.prop;
            LookAway();
            talkTarget = 0f;
            float up = Random.Range(0.55f, 0.8f);
            for (float t = 0; t < 1f; t += Time.deltaTime / up)
            {
                if (receivingDrink || body.prop != sipping) yield break;
                body.drink = t;
                yield return null;
            }
            if (receivingDrink || body.prop != sipping) yield break;
            body.drink = 1f;
            yield return new WaitForSeconds(Random.Range(0.8f, 1.6f));
            for (float t = 1; t > 0f; t -= Time.deltaTime / up)
            {
                if (receivingDrink || body.prop != sipping) yield break;
                body.drink = t;
                yield return null;
            }
            body.drink = 0f;
            yield return Wait(Random.Range(0.5f, 1.5f));
        }

        // ---------- Moverse ----------

        IEnumerator MoveTo(Seat target, bool fromDoor)
        {
            moving = true;
            LookAway();
            talkTarget = 0f;
            body.drink = 0f;
            var old = fromDoor ? null : seat;
            if (old != null && old != target)
            {
                if (seated) yield return StandUp(old);
                else yield return StepOut(old);
                ReleaseSeat(old);
            }
            seat = target;
            target.occupant = this;

            var path = owner.Nav.Path(body.anchor, target.approach, old?.tag, target.tag);
            yield return Walk(path);

            if (target.standing)
            {
                if ((target.top - target.approach).sqrMagnitude > 0.01f) yield return Walk(new List<Vector3> { target.top });
                yield return TurnTo(target.yaw);
                owner.Nav.AddCircle(target.top, 0.25f, this);
            }
            else yield return SitDown(target);

            moving = false;
        }

        void ReleaseSeat(Seat s)
        {
            if (s == null) return;
            if (s.occupant == this) s.occupant = null;
            if (s.standing) owner.Nav.RemoveTagged(this);
        }

        IEnumerator Walk(List<Vector3> path)
        {
            foreach (var wp in path)
            {
                Vector3 target = new Vector3(wp.x, 0f, wp.z);
                float blocked = 0f;
                while (true)
                {
                    Vector3 pos = new Vector3(body.anchor.x, 0f, body.anchor.z);
                    Vector3 to = target - pos;
                    float d = to.magnitude;
                    if (d < 0.06f) break;
                    Vector3 dir = to / d;
                    float desired = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
                    float delta = Mathf.Abs(Mathf.DeltaAngle(body.yaw, desired));
                    body.yaw = Mathf.MoveTowardsAngle(body.yaw, desired, 300f * Time.deltaTime);
                    float speed = owner.walkSpeed * Mathf.Clamp01(1f - (delta - 20f) / 70f);

                    // No atravesar al participante: si está en el camino, espera (un rato).
                    if (owner.PlayerBlocks(pos + dir * 0.45f) && blocked < 3f) { speed = 0f; blocked += Time.deltaTime; }

                    float step = Mathf.Min(d, speed * Time.deltaTime);
                    body.anchor = pos + dir * step;
                    body.walkSpeed = speed;
                    yield return null;
                }
            }
            body.walkSpeed = 0f;
        }

        IEnumerator TurnTo(float yaw)
        {
            while (Mathf.Abs(Mathf.DeltaAngle(body.yaw, yaw)) > 1f)
            {
                body.yaw = Mathf.MoveTowardsAngle(body.yaw, yaw, 240f * Time.deltaTime);
                yield return null;
            }
            body.yaw = yaw;
        }

        IEnumerator SitDown(Seat s)
        {
            yield return TurnTo(s.yaw);
            Vector3 from = body.anchor;
            for (float t = 0; t < 1f; t += Time.deltaTime / 0.9f)
            {
                float e = t * t * (3f - 2f * t);
                body.sit = e;
                body.anchor = Vector3.Lerp(from, s.top, e);
                yield return null;
            }
            body.sit = 1f;
            body.anchor = s.top;
            seated = true;
        }

        // De un lugar de pie pegado a la barra: primero un paso atrás, al pasillo.
        IEnumerator StepOut(Seat s)
        {
            if (s != null && s.standing && (s.top - s.approach).sqrMagnitude > 0.01f)
                yield return Walk(new List<Vector3> { s.approach });
        }

        IEnumerator StandUp(Seat s)
        {
            seated = false;
            Vector3 from = body.anchor;
            for (float t = 1; t > 0f; t -= Time.deltaTime / 0.8f)
            {
                float e = t * t * (3f - 2f * t);
                body.sit = e;
                body.anchor = Vector3.Lerp(s.approach, from, e);
                yield return null;
            }
            body.sit = 0f;
            body.anchor = s.approach;
        }

        IEnumerator Exit()
        {
            leaving = true;
            moving = true;
            LookAway();
            talkTarget = 0f;
            body.drink = 0f;
            if (seat != null)
            {
                if (seated) yield return StandUp(seat);
                else yield return StepOut(seat);
                ReleaseSeat(seat);
                var old = seat; seat = null;
                yield return Walk(owner.Nav.Path(body.anchor, owner.DoorInside, old.tag, null));
            }
            else yield return Walk(owner.Nav.Path(body.anchor, owner.DoorInside));

            // Cruza la puerta (el manager la abre cuando alguien llega) y desaparece.
            float waitDoor = 0f;
            while (!owner.DoorOpenRecently && waitDoor < 2f) { waitDoor += Time.deltaTime; yield return null; }
            yield return Walk(new List<Vector3> { owner.DoorInside + Vector3.back * 0.25f });
            gone = true;
            owner.OnGone(this);
            Destroy(gameObject);
        }
    }
}
