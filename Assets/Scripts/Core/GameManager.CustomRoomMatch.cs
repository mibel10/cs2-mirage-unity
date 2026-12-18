using System;
using CS2Prototype.Audio;
using CS2Prototype.Combat;
using CS2Prototype.Multiplayer;
using CS2Prototype.Weapons;
using UnityEngine;

namespace CS2Prototype.Core
{
    public partial class GameManager
    {
        private OnlineMultiplayerManager _customNetwork;
        private RoomRules _customRules;
        private RoomMatchSnapshot _customMatch;
        private readonly CompetitiveMatchRules _customCompetition = new CompetitiveMatchRules();
        private bool _customWasEnabled, _customPreviousOnline, _applyingCustomActor;
        private int _customLocalSpawnRound = -1, _customAppliedRound = -1;
        private int _customOwnedMask = -1;
        private float _customScoreRefresh;
        private MatchReviewCollector _customReview;
        internal bool RequestTactical(string team)
        {
            if (_customNetwork?.IsHost != true || _customMatch == null ||
                (_customMatch.phase != RoomMatchPhase.Freeze && _customMatch.phase != RoomMatchPhase.PostRound) ||
                _customMatch.pauseRemaining > 0 ||
                !MatchExtras.TryPause(ref _customMatch.pausesUsed, team, _customMatch.sidesSwapped)) return false;
            _customMatch.pauseTeam = team;
            _customMatch.pauseRemaining = MatchExtras.PauseSeconds;
            PublishCustomRoomSnapshot();
            return true;
        }

        public float TacticalRemaining => _customMatch?.pauseRemaining ?? localPause;
        public bool TacticalPauseActive => _customMatch != null ? !string.IsNullOrEmpty(_customMatch.pauseTeam) : localPause > 0;
        public string TacticalTeam => _customMatch?.pauseTeam ?? LocalPlayerTeam;
        public bool CanRequestTactical
        {
            get
            {
                if (IsOnlineMatch && (!CustomRoomOwnsMatch || _customNetwork.IsLocalRoomSpectator)) return false;
                if (CurrentRoundPhase != LocalRoundPhase.BuyFreeze &&
                    !(CustomRoomOwnsMatch && CurrentRoundPhase == LocalRoundPhase.PostRound)) return false;
                int spent = _customMatch?.pausesUsed ?? localSpent;
                int bit = MatchExtras.TeamBit(LocalPlayerTeam, _customMatch?.sidesSwapped ?? MatchRules.SidesSwapped);
                return TacticalPauseActive || (bit != 0 && (spent & bit) == 0);
            }
        }
        private float localPause;
        private int localSpent;
        public void RequestTactical()
        {
            if (!CanRequestTactical || TacticalPauseActive) return;
            if (CustomRoomOwnsMatch) _customNetwork.RequestRoomPause();
            else if (!IsOnlineMatch && MatchExtras.TryPause(ref localSpent, LocalPlayerTeam, MatchRules.SidesSwapped))
                localPause = MatchExtras.PauseSeconds;
        }

        public bool CustomRoomOwnsMatch => _customNetwork != null;
        public RoomMatchPhase CustomRoomPhase => _customMatch?.phase ?? RoomMatchPhase.Lobby;

        /// <summary>
        /// The bridge owns online ticks while this coordinator is active. The legacy
        /// MonoBehaviour loop is suspended, not rewritten, and is restored on teardown.
        /// Offline/training never enters this path. Integration can replace suspension
        /// with `if (CustomRoomOwnsMatch) return;` at the top of the legacy Update.
        /// </summary>
        public void BeginCustomRoomMatch(OnlineMultiplayerManager network)
        {
            if (network == null || !network.HasRoomRuntime) return;
            if (_customNetwork == network) return;
            if (_customNetwork != null) EndCustomRoomMatch();
            _customWasEnabled = enabled; _customPreviousOnline = IsOnlineMatch;
            StopAllCoroutines(); StopLocalObjective(); ClearRoundEntities();
            _customNetwork = network;
            enabled = false;
            IsOnlineMatch = true; IsTrainingMode = false;
            _trainingArena?.StopTraining(); _spectator?.StopSpectating();
            _matchSessionRunning = true; _mapAmbienceInMatch = true;
            _customLocalSpawnRound = _customAppliedRound = -1;
            _customOwnedMask = -1;
            _hostObjectiveHolds.Clear(); _serverCompletedDefuser = _hostDefuserPeer = 0;
            ApplyCustomRoomRules(network.CurrentRoomRules);
            _customMatch = network.CurrentRoomMatch ?? new RoomMatchSnapshot();
            _onlineTeam = _playerTeam = network.LocalTeam;
            if (!network.IsDedicatedServer)
            {
                _customReview = MatchReviewCollector.Install(this);
                network.HostReviewFinalReceived += ReceiveCustomRoomReview;
                network.HostConfirmedCombat += ReceiveCustomRoomCombat;
                _customReview.BindHostSession(network.RoomSessionId, network.LocalPeerId, network.CurrentMapId);
            }
            ResetCustomRoomLobby(); SyncMapSoundscape();
            _hud?.ShowRoundBanner("SALA PERSONALIZADA — CONFIRME PRONTO NO PAINEL DA SALA", new Color(.4f, .8f, 1));
        }

        public void EndCustomRoomMatch()
        {
            if (_customNetwork == null) return;
            _customNetwork.HostReviewFinalReceived -= ReceiveCustomRoomReview;
            _customNetwork.HostConfirmedCombat -= ReceiveCustomRoomCombat;
            _customReview?.EndPartialSession(MatchReviewEnd.Disconnected);
            _customReview = null;
            StopLocalObjective(); StopAllCoroutines(); ClearRoundEntities();
            _hostObjectiveHolds.Clear(); _serverCompletedDefuser = _hostDefuserPeer = 0;
            _customNetwork = null; _customRules = null; _customMatch = null;
            _roundActive = false; _onlineRoundEnded = false; _matchSessionRunning = false;
            IsOnlineMatch = _customPreviousOnline;
            _playerMovement?.SetObjectiveInteraction(false);
            _playerMovement?.SetMovementFrozen(false);
            enabled = _customWasEnabled;
        }

        internal void ApplyCustomRoomRules(RoomRules rules)
        {
            if (rules == null) return;
            _customRules = rules.Copy();
            SelectMapById(rules.map); SetGameMode(rules.Mode);
            // Match-scoped overrides live here; no saved/user settings are rewritten.
        }

        internal void ResetCustomRoomLobby()
        {
            if (_customNetwork == null) return;
            StopAllCoroutines(); ClearRoundEntities(); StopLocalObjective();
            _roundActive = false; _onlineIsWarmup = false; _onlineIsFreeze = false; _onlineRoundEnded = false;
            RoundNumber = CtScore = TScore = 0;
            _playerMovement?.SetMovementFrozen(true); _weaponController?.SetCanShoot(false);
        }

        internal void StartCustomRoomCompetition()
        {
            if (_customNetwork?.IsHost != true || _customRules == null) return;
            _customCompetition.ResetMatch(_customRules.halfRounds, _customRules.overtime);
            _customNetwork.ResetRoomMatchEconomy();
            StartCustomRoomRound(true);
        }

        private void StartCustomRoomRound(bool first)
        {
            bool regulationHalftime = _customCompetition.HalftimePending;
            bool swap = regulationHalftime || _customCompetition.SideSwapPending;
            if (swap) _customNetwork.SwapRoomTeams(resetMoney: regulationHalftime);
            _customCompetition.StartNextRound();
            StopAllCoroutines(); StopLocalObjective(); ClearRoundEntities();
            _hostObjectiveHolds.Clear(); _serverCompletedDefuser = _hostDefuserPeer = 0;
            _playerPlantProgress = _localDefusePrediction = 0;
            _c4Revision = 0; _c4GroundCacheRound = -1;
            RoundNumber = _customCompetition.RoundNumber;
            CtScore = _customCompetition.CtScore; TScore = _customCompetition.TScore;
            _customMatch = new RoomMatchSnapshot { round = RoundNumber, ctScore = CtScore, tScore = TScore,
                phase = _customRules.freezeSeconds > 0 ? RoomMatchPhase.Freeze : RoomMatchPhase.Live,
                roundRemaining = _customRules.roundSeconds, freezeRemaining = _customRules.freezeSeconds,
                buyRemaining = _customRules.freezeSeconds + _customRules.buySeconds,
                pausesUsed = first ? 0 : _customMatch.pausesUsed,
                sidesSwapped = _customCompetition.SidesSwapped };
            _roundTimer = _customMatch.roundRemaining;
            _onlineIsWarmup = false; _onlineIsFreeze = _customMatch.phase == RoomMatchPhase.Freeze;
            _onlineRoundEnded = false; _roundActive = true;
            if (ActiveMap != null && ActiveMap.TryGetComponent<MirageArenaMechanism>(out var arena)) arena.Restart();
            _customNetwork.JournalEvent(RoundNumber, MatchReviewEventKind.RoundObserved, "Início");
            _customNetwork.SpawnRoomRound(RoundNumber, first || regulationHalftime);
            _onlineBombCarrierPeerId = _customNetwork.PickRoomCarrier(RoundNumber);
            _customMatch.carrier = _onlineBombCarrierPeerId;
            _customAppliedRound = RoundNumber;
            _lastPurchase = null;
            _buyEndsAt = Time.time + _customMatch.buyRemaining;
            if (!_onlineIsFreeze) _customCompetition.SetLive();
            PublishCustomRoomSnapshot();
        }

        public void TickCustomRoomMatch(float dt)
        {
            if (_customNetwork == null || _customRules == null || _customMatch == null) return;
            if (!float.IsFinite(dt) || dt < 0) return;
            dt = Mathf.Min(dt, .25f);
            bool held = _customNetwork.IsProtectedReconnectGrace || _customNetwork.IsProtectedReconnectInProgress;
            if (_plantedBomb != null) _plantedBomb.IsPausedForReconnect = held;
            if (held)
            {
                _buyEndsAt += dt;
                _playerMovement?.SetMovementFrozen(true); _weaponController?.SetCanShoot(false);
                StopLocalObjective(); return;
            }
            if (!string.IsNullOrEmpty(_customMatch.pauseTeam))
            {
                bool resume = MatchExtras.TickPause(ref _customMatch.pauseRemaining, dt, _customNetwork.IsHost);
                _buyEndsAt += dt;
                _playerMovement?.SetMovementFrozen(true);
                _weaponController?.SetCanShoot(false);
                if (resume)
                {
                    _customMatch.pauseTeam = "";
                    PublishCustomRoomSnapshot();
                }
                return;
            }
            if (_customNetwork.IsHost)
            {
                _customNetwork.AdvanceJournal(dt);
                if (_customMatch.phase == RoomMatchPhase.PostRound)
                {
                    _customMatch.postRemaining = Mathf.Max(0, _customMatch.postRemaining - dt);
                    if (_customMatch.postRemaining <= 0) StartCustomRoomRound(false);
                }
                else if (_customMatch.phase == RoomMatchPhase.Freeze)
                {
                    _customMatch.freezeRemaining = Mathf.Max(0, _customMatch.freezeRemaining - dt);
                    if (_customMatch.freezeRemaining <= 0)
                    { _customMatch.phase = RoomMatchPhase.Live; _onlineIsFreeze = false; _customCompetition.SetLive(); PublishCustomRoomSnapshot(); }
                }
                else if (_customMatch.phase == RoomMatchPhase.Live)
                {
                    bool planted = _plantedBomb != null && !_plantedBomb.IsFinished;
                    if (!planted) _customMatch.roundRemaining = Mathf.Max(0, _customMatch.roundRemaining - dt);
                    _roundTimer = _customMatch.roundRemaining;
                    TickHostOnlineC4(_customNetwork);
                    if (planted || _roundTimer > 0f)
                        TickHostObjectiveHolds();
                    // A hold may have just planted/resolved this tick; do not reuse the stale flag.
                    planted = _plantedBomb != null && !_plantedBomb.IsFinished;
                    _customNetwork.CountRoomAlive(out int ct, out int t);
                    if (_customMatch.phase == RoomMatchPhase.Live && ct == 0) ResolveCustomRoomRound(false, RoundWinReason.Elimination);
                    else if (_customMatch.phase == RoomMatchPhase.Live && t == 0 && !planted) ResolveCustomRoomRound(true, RoundWinReason.Elimination);
                    else if (_customMatch.phase == RoomMatchPhase.Live && !planted && _roundTimer <= 0) ResolveCustomRoomRound(true, RoundWinReason.TimeExpired);
                }
            }
            else
            {
                if (_customMatch.phase == RoomMatchPhase.Freeze)
                    _customMatch.freezeRemaining = Mathf.Max(0, _customMatch.freezeRemaining - dt);
                // Clients never turn a locally elapsed deadline into an authoritative phase transition.
                if (_customMatch.phase == RoomMatchPhase.Live && !_customMatch.bombPlanted)
                    _customMatch.roundRemaining = Mathf.Max(0, _customMatch.roundRemaining - dt);
            }
            _customMatch.buyRemaining = Mathf.Max(0, _customMatch.buyRemaining - dt);
            _freezeRemaining = _customMatch.freezeRemaining;
            _buyEndsAt = Time.time + _customMatch.buyRemaining;
            _playerMovement?.SetMovementFrozen(_customMatch.phase != RoomMatchPhase.Live || !Alive);
            if (_customMatch.phase == RoomMatchPhase.Live && !_customNetwork.IsDedicatedServer) UpdateBombInteraction();
            else StopLocalObjective();
            _weaponController?.SetCanShoot(CanPlayerFire && !ObjectiveInputBlocked);
            _customScoreRefresh -= dt;
            if (_customScoreRefresh <= 0)
            {
                _customScoreRefresh = .1f;
                RefreshScoreboards(_plantedBomb != null ? _plantedBomb.TimeRemaining :
                    _onlineIsFreeze ? _freezeRemaining : _customMatch.roundRemaining, _plantedBomb != null);
            }
        }

        private void ResolveCustomRoomRound(bool ctWon, RoundWinReason reason)
        {
            if (_customNetwork?.IsHost != true || _customMatch.phase != RoomMatchPhase.Live ||
                !_customCompetition.TryResolveRound(ctWon, reason, out _, out var summary)) return;
            _roundActive = false; _onlineRoundEnded = true; StopLocalObjective(); ResetBuyWindow();
            _hostObjectiveHolds.Clear();
            CtScore = _customCompetition.CtScore; TScore = _customCompetition.TScore;
            _customMatch.ctScore = CtScore; _customMatch.tScore = TScore;
            _customMatch.phase = summary.matchFinished ? RoomMatchPhase.MatchOver : RoomMatchPhase.PostRound;
            _customMatch.postRemaining = summary.matchFinished ? 0 : 3.5f;
            _customNetwork.AwardRoomRound(RoundNumber, ctWon);
            _hud?.ShowRoundBanner(summary.matchFinished ? $"FIM DA SALA · {CtScore}:{TScore} · NÃO RANQUEADA" :
                $"{(ctWon ? "CT" : "T")} VENCE · {reason}", new Color(.95f, .75f, .35f));
            PublishCustomRoomSnapshot();
            if (summary.matchFinished) _customNetwork.PublishHostReviewFinal();
        }

        private void ReceiveCustomRoomReview(MatchReviewHostFinal final)
        {
            if (_customNetwork == null || _customMatch?.phase != RoomMatchPhase.MatchOver) return;
            _customReview?.BindHostSession(_customNetwork.RoomSessionId, _customNetwork.LocalPeerId, _customNetwork.CurrentMapId);
            _customReview?.ReceiveHostAuthoritativeFinal(final);
        }

        private void ReceiveCustomRoomCombat(RoomConfirmedCombat receipt)
        {
            if (_customNetwork == null || receipt == null || receipt.session != _customNetwork.RoomSessionId ||
                receipt.map != _customNetwork.CurrentMapId || receipt.round != RoundNumber) return;
            _customReview?.BindHostSession(_customNetwork.RoomSessionId, _customNetwork.LocalPeerId, _customNetwork.CurrentMapId);
            if (receipt.sourcePeer == _customNetwork.LocalPeerId)
            {
                MirageOnlineDamageRecap.Report(receipt.healthRemoved, receipt.round);
                if (receipt.targetPeer != receipt.sourcePeer && (receipt.healthRemoved > 0f || receipt.armorRemoved > 0f))
                {
                    _hud?.TriggerHitMarker(receipt.headshot, receipt.lethal);
                    _audio?.PlaySound(receipt.headshot ? SoundType.HeadshotDink : SoundType.BodyHit, .8f);
                }
            }
        }

        internal void CustomRoomBombPlanted(Vector3 position, string site, int peer)
        {
            if (_customNetwork?.IsHost != true || _customMatch.phase != RoomMatchPhase.Live || _plantedBomb != null) return;
            ClearLooseRadarC4(); _onlineBombCarrierPeerId = -1;
            _customNetwork.JournalEvent(RoundNumber, MatchReviewEventKind.Plant, site);
            _customCompetition.SetBombPlanted(peer.ToString());
            SpawnCustomRoomBomb(position, site, 40);
            _customNetwork.AwardRoomObjective(peer, RoundNumber, "plant", 300);
            PublishCustomRoomSnapshot();
        }

        private void SpawnCustomRoomBomb(Vector3 position, string site, float remaining)
        {
            _plantedBomb = PlantedBomb.Spawn(position, site, remaining, _customNetwork.IsHost);
            _plantedBomb.OnDefused += CustomRoomBombDefused;
            _plantedBomb.OnExploded += CustomRoomBombExploded;
        }

        private void CustomRoomBombDefused()
        {
            if (_customNetwork?.IsHost != true || _serverCompletedDefuser <= 0) return;
            _customNetwork.JournalEvent(RoundNumber, MatchReviewEventKind.Defuse, _plantedBomb.siteName);
            _customCompetition.RecordDefuse(_serverCompletedDefuser.ToString());
            _customNetwork.AwardRoomObjective(_serverCompletedDefuser, RoundNumber, "defuse", 300);
            ResolveCustomRoomRound(true, RoundWinReason.BombDefused);
        }

        private void CustomRoomBombExploded()
        {
            if (_customNetwork?.IsHost != true || _plantedBomb == null) return;
            _customNetwork.ApplyRoomBombBlast(_plantedBomb.transform.position);
            ResolveCustomRoomRound(false, RoundWinReason.BombExploded);
        }

        internal void SendCustomRoomObjective() => PublishCustomRoomSnapshot();

        internal void PublishCustomRoomSnapshot()
        {
            if (_customNetwork?.IsHost != true || _customMatch == null) return;
            _customMatch.carrier = _onlineBombCarrierPeerId;
            _customMatch.bombPlanted = _plantedBomb != null;
            _customMatch.bombRemaining = _plantedBomb != null ? _plantedBomb.TimeRemaining : 0;
            _customMatch.defuseProgress = _plantedBomb != null ? _plantedBomb.DefuseProgress : 0;
            _customMatch.defuser = _hostDefuserPeer;
            _customMatch.bombLoose = TryGetRadarDroppedC4(out var loose);
            _customMatch.bombPosition = _plantedBomb != null ? _plantedBomb.transform.position : loose;
            _customMatch.bombSite = _plantedBomb != null ? _plantedBomb.siteName : "A";
            if (ActiveMap != null && ActiveMap.TryGetComponent<MirageArenaMechanism>(out var arena))
                arena.WriteLift(_customMatch);
            _customNetwork.PublishRoomMatch(_customMatch);
        }

        internal void ApplyCustomRoomSnapshot(RoomMatchSnapshot state)
        {
            if (_customNetwork == null || _customNetwork.IsHost || state == null) return;
            bool newRound = _customAppliedRound != state.round;
            _customMatch = state.Copy();
            if (ActiveMap != null && ActiveMap.TryGetComponent<MirageArenaMechanism>(out var arena))
                arena.ReadLift(state);
            RoundNumber = state.round; CtScore = state.ctScore; TScore = state.tScore;
            _roundTimer = state.roundRemaining; _freezeRemaining = state.freezeRemaining;
            _onlineIsWarmup = false; _onlineIsFreeze = state.phase == RoomMatchPhase.Freeze;
            _onlineRoundEnded = state.phase == RoomMatchPhase.PostRound || state.phase == RoomMatchPhase.MatchOver;
            _roundActive = state.phase == RoomMatchPhase.Freeze || state.phase == RoomMatchPhase.Live;
            if (newRound)
            {
                StopAllCoroutines(); StopLocalObjective(); ClearRoundEntities();
                _customAppliedRound = state.round; _c4Revision = 0;
            }
            _buyEndsAt = Time.time + state.buyRemaining;
            _onlineBombCarrierPeerId = state.carrier;
            if (state.bombPlanted)
            {
                if (_plantedBomb == null) SpawnCustomRoomBomb(state.bombPosition, state.bombSite, state.bombRemaining);
                _plantedBomb.ApplyHostClock(state.bombRemaining);
                _plantedBomb.ApplyDefusePresentation(state.defuseProgress, state.defuser > 0);
            }
            else if (_plantedBomb != null) { Destroy(_plantedBomb.gameObject); _plantedBomb = null; }
            if (state.bombLoose) SpawnLooseRadarC4(state.bombPosition); else ClearLooseRadarC4();
            _hud?.ShowRoundBanner(state.phase == RoomMatchPhase.Lobby ? "SALA · MARQUE PRONTO NO PAINEL" :
                state.phase == RoomMatchPhase.MatchOver ? $"FIM DA SALA · {CtScore}:{TScore} · NÃO RANQUEADA" : "", Color.white);
        }

        internal void ApplyCustomRoomActor(RoomActorSnapshot actor)
        {
            if (_customNetwork == null || actor.peer != _customNetwork.LocalPeerId || _customNetwork.IsDedicatedServer || _applyingCustomActor) return;
            _applyingCustomActor = true;
            try
            {
                _onlineTeam = _playerTeam = actor.team;
                PlayerMoney = actor.money;
                bool spawn = actor.round > 0 && actor.round != _customLocalSpawnRound && actor.health > 0;
                if (spawn)
                {
                    _customLocalSpawnRound = actor.round;
                    _playerMovement?.TeleportTo(actor.position, Quaternion.Euler(0, actor.yaw, 0));
                    _playerHealth?.ResetWithEquippedArmor(false);
                    _weaponController?.ResetToPistolOnly();
                    _spectator?.StopSpectating();
                }
                if (_playerHealth != null)
                {
                    var armor = new ArmorSystem();
                    armor.SetBodyDurability(actor.bodyArmor);
                    if (actor.helmetArmor > 0) { armor.BuyHelmet(); armor.DrainDurability(100 - actor.helmetArmor, true); }
                    _playerHealth.EquipArmor(armor);
                    if (_playerHealth.CurrentHealth > actor.health)
                        _playerHealth.TakeDamage(_playerHealth.CurrentHealth - actor.health, "Servidor", "Confirmado", false, 1);
                }
                _playerMovement?.SetInputEnabled(actor.health > 0);
                RoomRuntimeWeaponAdapter.Apply(_weaponController, actor, _customOwnedMask != actor.ownedMask || spawn);
                _customOwnedMask = actor.ownedMask;
                _hud?.UpdateMoney(PlayerMoney);
            }
            finally { _applyingCustomActor = false; }
        }

        internal bool CustomRoomCanBuy(string team, Vector3 position) => _customMatch != null &&
            (_customMatch.phase == RoomMatchPhase.Freeze || _customMatch.phase == RoomMatchPhase.Live) && _customMatch.buyRemaining > 0 &&
            (team == "CT" ? playerSpawnPoint : tSpawnPoint) is Transform spawn && WithinBuyZone(position, spawn.position, buyZoneRadius);

        internal Vector3 CustomRoomSpawn(string team, int slot)
        {
            var spawn = team == "T" ? tSpawnPoint : playerSpawnPoint;
            return (spawn != null ? spawn.position : Vector3.zero) + Vector3.right * ((slot - (_customRules.teamSize - 1) * .5f) * 1.25f);
        }

        internal bool CustomRoomIsPaused => _customNetwork != null &&
            (_customNetwork.IsProtectedReconnectGrace || _customNetwork.IsProtectedReconnectInProgress);

        internal bool CustomRoomPositionValid(Vector3 feet)
        {
            if (!BombInteractionRules.Finite(feet) || ActiveMap == null) return false;
            // Authored map collision, not a Mirage-only rectangle. Conservative world bounds.
            return Mathf.Abs(feet.x) < 1024 && Mathf.Abs(feet.z) < 1024 && feet.y > -20 && feet.y < 200;
        }

        internal bool CustomRoomWorldLine(Vector3 from, Vector3 to, Transform ignore)
        {
            Vector3 delta = to - from;
            int count = Physics.RaycastNonAlloc(from, delta.normalized, _c4Hits, delta.magnitude, ~0, QueryTriggerInteraction.Ignore);
            if (count == _c4Hits.Length) return false;
            for (int i = 0; i < count; i++)
            {
                Collider c = _c4Hits[i].collider;
                if (c == null || ignore != null && c.transform.IsChildOf(ignore) ||
                    c.GetComponentInParent<RemotePlayerAvatar>() != null || c.GetComponentInParent<HealthSystem>() != null) continue;
                return false;
            }
            return true;
        }
    }
}
