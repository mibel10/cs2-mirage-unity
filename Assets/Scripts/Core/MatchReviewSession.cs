using System;
using UnityEngine;

namespace CS2Prototype.Core
{
    /// <summary>Bounded session accumulator. Nothing is publishable or spatially readable before Seal.
    /// Online accepts only owner-only HP_APPLIED receipts until a validated final host DTO arrives.</summary>
    public sealed class MatchReviewSession
    {
        private readonly MatchReviewRecord _record;
        private readonly Func<double> _clock;
        private readonly double _start;
        private bool _sealed;
        private float roundStart;
        private readonly UtilityTotals utilities = new UtilityTotals();

        public void LocalUtility(float removed, string kind, int projectile, int target)
        {
            if (_sealed || Online || _record.lastRound <= 0) return;
            if (kind == "Flash") utilities.Flash(_record.lastRound, projectile, target, true);
            else utilities.Applied(removed, true, kind);
            _record.flashHits = utilities.Flashes;
            _record.grenadeDamage = utilities.Damage;
        }

        public void OtherElimination(string detail)
        {
            if (!_sealed && !Online && _record.lastRound > 0)
                Add(MatchReviewEventKind.Kill, _record.lastRound, 0, detail);
        }

        public void Objective(bool planted, string detail)
        {
            if (!_sealed && !Online && _record.lastRound > 0)
                Add(planted ? MatchReviewEventKind.Plant : MatchReviewEventKind.Defuse, _record.lastRound, 0, detail);
        }

        public bool Online => _record.origin == MatchReviewOrigin.OwnerConfirmedOnline;
        public string MapId => _record.mapId;
        public bool IsSealed => _sealed;

        public MatchReviewSession(string id, string mapId, bool online, bool startedLate, Func<double> clock, DateTime startedUtc)
        {
            if (!MatchReviewText.IsId(id) || !MatchReviewText.IsId(mapId)) throw new ArgumentException("Identificador de revisão inválido.");
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            _start = clock();
            _record = new MatchReviewRecord { sessionId = id, mapId = mapId,
                origin = online ? MatchReviewOrigin.OwnerConfirmedOnline : MatchReviewOrigin.LocalObserved,
                startedUtc = startedUtc.ToUniversalTime().ToString("O"), startedLate = startedLate,
                roundClock = true, utilityKnown = !online,
                killsKnown = !online && !startedLate, deathsKnown = !online && !startedLate,
                damageDealtKnown = !online && !startedLate, damageReceivedKnown = !online && !startedLate,
                damageDealtComplete = !online && !startedLate };
        }

        private float Seconds
        {
            get
            {
                double elapsed = _clock() - _start;
                return double.IsNaN(elapsed) || double.IsInfinity(elapsed) ? 0 : (float)Math.Max(0, Math.Min(604800, elapsed));
            }
        }

        public bool ObserveRound(int round)
        {
            if (_sealed || round <= 0 || round > 10000 || round == _record.lastRound) return false;
            if (_record.firstRound == 0) _record.firstRound = round;
            _record.lastRound = round;
            roundStart = Seconds;
            Add(MatchReviewEventKind.RoundObserved, round, 0, "Rodada observada");
            return true;
        }

        public bool RecordLocalDamage(int round, float health, bool received, string detail)
        {
            if (Online || _sealed || !ValidHealth(round, health)) return false;
            if (received)
            {
                _record.damageReceived = Sum(_record.damageReceived, health);
                // Sem flag de completude companheira, startedLate não liga o total:
                // o subtotal pós-join seria exibido como total da partida.
                if (!_record.startedLate) _record.damageReceivedKnown = true;
            }
            else
            {
                _record.damageDealt = Sum(_record.damageDealt, health);
                _record.damageDealtKnown = true;
            }
            Add(received ? MatchReviewEventKind.DamageReceived : MatchReviewEventKind.DamageDealt, round, health, detail);
            return true;
        }

        // Transport has already authenticated and deduplicated the receipt. The current bridge has no
        // target/weapon/shot ID: do not count hits, accuracy, kills, assists, ADR, KAST or guessed events.
        public bool RecordConfirmedReceipt(int round, float health)
        {
            if (!Online || _sealed || !ValidHealth(round, health) || round != _record.lastRound) return false;
            _record.damageDealtKnown = true;
            _record.damageDealt = Sum(_record.damageDealt, health);
            _record.confirmedReceipts++;
            Add(MatchReviewEventKind.HostDamageReceipt, round, health, "PV confirmados pelo host (cobertura parcial)");
            return true;
        }

        public bool RecordLocalKill(int round, string victim)
        {
            if (_sealed || Online || round <= 0 || round > 10000) return false;
            _record.kills = Math.Min(100000, _record.kills + 1);
            if (!_record.startedLate) _record.killsKnown = true;
            Add(MatchReviewEventKind.Kill, round, 0, victim);
            return true;
        }

        public bool RecordLocalDeath(int round, Vector3 localPosition, string detail)
        {
            if (_sealed || Online || round <= 0 || round > 10000) return false;
            _record.deaths = Math.Min(100000, _record.deaths + 1);
            if (!_record.startedLate) _record.deathsKnown = true;
            Add(MatchReviewEventKind.Death, round, 0, detail);
            var point = new MatchReviewDeath { round = round, seconds = Seconds, localPosition = localPosition,
                callout = MapCallouts.ResolveLocal(MapId, localPosition) };
            if (MatchReviewText.ValidDeath(MapId, point))
            {
                if (_record.ownDeaths.Count < MatchReviewRecord.MaxDeaths) _record.ownDeaths.Add(point);
                else _record.deathsTruncated = true;
            }
            else _record.deathsTruncated = true;
            return true;
        }

        public bool TrySeal(MatchReviewEnd end, int ctScore, int tScore, bool scoreKnown, DateTime endedUtc,
            out MatchReviewRecord result, MatchReviewHostFinal hostFinal = null)
        {
            result = null;
            if (_sealed || !Enum.IsDefined(typeof(MatchReviewEnd), end)) return false;
            if (Online && end == MatchReviewEnd.Completed && (hostFinal == null || !hostFinal.IsValid() || hostFinal.mapId != MapId)) return false;
            if (hostFinal != null)
            {
                if (!Online || end != MatchReviewEnd.Completed || !hostFinal.IsValid() || hostFinal.mapId != MapId) return false;
                _record.sessionId = hostFinal.sessionId;
                _record.utilityKnown = hostFinal.utilityKnown;
                _record.flashHits = hostFinal.flashHits;
                _record.grenadeDamage = hostFinal.grenadeDamage;
                _record.hostSessionId = hostFinal.sessionId;
                _record.killsKnown = hostFinal.killsKnown; _record.deathsKnown = hostFinal.deathsKnown;
                _record.kills = hostFinal.killsKnown ? hostFinal.kills : 0;
                _record.deaths = hostFinal.deathsKnown ? hostFinal.deaths : 0;
                if (hostFinal.damageDealtKnown) { _record.damageDealt = hostFinal.damageDealt; _record.damageDealtKnown = true; }
                _record.damageDealtComplete = hostFinal.damageDealtKnown;
                _record.damageReceivedKnown = hostFinal.damageReceivedKnown;
                _record.damageReceived = hostFinal.damageReceivedKnown ? hostFinal.damageReceived : 0;
                ctScore = hostFinal.ctScore; tScore = hostFinal.tScore; scoreKnown = hostFinal.scoreKnown;
                if (hostFinal.canonicalEvents.Count > 0)
                {
                    _record.roundClock = hostFinal.roundClock;
                    _record.events.Clear();
                    _record.eventsTruncated = hostFinal.eventsTruncated;
                    _record.canonicalEvents.Clear();
                    foreach (var item in hostFinal.canonicalEvents)
                    {
                        var copy = new MatchReviewEvent { kind = item.kind, round = item.round,
                            seconds = item.seconds, health = item.health, detail = MatchReviewText.Plain(item.detail) };
                        _record.events.Add(copy);
                        _record.canonicalEvents.Add(copy);
                        if (_record.firstRound == 0 && copy.round > 0) _record.firstRound = copy.round;
                        _record.lastRound = Math.Max(_record.lastRound, copy.round);
                    }
                }
                foreach (var point in hostFinal.ownDeaths)
                    _record.ownDeaths.Add(new MatchReviewDeath { round = point.round, seconds = point.seconds,
                        localPosition = point.localPosition, callout = MapCallouts.ResolveLocal(MapId, point.localPosition) });
                _record.deathsTruncated = hostFinal.deathsKnown && hostFinal.ownDeaths.Count < hostFinal.deaths;
            }
            _record.end = end;
            _record.terminal = true;
            _record.scoreKnown = scoreKnown;
            _record.ctScore = Math.Max(0, Math.Min(512, ctScore));
            _record.tScore = Math.Max(0, Math.Min(512, tScore));
            _record.endedUtc = endedUtc.ToUniversalTime().ToString("O");
            _record.durationSeconds = Seconds;
            Add(MatchReviewEventKind.SessionEnded, _record.lastRound, 0, end.ToString());
            _sealed = true;
            result = _record.Copy(); // Subsequent writes, caller mutation or late receipts cannot alter the final snapshot.
            return true;
        }

        private void Add(MatchReviewEventKind kind, int round, float health, string detail)
        {
            if (_record.events.Count >= MatchReviewRecord.MaxEvents)
            {
                _record.eventsTruncated = true;
                if (kind == MatchReviewEventKind.DamageDealt || kind == MatchReviewEventKind.DamageReceived) return;
                int expendable = _record.events.FindIndex(e => e.kind == MatchReviewEventKind.DamageDealt ||
                    e.kind == MatchReviewEventKind.DamageReceived);
                if (expendable < 0)
                {
                    if (kind != MatchReviewEventKind.SessionEnded) return;
                    expendable = _record.events.Count - 1;
                }
                _record.events.RemoveAt(expendable);
            }
            _record.events.Add(new MatchReviewEvent { kind = kind, round = round, seconds = Mathf.Max(0, Seconds - roundStart),
                health = health, detail = MatchReviewText.Plain(detail) });
        }
        private static float Sum(float a, float b) => Mathf.Min(10000000f, a + b);
        private static bool ValidHealth(int round, float health) => round > 0 && round <= 10000 &&
            CrosshairProfile.IsFinite(health) && health > 0 && health <= 500;
    }
}
