using System;
using System.Globalization;
using CS2Prototype.Multiplayer;
using CS2Prototype.Audio;
using CS2Prototype.UI;
using UnityEngine;

namespace CS2Prototype.Core
{
    /// <summary>Local simulation or host-owned Relay simulation, with position snapshots on the guest.</summary>
    public sealed class MirageArenaMechanism : MonoBehaviour
    {
        internal MirageArenaCatalog Owner { get; set; }
        internal Transform[] Gates { get; set; }
        internal Transform[] Pads { get; set; }
        internal Transform Water { get; set; }
        internal Transform Lift;
        private bool liftUp, boarded, guestLiftUp;
        private float liftHeight, lastLift;
        private CharacterController rider;
        internal Rigidbody Wagon { get; set; }
        internal TextMesh Caption { get; set; }

        private readonly Collider[] near = new Collider[48];
        private Vector3[] shut;
        private Vector3 waterBase, wagonBase;
        private float clock, padUntil, nextCheck, targetAt;
        private int previousPad = -1, pendingPad = -1, direction = 1, seenSeconds = -1;
        private bool alternate, pending, waitingAtStation, wagonPendingSnap;
        private string previousCaption;
        private int generation = -1, sent, received;
        private float sendAfter;
        private readonly float[] guestGateOffset = new float[4];
        private float guestWaterOffset, guestTrainOffset;
        private bool gotSnapshot;
        private GameManager gameManager;
        private string visualPrismDiagonal;
        private ProceduralAudio arenaAudio;
        private MainMenuController localMenu;

        private void Start()
        {
            if (Gates != null)
            {
                shut = new Vector3[Gates.Length];
                for (int i = 0; i < Gates.Length; i++) shut[i] = Gates[i].localPosition;
            }
            if (Water != null) waterBase = Water.localPosition;
            if (Wagon != null) wagonBase = Wagon.position;
            gameManager = FindFirstObjectByType<GameManager>();
            arenaAudio = FindFirstObjectByType<ProceduralAudio>();
            localMenu = FindFirstObjectByType<MainMenuController>(FindObjectsInactive.Include);
            Restart();
        }

        internal void Restart()
        {
            clock = nextCheck = padUntil = 0;
            liftUp = boarded = false;
            if (Lift != null) MoveLift(0);
            targetAt = Wagon != null ? 1.5f : 0f;
            pendingPad = previousPad = -1;
            alternate = pending = waitingAtStation = false;
            direction = 1;
            previousCaption = null;
            visualPrismDiagonal = null;
            seenSeconds = -1;
            if (Gates != null && shut != null)
                for (int i = 0; i < Gates.Length && i < shut.Length; i++) Gates[i].localPosition = shut[i];
            if (Water != null) Water.localPosition = waterBase;
            wagonPendingSnap = Wagon != null;
            if (Wagon != null && !Occupied(wagonBase, new Vector3(3.75f,1.8f,1.45f), Quaternion.identity))
            {
                Wagon.position = wagonBase;
                wagonPendingSnap = false;
            }
        }

        private void FixedUpdate()
        {
            if (Owner == null) return;
            float step = Time.fixedDeltaTime;
            var net = OnlineMultiplayerManager.Instance;
            bool online = gameManager != null && gameManager.IsOnlineMatch;
            if (online)
            {
                if (net == null || net.IsProtectedReconnectGrace || net.IsProtectedReconnectInProgress) return;
                SetGeneration(net.HostGameplayGeneration);
                if (!net.IsHost)
                {
                    if (gotSnapshot) InterpolateGuest(step);
                    return;
                }
            }
            // Base do vagão pode estar ocupada no Restart (chamadores limpam depois):
            // repete o snap até liberar, antes do ciclo mover o vagão.
            if (wagonPendingSnap && Wagon != null &&
                !Occupied(wagonBase, new Vector3(3.75f,1.8f,1.45f), Quaternion.identity))
            {
                Wagon.position = wagonBase;
                wagonPendingSnap = false;
            }
            clock += step;
            switch (Owner.Kind)
            {
                case MirageArenaCatalog.Arena.Astrolabio: Observatory(step); break;
                case MirageArenaCatalog.Arena.DocaNove: Tide(step); break;
                case MirageArenaCatalog.Arena.Prisma: Prism(step); break;
                case MirageArenaCatalog.Arena.Horizonte: Railway(step); break;
                case MirageArenaCatalog.Arena.Torre:
                case MirageArenaCatalog.Arena.Mirante:
                    if (gameManager != null && (gameManager.CurrentRoundPhase == GameManager.LocalRoundPhase.Live ||
                        gameManager.IsOfflinePractice)) Tower(step);
                    break;
                case MirageArenaCatalog.Arena.Circuito:
                case MirageArenaCatalog.Arena.Fundicao:
                    if (gameManager != null && (gameManager.CurrentRoundPhase == GameManager.LocalRoundPhase.Live ||
                        gameManager.IsOfflinePractice)) Observatory(step);
                    break;
            }
            if (online && Lift != null && net.HasRoomRuntime)
            {
                if (Time.unscaledTime >= sendAfter && (liftHeight > 0 && liftHeight < MatchExtras.Top || liftHeight != lastLift))
                {
                    lastLift = liftHeight;
                    sendAfter = Time.unscaledTime + .2f;
                    gameManager.PublishCustomRoomSnapshot();
                }
                return;
            }
            if (online && net != null && net.SupportsHostGameplaySync && Time.unscaledTime >= sendAfter)
                Publish(net);
        }

        private void SetGeneration(int next)
        {
            if (generation == next) return;
            generation=next;
            sent=received=0;
            sendAfter=0;
            gotSnapshot=false;
        }

        private void Publish(OnlineMultiplayerManager net)
        {
            if (gameManager.ActiveMap == null) return;
            sendAfter=Time.unscaledTime+.12f;
            var builder=new System.Text.StringBuilder(180);
            builder.Append("ARENA_STATE|").Append(gameManager.ActiveMap.mapId).Append('|').Append(++sent);
            for (int i=0;i<4;i++)
                Append(builder,shut != null && i<shut.Length ? Gates[i].localPosition.y-shut[i].y : 0);
            Append(builder, Water != null ? Water.localPosition.y-waterBase.y : 0);
            Append(builder, Lift != null ? liftHeight : Wagon != null ? Vector3.Dot(Wagon.position-wagonBase,Owner.transform.right) : 0);
            var label=previousCaption ?? "";
            if (label.Length > 96 || label.IndexOf('|') >= 0) label="";
            builder.Append('|').Append(label);
            net.SendArenaSnapshot(builder.ToString());
        }

        private static void Append(System.Text.StringBuilder builder,float value) =>
            builder.Append('|').Append(value.ToString("F3",CultureInfo.InvariantCulture));

        internal static void ReadSnapshot(OnlineMultiplayerManager net,string[] parts)
        {
            if (parts.Length != 10 || parts[1].Length > 20 || parts[9].Length > 96 ||
                !int.TryParse(parts[2],NumberStyles.None,CultureInfo.InvariantCulture,out int sequence) || sequence <= 0 ||
                !OnlineMultiplayerManager.Number(parts,3,-.001f,3.501f,out float gate0) ||
                !OnlineMultiplayerManager.Number(parts,4,-.001f,3.501f,out float gate1) ||
                !OnlineMultiplayerManager.Number(parts,5,-.001f,3.501f,out float gate2) ||
                !OnlineMultiplayerManager.Number(parts,6,-.001f,3.501f,out float gate3) ||
                !OnlineMultiplayerManager.Number(parts,7,-.001f,.921f,out float water) ||
                !OnlineMultiplayerManager.Number(parts,8,-.05f,32.05f,out float train)) return;
            var gm = FindFirstObjectByType<GameManager>();
            if (gm == null || !gm.IsOnlineMatch || gm.ActiveMap == null ||
                !string.Equals(gm.ActiveMap.mapId,parts[1],StringComparison.Ordinal) ||
                !gm.ActiveMap.TryGetComponent<MirageArenaMechanism>(out var target)) return;
            target.SetGeneration(net.HostGameplayGeneration);
            if (sequence <= target.received) return;
            target.received=sequence;
            target.guestGateOffset[0]=gate0;
            target.guestGateOffset[1]=gate1;
            target.guestGateOffset[2]=gate2;
            target.guestGateOffset[3]=gate3;
            target.guestWaterOffset=water;
            if (target.Lift != null && net.HasRoomRuntime) return;
            target.guestTrainOffset=train;
            bool hadSnapshot = target.gotSnapshot;
            target.gotSnapshot=true;
            if (SafeCaption(parts[9])) target.Say(parts[9], hadSnapshot);
        }

        private static bool SafeCaption(string label)
        {
            foreach(char c in label)
                if (!char.IsLetterOrDigit(c) && c!=' ' && c!='/' && c!='←' && c!='→') return false;
            return true;
        }

        private void InterpolateGuest(float step)
        {
            if (Lift != null)
            {
                if (OnlineMultiplayerManager.Instance?.HasRoomRuntime == true &&
                    gameManager.CurrentRoundPhase == GameManager.LocalRoundPhase.Live)
                    guestTrainOffset = MatchExtras.LiftStep(guestTrainOffset, guestLiftUp, step);
                MoveLift(Mathf.MoveTowards(liftHeight, Mathf.Clamp(guestTrainOffset, 0, MatchExtras.Top), 4 * step));
            }
            if (Gates != null && shut != null)
                for(int i=0;i<Gates.Length;i++)
                {
                    Vector3 target=shut[i]+Vector3.up*guestGateOffset[i];
                    Gates[i].localPosition=Vector3.MoveTowards(Gates[i].localPosition,target,7.2f*step);
                }
            if (Water != null)
                Water.localPosition=Vector3.MoveTowards(Water.localPosition,waterBase+Vector3.up*guestWaterOffset,1.5f*step);
            if (Wagon != null)
            {
                Vector3 target=wagonBase+Owner.transform.right*guestTrainOffset;
                if ((target-Wagon.position).sqrMagnitude > 12) Wagon.position=target;
                else Wagon.MovePosition(Vector3.MoveTowards(Wagon.position,target,6.6f*step));
            }
        }

        internal void WriteLift(RoomMatchSnapshot state)
        {
            state.liftHeight = liftHeight;
            state.liftUp = liftUp;
        }

        internal void ReadLift(RoomMatchSnapshot state)
        {
            if (Lift == null) return;
            var net = OnlineMultiplayerManager.Instance;
            if (net != null) SetGeneration(net.HostGameplayGeneration);
            guestLiftUp = state.liftUp;
            guestTrainOffset = state.liftHeight;
            gotSnapshot = true;
        }

        private void Tower(float step)
        {
            int call = NewPad();
            bool occupied = Occupied(Lift.position + Vector3.up * 2.95f,
                new Vector3(1.35f,.65f,1.35f), Lift.rotation, true);
            if (call >= 0) liftUp = call == 1;
            else if (occupied && !boarded && (liftHeight == 0 || liftHeight == MatchExtras.Top))
                liftUp = liftHeight == 0;
            boarded = occupied;
            MoveLift(MatchExtras.LiftStep(liftHeight, liftUp, step));
        }

        private void MoveLift(float height)
        {
            if (liftHeight == height) return;
            if (rider == null)
            {
                var pawn = FindFirstObjectByType<CS2Prototype.Player.PlayerMovement>();
                if (pawn != null) rider = pawn.GetComponent<CharacterController>();
            }
            Vector3 delta = Vector3.up * (height - liftHeight);
            Vector3 offset = rider == null ? Vector3.zero : rider.transform.position - Lift.position;
            bool riding = rider != null && rider.enabled && rider.gameObject.activeInHierarchy && Mathf.Abs(offset.x) < 2 &&
                Mathf.Abs(offset.z) < 2 && Mathf.Abs(offset.y - 2.25f) < .24f;
            if (riding && delta.y > 0) rider.Move(delta);
            Lift.position += delta;
            if (riding && delta.y < 0) { Physics.SyncTransforms(); rider.Move(delta); }
            liftHeight = height;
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
            var net=OnlineMultiplayerManager.Instance;
            if (gameManager != null && gameManager.IsOnlineMatch && net != null && net.IsHost)
            {
                if (Lift != null && net.HasRoomRuntime)
                    return net.HasRemoteRider(center, half);
                Quaternion inv=Quaternion.Inverse(rotation);
                foreach(var pair in net.RemotePlayers)
                {
                    var avatar=pair.Value;
                    if (avatar == null || !avatar.isAlive) continue;
                    Vector3 p=inv*(avatar.transform.position+Vector3.up*.8f-center);
                    if (Mathf.Abs(p.x)<=half.x+.27f && Mathf.Abs(p.y)<=half.y+.64f &&
                        Mathf.Abs(p.z)<=half.z+.27f) return true;
                }
            }
            return false;
        }

        private void Say(string text, bool playCue = true)
        {
            if (Caption == null || previousCaption == text) return;
            string previous = previousCaption;
            previousCaption=text;
            Caption.text=text;

            // Guests consume the same authoritative caption transition; the first state
            // after joining is only a baseline, not a replay of an old warning.
            bool diagonalChanged = At(text, "PRISMA") && visualPrismDiagonal != null && text != visualPrismDiagonal;
            if (At(text, "PRISMA")) visualPrismDiagonal = text;
            if (!playCue || arenaAudio == null || (localMenu != null && localMenu.IsInMenuOrPaused)) return;
            if (!TryCue(previous, text, diagonalChanged, out var cue)) return;
            Vector3 origin = Caption.transform.position;
            if ((cue == SoundType.TrainWarning || cue == SoundType.TrainRoll) && Wagon != null)
                origin = Wagon.position;
            arenaAudio.PlaySoundAtPoint(cue, origin, .72f);
        }

        private static bool TryCue(string before, string current, bool diagonalChanged, out SoundType cue)
        {
            cue = default;
            if (current.IndexOf("TROCANDO PARA", StringComparison.Ordinal) >= 0)
                cue = SoundType.ObservatoryWarning;
            else if (before != null && before.IndexOf("TROCANDO PARA", StringComparison.Ordinal) >= 0 && At(current, "FASE "))
                cue = SoundType.ObservatoryDrive;
            else if (At(current, "AVISO"))
                cue = SoundType.TideWarning;
            else if ((At(current, "MARÉ ALTA") && !At(before, "MARÉ ALTA")) || At(current, "DRENAGEM"))
                cue = SoundType.TideSluice;
            else if (At(current, "OUTRA PLACA") && !At(before, "OUTRA PLACA"))
                cue = SoundType.PrismArm;
            else if (diagonalChanged)
                cue = SoundType.PrismShift;
            else if (At(current, "SINAL"))
                cue = SoundType.TrainWarning;
            else if (current.EndsWith("COBERTURA EM MOVIMENTO", StringComparison.Ordinal) &&
                (before == null || !before.EndsWith("COBERTURA EM MOVIMENTO", StringComparison.Ordinal)))
                cue = SoundType.TrainRoll;
            else return false;
            return true;
        }

        private static bool At(string value, string prefix) =>
            value != null && value.StartsWith(prefix, StringComparison.Ordinal);
    }
}
