using System;
using CS2Prototype.AI;
using CS2Prototype.Combat;
using CS2Prototype.Multiplayer;
using CS2Prototype.Player;
using UnityEngine;

namespace CS2Prototype.Core
{
    /// <summary>Installed from the existing HUD, hosted on GameManager so hiding the HUD does not lose
    /// terminal/abandon transitions. Observes only public state and real applied health deltas.</summary>
    public sealed class MatchReviewCollector : MonoBehaviour
    {
        private GameManager _game;
        private PlayerMovement _pawn;
        private HealthSystem _health;
        private MapDefinition _map;
        private MatchReviewSession _session;
        private MatchReviewStore _store;
        private int _lastRound, _ctScore, _tScore;
        private GameManager.LocalRoundPhase _previousPhase;
        private float _nextProbe;
        private string _hostSession;
        private int _hostOwner = -1;
        private bool _hostFinalAccepted, _observedTerminal, _suspendUntilExit;
        public event Action<MatchReviewRecord> ReviewReady;
        public bool HasRunningSession => _session != null && !_session.IsSealed;
        public string LastPersistenceError => _store?.LastError;
        // Even a final network DTO does not unfreeze gameplay. UI waits for the orchestrator to stop
        // the match, instead of opening a mouse modal over an otherwise live online pawn.
        public bool CanOpenReview => _game == null || CanPresent(_game.CurrentRoundPhase);
        public static bool CanPresent(GameManager.LocalRoundPhase phase) => phase == GameManager.LocalRoundPhase.Idle ||
            phase == GameManager.LocalRoundPhase.MatchOver;

        public static MatchReviewCollector Install(GameManager game)
        {
            if (game == null) return null;
            if (!game.TryGetComponent(out MatchReviewCollector collector)) collector = game.gameObject.AddComponent<MatchReviewCollector>();
            collector._game = game;
            return collector;
        }

        private void Awake()
        {
            _game = GetComponent<GameManager>();
            _store = new MatchReviewStore(MatchReviewStore.DefaultPath);
            HealthSystem.DamageApplied += OnDamage;
            MirageOnlineDamageRecap.Confirmed += OnConfirmedReceipt;
            ProbePawn();
        }

        private void Update()
        {
            if (Time.unscaledTime >= _nextProbe) { _nextProbe = Time.unscaledTime + .25f; ProbePawn(); }
            ObserveState();
        }

        private void BeginObservedSession(bool late)
        {
            if (_game == null || _game.ActiveMap == null || !MatchReviewText.IsId(_game.ActiveMap.mapId)) return;
            _map = _game.ActiveMap;
            _session = new MatchReviewSession(Guid.NewGuid().ToString("N"), _map.mapId, _game.IsOnlineMatch,
                late, () => Time.timeAsDouble, DateTime.UtcNow);
            _ctScore = _game.CtScore; _tScore = _game.TScore; _lastRound = 0;
        }

        private void ProbePawn()
        {
            if (_pawn != null && _health != null) return;
            if (_health != null) _health.OnDied -= OnLocalDeath;
            _pawn = FindFirstObjectByType<PlayerMovement>();
            _health = _pawn != null ? _pawn.GetComponent<HealthSystem>() : null;
            if (_health != null) _health.OnDied += OnLocalDeath;
        }

        private void ObserveState()
        {
            if (_game == null) return;
            var phase = _game.CurrentRoundPhase;
            bool training = _game.IsTrainingMode;
            bool idle = phase == GameManager.LocalRoundPhase.Idle;
            bool terminal = phase == GameManager.LocalRoundPhase.MatchOver && !_game.IsOnlineMatch;
            bool active = !training && !idle && !terminal;
            if (HasRunningSession && (training || idle))
                Finish(_session.Online ? MatchReviewEnd.Disconnected : MatchReviewEnd.LeftSession, false);
            if (HasRunningSession && (_map != _game.ActiveMap || _session.Online != _game.IsOnlineMatch ||
                (_lastRound > 0 && _game.RoundNumber < _lastRound)))
                Finish(MatchReviewEnd.Replaced, false);
            if (!active && !terminal)
            {
                _observedTerminal = _hostFinalAccepted = _suspendUntilExit = false;
                _hostSession = null; _hostOwner = -1;
            }
            if (_observedTerminal && active && (_previousPhase == GameManager.LocalRoundPhase.MatchOver ||
                _previousPhase == GameManager.LocalRoundPhase.Idle)) _observedTerminal = false;
            if (active && !HasRunningSession && !_hostFinalAccepted && !_observedTerminal && !_suspendUntilExit && _game.RoundNumber > 0 && _game.ActiveMap != null)
            {
                bool late = _game.RoundNumber > 1 || phase == GameManager.LocalRoundPhase.Live || phase == GameManager.LocalRoundPhase.PostRound;
                BeginObservedSession(late);
            }
            if (HasRunningSession)
            {
                _session.ObserveRound(_game.RoundNumber);
                _lastRound = _game.RoundNumber;
                _ctScore = _game.CtScore; _tScore = _game.TScore;
                if (terminal)
                {
                    Finish(MatchReviewEnd.Completed, _game.CurrentGameMode != GameMode.Deathmatch);
                    _observedTerminal = true;
                }
            }
            _previousPhase = phase;
        }

        private bool CanCollectLocal()
        {
            ObserveState();
            return HasRunningSession && !_session.Online && _game != null && !_game.IsTrainingMode &&
                _game.CurrentRoundPhase == GameManager.LocalRoundPhase.Live;
        }

        private bool IsLocalAttacker(string attacker) => string.Equals(attacker, "Você", StringComparison.Ordinal) ||
            (_pawn != null && string.Equals(attacker, _pawn.gameObject.name, StringComparison.Ordinal));

        public void Objective(bool planted, string detail)
        {
            if (CanCollectLocal()) _session.Objective(planted, detail);
        }

        public void FlashBot(int projectile, BotAI target)
        {
            if (CanCollectLocal() && (target.FreeForAll || target.Team != BotTeamRules.FromTeam(_game.LocalPlayerTeam)))
                _session.LocalUtility(0, "Flash", projectile, target.GetInstanceID());
        }

        private void OnDamage(HealthSystem target, string attacker, float health, float armor)
        {
            if (!CanCollectLocal() || target == null || _health == null || health <= 0) return;
            if (target == _health) _session.RecordLocalDamage(_lastRound, health, true, attacker);
            else if (target.GetComponent<BotAI>() != null && !IsLocalAttacker(attacker) && target.CurrentHealth <= 0)
                _session.OtherElimination(attacker + " → " + target.gameObject.name);
            else if (target.GetComponent<BotAI>() != null && IsLocalAttacker(attacker))
            {
                var bot = target.GetComponent<BotAI>();
                bool enemy = bot.FreeForAll || bot.Team != BotTeamRules.FromTeam(_game.LocalPlayerTeam);
                if (enemy)
                {
                    _session.LocalUtility(health, target.LastDamageKind, 0, 0);
                    _session.RecordLocalDamage(_lastRound, health, false, target.gameObject.name);
                    // DamageApplied precedes OnDied and reports clamped actual PV, including the lethal hit.
                    if (target.CurrentHealth <= 0) _session.RecordLocalKill(_lastRound, target.gameObject.name);
                }
            }
        }

        private void OnLocalDeath(HealthSystem target, string attacker, string weapon, bool headshot)
        {
            // GameManager's earlier OnDied handler may already have ended the round. Do NOT poll/seal
            // before recording this final real death, and do not trust locally mirrored online health.
            if (!HasRunningSession || _session.Online || _game == null || _game.IsTrainingMode || _map == null || target != _health) return;
            _session.RecordLocalDeath(_lastRound, _map.transform.InverseTransformPoint(target.transform.position),
                MatchReviewText.Plain(attacker, 30) + " / " + MatchReviewText.Plain(weapon, 30));
        }

        private void OnConfirmedReceipt(float health, int round)
        {
            ObserveState();
            if (HasRunningSession && _session.Online && _game != null && _game.IsOnlineMatch && _game.RoundNumber == round)
                _session.RecordConfirmedReceipt(round, health);
        }

        /// <summary>Call only from authenticated host session/start handling, not from UI or client claims.
        /// A reconnect must use the authoritative match identity; switching the binding discards neither
        /// the previous partial review nor its receipts.</summary>
        public bool BindHostSession(string authoritativeSessionId, int ownerPeerId, string mapId)
        {
            if (_game == null || !_game.IsOnlineMatch || _game.IsTrainingMode || !MatchReviewText.IsId(authoritativeSessionId) || ownerPeerId < 0 ||
                _game.ActiveMap == null || _game.ActiveMap.mapId != mapId || _hostFinalAccepted || _suspendUntilExit) return false;
            var net = OnlineMultiplayerManager.Instance;
            if (net == null || !net.IsOnlineActive || net.LocalPeerId != ownerPeerId) return false;
            ObserveState();
            if (_hostSession != null && (_hostSession != authoritativeSessionId || _hostOwner != ownerPeerId) && HasRunningSession)
                Finish(MatchReviewEnd.Replaced, false);
            _hostSession = authoritativeSessionId; _hostOwner = ownerPeerId;
            return true;
        }

        /// <summary>Receives only a TERMINAL, host-authenticated owner-specific summary. The caller must
        /// deduplicate/authenticate its wire envelope. This method never sends or interprets peer claims.</summary>
        public bool ReceiveHostAuthoritativeFinal(MatchReviewHostFinal final)
        {
            if (final == null || !final.IsValid() || _hostFinalAccepted || _hostSession == null ||
                final.sessionId != _hostSession || final.ownerPeerId != _hostOwner || _game == null || !_game.IsOnlineMatch ||
                _game.IsTrainingMode || _suspendUntilExit || _game.ActiveMap == null || final.mapId != _game.ActiveMap.mapId) return false;
            // A final packet can arrive in the same frame as the host's terminal transition. Polling
            // Idle here would incorrectly seal a partial before consuming that authenticated final.
            if (HasRunningSession && (_session.MapId != final.mapId || !_session.Online)) return false;
            if (!HasRunningSession) BeginObservedSession(true);
            if (!HasRunningSession || !_session.Online || !_session.TrySeal(MatchReviewEnd.Completed, 0, 0, false,
                DateTime.UtcNow, out var record, final)) return false;
            _hostFinalAccepted = true;
            Publish(record);
            return true;
        }

        // Optional coordinator hook to distinguish a user leaving from a transport loss. Does not award MMR.
        public void EndPartialSession(MatchReviewEnd reason = MatchReviewEnd.LeftSession)
        {
            if (reason == MatchReviewEnd.Completed || !Enum.IsDefined(typeof(MatchReviewEnd), reason)) return;
            Finish(reason, false);
            _suspendUntilExit = true;
        }

        private void Finish(MatchReviewEnd end, bool scoreKnown)
        {
            if (!HasRunningSession || !_session.TrySeal(end, _ctScore, _tScore, scoreKnown && !_session.Online,
                DateTime.UtcNow, out var record)) return;
            Publish(record);
            _hostSession = null; _hostOwner = -1;
        }

        private void Publish(MatchReviewRecord record)
        {
            _store.Add(record, out bool kept);
            if (!kept) return; // Inválido ou duplicado.
            // Mesmo sem gravação, a revisão desta sessão continua disponível no painel.
            ReviewReady?.Invoke(record.Copy());
        }
        private void OnApplicationQuit() => Finish(MatchReviewEnd.ApplicationQuit, false);
        private void OnDestroy()
        {
            Finish(MatchReviewEnd.Interrupted, false);
            HealthSystem.DamageApplied -= OnDamage;
            MirageOnlineDamageRecap.Confirmed -= OnConfirmedReceipt;
            if (_health != null) _health.OnDied -= OnLocalDeath;
        }
    }
}
