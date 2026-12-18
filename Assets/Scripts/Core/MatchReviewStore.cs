using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace CS2Prototype.Core
{
    [Serializable]
    public sealed class MatchReviewStoreSummary
    {
        public int totalSessions;
        public int completedSessions;
        public int partialSessions;
        public int totalKills;
        public int totalDeaths;
        public float totalDamageDealt;
        public float totalDamageReceived;
        public int totalFlashHits;
        public float totalGrenadeDamage;
        public string latestSessionId;
        public string latestEndedUtc;
    }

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

        public bool Add(MatchReviewRecord record, bool persist = true) => Add(record, out _, persist);

        internal bool Add(MatchReviewRecord record, out bool kept, bool persist = true)
        {
            kept = false;
            if (record == null) return false;
            var copy = record.Copy();
            if (!Valid(copy)) return false;
            foreach (var existing in _records) if (existing.sessionId == copy.sessionId) return false;
            _records.Insert(0, copy);
            kept = true;
            if (_records.Count > MaxRecords) _records.RemoveRange(MaxRecords, _records.Count - MaxRecords);
            // A gravação pode falhar sem descartar a revisão disponível nesta sessão.
            return !persist || Save();
        }

        public MatchReviewRecord Latest() => _records.Count > 0 ? _records[0].Copy() : null;

        public IReadOnlyList<MatchReviewRecord> Snapshot()
        {
            var list = new List<MatchReviewRecord>(_records.Count);
            for (int i = 0; i < _records.Count; i++) list.Add(_records[i].Copy());
            return list;
        }

        public MatchReviewStoreSummary GetSummary()
        {
            var summary = new MatchReviewStoreSummary();
            summary.totalSessions = _records.Count;
            for (int i = 0; i < _records.Count; i++)
            {
                MatchReviewRecord r = _records[i];
                if (r == null) continue;
                if (r.end == MatchReviewEnd.Completed && !r.IsPartial) summary.completedSessions++;
                else summary.partialSessions++;
                if (r.killsKnown) summary.totalKills += Math.Max(0, r.kills);
                if (r.deathsKnown) summary.totalDeaths += Math.Max(0, r.deaths);
                if (r.damageDealtKnown) summary.totalDamageDealt += Math.Max(0f, r.damageDealt);
                if (r.damageReceivedKnown) summary.totalDamageReceived += Math.Max(0f, r.damageReceived);
                summary.totalFlashHits += Math.Max(0, r.flashHits);
                summary.totalGrenadeDamage += Math.Max(0f, r.grenadeDamage);
            }
            if (_records.Count > 0 && _records[0] != null)
            {
                summary.latestSessionId = _records[0].sessionId;
                summary.latestEndedUtc = _records[0].endedUtc;
            }
            return summary;
        }

        public bool Clear(bool persist = true)
        {
            var previous = new List<MatchReviewRecord>(_records);
            _records.Clear();
            LastError = null;
            if (!persist) return true;
            if (Save()) return true;
            _records.Clear();
            _records.AddRange(previous);
            return false;
        }

        public void Load()
        {
            _records.Clear(); LastError = null;
            if (_path == null) return;
            bool primaryExists = File.Exists(_path);
            bool backupExists = File.Exists(_path + ".bak");
            if (!primaryExists && !backupExists) return;
            string warning = null;
            bool primaryReadable = primaryExists && TryRead(_path, _records, out warning);
            if (primaryReadable && warning == null) return;
            if (!primaryExists) warning = "Histórico principal não encontrado.";
            if (backupExists)
            {
                var recovered = new List<MatchReviewRecord>(MaxRecords);
                // Records já validados item a item: backup parcial também entra no merge
                // (dedup por sessionId), mesmo quando o principal tem warnings próprios.
                if (TryRead(_path + ".bak", recovered, out string backupWarning))
                {
                    if (primaryReadable)
                    {
                        // Mantém também as revisões legíveis mais recentes do principal.
                        var ids = new HashSet<string>(StringComparer.Ordinal);
                        foreach (var record in _records) ids.Add(record.sessionId);
                        foreach (var record in recovered)
                            if (_records.Count < MaxRecords && ids.Add(record.sessionId)) _records.Add(record);
                    }
                    else _records.AddRange(recovered);
                    LastError = "Histórico recuperado do backup.";
                    if (warning != null) LastError += " " + warning;
                    if (backupWarning != null) LastError += " " + backupWarning;
                    return;
                }
                // Propaga o erro real do backup quando ele também está ilegível
                // (ex.: principal ausente não pode esconder a causa no .bak).
                if (backupWarning != null)
                    warning = warning == null ? backupWarning : warning + " " + backupWarning;
            }
            LastError = warning;
        }

        private static bool TryRead(string path, List<MatchReviewRecord> destination, out string warning)
        {
            warning = null;
            try
            {
                if (new FileInfo(path).Length > MaxFileBytes) throw new InvalidDataException("Histórico de revisão excede 2 MiB.");
                // Campos ausentes não podem virar um diário vazio considerado saudável.
                var journal = new Journal { version = 0, records = null };
                JsonUtility.FromJsonOverwrite(File.ReadAllText(path), journal);
                if (journal.version != MatchReviewRecord.SchemaVersion || journal.records == null)
                    throw new InvalidDataException("Versão de histórico indisponível.");
                var ids = new HashSet<string>(StringComparer.Ordinal);
                foreach (var record in journal.records)
                {
                    if (destination.Count == MaxRecords) break;
                    if (Valid(record) && ids.Add(record.sessionId)) destination.Add(record);
                    else warning = "Algumas sessões inválidas não foram carregadas.";
                }
                return true;
            }
            catch (Exception ex) { destination.Clear(); warning = ex.Message; return false; }
        }

        public bool Save()
        {
            if (_path == null) return true;
            string temporary = _path + ".tmp";
            try
            {
                string json = JsonUtility.ToJson(new Journal { records = _records });
                if (System.Text.Encoding.UTF8.GetByteCount(json) > MaxFileBytes) throw new InvalidDataException("Histórico excede o limite.");
                string directory = Path.GetDirectoryName(_path);
                if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
                byte[] bytes = System.Text.Encoding.UTF8.GetBytes(json);
                using (var file = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    file.Write(bytes, 0, bytes.Length);
                    file.Flush(true);
                }
                if (File.Exists(_path))
                {
                    // Versão desconhecida/oversize é a única cópia de um schema futuro:
                    // quarentena antes de sobrescrever; sem quarentena, bloqueia a escrita.
                    if (IncompatiblePrimary(_path, out string rejectedPath) && !Quarantine(_path, rejectedPath))
                    {
                        LastError = "Histórico incompatível preservado; gravação bloqueada.";
                        return false;
                    }
                    // Principal legível (mesmo parcial) vira .bak; ilegível/corrompido
                    // preserva o .bak existente via Replace(..., null).
                    bool readable = TryRead(_path, new List<MatchReviewRecord>(MaxRecords), out _);
                    File.Replace(temporary, _path, readable ? _path + ".bak" : null);
                }
                else File.Move(temporary, _path);
                LastError = null;
                return true;
            }
            catch (Exception ex) { LastError = ex.Message; return false; }
            finally
            {
                try { if (File.Exists(temporary)) File.Delete(temporary); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        private static bool IncompatiblePrimary(string path, out string rejectedPath)
        {
            rejectedPath = null;
            try
            {
                var info = new FileInfo(path);
                if (!info.Exists) return false;
                if (info.Length > MaxFileBytes) { rejectedPath = path + ".rejected-oversize"; return true; }
                // Versão 0 é o sentinela de campo ausente (ex.: "{}"): corrupção comum,
                // tratada pelo ramo que preserva o .bak, não como schema futuro.
                var journal = new Journal { version = 0, records = null };
                JsonUtility.FromJsonOverwrite(File.ReadAllText(path), journal);
                if (journal.version != 0 && journal.version != MatchReviewRecord.SchemaVersion)
                {
                    rejectedPath = path + ".rejected-" + journal.version;
                    return true;
                }
            }
            catch (Exception) { }
            return false;
        }

        private static bool Quarantine(string path, string rejectedPath)
        {
            try { File.Copy(path, rejectedPath, true); return true; }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is NotSupportedException)
            { return false; }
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
                !MatchReviewText.ValidTotal(r.grenadeDamage) || r.flashHits < 0 || !MatchReviewText.ValidTotal(r.damageDealt) || !MatchReviewText.ValidTotal(r.damageReceived) ||
                !CrosshairProfile.IsFinite(r.durationSeconds) || r.durationSeconds < 0 || r.durationSeconds > 604800 ||
                r.ctScore < 0 || r.ctScore > 512 || r.tScore < 0 || r.tScore > 512 || r.kills < 0 || r.kills > 100000 ||
                r.deaths < 0 || r.deaths > 100000 || (r.startedUtc?.Length ?? 0) > 48 || (r.endedUtc?.Length ?? 0) > 48) return false;
            if (r.origin == MatchReviewOrigin.OwnerConfirmedOnline && r.end == MatchReviewEnd.Completed && !MatchReviewText.IsId(r.hostSessionId)) return false;
            // Coleta tardia: mortes observadas após o join são pontos reais, mas o
            // total segue desconhecido (deathsKnown=false) — IsPartial já sinaliza.
            if (r.ownDeaths.Count > 0 && ((!r.deathsKnown && !r.startedLate) || r.ownDeaths.Count > r.deaths)) return false;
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
