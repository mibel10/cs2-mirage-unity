#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace CS2Prototype.Editor.UGS
{
    /// <summary>
    /// Validates Unity Gaming Services (UGS) setup for the project.
    /// Provides MenuItems to check packages, scripting defines, project settings,
    /// and create a default UgsConfig asset when the ScriptableObject type exists.
    /// </summary>
    public static class UgsSetupValidator
    {
        private const string MenuRoot = "CS2 Prototype/UGS/";
        private const string DefaultUgsConfigPath = "Assets/Resources/UgsConfig.asset";

        private static readonly string[] RecommendedPackages =
        {
            "com.unity.services.core",
            "com.unity.services.authentication",
            "com.unity.services.multiplayer",
            "com.unity.services.qos",
            "com.unity.services.vivox",
            "com.unity.transport",
            "com.unity.netcode.gameobjects"
        };

        private static readonly string[] OptionalPackages =
        {
            "com.unity.services.analytics",
            "com.unity.remote-config",
            "com.unity.services.leaderboards",
            "com.unity.services.economy",
            "com.unity.services.cloudsave",
            "com.unity.services.cloudcode"
        };

        private static readonly string[] RequiredUgsDefines =
        {
            "UNITY_SERVICES_CORE",
            "UNITY_SERVICES_AUTHENTICATION",
            "UNITY_SERVICES_MULTIPLAYER",
            "UNITY_SERVICES_MATCHMAKER",
            "UNITY_SERVICES_RELAY",
            "UNITY_SERVICES_QOS",
            "UNITY_NETWORKING_TRANSPORT",
            "UNITY_SERVICES_VIVOX",
            "VIVOX",
            "UGS_ENABLED"
        };

        [MenuItem(MenuRoot + "Apply UGS Scripting Defines")]
        public static void ApplyUgsScriptingDefines()
        {
            NamedBuildTarget[] targets =
            {
                NamedBuildTarget.Standalone,
                NamedBuildTarget.Android
            };

            foreach (NamedBuildTarget target in targets)
            {
                string current = PlayerSettings.GetScriptingDefineSymbols(target);
                HashSet<string> set = ParseDefines(current);
                bool changed = false;

                foreach (string define in RequiredUgsDefines)
                {
                    if (set.Add(define))
                        changed = true;
                }

                if (changed)
                {
                    string updated = string.Join(";", set.OrderBy(s => s, StringComparer.Ordinal));
                    PlayerSettings.SetScriptingDefineSymbols(target, updated);
                    Debug.Log($"[UGS] Updated scripting defines for {target.TargetName}: {updated}");
                }
                else
                {
                    Debug.Log($"[UGS] Scripting defines already present for {target.TargetName}.");
                }
            }

            AssetDatabase.SaveAssets();
        }

        [MenuItem(MenuRoot + "Validate UGS Setup")]
        public static void ValidateUgsSetup()
        {
            var report = new StringBuilder();
            int warnings = 0;
            int errors = 0;

            report.AppendLine("=== UGS Setup Validation ===");
            report.AppendLine();

            ValidateManifestPackages(report, ref warnings, ref errors);
            report.AppendLine();
            ValidateScriptingDefines(report, ref warnings);
            report.AppendLine();
            ValidateProjectSettings(report, ref warnings);
            report.AppendLine();
            ValidateUgsConfigAsset(report, ref warnings);

            report.AppendLine();
            report.AppendLine($"=== Validation complete: {errors} error(s), {warnings} warning(s) ===");

            if (errors > 0)
            {
                Debug.LogError(report.ToString());
            }
            else if (warnings > 0)
            {
                Debug.LogWarning(report.ToString());
            }
            else
            {
                Debug.Log(report.ToString());
            }

            if (!Application.isBatchMode)
            {
                EditorUtility.DisplayDialog(
                    "UGS Setup Validation",
                    $"Validation complete.\n\nErrors: {errors}\nWarnings: {warnings}\n\nSee Console for full report.",
                    "OK");
            }
        }

        [MenuItem(MenuRoot + "Create Default UgsConfig Asset")]
        public static void CreateDefaultUgsConfigAsset()
        {
            Type configType = FindUgsConfigType();
            if (configType == null)
            {
                Debug.LogWarning(
                    "[UGS] UgsConfig type was not found in loaded assemblies. " +
                    "Ensure the UGS runtime assembly is loaded, then rerun this command.");
                if (!Application.isBatchMode)
                {
                    EditorUtility.DisplayDialog(
                        "UGS Config",
                        "UgsConfig type not found.\n\nEnsure the UGS runtime assembly is loaded, then try again.",
                        "OK");
                }
                return;
            }

            if (!typeof(ScriptableObject).IsAssignableFrom(configType))
            {
                // The real UgsConfig is a plain [Serializable] class serialized inline
                // in UgsBootstrap.config; there is no .asset to create for it.
                Debug.Log("[UGS] UgsConfig is a plain serializable type (not a ScriptableObject); " +
                          "it is configured inline on UgsBootstrap.config, so no UgsConfig asset is created.");
                if (!Application.isBatchMode)
                {
                    EditorUtility.DisplayDialog(
                        "UGS Config",
                        "UgsConfig is a plain [Serializable] type, not a ScriptableObject.\n\nIt is configured inline on the UgsBootstrap (config field); no separate asset is needed.",
                        "OK");
                }
                return;
            }

            string existingPath = FindExistingAssetPath(configType);
            if (!string.IsNullOrEmpty(existingPath))
            {
                Debug.Log($"[UGS] UgsConfig asset already exists at: {existingPath}");
                Selection.activeObject = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(existingPath);
                if (!Application.isBatchMode)
                    EditorUtility.DisplayDialog("UGS Config", $"UgsConfig asset already exists:\n{existingPath}", "OK");
                return;
            }

            EnsureAssetDirectory(DefaultUgsConfigPath);

            ScriptableObject instance = ScriptableObject.CreateInstance(configType);
            if (instance == null)
            {
                Debug.LogError($"[UGS] Failed to create ScriptableObject instance of '{configType.FullName}'.");
                return;
            }

            try
            {
                ApplyDefaultConfigValues(instance);
                AssetDatabase.CreateAsset(instance, DefaultUgsConfigPath);
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
                Selection.activeObject = instance;
                Debug.Log($"[UGS] Created default UgsConfig asset at: {DefaultUgsConfigPath}");
                if (!Application.isBatchMode)
                    EditorUtility.DisplayDialog("UGS Config", $"Created default UgsConfig asset:\n{DefaultUgsConfigPath}", "OK");
            }
            catch (Exception ex)
            {
                UnityEngine.Object.DestroyImmediate(instance);
                Debug.LogError($"[UGS] Failed to create UgsConfig asset: {ex.Message}");
            }
        }

        private static void ValidateManifestPackages(StringBuilder report, ref int warnings, ref int errors)
        {
            report.AppendLine("[Packages]");

            string manifestPath = Path.Combine(Directory.GetCurrentDirectory(), "Packages", "manifest.json");
            if (!File.Exists(manifestPath))
            {
                report.AppendLine("  ERROR: Packages/manifest.json not found.");
                errors++;
                return;
            }

            string manifestText;
            try
            {
                manifestText = File.ReadAllText(manifestPath);
            }
            catch (Exception ex)
            {
                report.AppendLine($"  ERROR: Failed to read manifest.json: {ex.Message}");
                errors++;
                return;
            }

            foreach (string packageId in RecommendedPackages)
            {
                bool present = ContainsPackage(manifestText, packageId);
                if (present)
                {
                    report.AppendLine($"  OK: {packageId}");
                }
                else
                {
                    report.AppendLine($"  MISSING (recommended): {packageId}");
                    warnings++;
                }
            }

            foreach (string packageId in OptionalPackages)
            {
                bool present = ContainsPackage(manifestText, packageId);
                report.AppendLine(present
                    ? $"  OK (optional): {packageId}"
                    : $"  INFO (optional, not installed): {packageId}");
            }
        }

        private static void ValidateScriptingDefines(StringBuilder report, ref int warnings)
        {
            report.AppendLine("[Scripting Define Symbols]");

            BuildTargetGroup[] groups = GetRelevantBuildTargetGroups();
            bool anyMissing = false;
            bool hasUgsPackage = HasAnyUgsPackageInstalled();

            foreach (BuildTargetGroup group in groups)
            {
                string defines = GetScriptingDefines(group);
                HashSet<string> defineSet = ParseDefines(defines);

                report.AppendLine($"  {group}: {(string.IsNullOrWhiteSpace(defines) ? "<none>" : defines)}");

                List<string> missing = RequiredUgsDefines.Where(d => !defineSet.Contains(d)).ToList();
                if (missing.Count > 0)
                {
                    anyMissing = true;
                    if (hasUgsPackage)
                    {
                        report.AppendLine($"    MISSING: {string.Join(", ", missing)} (run '{MenuRoot}Apply UGS Scripting Defines').");
                    }
                }
            }

            if (anyMissing)
            {
                report.AppendLine($"  SUGGESTION: Apply the missing UGS defines above to the checked build targets (Standalone/Android).");
                warnings++;
            }
            else
            {
                report.AppendLine($"  OK: all required UGS defines are present on checked build targets.");
            }
        }

        private static void ValidateProjectSettings(StringBuilder report, ref int warnings)
        {
            report.AppendLine("[Project Settings]");

            if (!PlayerSettings.runInBackground)
            {
                report.AppendLine("  WARNING: PlayerSettings.runInBackground is disabled. UGS/networked flows often benefit from running in background.");
                warnings++;
            }
            else
            {
                report.AppendLine("  OK: PlayerSettings.runInBackground is enabled.");
            }

            string company = PlayerSettings.companyName;
            string product = PlayerSettings.productName;
            if (string.IsNullOrWhiteSpace(company) || string.IsNullOrWhiteSpace(product))
            {
                report.AppendLine("  WARNING: Company/Product name is empty. Verify Project Settings > Player identity fields.");
                warnings++;
            }
            else
            {
                report.AppendLine($"  OK: Player identity set ({company} / {product}).");
            }

            string bundleId = PlayerSettings.applicationIdentifier;
            if (string.IsNullOrWhiteSpace(bundleId))
            {
                report.AppendLine("  WARNING: Application identifier is empty. Verify platform-specific identifiers before UGS deployment.");
                warnings++;
            }
            else
            {
                report.AppendLine($"  OK: Default application identifier: {bundleId}");
            }

            report.AppendLine("  INFO: Verify Unity Cloud Project ID / Organization linkage in Project Settings > Services for UGS runtime use.");
        }

        private static void ValidateUgsConfigAsset(StringBuilder report, ref int warnings)
        {
            report.AppendLine("[UgsConfig Asset]");

            Type configType = FindUgsConfigType();
            if (configType == null)
            {
                report.AppendLine("  INFO: UgsConfig type not found. Skipping asset validation.");
                report.AppendLine("  SUGGESTION: Ensure the UGS runtime assembly defining UgsConfig is loaded.");
                return;
            }

            report.AppendLine($"  OK: UgsConfig type found: {configType.FullName}");

            if (!typeof(ScriptableObject).IsAssignableFrom(configType))
            {
                // Plain [Serializable] config lives inline on UgsBootstrap.config; no .asset expected.
                report.AppendLine("  OK: UgsConfig is a plain serializable type configured inline on UgsBootstrap.config (no asset expected).");
                return;
            }

            string existingPath = FindExistingAssetPath(configType);
            if (string.IsNullOrEmpty(existingPath))
            {
                report.AppendLine($"  WARNING: No UgsConfig asset found. Use '{MenuRoot}Create Default UgsConfig Asset' to create one at {DefaultUgsConfigPath}.");
                warnings++;
            }
            else
            {
                report.AppendLine($"  OK: UgsConfig asset found: {existingPath}");
            }
        }

        private static bool ContainsPackage(string manifestText, string packageId)
        {
            // Simple robust check: look for the package id as a JSON key.
            return manifestText.IndexOf("\"" + packageId + "\"", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool HasAnyUgsPackageInstalled()
        {
            string manifestPath = Path.Combine(Directory.GetCurrentDirectory(), "Packages", "manifest.json");
            if (!File.Exists(manifestPath))
            {
                return false;
            }

            try
            {
                string manifestText = File.ReadAllText(manifestPath);
                foreach (string packageId in RecommendedPackages)
                {
                    if (ContainsPackage(manifestText, packageId))
                    {
                        return true;
                    }
                }
            }
            catch
            {
                // Ignore read errors for this advisory check.
            }

            return false;
        }

        private static BuildTargetGroup[] GetRelevantBuildTargetGroups()
        {
            // Only the targets ApplyUgsScriptingDefines actually covers
            // (Standalone/Android); validating iOS/WebGL would warn forever.
            var groups = new List<BuildTargetGroup>
            {
                BuildTargetGroup.Standalone,
                BuildTargetGroup.Android
            };

            return groups
                .Where(IsValidBuildTargetGroup)
                .Distinct()
                .ToArray();
        }

        private static bool IsValidBuildTargetGroup(BuildTargetGroup group)
        {
            if (group == BuildTargetGroup.Unknown)
            {
                return false;
            }

            // Avoid obsolete/invalid enum values throwing in some Unity versions.
            string name = group.ToString();
            return !string.IsNullOrEmpty(name) && name != "Unknown";
        }

        private static string GetScriptingDefines(BuildTargetGroup group)
        {
            try
            {
                // Unity 2021.2+ preferred API.
                NamedBuildTarget namedTarget = NamedBuildTarget.FromBuildTargetGroup(group);
                return PlayerSettings.GetScriptingDefineSymbols(namedTarget);
            }
            catch
            {
                // Fallback for older API shapes / unexpected group mappings.
#pragma warning disable CS0618
                return PlayerSettings.GetScriptingDefineSymbolsForGroup(group);
#pragma warning restore CS0618
            }
        }

        private static HashSet<string> ParseDefines(string defines)
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            if (string.IsNullOrWhiteSpace(defines))
            {
                return set;
            }

            string[] parts = defines.Split(new[] { ';', ',', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string part in parts)
            {
                string trimmed = part.Trim();
                if (!string.IsNullOrEmpty(trimmed))
                {
                    set.Add(trimmed);
                }
            }

            return set;
        }

        private static Type FindUgsConfigType()
        {
            // Prefer exact names first, then fall back to any type named UgsConfig.
            Type[] candidates = GetAllLoadedTypes()
                .Where(t => t != null && string.Equals(t.Name, "UgsConfig", StringComparison.Ordinal))
                .Where(t => !t.IsAbstract)
                .ToArray();

            if (candidates.Length == 0)
            {
                return null;
            }

            // Prefer project namespace if present.
            Type preferred = candidates.FirstOrDefault(t =>
                t.FullName != null &&
                t.FullName.IndexOf("CS2Prototype", StringComparison.OrdinalIgnoreCase) >= 0);
            return preferred ?? candidates[0];
        }

        private static IEnumerable<Type> GetAllLoadedTypes()
        {
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type[] types;
                try
                {
                    types = assembly.GetTypes();
                }
                catch (ReflectionTypeLoadException ex)
                {
                    types = ex.Types.Where(t => t != null).ToArray();
                }
                catch
                {
                    continue;
                }

                foreach (Type type in types)
                {
                    if (type != null)
                    {
                        yield return type;
                    }
                }
            }
        }

        private static string FindExistingAssetPath(Type configType)
        {
            if (configType == null)
            {
                return null;
            }

            string filter = $"t:{configType.Name}";
            string[] guids = AssetDatabase.FindAssets(filter);
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                UnityEngine.Object asset = AssetDatabase.LoadAssetAtPath(path, configType);
                if (asset != null)
                {
                    return path;
                }
            }

            return null;
        }

        private static void EnsureAssetDirectory(string assetPath)
        {
            string directory = Path.GetDirectoryName(assetPath);
            if (string.IsNullOrEmpty(directory))
            {
                return;
            }

            string normalized = directory.Replace("\\", "/");
            if (AssetDatabase.IsValidFolder(normalized))
            {
                return;
            }

            string[] parts = normalized.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0)
            {
                return;
            }

            string current = parts[0]; // "Assets"
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                {
                    AssetDatabase.CreateFolder(current, parts[i]);
                }

                current = next;
            }
        }

        private static void ApplyDefaultConfigValues(ScriptableObject instance)
        {
            if (instance == null)
            {
                return;
            }

            Type type = instance.GetType();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

            // Best-effort defaults: only set fields/properties that obviously exist.
            TrySetStringMember(type, instance, flags, "environmentName", "production");
            TrySetStringMember(type, instance, flags, "environmentId", string.Empty);
            TrySetStringMember(type, instance, flags, "projectId", string.Empty);
            TrySetBoolMember(type, instance, flags, "enableUgs", false);
            TrySetBoolMember(type, instance, flags, "enableAuthentication", true);
            TrySetBoolMember(type, instance, flags, "enableEconomy", false);
            TrySetBoolMember(type, instance, flags, "enableCloudSave", false);
            TrySetBoolMember(type, instance, flags, "enableCloudCode", false);
            TrySetBoolMember(type, instance, flags, "enableAnalytics", false);
            TrySetBoolMember(type, instance, flags, "verboseLogging", true);
        }

        private static void TrySetStringMember(Type type, object instance, BindingFlags flags, string name, string value)
        {
            FieldInfo field = type.GetField(name, flags);
            if (field != null && field.FieldType == typeof(string) && !field.IsInitOnly)
            {
                field.SetValue(instance, value);
                return;
            }

            PropertyInfo prop = type.GetProperty(name, flags);
            if (prop != null && prop.PropertyType == typeof(string) && prop.CanWrite)
            {
                prop.SetValue(instance, value);
            }
        }

        private static void TrySetBoolMember(Type type, object instance, BindingFlags flags, string name, bool value)
        {
            FieldInfo field = type.GetField(name, flags);
            if (field != null && field.FieldType == typeof(bool) && !field.IsInitOnly)
            {
                field.SetValue(instance, value);
                return;
            }

            PropertyInfo prop = type.GetProperty(name, flags);
            if (prop != null && prop.PropertyType == typeof(bool) && prop.CanWrite)
            {
                prop.SetValue(instance, value);
            }
        }
    }
}
#endif
