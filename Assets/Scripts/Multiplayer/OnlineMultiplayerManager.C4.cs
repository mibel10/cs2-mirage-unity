using System;
using System.Globalization;
using System.Net;
using CS2Prototype.Core;
using UnityEngine;

namespace CS2Prototype.Multiplayer
{
    public partial class OnlineMultiplayerManager
    {
        // Compatibility with the common service surface; never trust caller-provided coordinates.
        public void SendBombPlanted(Vector3 ignoredPosition, string site)
        {
            var gm = FindFirstObjectByType<GameManager>();
            if (gm != null) SendBombPlanted(gm.RoundNumber, site);
        }

        internal void SendBombPlanted(int round, string site)
        {
            if (!IsOnlineActive) return;
            if (IsHost)
                ProcessOnlineC4Plant(round, LocalPeerId, site);
            else if (IsClient && _hostEndPoint != null)
                SendReliableToEndpoint(_hostEndPoint, FormattableString.Invariant($"BOMB_PLANT_REQ|{round}|{site}"));
        }

        internal void SendObjectiveHold(int round,bool plant,string site,bool held)
        {
            if(!IsOnlineActive||(site!="A"&&site!="B"))return;
            if(IsHost)FindFirstObjectByType<GameManager>()?.ReceiveObjectiveHold(LocalPeerId,round,plant,site,held);
            else if(IsClient&&_hostEndPoint!=null)
                SendReliableToEndpoint(_hostEndPoint,FormattableString.Invariant(
                    $"C4_HOLD|{LocalPeerId}|{round}|{(plant?"P":"D")}|{site}|{(held?1:0)}"));
        }

        internal void FinishValidatedPlant(int round,int peer,string site)
        {
            if(IsHost&&IsOnlineActive)ProcessOnlineC4Plant(round,peer,site);
        }

        internal void PublishDefuseProgress(int round,int peer,float progress)
        {
            if(!IsHost||!IsOnlineActive)return;
            BroadcastReliableFromHost(FormattableString.Invariant($"C4_PROGRESS|{round}|{peer}|{Mathf.Clamp01(progress):F3}"));
        }

        private void ProcessOnlineC4Plant(int round, int planter, string site)
        {
            var gm = FindFirstObjectByType<GameManager>();
            if (gm == null || !gm.TryAcceptOnlineC4Plant(round, planter, site, out var pos)) return;
            if (HasRoomRuntime) { gm.CustomRoomBombPlanted(pos, site, planter); return; }
            BroadcastReliableFromHost(FormattableString.Invariant(
                $"BOMB_PLANTED|{pos.x:F2}|{pos.y:F2}|{pos.z:F2}|{site}|{planter}"));
            OnBombPlantedReceived?.Invoke(pos, site, planter);
        }

        internal void SendOnlineC4State(int targetPeerId, int round, int revision, int carrier, bool loose, Vector3 pos)
        {
            if (!IsOnlineActive || !IsHost) return;
            string packet = FormattableString.Invariant(
                $"C4_STATE|{round}|{revision}|{(loose ? 0 : carrier > 0 ? carrier : 0)}|{(loose ? 1 : 0)}|{pos.x:F2}|{pos.y:F2}|{pos.z:F2}");
            if (targetPeerId > 0) SendHostGameplayToPeer(targetPeerId, packet);
            else BroadcastReliableFromHost(packet);
        }

        internal static bool TryReadOnlineC4State(string[] fields, out int round, out int revision,
            out int carrier, out bool loose, out Vector3 pos)
        {
            round = revision = carrier = 0;
            pos = default;
            loose = false;
            if (fields.Length != 8 || fields[0] != "C4_STATE" || !Int(fields, 1, 1, int.MaxValue, out round) ||
                !Int(fields, 2, 0, int.MaxValue, out revision) || !Int(fields, 3, 0, int.MaxValue, out carrier) ||
                (fields[4] != "0" && fields[4] != "1") || !Vec(fields, 5, 1024f, out pos))
                return false;
            loose = fields[4] == "1";
            if (loose && carrier != 0 || !loose && pos != Vector3.zero) return false;
            if (carrier == 0) carrier = -1;
            return true;
        }

        private bool ReadOnlineC4Packet(IPEndPoint sender, string[] fields, string command)
        {
            if(command=="C4_HOLD")
            {
                if(!IsHost||!IsOnlineActive||fields.Length!=6||
                    !Int(fields,1,1,int.MaxValue,out int claimed)||!Int(fields,2,1,int.MaxValue,out int holdRound)||
                    (fields[3]!="P"&&fields[3]!="D")||(fields[4]!="A"&&fields[4]!="B")||
                    (fields[5]!="0"&&fields[5]!="1"))return true;
                int actual=GetPeerIdByEndpoint(sender);
                if(actual>1&&actual==claimed&&_roomRate.TryConsume(actual.ToString(CultureInfo.InvariantCulture),"c4hold").Allowed)
                    FindFirstObjectByType<GameManager>()?.ReceiveObjectiveHold(actual,holdRound,fields[3]=="P",fields[4],fields[5]=="1");
                return true;
            }
            if(command=="C4_PROGRESS")
            {
                if(IsClient&&IsJoined&&!IsHost&&sender.Equals(_hostEndPoint)&&fields.Length==4&&
                    Int(fields,1,1,int.MaxValue,out int progressRound)&&Int(fields,2,0,int.MaxValue,out int defuser)&&
                    Number(fields,3,0,1,out float progress))
                    FindFirstObjectByType<GameManager>()?.ReceiveDefuseProgress(progressRound,defuser,progress);
                return true;
            }
            if (command == "BOMB_PLANT_REQ")
            {
                if (!IsHost || !IsOnlineActive || fields.Length != 3 ||
                    !Int(fields, 1, 1, int.MaxValue, out int round) || (fields[2] != "A" && fields[2] != "B"))
                    return true;
                int planter = GetPeerIdByEndpoint(sender);
                if (planter > 1 && _roomRate.TryConsume(planter.ToString(CultureInfo.InvariantCulture), "request").Allowed) ProcessOnlineC4Plant(round, planter, fields[2]);
                return true;
            }

            if (command != "C4_STATE") return false;
            if (IsClient && IsJoined && !IsHost && sender.Equals(_hostEndPoint) &&
                TryReadOnlineC4State(fields, out int currentRound, out int revision, out int carrier,
                    out bool loose, out Vector3 pos))
                FindFirstObjectByType<GameManager>()?.ReceiveOnlineC4State(currentRound, revision, carrier, loose, pos);
            return true;
        }
    }
}
