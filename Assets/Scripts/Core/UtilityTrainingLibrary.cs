using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using CS2Prototype.Combat;
using UnityEngine;

namespace CS2Prototype.Core
{
    [Serializable]
    public sealed class UtilityTrainingRecord
    {
        public string id;
        public string name;
        public string mapId;
        public PracticePose pose;
        public int utility;
        public int intensity;
        public float force;
        public Vector3 origin;
        public Vector3 direction;
        public Vector3[] points;
        public Vector3 burst;
        public float flightSeconds;
        public bool hasTarget;
        public Vector3 target;
    }

    [Serializable]
    public sealed class UtilityTrainingLibrary
    {
        public const int Version = 1;
        public const int MaxRecords = 24;
        public const int MaxPoints = 384;
        public const int MaxBytes = 2 * 1024 * 1024;
        // No defaults during deserialization: a missing version/list is not a valid empty library.
        public int version;
        public List<UtilityTrainingRecord> records;
        public static UtilityTrainingLibrary Empty() => new UtilityTrainingLibrary
            { version = Version, records = new List<UtilityTrainingRecord>() };

        public static bool Supported(UtilityType type) => type == UtilityType.Smoke || type == UtilityType.Flash ||
            type == UtilityType.HE || type == UtilityType.Molotov;

        public static bool Valid(UtilityTrainingRecord record)
        {
            if (record == null || !Guid.TryParseExact(record.id, "N", out _) || !TextValid(record.name, 48, false) ||
                !TextValid(record.mapId, 32, true) || !record.pose.IsValid || !Supported((UtilityType)record.utility) ||
                record.intensity < 0 || record.intensity > 2 || !PracticeSessionRules.Finite(record.force) ||
                record.force < 1f || record.force > 64f || !PracticeSessionRules.Bounded(record.origin) ||
                !PracticeSessionRules.Finite(record.direction) || record.direction.sqrMagnitude < .98f ||
                record.direction.sqrMagnitude > 1.02f || (record.origin - record.pose.feet).sqrMagnitude > 9f ||
                !PracticeSessionRules.Bounded(record.burst) || !PracticeSessionRules.Finite(record.flightSeconds) ||
                record.flightSeconds < 0f || record.flightSeconds > 60f || record.points == null ||
                record.points.Length < 2 || record.points.Length > MaxPoints ||
                (record.hasTarget && !PracticeSessionRules.Bounded(record.target))) return false;
            foreach (var point in record.points) if (!PracticeSessionRules.Bounded(point)) return false;
            return (record.points[0] - record.origin).sqrMagnitude <= .01f &&
                (record.points[record.points.Length - 1] - record.burst).sqrMagnitude <= .01f;
        }

        private static bool TextValid(string text, int max, bool identifier)
        {
            if (string.IsNullOrWhiteSpace(text) || text.Length > max) return false;
            foreach (char c in text)
                if (char.IsControl(c) || c == '<' || c == '>' ||
                    (identifier && !(char.IsLetterOrDigit(c) || c == '_' || c == '-'))) return false;
            return true;
        }

        public static bool TryDecode(string json, out UtilityTrainingLibrary library)
        {
            library = null;
            if (string.IsNullOrEmpty(json) || json.Length > MaxBytes || Encoding.UTF8.GetByteCount(json) > MaxBytes || !BoundedShape(json)) return false;
            try
            {
                var value = JsonUtility.FromJson<UtilityTrainingLibrary>(json);
                if (value == null || value.version != Version || value.records == null || value.records.Count > MaxRecords)
                    return false;
                var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var record in value.records) if (!Valid(record) || !ids.Add(record.id)) return false;
                library = value;
                return true;
            }
            catch (ArgumentException) { return false; }
        }

        public UtilityTrainingLibrary Copy() => JsonUtility.FromJson<UtilityTrainingLibrary>(JsonUtility.ToJson(this));

        private static bool BoundedShape(string json)
        {
            int depth = 0;
            bool quoted = false, escaped = false;
            foreach (char c in json)
            {
                if (quoted)
                {
                    if (escaped) { escaped = false; continue; }
                    if (c == '\\') escaped = true;
                    else if (c == '"') quoted = false;
                }
                else if (c == '"') quoted = true;
                else if (c == '{' || c == '[') { if (++depth > 12) return false; }
                else if (c == '}' || c == ']') { if (--depth < 0) return false; }
            }
            return !quoted && depth == 0;
        }
    }

    /// <summary>Fixed paths, bounded input, atomic replacement and a last-known-valid backup. Never touches rank/PlayerPrefs.</summary>
    public sealed class UtilityTrainingStore
    {
        private readonly string path;
        private bool initialized;
        public bool CanWrite { get; private set; } = true;
        public string Status { get; private set; }

        public UtilityTrainingStore(string directory)
        {
            path = Path.Combine(directory, "utility-training-v1.json");
        }

        public UtilityTrainingLibrary Load()
        {
            initialized = true;
            CanWrite = true;
            if (Read(path, out var primary)) { Status = "Lançamentos locais carregados."; return primary; }
            if (Read(path + ".bak", out var backup))
            {
                // Do not replace an unknown-version/corrupt primary just because an older backup exists.
                CanWrite = !File.Exists(path);
                Status = CanWrite ? "Backup válido recuperado; arquivo principal ausente." :
                    "Principal inválido/incompatível: backup recuperado SOMENTE LEITURA. Arquivos originais preservados.";
                return backup;
            }
            CanWrite = !File.Exists(path) && !File.Exists(path + ".bak");
            Status = CanWrite ? "Nenhum lançamento salvo ainda." :
                "Biblioteca inválida/incompatível: preservada no disco; gravação bloqueada.";
            return UtilityTrainingLibrary.Empty();
        }

        private static bool Read(string file, out UtilityTrainingLibrary library)
        {
            library = null;
            try
            {
                if (!File.Exists(file)) return false;
                using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    long length = stream.Length;
                    if (length <= 0 || length > UtilityTrainingLibrary.MaxBytes) return false;
                    var bytes = new byte[(int)length];
                    int read = 0;
                    while (read < bytes.Length)
                    {
                        int count = stream.Read(bytes, read, bytes.Length - read);
                        if (count <= 0) return false;
                        read += count;
                    }
                    if (stream.ReadByte() != -1) return false;
                    return UtilityTrainingLibrary.TryDecode(new UTF8Encoding(false, true).GetString(bytes), out library);
                }
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
            catch (DecoderFallbackException) { return false; }
        }

        public bool Save(UtilityTrainingLibrary library, out string message)
        {
            message = "Biblioteca inválida ou protegida contra sobrescrita.";
            if (!initialized) Load();
            if (!CanWrite || library == null) return false;
            string json = JsonUtility.ToJson(library);
            if (!UtilityTrainingLibrary.TryDecode(json, out _)) return false;
            string temporary = path + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                if (File.Exists(path) && !Read(path, out _))
                {
                    CanWrite = false;
                    message = Status = "O arquivo mudou/ficou inválido; não foi sobrescrito.";
                    return false;
                }
                byte[] bytes = Encoding.UTF8.GetBytes(json);
                using (var file = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    file.Write(bytes, 0, bytes.Length);
                    file.Flush(true);
                }
                if (File.Exists(path))
                    File.Replace(temporary, path, path + ".bak");
                else
                {
                    // Create a recovery copy before the first commit, not after reporting a successful primary write.
                    if (!File.Exists(path + ".bak")) File.Copy(temporary, path + ".bak");
                    File.Move(temporary, path);
                }
                message = Status = "Lançamento salvo localmente (com backup).";
                return true;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is NotSupportedException)
            {
                message = Status = "Não foi possível gravar com segurança: " + ex.GetType().Name;
                return false; // No delete-then-move fallback: preserve the previous primary on unsupported filesystems.
            }
            finally
            {
                try { if (File.Exists(temporary)) File.Delete(temporary); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }
}
