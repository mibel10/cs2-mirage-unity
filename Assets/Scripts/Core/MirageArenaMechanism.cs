using UnityEngine;

namespace CS2Prototype.Core
{
    /// <summary>All four mechanisms are intentionally local. Physics is never client-authoritative in Relay.</summary>
    public sealed class MirageArenaMechanism : MonoBehaviour
    {
        internal MirageArenaCatalog Owner { get; set; }
        internal Transform[] Gates { get; set; }
        internal Transform[] Pads { get; set; }
        internal Transform Water { get; set; }
        internal Rigidbody Wagon { get; set; }
        internal TextMesh Caption { get; set; }

        private readonly Collider[] near = new Collider[48];
        private Vector3[] shut;
        private Vector3 waterBase, wagonBase;
        private float clock, padUntil, nextCheck, targetAt;
        private int previousPad = -1, pendingPad = -1, direction = 1, seenSeconds = -1;
        private bool alternate, pending, waitingAtStation;
        private string previousCaption;

        private void Start()
        {
            if (Gates != null)
            {
                shut = new Vector3[Gates.Length];
                for (int i = 0; i < Gates.Length; i++) shut[i] = Gates[i].localPosition;
            }
            if (Water != null) waterBase = Water.localPosition;
            if (Wagon != null) wagonBase = Wagon.position;
            Restart();
        }

        internal void Restart()
        {
            clock = nextCheck = targetAt = padUntil = 0;
            pendingPad = previousPad = -1;
            alternate = pending = waitingAtStation = false;
            direction = 1;
            previousCaption = null;
            seenSeconds = -1;
            if (Wagon != null && !Occupied(wagonBase, new Vector3(3.75f,1.8f,1.45f), Quaternion.identity))
                Wagon.position = wagonBase;
        }

        private void FixedUpdate()
        {
            if (Owner == null) return;
            float step = Time.fixedDeltaTime;
            clock += step;
            switch (Owner.Kind)
            {
                case MirageArenaCatalog.Arena.Astrolabio: Observatory(step); break;
                case MirageArenaCatalog.Arena.DocaNove: Tide(step); break;
                case MirageArenaCatalog.Arena.Prisma: Prism(step); break;
                case MirageArenaCatalog.Arena.Horizonte: Railway(step); break;
            }
        }

        private void Observatory(float step)
        {
            int pad = NewPad();
            if (pad >= 0 && clock >= padUntil && (!pending || pad != pendingPad))
            {
                pending = true;
                pendingPad = pad;
                targetAt = clock + 1.2f;
                Say(pad == 0 ? "ÂMBAR   /   TROCANDO PARA EIXO CENTRAL" : "AZUL   /   TROCANDO PARA DOIS ATALHOS");
            }
            if (pending && clock >= targetAt)
            {
                alternate = pendingPad == 1;
                pending = false;
                padUntil = clock+3.5f;
            }
            if (!pending) Say(alternate ? "FASE AZUL   /   DOIS ATALHOS" : "FASE ÂMBAR   /   EIXO CENTRAL");
            MoveGate(0, alternate, step);
            MoveGate(1, !alternate, step);
            MoveGate(2, alternate, step);
        }

        private void Tide(float step)
        {
            // A whole cycle: dry, visible warning, flood, drain. The field cannot trap a player.
            float phase = clock % 34f;
            bool flooded = phase >= 14 && phase < 26;
            float amount = Mathf.Clamp01(Mathf.Min(phase-11f,30f-phase)/5f);
            if (Water != null) Water.localPosition = waterBase + Vector3.up * (amount*.92f);
            if (Gates != null)
            {
                Vector3 middle = (Gates[0].position + Gates[1].position)*.5f;
                middle.y = Owner.transform.position.y + 1.3f;
                bool passageOccupied = flooded && Occupied(middle,new Vector3(3.2f,1.5f,8.8f),Owner.transform.rotation);
                MoveGate(0, !flooded || passageOccupied, step);
                MoveGate(1, !flooded || passageOccupied, step);
                if (passageOccupied) Say("MARÉ ALTA   /   SAIA DO TÚNEL");
                else if (flooded) Say("MARÉ ALTA   /   USE A DOCA LATERAL");
                else if (phase >= 11 && phase < 14) Say("AVISO   /   MARÉ SUBINDO");
                else if (phase >= 26 && phase < 30) Say("DRENAGEM   /   TÚNEL ABERTO");
                else Say("MARÉ BAIXA   /   TÚNEL ABERTO");
            }
        }

        private void Prism(float step)
        {
            int pad = NewPad();
            if (pending && clock >= targetAt) { pending=false; pendingPad=-1; }
            if (pad >= 0 && clock >= padUntil)
            {
                if (pending && pad != pendingPad)
                {
                    alternate = !alternate;
                    pending = false;
                    pendingPad=-1;
                    padUntil=clock+4;
                }
                else if (!pending)
                {
                    pending=true;
                    pendingPad=pad;
                    targetAt=clock+12f;
                    seenSeconds=-1;
                }
            }
            if (pending)
            {
                int seconds = Mathf.CeilToInt(targetAt-clock);
                if (seconds != seenSeconds)
                {
                    seenSeconds=seconds;
                    Say("OUTRA PLACA   /   " + seconds + " s");
                }
            }
            else Say(alternate ? "PRISMA   /   DIAGONAL ROSA" : "PRISMA   /   DIAGONAL AZUL");
            MoveGate(0,!alternate,step);
            MoveGate(1,alternate,step);
            MoveGate(2,alternate,step);
            MoveGate(3,!alternate,step);
        }

        private void Railway(float step)
        {
            if (Wagon == null) return;
            if (clock < targetAt)
            {
                Say(targetAt-clock > 1.5f ? "VAGÃO PARADO   /   TRILHO LIVRE" : "SINAL   /   VAGÃO EM PARTIDA");
                return;
            }
            if (waitingAtStation)
            {
                direction=-direction;
                waitingAtStation=false;
            }
            Vector3 target = wagonBase+Owner.transform.right * (direction > 0 ? 32 : 0);
            Vector3 next = Vector3.MoveTowards(Wagon.position,target,3.3f*step);
            Vector3 probe = next+Owner.transform.right * (direction*.42f);
            if (Occupied(probe,new Vector3(3.74f,1.67f,1.42f),Wagon.rotation))
            {
                Say("VAGÃO PARADO   /   LIBERE O TRILHO");
                return;
            }
            Wagon.MovePosition(next);
            Say(direction > 0 ? "VAGÃO →   /   COBERTURA EM MOVIMENTO" : "← VAGÃO   /   COBERTURA EM MOVIMENTO");
            if ((next-target).sqrMagnitude < .0025f)
            {
                waitingAtStation=true;
                targetAt=clock+5.5f;
            }
        }

        private int NewPad()
        {
            if (Pads == null || clock < nextCheck) return -1;
            nextCheck = clock+.13f;
            int found = -1;
            for (int i=0;i<Pads.Length;i++)
            {
                if (Occupied(Pads[i].position+Vector3.up*.67f,new Vector3(1.29f,.69f,1.29f),Pads[i].rotation,true))
                {
                    found=i;
                    break;
                }
            }
            int edge = found != previousPad ? found : -1;
            previousPad=found;
            return edge;
        }

        private void MoveGate(int index,bool open,float step)
        {
            if (shut == null || index >= shut.Length) return;
            var g=Gates[index];
            Vector3 target=shut[index]+Vector3.up*(open?3.5f:0);
            if (!open && (g.localPosition-shut[index]).sqrMagnitude > .0001f &&
                Occupied(g.parent.TransformPoint(shut[index]),
                new Vector3(g.lossyScale.x*.58f,1.67f,.69f),g.rotation))
                target=shut[index]+Vector3.up*3.5f;
            g.localPosition=Vector3.MoveTowards(g.localPosition,target,3.6f*step);
        }

        private bool Occupied(Vector3 center,Vector3 half,Quaternion rotation,bool playersOnly=false)
        {
            int hits=Physics.OverlapBoxNonAlloc(center,half,near,rotation,Physics.AllLayers,QueryTriggerInteraction.Ignore);
            if (hits == near.Length) return true; // Conservative: stop if the query could not enumerate everybody.
            for (int n=0;n<hits;n++)
            {
                if (near[n] is CharacterController controller &&
                    (!playersOnly || controller.GetComponent<CS2Prototype.Player.PlayerMovement>() != null))
                    return true;
            }
            return false;
        }

        private void Say(string text)
        {
            if (Caption == null || previousCaption == text) return;
            previousCaption=text;
            Caption.text=text;
        }
    }
}
