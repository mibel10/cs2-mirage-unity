using System;
using System.IO;
using CS2Prototype.Combat;
using CS2Prototype.Core;
using UnityEngine;

/// <summary>Version/limits/recovery checks in a unique temporary directory, never in the real practice/profile directory.</summary>
public static class UtilityTrainingTests
{
    public static int RunAll()
    {
        int checks = 0;
        void Check(bool valid, string name)
        {
            if (!valid) throw new InvalidOperationException("[UtilityTrainingTests] " + name);
            checks++;
        }
        var contactMethod = typeof(GrenadeBehavior).GetMethod("ContactReached",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        Check(contactMethod != null, "Runtime contact predicate is present");
        var reached = (Func<float, float, bool>)contactMethod.CreateDelegate(typeof(Func<float, float, bool>));
        Check(!reached(.100f, .109f), "Cast skin does not bounce before the current step reaches the surface");
        Check(reached(.100f, .100f) && reached(.100f, .099f), "At and inside step boundary count as contact");
        Check(reached(.100f, 0f), "Actual resting contact is still handled");
        Check(!reached(.100f, -.001f) && !reached(.100f, float.NaN), "Invalid distances do not count as contact");
        var library = UtilityTrainingLibrary.Empty();
        var record = Fixture();
        library.records.Add(record);
        Check(UtilityTrainingLibrary.Valid(record), "Supported throw record contains bounded pose, arc parameters and observed points");
        Check(UtilityTrainingLibrary.TryDecode(JsonUtility.ToJson(library), out var decoded) &&
            decoded.records.Count == 1 && decoded.records[0].origin == record.origin && decoded.records[0].intensity == 2,
            "A versioned record round-trips its actual launch parameters");
        Check(!UtilityTrainingLibrary.TryDecode("{}", out _), "Missing version/list is not a valid empty save");
        Check(!UtilityTrainingLibrary.TryDecode("{\"version\":999,\"records\":[]}", out _), "Unknown version is rejected rather than silently migrated");
        Check(!UtilityTrainingLibrary.TryDecode("{\"version\":1,\"records\":null}", out _), "Explicit null collection is rejected");
        Check(!UtilityTrainingLibrary.TryDecode("{broken", out _), "Truncated JSON fails closed");
        Check(!UtilityTrainingLibrary.TryDecode(new string(' ', UtilityTrainingLibrary.MaxBytes + 1), out _), "Oversized save is rejected before parse");
        var duplicate = JsonUtility.FromJson<UtilityTrainingRecord>(JsonUtility.ToJson(record));
        duplicate.id = record.id.ToUpperInvariant(); library.records.Add(duplicate);
        Check(!UtilityTrainingLibrary.TryDecode(JsonUtility.ToJson(library), out _), "Duplicate IDs are rejected regardless of hexadecimal letter case");
        library.records.RemoveAt(1);
        record.force = float.NaN;
        Check(!UtilityTrainingLibrary.Valid(record), "Non-finite throw force is rejected");
        record.force = 14;
        record.pose = new PracticePose { feet = Vector3.zero, pitch = 89 };
        Check(!UtilityTrainingLibrary.Valid(record), "Saved view pitch is range-limited");
        record.pose = new PracticePose { feet = Vector3.zero };
        record.points = new Vector3[UtilityTrainingLibrary.MaxPoints + 1];
        Check(!UtilityTrainingLibrary.Valid(record), "Point count is bounded");
        library.records[0] = Fixture();
        while (library.records.Count <= UtilityTrainingLibrary.MaxRecords) library.records.Add(Fixture());
        Check(!UtilityTrainingLibrary.TryDecode(JsonUtility.ToJson(library), out _), "Record count is bounded");

        string directory = Path.Combine(Path.GetTempPath(), "MiragePracticeTests-" + Guid.NewGuid().ToString("N"));
        string primary = Path.Combine(directory, "utility-training-v1.json");
        try
        {
            var store = new UtilityTrainingStore(directory);
            var initial = store.Load();
            Check(store.CanWrite && initial.version == 1 && initial.records.Count == 0, "Fresh store is an explicit valid empty library");
            initial.records.Add(Fixture());
            Check(store.Save(initial, out var error), "First atomic save succeeds on the validation filesystem: " + error);
            string first = File.ReadAllText(primary);
            Check(File.ReadAllText(primary + ".bak") == first, "First commit has a backup");
            var changed = initial.Copy(); changed.records[0].name = "Segundo";
            Check(store.Save(changed, out error), "Replacement succeeds without delete-then-move: " + error);
            Check(File.ReadAllText(primary + ".bak") == first, "Replacement preserves the previous valid bytes as backup");
            Check(new UtilityTrainingStore(directory).Load().records[0].name == "Segundo", "Primary is read back after replacement");
            const string future = "{\"version\":999,\"records\":[]}";
            File.WriteAllText(primary, future);
            var recovery = new UtilityTrainingStore(directory);
            var recovered = recovery.Load();
            Check(!recovery.CanWrite && recovered.records.Count == 1 && recovered.records[0].name != "Segundo", "Valid backup is usable read-only when primary is corrupt or from a future version");
            Check(!recovery.Save(changed, out _) && File.ReadAllText(primary) == future && File.ReadAllText(primary + ".bak") == first,
                "Recovery does not overwrite unknown primary or known-good backup");
        }
        finally
        {
            // Only the three known files in this invocation's unique directory are eligible for cleanup.
            foreach (var file in new[] { primary, primary + ".bak", primary + ".tmp" }) if (File.Exists(file)) File.Delete(file);
            if (Directory.Exists(directory) && Directory.GetFileSystemEntries(directory).Length == 0) Directory.Delete(directory);
        }
        return checks;
    }

    public static UtilityTrainingRecord Fixture()
    {
        var origin = new Vector3(0, 1.55f, 0);
        var burst = new Vector3(0, .12f, 4);
        return new UtilityTrainingRecord
        {
            id = Guid.NewGuid().ToString("N"), name = "Teste local", mapId = "reator",
            pose = new PracticePose { feet = Vector3.zero, yaw = 0, pitch = 0 },
            utility = (int)UtilityType.Smoke, intensity = 2, force = 14,
            origin = origin, direction = Vector3.forward, points = new[] { origin, burst },
            burst = burst, flightSeconds = 2.2f, hasTarget = true, target = new Vector3(0, 0, 4)
        };
    }
}
