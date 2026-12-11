using System;
using System.Collections.Generic;

namespace CS2Prototype.Core
{
    public enum MatchPhase
    {
        Warmup,
        FreezeTime,
        Live,
        BombPlanted,
        RoundEnd,
        Halftime,
        OvertimeFreeze,
        MatchEnd
    }

    public enum RoundWinReason
    {
        Elimination,
        BombExploded,
        BombDefused,
        TimeExpired
    }

    public struct RoundMvpInfo
    {
        public string playerName;
        public string reason;
        public int scorePoints;
    }

    public struct MatchResultSummary
    {
        public bool matchFinished;
        public string winnerSide; // "CT", "T", or "DRAW"
        public int ctScore;
        public int tScore;
        public int totalRounds;
        public bool wentToOvertime;
        public RoundMvpInfo matchMvp;
    }

    /// <summary>
    /// Server-authoritative MR12 competitive match state machine with Halftime side-swap,
    /// configurable MR3 Overtime, duplicate round-end protection, and per-round / match MVP calculation.
    /// </summary>
    public class CompetitiveMatchRules
    {
        private int _halfRounds = 12;
        private int _overtimeHalfRounds = 3;

        public int HalfRounds { get => _halfRounds; set => _halfRounds = Math.Max(1, value); }          // MR12: 12 rounds per half, first to 13 wins
        public bool OvertimeEnabled { get; set; } = true;  // MR3 overtime on 12-12 tie
        public int OvertimeHalfRounds { get => _overtimeHalfRounds; set => _overtimeHalfRounds = Math.Max(1, value); }

        public MatchPhase Phase { get; private set; } = MatchPhase.Warmup;
        public int RoundNumber { get; private set; }
        public int CtScore { get; private set; }
        public int TScore { get; private set; }
        public bool SidesSwapped { get; private set; }
        public bool IsOvertime { get; private set; }
        public int OvertimePeriod { get; private set; }
        // Regulation halftime only (after HalfRounds): callers may reset money/equipment here.
        public bool HalftimePending { get; private set; }
        // Overtime MR3 side-swap only: swap sides WITHOUT the halftime money/equipment reset.
        public bool SideSwapPending { get; private set; }

        private int _lastResolvedRound = -1;
        private readonly Dictionary<string, int> _roundMvpPoints = new Dictionary<string, int>();
        private readonly Dictionary<string, string> _roundMvpReason = new Dictionary<string, string>();
        private readonly Dictionary<string, int> _matchMvpCount = new Dictionary<string, int>();

        public int RegulationWinTarget => HalfRounds + 1; // 13 in MR12

        public void ResetMatch(int halfRounds = 12, bool overtimeEnabled = true)
        {
            HalfRounds = Math.Max(1, halfRounds);
            OvertimeEnabled = overtimeEnabled;
            Phase = MatchPhase.Warmup;
            RoundNumber = 0;
            CtScore = 0;
            TScore = 0;
            SidesSwapped = false;
            IsOvertime = false;
            OvertimePeriod = 0;
            HalftimePending = false;
            SideSwapPending = false;
            _lastResolvedRound = -1;
            _roundMvpPoints.Clear();
            _roundMvpReason.Clear();
            _matchMvpCount.Clear();
        }

        public void StartNextRound()
        {
            if (Phase != MatchPhase.Warmup && Phase != MatchPhase.RoundEnd && Phase != MatchPhase.Halftime) return;

            if (HalftimePending || SideSwapPending)
            {
                SwapSides();
                HalftimePending = false;
                SideSwapPending = false;
            }

            RoundNumber++;
            _roundMvpPoints.Clear();
            _roundMvpReason.Clear();
            Phase = IsOvertime ? MatchPhase.OvertimeFreeze : MatchPhase.FreezeTime;
        }

        public void SetLive()
        {
            if (Phase == MatchPhase.FreezeTime || Phase == MatchPhase.OvertimeFreeze)
            {
                Phase = MatchPhase.Live;
            }
        }

        public void SetBombPlanted(string planterName)
        {
            if (Phase != MatchPhase.Live) return;
            Phase = MatchPhase.BombPlanted;
            RecordRoundAction(planterName, 2, "Plant da C4");
        }

        public void RecordKill(string killerName, bool isHeadshot)
        {
            if (string.IsNullOrEmpty(killerName)) return;
            RecordRoundAction(killerName, isHeadshot ? 3 : 2, isHeadshot ? "Eliminações (HS)" : "Eliminações");
        }

        public void RecordDefuse(string defuserName)
        {
            if (string.IsNullOrEmpty(defuserName)) return;
            RecordRoundAction(defuserName, 4, "Desarme da C4");
        }

        private void RecordRoundAction(string playerName, int pts, string reason)
        {
            if (string.IsNullOrEmpty(playerName)) return;
            _roundMvpPoints[playerName] = (_roundMvpPoints.TryGetValue(playerName, out int cur) ? cur : 0) + pts;
            _roundMvpReason[playerName] = reason;
        }

        /// <summary>
        /// Server-authoritative round resolution with strict duplicate-resolution protection.
        /// Returns false if this round was already resolved (prevents double-scoring on simultaneous events).
        /// </summary>
        public bool TryResolveRound(bool ctWon, RoundWinReason reason, out RoundMvpInfo roundMvp, out MatchResultSummary matchSummary)
        {
            roundMvp = default;
            matchSummary = default;

            if ((Phase != MatchPhase.Live && Phase != MatchPhase.BombPlanted) ||
                _lastResolvedRound == RoundNumber || RoundNumber <= 0)
            {
                return false;
            }

            _lastResolvedRound = RoundNumber;
            if (ctWon) CtScore++;
            else TScore++;

            // Select Round MVP
            string bestName = ctWon ? "Equipe CT" : "Equipe T";
            int bestPts = 0;
            string bestReason = reason.ToString();
            foreach (var kv in _roundMvpPoints)
            {
                if (kv.Value > bestPts)
                {
                    bestPts = kv.Value;
                    bestName = kv.Key;
                    bestReason = _roundMvpReason.TryGetValue(kv.Key, out string r) ? r : "Destaque do Round";
                }
            }
            roundMvp = new RoundMvpInfo { playerName = bestName, reason = bestReason, scorePoints = bestPts };
            _matchMvpCount[bestName] = (_matchMvpCount.TryGetValue(bestName, out int mc) ? mc : 0) + 1;

            int totalPlayed = CtScore + TScore;

            // Check regulation / overtime victory
            if (!IsOvertime)
            {
                if (CtScore >= RegulationWinTarget || TScore >= RegulationWinTarget)
                {
                    Phase = MatchPhase.MatchEnd;
                    matchSummary = BuildMatchSummary();
                    return true;
                }

                if (CtScore == HalfRounds && TScore == HalfRounds)
                {
                    if (OvertimeEnabled)
                    {
                        IsOvertime = true;
                        OvertimePeriod = 1;
                        HalftimePending = false;
                        SideSwapPending = false;
                        Phase = MatchPhase.RoundEnd;
                        return true;
                    }
                    else
                    {
                        Phase = MatchPhase.MatchEnd;
                        matchSummary = BuildMatchSummary();
                        return true;
                    }
                }

                // Trigger Halftime side-swap right after HalfRounds (round 12 in MR12)
                if (totalPlayed == HalfRounds)
                {
                    HalftimePending = true;
                    Phase = MatchPhase.Halftime;
                    return true;
                }
            }
            else
            {
                // Overtime MR3 logic: each OT period has 6 rounds (3 per side), target is base + 4 (win by 2+)
                int otBase = HalfRounds + (OvertimePeriod - 1) * OvertimeHalfRounds;
                int otWinTarget = otBase + OvertimeHalfRounds + 1; // e.g. 16 in first MR3 OT

                if (CtScore >= otWinTarget || TScore >= otWinTarget)
                {
                    Phase = MatchPhase.MatchEnd;
                    matchSummary = BuildMatchSummary();
                    return true;
                }

                int otRoundsPlayed = totalPlayed - (HalfRounds * 2);
                if (otRoundsPlayed > 0 && (otRoundsPlayed % OvertimeHalfRounds) == 0)
                {
                    // OT swap is NOT a regulation halftime: never set HalftimePending/Phase.Halftime,
                    // so callers do not reset money/equipment every 3 OT rounds.
                    SideSwapPending = true;
                    if ((otRoundsPlayed % (OvertimeHalfRounds * 2)) == 0)
                    {
                        OvertimePeriod++;
                    }
                    Phase = MatchPhase.RoundEnd;
                    return true;
                }
            }

            Phase = MatchPhase.RoundEnd;
            return true;
        }

        private void SwapSides()
        {
            int tmp = CtScore;
            CtScore = TScore;
            TScore = tmp;
            SidesSwapped = !SidesSwapped;
        }

        public MatchResultSummary BuildMatchSummary()
        {
            string winner = CtScore > TScore ? "CT" : (TScore > CtScore ? "T" : "DRAW");
            string topMvp = "N/A";
            int topCount = 0;
            foreach (var kv in _matchMvpCount)
            {
                if (kv.Value > topCount)
                {
                    topCount = kv.Value;
                    topMvp = kv.Key;
                }
            }
            return new MatchResultSummary
            {
                matchFinished = Phase == MatchPhase.MatchEnd,
                winnerSide = winner,
                ctScore = CtScore,
                tScore = TScore,
                totalRounds = CtScore + TScore,
                wentToOvertime = IsOvertime,
                matchMvp = new RoundMvpInfo { playerName = topMvp, reason = $"{topCount} MVPs", scorePoints = topCount }
            };
        }
    }
}
