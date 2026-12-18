using System.Collections.Generic;
using CS2Prototype.Audio;
using CS2Prototype.Combat;
using CS2Prototype.Multiplayer;
using UnityEngine;

namespace CS2Prototype.Core
{
    public partial class GameManager
    {
        private readonly Dictionary<int,ObjectiveHoldClock> _hostObjectiveHolds = new Dictionary<int,ObjectiveHoldClock>(16);
        private readonly List<int> _expiredObjectiveHolds = new List<int>(16);
        private bool _objectiveBusy, _objectivePlant;
        private string _objectiveSite = "A";
        private float _nextObjectivePulse, _nextPlantCommit, _localDefusePrediction, _nextDefusePublish;
        private int _objectiveBeat = -1, _hostDefuserPeer, _serverCompletedDefuser;
        private bool _wasPublishingDefuse;
        // Offline only: true while the local hold (token 0) owns the bomb timer.
        private bool _localDefuseOwnsBomb;

        private bool CanInteractWithBomb()
        {
            if (!_roundActive || _playerMovement == null || ObjectiveInputBlocked || !Alive ||
                (!IsOnlineMatch && CurrentGameMode == GameMode.Deathmatch) || CurrentRoundPhase != LocalRoundPhase.Live) return false;
            Vector3 feet = _playerMovement.transform.position;
            if (_playerTeam == "CT") return _plantedBomb != null && !_plantedBomb.IsFinished &&
                BombInteractionRules.InSite(feet,_plantedBomb.transform.position,BombInteractionRules.DefuseRadius) &&
                ObjectiveLineOpen(feet,_plantedBomb.transform.position);
            return _plantedBomb == null && (!IsOnlineMatch || CanLocalOnlineTerroristPlant()) && LocalPlantSite(feet) != null;
        }

        private string LocalPlantSite(Vector3 feet)
        {
            if (bombSiteA != null && BombInteractionRules.InSite(feet,bombSiteA.position)) return "A";
            if (CurrentGameMode != GameMode.Wingman && bombSiteB != null && BombInteractionRules.InSite(feet,bombSiteB.position)) return "B";
            return null;
        }

        private void UpdateBombInteraction()
        {
            if (!CanInteractWithBomb())
            {
                _playerPlantProgress = 0;
                CancelLocalDefuse();
                StopLocalObjective();
                _hud?.SetDefuseProgress(false,0);
                if (_playerMovement != null && Alive && !ObjectiveInputBlocked && _weaponController != null)
                {
                    var nearby = _weaponController.FindNearestDroppedWeapon(3);
                    _hud?.SetInteractionPrompt(nearby != null ? $"[E] / [X] PEGAR {nearby.displayName.ToUpper()}" : "");
                }
                else _hud?.SetInteractionPrompt("");
                return;
            }
            bool grounded = _playerMovement.IsPhysicallyGrounded;
            bool holdingInteract = CrossPlatformInput.GetInteractHeld() && grounded;
            bool holding = holdingInteract;
            if (_playerTeam == "CT")
            {
                _playerPlantProgress = 0;
                _localDefuseHeld = holding;
                float defuseDuration = BombInteractionRules.DefuseDuration(HasDefuseKit);
                _localDefusePrediction = BombInteractionRules.Advance(_localDefusePrediction,holding,Time.deltaTime,defuseDuration);
                UpdateLocalObjective(holding,false,_plantedBomb.siteName,_localDefusePrediction);
                if (holding && !_plantedBomb.IsDefusing) _localDefuseOwnsBomb = true;
                else if (!holding) _localDefuseOwnsBomb = false;
                if (!IsOnlineMatch)
                {
                    _plantedBomb.defuseDuration = BombInteractionRules.DefuseDuration(HasDefuseKit);
                    _plantedBomb.UpdateDefuse(holding, Time.deltaTime);
                }
                float progress = IsOnlineMatch ? Mathf.Min(.99f,Mathf.Max(_plantedBomb.DefuseProgress,_localDefusePrediction)) : _plantedBomb.DefuseProgress;
                float seconds = (1-progress)*defuseDuration;
                bool enough = _plantedBomb.TimeRemaining >= seconds;
                string kit = HasDefuseKit ? " / KIT" : " / SEM KIT";
                _hud?.SetInteractionPrompt(holding ? $"DESARMANDO{kit} / {seconds:0.0}s{(enough?"":" / SEM TEMPO!")}" : $"SEGURE [E] / [X] PARA DESARMAR{kit} / {defuseDuration:0.0}s");
                _hud?.SetDefuseProgress(holding,progress);
                return;
            }

            // T plantando: aceita E (interact) ou M1 (fire) quando C4 equipada — estilo CS2.
            bool bombEquipped = false;
            var grenade = FindFirstObjectByType<CS2Prototype.Combat.GrenadeThrowController>();
            if (grenade != null) bombEquipped = grenade.IsBombEquipped;
            bool holdingPlant = (holdingInteract || (CrossPlatformInput.GetFireHeld() && bombEquipped)) && grounded;
            string site = LocalPlantSite(_playerMovement.transform.position);
            if (_objectiveBusy && (!_objectivePlant || _objectiveSite != site)) _playerPlantProgress = 0;
            _playerPlantProgress = BombInteractionRules.Advance(_playerPlantProgress,holdingPlant,Time.deltaTime,BombInteractionRules.PlantSeconds);
            UpdateLocalObjective(holdingPlant,true,site,_playerPlantProgress);
            float remaining=(1-_playerPlantProgress)*BombInteractionRules.PlantSeconds;
            _hud?.SetInteractionPrompt(!holding ? $"SEGURE [E] / [X] PARA ARMAR NO {site} / 3.2s" :
                _playerPlantProgress < 1 ? $"ARMANDO C4 / SITE {site} / {remaining:0.0}s" : "CONFIRMANDO COM O ANFITRIÃO…");
            _hud?.SetDefuseProgress(holdingPlant,_playerPlantProgress);
            if (_playerPlantProgress < 1) return;
            if (IsOnlineMatch)
            {
                if (Time.unscaledTime >= _nextPlantCommit)
                {
                    _nextPlantCommit=Time.unscaledTime+.2f;
                    OnlineMultiplayerManager.Instance?.SendBombPlanted(RoundNumber,site);
                }
            }
            else
            {
                HandleBombPlanted(_playerMovement.transform.position,site,true);
                _playerPlantProgress=0;
                StopLocalObjective();
                _hud?.SetDefuseProgress(false,0);
            }
        }

        public bool TryBuyDefuseKit()
        {
            if (!BeginPurchase()) return false;
            bool completed = false;
            try
            {
                if (!CanBuyEquipment || _playerTeam != "CT" || HasDefuseKit) return false;
                var net = OnlineMultiplayerManager.Instance;
                if (IsOnlineMatch && net?.HasRoomRuntime == true) return false; // sem comando de kit no room runtime
                if (LegacyOnlinePurchaseBlocked(net)) return false;
                if (!SpendMoney(BombInteractionRules.DefuseKitPrice)) return false;
                HasDefuseKit = true;
                _hud?.ShowWarningToast("KIT DE DEFUSE COMPRADO", new Color(0.35f, 0.95f, 0.55f));
                _audio?.PlaySound(SoundType.BuySuccess, 0.8f);
                completed = true;
                return true;
            }
            finally { FinishPurchase(completed); }
        }

        private void UpdateLocalObjective(bool held,bool plant,string site,float progress=0)
        {
            var net=OnlineMultiplayerManager.Instance;
            bool changed=held!=_objectiveBusy || plant!=_objectivePlant || site!=_objectiveSite;
            if (IsOnlineMatch && net!=null && _objectiveBusy && changed)
                net.SendObjectiveHold(RoundNumber,_objectivePlant,_objectiveSite,false);
            if (IsOnlineMatch && net!=null && held && (changed || Time.unscaledTime>=_nextObjectivePulse))
            {
                _nextObjectivePulse=Time.unscaledTime+.10f;
                net.SendObjectiveHold(RoundNumber,plant,site,true);
            }
            if (_objectiveBusy != held)
            {
                _objectiveBusy=held;
                _playerMovement?.SetObjectiveInteraction(held);
                _weaponController?.SetCanShoot(!held && CanPlayerFire && !ObjectiveInputBlocked);
                if (!held) _objectiveBeat=-1;
            }
            _objectivePlant=plant;_objectiveSite=site??"A";
            _weaponController?.SetObjectivePose(held,progress);
            int beat=held?Mathf.FloorToInt(progress*(plant?7:5)):-1;
            if(beat>=0&&beat!=_objectiveBeat)
            {
                _objectiveBeat=beat;
                _audio?.PlaySound(SoundType.ScopeClick,plant ? .32f : .18f);
            }
        }
        private void StopLocalObjective() => UpdateLocalObjective(false,_objectivePlant,_objectiveSite);

        internal bool IsPeerUsingObjective(int peer)
        {
            var net=OnlineMultiplayerManager.Instance;
            if(net==null||!net.IsHost||!_hostObjectiveHolds.TryGetValue(peer,out var hold))return false;
            return HostObjectiveEligible(peer,hold.Plant,hold.Site,out var feet)&&hold.IsActiveAt(Time.unscaledTimeAsDouble,feet);
        }

        internal void ReceiveObjectiveHold(int peer,int round,bool plant,string site,bool held)
        {
            var net=OnlineMultiplayerManager.Instance;
            if(net==null||!net.IsHost||peer<=0)return;
            Vector3 feet=default;
            bool eligible=round==RoundNumber&&HostObjectiveEligible(peer,plant,site,out feet);
            if(!held||!eligible){_hostObjectiveHolds.Remove(peer);return;}
            if(!_hostObjectiveHolds.TryGetValue(peer,out var clock))
            {
                if(_hostObjectiveHolds.Count>=16)return;
                _hostObjectiveHolds.Add(peer,clock=new ObjectiveHoldClock());
            }
            clock.Pulse(round,plant,site,feet,Time.unscaledTimeAsDouble,held,eligible);
        }

        private bool HostObjectiveEligible(int peer,bool plant,string site,out Vector3 feet)
        {
            feet=default;
            var net=OnlineMultiplayerManager.Instance;
            if(net==null||!net.IsHost||!IsOnlineMatch||!_roundActive||_onlineIsWarmup||_onlineIsFreeze||_onlineRoundEnded||HoldForProtectedReconnect)return false;
            string team;
            if(peer==net.LocalPeerId)
            {
                if(!Alive||_playerMovement==null||ObjectiveInputBlocked)return false;
                feet=_playerMovement.transform.position;team=net.LocalTeam;
            }
            else
            {
                if(!net.RemotePlayers.TryGetValue(peer,out var avatar)||avatar==null||!avatar.gameObject.activeInHierarchy||!avatar.isAlive||avatar.health<=0)return false;
                feet=avatar.LastNetworkPosition;team=avatar.team;
            }
            if(!BombInteractionRules.Finite(feet)||!ObjectiveGrounded(feet))return false;
            if(plant)
            {
                Transform target=site=="A"?bombSiteA:site=="B"&&CurrentGameMode!=GameMode.Wingman?bombSiteB:null;
                return team=="T"&&_plantedBomb==null&&peer==_onlineBombCarrierPeerId&&target!=null&&BombInteractionRules.InSite(feet,target.position);
            }
            return team=="CT"&&_plantedBomb!=null&&!_plantedBomb.IsFinished&&
                BombInteractionRules.InSite(feet,_plantedBomb.transform.position,BombInteractionRules.DefuseRadius)&&
                ObjectiveLineOpen(feet,_plantedBomb.transform.position);
        }

        private bool ObjectiveGrounded(Vector3 feet)
        {
            int count=Physics.RaycastNonAlloc(feet+Vector3.up*.25f,Vector3.down,_c4Hits,.70f,~0,QueryTriggerInteraction.Ignore);
            if(count==_c4Hits.Length)return false;
            for(int i=0;i<count;i++)
            {
                var hit=_c4Hits[i];
                if(hit.collider!=null&&hit.normal.y>.55f&&hit.collider.GetComponentInParent<HealthSystem>()==null&&
                    hit.collider.GetComponentInParent<RemotePlayerAvatar>()==null)return true;
            }
            return false;
        }

        private bool ObjectiveLineOpen(Vector3 feet,Vector3 target)
        {
            Vector3 origin=feet+Vector3.up*.65f,delta=target+Vector3.up*.15f-origin;
            int count=Physics.RaycastNonAlloc(origin,delta.normalized,_c4Hits,delta.magnitude,~0,QueryTriggerInteraction.Ignore);
            if(count==_c4Hits.Length)return false;
            for(int i=0;i<count;i++)
            {
                Collider c=_c4Hits[i].collider;
                if(c==null||c.GetComponentInParent<HealthSystem>()!=null||c.GetComponentInParent<RemotePlayerAvatar>()!=null||
                    (_plantedBomb!=null&&c.transform.IsChildOf(_plantedBomb.transform)))continue;
                return false;
            }
            return true;
        }

        private void TickHostObjectiveHolds()
        {
            var net=OnlineMultiplayerManager.Instance;
            if(net==null||!net.IsHost||!IsOnlineMatch)return;
            double now=Time.unscaledTimeAsDouble;
            int plantPeer=0,defuser=0;ObjectiveHoldClock plant=null,defuse=null;
            _expiredObjectiveHolds.Clear();
            foreach(var item in _hostObjectiveHolds)
            {
                var clock=item.Value;
                if(clock.Round!=RoundNumber||!HostObjectiveEligible(item.Key,clock.Plant,clock.Site,out var feet)||!clock.IsActiveAt(now,feet))
                {_expiredObjectiveHolds.Add(item.Key);continue;}
                if(clock.Plant&&clock.ProgressAt(now)>=1){plantPeer=item.Key;plant=clock;}
                if(!clock.Plant&&(defuse==null||item.Key==_hostDefuserPeer||
                    (defuser!=_hostDefuserPeer&&(clock.StartedAt<defuse.StartedAt||clock.StartedAt==defuse.StartedAt&&item.Key<defuser))))
                {defuser=item.Key;defuse=clock;}
            }
            foreach(int peer in _expiredObjectiveHolds)_hostObjectiveHolds.Remove(peer);
            // A second CT may cover the defuser, but may not bank a parallel timer.
            _expiredObjectiveHolds.Clear();
            foreach(var item in _hostObjectiveHolds)
                if(!item.Value.Plant&&item.Key!=defuser)_expiredObjectiveHolds.Add(item.Key);
            foreach(int peer in _expiredObjectiveHolds)_hostObjectiveHolds.Remove(peer);
            if(plantPeer>0)net.FinishValidatedPlant(RoundNumber,plantPeer,plant.Site);
            if(_plantedBomb==null||_plantedBomb.IsFinished)return;
            _hostDefuserPeer=defuser;
            float progress=defuse?.ProgressAt(now)??0;
            if(progress>=1)_serverCompletedDefuser=defuser;
            _plantedBomb.SetAuthoritativeDefuse(progress,defuse!=null);
            if(Time.unscaledTime>=_nextDefusePublish||_wasPublishingDefuse!=(defuse!=null))
            {
                _nextDefusePublish=Time.unscaledTime+.15f;_wasPublishingDefuse=defuse!=null;
                net.PublishDefuseProgress(RoundNumber,defuser,progress);
            }
        }

        internal void ReceiveDefuseProgress(int round,int peer,float progress)
        {
            var net=OnlineMultiplayerManager.Instance;
            if(net==null||net.IsHost||!IsOnlineMatch||round!=RoundNumber||_plantedBomb==null)return;
            _plantedBomb.ApplyDefusePresentation(progress,peer>0);
        }
    }
}
