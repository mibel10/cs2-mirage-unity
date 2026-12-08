using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace CS2Prototype.Core
{
    /// <summary>Local review journal, never a ranked/authenticated backend. At most 12 terminal sessions,
    /// 256 events and 128 own death points per session; no live positions are written to disk.</summary>
    public sealed class MatchReviewStore
    {
        public const int MaxRecords = 12;
        public const int MaxFileBytes = 2 * 1024 * 1024;
        [Serializable] private sealed class Journal
        {
            public int version = MatchReviewRecord.SchemaVersion;
            public List<MatchReviewRecord> records = new List<MatchReviewRecord>();
        }
        private readonly string _path;
        private readonly List<MatchReviewRecord> _records = new List<MatchReviewRecord>(MaxRecords);
        public string LastError { get; private set; }
        public int Count => _records.Count;
        public static string DefaultPath => Path.Combine(Application.persistentDataPath, "match_reviews_v1.json");

        // Explicit path is mandatory for testability. null means bounded memory only, never the real journal.
        public MatchReviewStore(string path) { _path = path; Load(); }
        public MatchReviewRecord Get(int index) => index >= 0 && index < _records.Count ? _records[index].Copy() : null;

        public bool Add(MatchReviewRecord record, bool persist = true)
        {
            if (!Valid(record)) return false;
            foreach (var existing in _records) if (existing.sessionId == record.sessionId) return false;
            _records.Insert(0, record.Copy());
            if (_records.Count > MaxRecords) _records.RemoveRange(MaxRecords, _records.Count - MaxRecords);
            if (persist) Save();
            return true;
        }

        public void Load()
        {
            _records.Clear(); LastError = null;
            if (_path == null || !File.Exists(_path)) return;
            try
            {
                if (new FileInfo(_path).Length > MaxFileBytes) throw new InvalidDataException("Histórico de revisão excede 2 MiB.");
                var journal = JsonUtility.FromJson<Journal>(File.ReadAllText(_path));
                if (journal == null || journal.version != MatchReviewRecord.SchemaVersion || journal.records == null)
                    throw new InvalidDataException("Versão de histórico indisponível.");
                var ids = new HashSet<string>(StringComparer.Ordinal);
                foreach (var record in journal.records)
                {
                    if (_records.Count == MaxRecords) break;
                    if (Valid(record) && ids.Add(record.sessionId)) _records.Add(record.Copy());
                    else LastError = "Algumas sessões inválidas não foram carregadas; o arquivo original foi preservado.";
                }
            }
            catch (Exception ex) { LastError = ex.Message; }
        }

        public bool Save()
        {
            if (_path == null) return true;
            try
            {
                string json = JsonUtility.ToJson(new Journal { records = _records });
                if (System.Text.Encoding.UTF8.GetByteCount(json) > MaxFileBytes) throw new InvalidDataException("Histórico excede o limite.");
                string directory = Path.GetDirectoryName(_path);
                if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
                string temporary = _path + ".tmp";
                File.WriteAllText(temporary, json);
                if (File.Exists(_path))
                {
                    File.Copy(_path, _path + ".bak", true);
                    File.Replace(temporary, _path, null);
                }
                else File.Move(temporary, _path);
                LastError = null;
                return true;
            }
            catch (Exception ex) { LastError = ex.Message; return false; }
        }

        public static bool Valid(MatchReviewRecord r)
        {
            if (r != null)
            {
                // JsonUtility omits newly-added lists in old version-1 records. Treat only those
                // absent collections as empty; never synthesize a metric or an event.
                r.events ??= new List<MatchReviewEvent>();
                r.canonicalEvents ??= new List<MatchReviewEvent>();
                r.ownDeaths ??= new List<MatchReviewDeath>();
            }
            if (r == null || r.version != MatchReviewRecord.SchemaVersion || !r.terminal ||
                !MatchReviewText.IsId(r.sessionId) || !MatchReviewText.IsId(r.mapId) ||
                !Enum.IsDefined(typeof(MatchReviewOrigin), r.origin) || !Enum.IsDefined(typeof(MatchReviewEnd), r.end) ||
                r.events == null || r.events.Count > MatchReviewRecord.MaxEvents ||
                r.ownDeaths == null || r.ownDeaths.Count > MatchReviewRecord.MaxDeaths ||
                !MatchReviewText.ValidTotal(r.damageDealt) || !MatchReviewText.ValidTotal(r.damageReceived) ||
                !CrosshairProfile.IsFinite(r.durationSeconds) || r.durationSeconds < 0 || r.durationSeconds > 604800 ||
                r.ctScore < 0 || r.ctScore > 512 || r.tScore < 0 || r.tScore > 512 || r.kills < 0 || r.kills > 100000 ||
                r.deaths < 0 || r.deaths > 100000 || (r.startedUtc?.Length ?? 0) > 48 || (r.endedUtc?.Length ?? 0) > 48) return false;
            if (r.origin == MatchReviewOrigin.OwnerConfirmedOnline && r.end == MatchReviewEnd.Completed && !MatchReviewText.IsId(r.hostSessionId)) return false;
            if (r.ownDeaths.Count > 0 && (!r.deathsKnown || r.ownDeaths.Count > r.deaths)) return false;
            foreach (var e in r.events)
                if (e == null || !Enum.IsDefined(typeof(MatchReviewEventKind), e.kind) || !CrosshairProfile.IsFinite(e.seconds) ||
                    e.seconds < 0 || e.seconds > 604800 || !MatchReviewText.ValidTotal(e.health) || (e.detail?.Length ?? 0) > 80 || e.round < 0 || e.round > 10000) return false;
            if (r.canonicalEvents == null || r.canonicalEvents.Count > MatchReviewRecord.MaxEvents) return false;
            foreach (var e in r.canonicalEvents)
                if (e == null || e.kind == MatchReviewEventKind.SessionEnded || !Enum.IsDefined(typeof(MatchReviewEventKind), e.kind) ||
                    e.round < 0 || e.round > 10000 || !CrosshairProfile.IsFinite(e.seconds) || e.seconds < 0 || e.seconds > 604800 ||
                    !MatchReviewText.ValidTotal(e.health) || (e.detail?.Length ?? 0) > 80) return false;
            foreach (var point in r.ownDeaths) if (!MatchReviewText.ValidDeath(r.mapId, point) || (point.callout?.Length ?? 0) > 96) return false;
            return true;
        }
    }
}
