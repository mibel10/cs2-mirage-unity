#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using CS2Prototype.Audio;
using CS2Prototype.Multiplayer;
using CS2Prototype.Network.UGS.Core;
using UnityEditor;
using UnityEngine;

#if UNITY_INCLUDE_TESTS
using NUnit.Framework;
#endif

namespace CS2Prototype.Editor.UGS
{
    /// <summary>
    /// Integration validation for UGS-related editor/runtime wiring.
    /// Runs as an Editor validation script (MenuItem) and also exposes NUnit-compatible
    /// tests when Unity Test Framework is present (UNITY_INCLUDE_TESTS).
    /// </summary>
    public static class UgsIntegrationTests
    {
        private const string MenuRoot = "CS2 Prototype/UGS/Tests/";
        private const string ManifestRelativePath = "Packages/manifest.json";

        private static readonly string[] RequiredManifestPackages =
        {
            "com.unity.services.core",
            "com.unity.services.authentication",
            "com.unity.services.multiplayer",
            "com.unity.services.qos",
            "com.unity.services.vivox"
        };

        private static readonly string[] ExpectedRuntimeTypes =
        {
            "CS2Prototype.Network.UGS.Core.UgsBootstrap",
            "CS2Prototype.Network.UGS.Core.UgsConfig",
            "CS2Prototype.Network.UGS.Core.NetworkServiceSelector",
            "CS2Prototype.Network.UGS.Auth.UgsAuthService",
            "CS2Prototype.Network.UGS.Matchmaking.UgsMatchmakerService",
            "CS2Prototype.Network.UGS.Matchmaking.UgsQueueCatalog",
            "CS2Prototype.Network.UGS.Relay.UgsRelayService",
            "CS2Prototype.Network.UGS.Sessions.UgsSessionCreateService",
            "CS2Prototype.Network.UGS.Sessions.UgsLobbyFlowCoordinator",
            "CS2Prototype.Network.UGS.Vivox.VivoxVoiceService",
            "CS2Prototype.Network.UGS.Vivox.UgsVivoxCoordinator",
            "CS2Prototype.Network.UGS.Core.UgsNetworkGameService",
            "CS2Prototype.UI.UGS.LobbyRoomListRowView",
            "CS2Prototype.Multiplayer.UgsLegacyNetworkBridge"
        };

        private static readonly string[] ExpectedEditorTypes =
        {
            "CS2Prototype.Editor.UGS.UgsSetupValidator",
            "CS2Prototype.Editor.UGS.MatchmakingQueueSchemaExporter"
        };

        public sealed class ValidationResult
        {
            public readonly List<string> Passes = new List<string>();
            public readonly List<string> Failures = new List<string>();
            public readonly List<string> Warnings = new List<string>();

            public bool Success => Failures.Count == 0;
            public int Total => Passes.Count + Failures.Count;

            public string BuildReport()
            {
                var sb = new StringBuilder();
                sb.AppendLine("=== UGS Integration Validation ===");
                sb.AppendLine($"Result: {(Success ? "PASS" : "FAIL")} ({Passes.Count}/{Total} checks passed, {Warnings.Count} warning(s))");
                sb.AppendLine();

                if (Failures.Count > 0)
                {
                    sb.AppendLine("[Failures]");
                    foreach (string failure in Failures)
                    {
                        sb.AppendLine("  - " + failure);
                    }
                    sb.AppendLine();
                }

                if (Warnings.Count > 0)
                {
                    sb.AppendLine("[Warnings]");
                    foreach (string warning in Warnings)
                    {
                        sb.AppendLine("  - " + warning);
                    }
                    sb.AppendLine();
                }

                sb.AppendLine("[Passes]");
                foreach (string pass in Passes)
                {
                    sb.AppendLine("  - " + pass);
                }

                return sb.ToString();
            }
        }

        [MenuItem(MenuRoot + "Run UGS Integration Validation")]
        public static void RunValidationMenu()
        {
            ValidationResult result = RunValidation();
            string report = result.BuildReport();

            if (result.Success)
            {
                Debug.Log(report);
            }
            else
            {
                Debug.LogError(report);
                if (Application.isBatchMode)
                    throw new Exception($"UGS Integration Validation failed ({result.Failures.Count} failures).");
            }

            if (!Application.isBatchMode)
            {
                EditorUtility.DisplayDialog(
                    "UGS Integration Validation",
                    result.Success
                        ? $"PASS\n\n{result.Passes.Count}/{result.Total} checks passed.\nWarnings: {result.Warnings.Count}\n\nSee Console for details."
                        : $"FAIL\n\n{result.Passes.Count}/{result.Total} checks passed.\nFailures: {result.Failures.Count}\nWarnings: {result.Warnings.Count}\n\nSee Console for details.",
                    "OK");
            }
        }

        public static ValidationResult RunValidation()
        {
            var result = new ValidationResult();

            ValidateManifestPackages(result);
            ValidateExpectedTypes(result);
            ValidateUgsConfigDefaults(result);
            ValidateUgsBootstrapContract(result);
            ValidateNetworkServiceSelector(result);
            ValidateMatchmakingQueueSchemaExporter(result);
            ValidateUgsSetupValidatorContract(result);
            ValidateUgsAuthServiceContract(result);
            ValidateUgsMatchmakerServiceContract(result);
            ValidateRuntimeDefaultsAndSecurity(result);

            return result;
        }

        private static void ValidateManifestPackages(ValidationResult result)
        {
            string manifestPath = Path.Combine(Directory.GetCurrentDirectory(), ManifestRelativePath);
            if (!File.Exists(manifestPath))
            {
                result.Failures.Add($"Manifest missing: {ManifestRelativePath}");
                return;
            }

            string manifest;
            try
            {
                manifest = File.ReadAllText(manifestPath);
            }
            catch (Exception ex)
            {
                result.Failures.Add($"Manifest read failed: {ex.Message}");
                return;
            }

            foreach (string packageId in RequiredManifestPackages)
            {
                if (manifest.IndexOf("\"" + packageId + "\"", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    result.Passes.Add($"Manifest contains required package: {packageId}");
                }
                else
                {
                    result.Failures.Add($"Manifest missing required UGS package: {packageId}");
                }
            }
        }

        private static void ValidateExpectedTypes(ValidationResult result)
        {
            foreach (string typeName in ExpectedRuntimeTypes)
            {
                AssertTypeExists(result, typeName, "runtime");
            }

            foreach (string typeName in ExpectedEditorTypes)
            {
                AssertTypeExists(result, typeName, "editor");
            }
        }

        private static void AssertTypeExists(ValidationResult result, string fullName, string category)
        {
            Type type = FindType(fullName);
            if (type != null)
            {
                result.Passes.Add($"Type resolved ({category}): {fullName}");
            }
            else
            {
                result.Failures.Add($"Missing expected {category} type: {fullName}");
            }
        }

        private static void ValidateUgsConfigDefaults(ValidationResult result)
        {
            try
            {
                UgsConfig config = UgsConfig.CreateDefault();

                CheckEqual(result, "UgsConfig default EnvironmentName", UgsConfig.DefaultEnvironment, config.EnvironmentName);
                CheckEqual(result, "UgsConfig default ProfileName", UgsConfig.DefaultProfile, config.ProfileName);
                CheckEqual(result, "UgsConfig default UseUGSNetworking", false, config.UseUGSNetworking);
                CheckEqual(result, "UgsConfig default InitializeOnStartup", true, config.InitializeOnStartup);
                CheckEqual(result, "UgsConfig default VerboseLogging", false, config.VerboseLogging);

                config.EnvironmentName = "  staging  ";
                config.ProfileName = "  qa-profile  ";
                config.UseUGSNetworking = true;
                config.InitializeOnStartup = false;
                config.VerboseLogging = true;

                CheckEqual(result, "UgsConfig trims EnvironmentName", "staging", config.EnvironmentName);
                CheckEqual(result, "UgsConfig trims ProfileName", "qa-profile", config.ProfileName);

                UgsConfig clone = config.Clone();
                bool cloneMatches =
                    clone != null &&
                    clone.EnvironmentName == config.EnvironmentName &&
                    clone.ProfileName == config.ProfileName &&
                    clone.UseUGSNetworking == config.UseUGSNetworking &&
                    clone.InitializeOnStartup == config.InitializeOnStartup &&
                    clone.VerboseLogging == config.VerboseLogging;

                if (cloneMatches)
                {
                    result.Passes.Add("UgsConfig.Clone copies all fields");
                }
                else
                {
                    result.Failures.Add("UgsConfig.Clone did not copy all fields correctly");
                }

                if (ReferenceEquals(clone, config))
                {
                    result.Failures.Add("UgsConfig.Clone returned same instance");
                }
                else
                {
                    result.Passes.Add("UgsConfig.Clone returns a distinct instance");
                }

                clone.EnvironmentName = "production";
                if (config.EnvironmentName == "staging")
                {
                    result.Passes.Add("UgsConfig.Clone is independent from original");
                }
                else
                {
                    result.Failures.Add("UgsConfig.Clone is not independent from original");
                }

                config.ApplyDefaults();
                bool defaultsRestored =
                    config.EnvironmentName == UgsConfig.DefaultEnvironment &&
                    config.ProfileName == UgsConfig.DefaultProfile &&
                    !config.UseUGSNetworking &&
                    config.InitializeOnStartup &&
                    !config.VerboseLogging;
                if (defaultsRestored)
                {
                    result.Passes.Add("UgsConfig.ApplyDefaults restores defaults");
                }
                else
                {
                    result.Failures.Add("UgsConfig.ApplyDefaults did not restore defaults");
                }
            }
            catch (Exception ex)
            {
                result.Failures.Add($"UgsConfig validation threw exception: {ex.Message}");
            }
        }

        private static void ValidateUgsBootstrapContract(ValidationResult result)
        {
            try
            {
                // UgsBootstrap/UgsInitializationState are gated by UNITY_SERVICES_CORE;
                // resolve by reflection so a missing package is a Failure, not CS0246.
                Type enumType = FindType("CS2Prototype.Network.UGS.Core.UgsInitializationState");
                if (enumType == null)
                {
                    result.Failures.Add("UgsInitializationState type not found (UNITY_SERVICES_CORE may be inactive)");
                }
                else
                {
                    CheckEnumValueByType(result, enumType, "NotInitialized", 0);
                    CheckEnumValueByType(result, enumType, "Initializing", 1);
                    CheckEnumValueByType(result, enumType, "Initialized", 2);
                    CheckEnumValueByType(result, enumType, "Failed", 3);
                }

                Type bootstrapType = FindType("CS2Prototype.Network.UGS.Core.UgsBootstrap");
                if (bootstrapType == null)
                {
                    result.Failures.Add("UgsBootstrap type not found (UNITY_SERVICES_CORE may be inactive)");
                    return;
                }

                AssertStaticMemberExists(result, bootstrapType, "Instance", MemberTypes.Property);
                AssertStaticMemberExists(result, bootstrapType, "State", MemberTypes.Property);
                AssertStaticMemberExists(result, bootstrapType, "IsInitialized", MemberTypes.Property);
                AssertStaticMemberExists(result, bootstrapType, "IsInitializing", MemberTypes.Property);
                AssertStaticMemberExists(result, bootstrapType, "LastError", MemberTypes.Property);
                AssertStaticMemberExists(result, bootstrapType, "ActiveConfig", MemberTypes.Property);
                AssertStaticMethodExists(result, bootstrapType, "InitializeAsync");

                Type configFieldType = bootstrapType.GetField("config", BindingFlags.Instance | BindingFlags.NonPublic)?.FieldType;
                if (configFieldType == typeof(UgsConfig))
                {
                    result.Passes.Add("UgsBootstrap has serialized UgsConfig field");
                }
                else
                {
                    result.Failures.Add("UgsBootstrap missing serialized UgsConfig field named 'config'");
                }
            }
            catch (Exception ex)
            {
                result.Failures.Add($"UgsBootstrap contract validation threw exception: {ex.Message}");
            }
        }

        private static void ValidateNetworkServiceSelector(ValidationResult result)
        {
            try
            {
                Type selectorType = typeof(NetworkServiceSelector);
                AssertStaticMethodExists(result, selectorType, "Select");
                AssertStaticMethodExists(result, selectorType, "ShouldUseUgs");

                MethodInfo select = selectorType.GetMethod("Select", BindingFlags.Public | BindingFlags.Static);
                MethodInfo shouldUse = selectorType.GetMethod("ShouldUseUgs", BindingFlags.Public | BindingFlags.Static);
                if (select == null || shouldUse == null)
                {
                    return;
                }

                object legacy = new StubNetworkGameService(true);
                object ugsUnavailable = new StubNetworkGameService(false);

                object selected = select.Invoke(null, new[] { legacy, ugsUnavailable });
                if (ReferenceEquals(selected, legacy))
                {
                    result.Passes.Add("NetworkServiceSelector.Select falls back to legacy when UGS unavailable");
                }
                else
                {
                    result.Failures.Add("NetworkServiceSelector.Select did not fall back to legacy when UGS unavailable");
                }

                object shouldUseResult = shouldUse.Invoke(null, new object[] { ugsUnavailable });
                if (shouldUseResult is bool b && !b)
                {
                    result.Passes.Add("NetworkServiceSelector.ShouldUseUgs returns false when UGS unavailable");
                }
                else
                {
                    result.Failures.Add("NetworkServiceSelector.ShouldUseUgs did not return false for unavailable UGS service");
                }

                object selectedNull = select.Invoke(null, new[] { legacy, null });
                if (ReferenceEquals(selectedNull, legacy))
                {
                    result.Passes.Add("NetworkServiceSelector.Select falls back to legacy when UGS service is null");
                }
                else
                {
                    result.Failures.Add("NetworkServiceSelector.Select did not fall back to legacy for null UGS service");
                }
            }
            catch (TargetInvocationException ex)
            {
                string message = ex.InnerException != null ? ex.InnerException.Message : ex.Message;
                result.Failures.Add($"NetworkServiceSelector validation threw exception: {message}");
            }
            catch (Exception ex)
            {
                result.Failures.Add($"NetworkServiceSelector validation threw exception: {ex.Message}");
            }
        }

        private static void ValidateMatchmakingQueueSchemaExporter(ValidationResult result)
        {
            try
            {
                Type exporterType = FindType("CS2Prototype.Editor.UGS.MatchmakingQueueSchemaExporter");
                if (exporterType == null)
                {
                    result.Failures.Add("MatchmakingQueueSchemaExporter type not found for schema validation");
                    return;
                }

                ValidateQueueFactory(result, exporterType, "Premier5v5", "premier-5v5", 5, false, 2);
                ValidateQueueFactory(result, exporterType, "Competitive5v5", "competitive-5v5", 5, false, 2);
                ValidateQueueFactory(result, exporterType, "Wingman2v2", "wingman-2v2", 2, false, 2);
                ValidateQueueFactory(result, exporterType, "DeathmatchBackfill", "deathmatch-backfill", 4, true, 1);

                MethodInfo serialize = exporterType.GetMethod("SerializeJson", BindingFlags.NonPublic | BindingFlags.Static);
                if (serialize != null)
                {
                    object queue = InvokePrivateStatic(exporterType, "Premier5v5");
                    object jsonObj = serialize.Invoke(null, new[] { queue, 0 });
                    string json = jsonObj as string;
                    if (!string.IsNullOrEmpty(json) && json.Contains("\"name\": \"premier-5v5\"") && json.TrimStart().StartsWith("{"))
                    {
                        result.Passes.Add("MatchmakingQueueSchemaExporter.SerializeJson produces JSON object for queue schema");
                    }
                    else
                    {
                        result.Failures.Add("MatchmakingQueueSchemaExporter.SerializeJson did not produce expected JSON output");
                    }
                }
                else
                {
                    result.Failures.Add("MatchmakingQueueSchemaExporter.SerializeJson not found; JSON serialization check skipped");
                }
            }
            catch (TargetInvocationException ex)
            {
                string message = ex.InnerException != null ? ex.InnerException.Message : ex.Message;
                result.Failures.Add($"MatchmakingQueueSchemaExporter validation threw exception: {message}");
            }
            catch (Exception ex)
            {
                result.Failures.Add($"MatchmakingQueueSchemaExporter validation threw exception: {ex.Message}");
            }
        }

        private static void ValidateQueueFactory(
            ValidationResult result,
            Type exporterType,
            string methodName,
            string expectedName,
            int expectedMaxPlayersPerTicket,
            bool expectedBackfill,
            int expectedTeamCount)
        {
            object queueObj = InvokePrivateStatic(exporterType, methodName);
            if (!(queueObj is Dictionary<string, object> queue))
            {
                result.Failures.Add($"{methodName} did not return Dictionary<string, object>");
                return;
            }

            CheckEqual(result, $"{methodName}.name", expectedName, queue.TryGetValue("name", out object name) ? name as string : null);
            CheckEqual(result, $"{methodName}.maxPlayersPerTicket", expectedMaxPlayersPerTicket, queue.TryGetValue("maxPlayersPerTicket", out object maxPlayers) ? maxPlayers : null);

            if (!queue.TryGetValue("defaultPool", out object poolObj) || !(poolObj is Dictionary<string, object> pool))
            {
                result.Failures.Add($"{methodName}.defaultPool missing or invalid");
                return;
            }

            if (!pool.TryGetValue("matchLogic", out object logicObj) || !(logicObj is Dictionary<string, object> logic))
            {
                result.Failures.Add($"{methodName}.defaultPool.matchLogic missing or invalid");
                return;
            }

            CheckEqual(result, $"{methodName}.backfillEnabled", expectedBackfill, logic.TryGetValue("backfillEnabled", out object backfill) ? backfill : null);

            if (!logic.TryGetValue("matchDefinition", out object defObj) || !(defObj is Dictionary<string, object> def))
            {
                result.Failures.Add($"{methodName}.matchDefinition missing or invalid");
                return;
            }

            if (!def.TryGetValue("teams", out object teamsObj) || !(teamsObj is List<object> teams))
            {
                result.Failures.Add($"{methodName}.teams missing or invalid");
                return;
            }

            if (teams.Count == expectedTeamCount)
            {
                result.Passes.Add($"{methodName} has expected team count: {expectedTeamCount}");
            }
            else
            {
                result.Failures.Add($"{methodName} team count expected {expectedTeamCount}, got {teams.Count}");
            }
        }

        private static void ValidateUgsSetupValidatorContract(ValidationResult result)
        {
            try
            {
                Type validatorType = FindType("CS2Prototype.Editor.UGS.UgsSetupValidator");
                if (validatorType == null)
                {
                    result.Failures.Add("UgsSetupValidator type not found");
                    return;
                }

                AssertStaticMethodExists(result, validatorType, "ValidateUgsSetup");
                AssertStaticMethodExists(result, validatorType, "CreateDefaultUgsConfigAsset");

                // Check MenuItem attributes exist on expected methods (compile-time/editor metadata contract).
                CheckMenuItem(result, validatorType, "ValidateUgsSetup", "CS2 Prototype/UGS/Validate UGS Setup");
                CheckMenuItem(result, validatorType, "CreateDefaultUgsConfigAsset", "CS2 Prototype/UGS/Create Default UgsConfig Asset");
            }
            catch (Exception ex)
            {
                result.Failures.Add($"UgsSetupValidator contract validation threw exception: {ex.Message}");
            }
        }

        private static void ValidateUgsAuthServiceContract(ValidationResult result)
        {
            try
            {
                Type authType = FindType("CS2Prototype.Network.UGS.Auth.UgsAuthService");
                if (authType == null)
                {
                    result.Failures.Add("UgsAuthService type not found");
                    return;
                }

                AssertInstancePropertyExists(result, authType, "IsSignedIn", typeof(bool));
                AssertInstancePropertyExists(result, authType, "PlayerId", typeof(string));
                AssertInstancePropertyExists(result, authType, "DisplayName", typeof(string));
                AssertInstanceMethodExists(result, authType, "SignInAnonymouslyAsync");
                AssertInstanceMethodExists(result, authType, "SetDisplayNameAsync");

                object instance = Activator.CreateInstance(authType);
                object isSignedIn = authType.GetProperty("IsSignedIn")?.GetValue(instance);
                if (isSignedIn is bool signedIn && !signedIn)
                {
                    result.Passes.Add("UgsAuthService default IsSignedIn is false in editor/test context");
                }
                else
                {
                    result.Failures.Add("UgsAuthService default IsSignedIn was not false; environment/package define may be active");
                }
            }
            catch (Exception ex)
            {
                result.Failures.Add($"UgsAuthService contract validation threw exception: {ex.Message}");
            }
        }

        private static void ValidateUgsMatchmakerServiceContract(ValidationResult result)
        {
            try
            {
                Type mmType = FindType("CS2Prototype.Network.UGS.Matchmaking.UgsMatchmakerService");
                if (mmType == null)
                {
                    result.Failures.Add("UgsMatchmakerService type not found");
                    return;
                }

                AssertInstanceMethodExists(result, mmType, "CreateTicketAsync");
                AssertInstanceMethodExists(result, mmType, "GetTicketStatusAsync");
                AssertInstanceMethodExists(result, mmType, "GetAssignmentAsync");
                AssertInstanceMethodExists(result, mmType, "CancelTicketAsync");
                AssertInstanceMethodExists(result, mmType, "ResetLocalState");
                AssertInstancePropertyExists(result, mmType, "CurrentTicketId", typeof(string));
                AssertInstancePropertyExists(result, mmType, "HasActiveTicket", typeof(bool));

                object instance = Activator.CreateInstance(mmType);
                mmType.GetMethod("ResetLocalState")?.Invoke(instance, null);
                object ticketId = mmType.GetProperty("CurrentTicketId")?.GetValue(instance);
                object hasActive = mmType.GetProperty("HasActiveTicket")?.GetValue(instance);

                if (ticketId is string s && string.IsNullOrEmpty(s) && hasActive is bool b && !b)
                {
                    result.Passes.Add("UgsMatchmakerService.ResetLocalState clears local ticket state");
                }
                else
                {
                    result.Failures.Add("UgsMatchmakerService.ResetLocalState did not clear local ticket state as expected");
                }
            }
            catch (Exception ex)
            {
                result.Failures.Add($"UgsMatchmakerService contract validation threw exception: {ex.Message}");
            }
        }

        private static void ValidateRuntimeDefaultsAndSecurity(ValidationResult result)
        {
            try
            {
                CheckEqual(result, "UgsConfig.DefaultEnvironment is production", UgsConfig.ProductionEnvironment, UgsConfig.DefaultEnvironment);

                // VivoxSpeechToTextService/UgsAuthService are define-gated
                // (UNITY_SERVICES_VIVOX / UNITY_SERVICES_AUTHENTICATION); resolve by
                // reflection so a missing package becomes a Failure, not CS0246.
                Type sttType = FindType("CS2Prototype.Network.UGS.Vivox.VivoxSpeechToTextService");
                if (sttType == null)
                {
                    result.Failures.Add("VivoxSpeechToTextService type not found (UNITY_SERVICES_VIVOX may be inactive)");
                }
                else
                {
                    // VivoxSpeechToTextService(bool enabled = false): pass the arg
                    // explicitly; Activator.CreateInstance(type) does not bind
                    // constructors with only optional parameters.
                    object stt = Activator.CreateInstance(sttType, false);
                    object sttEnabled = sttType.GetProperty("IsEnabled")?.GetValue(stt);
                    CheckEqual(result, "VivoxSpeechToTextService default IsEnabled is false", false, sttEnabled);
                }

                Type authType = FindType("CS2Prototype.Network.UGS.Auth.UgsAuthService");
                if (authType == null)
                {
                    result.Failures.Add("UgsAuthService type not found (UNITY_SERVICES_AUTHENTICATION may be inactive)");
                }
                else
                {
                    AssertInstanceMethodExists(result, authType, "SignUpWithUsernamePasswordAsync");
                    AssertInstanceMethodExists(result, authType, "SignInWithUsernamePasswordAsync");
                }

                var validator = new CS2Prototype.Network.UGS.Security.HostAuthorityValidator();
                var invalidPurchase = CS2Prototype.Network.UGS.Security.PurchaseValidationRequest.CreateDefault(1, "ak47", 2700, 800);
                var purchaseResult = validator.ValidatePurchase(invalidPurchase);
                CheckEqual(result, "HostAuthorityValidator rejects insufficient money purchase", false, purchaseResult.IsAccepted);

                var rateLimiter = new CS2Prototype.Network.UGS.Security.NetworkRateLimiter();
                rateLimiter.SetRule("test_action", CS2Prototype.Network.UGS.Security.NetworkRateLimitRule.PerWindow(1, 10.0));
                bool firstAllowed = rateLimiter.TryConsume("peer1", "test_action").Allowed;
                bool secondAllowed = rateLimiter.TryConsume("peer1", "test_action").Allowed;
                if (firstAllowed && !secondAllowed)
                    result.Passes.Add("NetworkRateLimiter enforces burst window limit");
                else
                    result.Failures.Add($"NetworkRateLimiter burst check failed (first={firstAllowed}, second={secondAllowed})");
            }
            catch (Exception ex)
            {
                result.Failures.Add($"Runtime defaults and security validation threw exception: {ex.Message}");
            }
        }

        private static void CheckMenuItem(ValidationResult result, Type type, string methodName, string expectedMenuPath)
        {
            MethodInfo method = type.GetMethod(methodName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            if (method == null)
            {
                result.Failures.Add($"MenuItem check failed: method not found {type.FullName}.{methodName}");
                return;
            }

            MenuItem attr = method.GetCustomAttributes(typeof(MenuItem), false).OfType<MenuItem>().FirstOrDefault();
            if (attr == null)
            {
                result.Failures.Add($"Missing MenuItem attribute on {type.Name}.{methodName}");
                return;
            }

            if (string.Equals(attr.menuItem, expectedMenuPath, StringComparison.Ordinal))
            {
                result.Passes.Add($"MenuItem present: {type.Name}.{methodName} -> {expectedMenuPath}");
            }
            else
            {
                result.Failures.Add($"MenuItem path mismatch on {type.Name}.{methodName}: expected '{expectedMenuPath}', got '{attr.menuItem}'");
            }
        }

        private static void CheckEnumValue<TEnum>(ValidationResult result, string name, int expectedValue) where TEnum : struct
        {
            try
            {
                if (!Enum.TryParse(name, false, out TEnum parsed))
                {
                    result.Failures.Add($"{typeof(TEnum).Name} missing enum value: {name}");
                    return;
                }

                int actual = Convert.ToInt32((object)parsed);
                if (actual == expectedValue)
                {
                    result.Passes.Add($"{typeof(TEnum).Name}.{name} == {expectedValue}");
                }
                else
                {
                    result.Failures.Add($"{typeof(TEnum).Name}.{name} expected {expectedValue}, got {actual}");
                }
            }
            catch (Exception ex)
            {
                result.Failures.Add($"Enum check failed for {typeof(TEnum).Name}.{name}: {ex.Message}");
            }
        }

        private static void CheckEnumValueByType(ValidationResult result, Type enumType, string name, int expectedValue)
        {
            try
            {
                if (enumType == null || !enumType.IsEnum)
                {
                    result.Failures.Add($"{enumType?.Name} missing enum value: {name}");
                    return;
                }

                object parsed = Enum.Parse(enumType, name, false);
                int actual = Convert.ToInt32(parsed);
                if (actual == expectedValue)
                {
                    result.Passes.Add($"{enumType.Name}.{name} == {expectedValue}");
                }
                else
                {
                    result.Failures.Add($"{enumType.Name}.{name} expected {expectedValue}, got {actual}");
                }
            }
            catch (Exception ex)
            {
                result.Failures.Add($"Enum check failed for {enumType?.Name}.{name}: {ex.Message}");
            }
        }

        private static void CheckEqual(ValidationResult result, string label, object expected, object actual)
        {
            bool equal = Equals(expected, actual);
            if (equal)
            {
                result.Passes.Add($"{label} == {FormatValue(expected)}");
            }
            else
            {
                result.Failures.Add($"{label} expected {FormatValue(expected)}, got {FormatValue(actual)}");
            }
        }

        private static string FormatValue(object value)
        {
            if (value == null) return "null";
            if (value is string s) return "\"" + s + "\"";
            return value.ToString();
        }

        private static void AssertStaticMethodExists(ValidationResult result, Type type, string methodName)
        {
            MethodInfo method = type.GetMethod(methodName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            if (method != null)
            {
                result.Passes.Add($"Static method exists: {type.Name}.{methodName}");
            }
            else
            {
                result.Failures.Add($"Missing static method: {type.Name}.{methodName}");
            }
        }

        private static void AssertInstanceMethodExists(ValidationResult result, Type type, string methodName)
        {
            MethodInfo method = type.GetMethod(methodName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (method != null)
            {
                result.Passes.Add($"Instance method exists: {type.Name}.{methodName}");
            }
            else
            {
                result.Failures.Add($"Missing instance method: {type.Name}.{methodName}");
            }
        }

        private static void AssertInstancePropertyExists(ValidationResult result, Type type, string propertyName, Type expectedType)
        {
            PropertyInfo prop = type.GetProperty(propertyName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (prop == null)
            {
                result.Failures.Add($"Missing instance property: {type.Name}.{propertyName}");
                return;
            }

            if (expectedType == null || prop.PropertyType == expectedType)
            {
                result.Passes.Add($"Instance property exists: {type.Name}.{propertyName} ({prop.PropertyType.Name})");
            }
            else
            {
                result.Failures.Add($"Property type mismatch: {type.Name}.{propertyName} expected {expectedType.Name}, got {prop.PropertyType.Name}");
            }
        }

        private static void AssertStaticMemberExists(ValidationResult result, Type type, string memberName, MemberTypes memberTypes)
        {
            MemberInfo[] members = type.GetMember(memberName, memberTypes, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            if (members != null && members.Length > 0)
            {
                result.Passes.Add($"Static member exists: {type.Name}.{memberName}");
            }
            else
            {
                result.Failures.Add($"Missing static member: {type.Name}.{memberName}");
            }
        }

        private static object InvokePrivateStatic(Type type, string methodName, params object[] args)
        {
            MethodInfo method = type.GetMethod(methodName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            if (method == null)
            {
                throw new MissingMethodException(type.FullName, methodName);
            }

            return method.Invoke(null, args);
        }

        private static Type FindType(string fullName)
        {
            if (string.IsNullOrWhiteSpace(fullName))
            {
                return null;
            }

            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type type = assembly.GetType(fullName);
                if (type != null)
                {
                    return type;
                }
            }

            Type fallback = Type.GetType(fullName);
            if (fallback != null)
            {
                return fallback;
            }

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
                    if (string.Equals(type.FullName, fullName, StringComparison.Ordinal))
                    {
                        return type;
                    }
                }
            }

            return null;
        }

        /// <summary>
        /// Minimal compile-safe stub for NetworkServiceSelector validation.
        /// Implements the current INetworkGameService contract; if the interface changes,
        /// compilation will surface required updates.
        /// </summary>
        private sealed class StubNetworkGameService : INetworkGameService
        {
            private readonly Dictionary<int, RemotePlayerAvatar> _remotePlayers = new Dictionary<int, RemotePlayerAvatar>();

            public bool IsAvailable { get; }

            public StubNetworkGameService(bool isAvailable)
            {
                IsAvailable = isAvailable;
            }

            public bool IsOnlineActive => false;
            public bool IsHost => false;
            public bool IsClient => false;
            public bool IsJoined => false;
            public bool IsConnecting => false;
            public int LocalPeerId => -1;
            public string LocalPlayerName => string.Empty;
            public string LocalTeam => string.Empty;
            public string CurrentMapId { get; set; } = string.Empty;
            public string RoomCode => string.Empty;
            public string InviteCode => string.Empty;
            public string StatusMessage => string.Empty;

            public int LocalOnlineKills => 0;
            public int LocalOnlineDeaths => 0;

            public Dictionary<int, RemotePlayerAvatar> RemotePlayers => _remotePlayers;

            public event Action<string> OnHostReady;
            public event Action OnClientJoined;
            public event Action<string> OnConnectionFailed;
            public event Action<string> OnStatusChanged;
            public event Action<int, string, string> OnPeerJoined;
            public event Action<int> OnPeerLeft;

            public event Action<int, int, int, float, float, int, bool> OnRoundStartReceived;
            public event Action<int, int, int, float, bool, bool, int, bool, Vector3, string, float> OnRoundSyncReceived;
            public event Action<bool, int, int, string> OnRoundEndReceived;

            public event Action<Vector3, string, int> OnBombPlantedReceived;
            public event Action<int, string> OnBombDefuseRequested;
            public event Action<Vector3> OnBombExplodedReceived;

            public void StartHostAsync(string playerName, string team, string mapId = "mirage") { }
            public void JoinByCodeAsync(string inviteCode, string playerName, string team) { }
            public void Disconnect() { }

            public void SendHitToRemote(int targetPeerId, float damage, string weaponName, bool isHeadshot) { }
            public void SendShootSound(Vector3 origin, SoundType soundType) { }

            public void BroadcastRoundStart(int roundNum, int ctScore, int tScore, float freezeSecs, float roundSecs, int bombCarrierPeerId, bool isWarmup) { }
            public void SendRoundSyncToPeer(int targetPeerId, int roundNum, int ctScore, int tScore, float timeRem, bool isFreeze, bool isWarmup, int bombCarrierPeerId, bool bombPlanted, Vector3 bombPos, string bombSite, float bombTimeRem) { }
            public void BroadcastRoundEnd(bool ctWon, int ctScore, int tScore, string bannerMsg) { }
            public void SendBombPlanted(Vector3 pos, string siteName) { }
            public void SendBombDefused() { }
            public void BroadcastBombExploded(Vector3 pos) { }

            private void SuppressWarnings()
            {
                OnHostReady?.Invoke(string.Empty);
                OnClientJoined?.Invoke();
                OnConnectionFailed?.Invoke(string.Empty);
                OnStatusChanged?.Invoke(string.Empty);
                OnPeerJoined?.Invoke(0, string.Empty, string.Empty);
                OnPeerLeft?.Invoke(0);
                OnRoundStartReceived?.Invoke(0, 0, 0, 0f, 0f, 0, false);
                OnRoundSyncReceived?.Invoke(0, 0, 0, 0f, false, false, 0, false, Vector3.zero, string.Empty, 0f);
                OnRoundEndReceived?.Invoke(false, 0, 0, string.Empty);
                OnBombPlantedReceived?.Invoke(Vector3.zero, string.Empty, 0);
                OnBombDefuseRequested?.Invoke(0, string.Empty);
                OnBombExplodedReceived?.Invoke(Vector3.zero);
            }
        }

#if UNITY_INCLUDE_TESTS
        public class UgsIntegrationNUnitTests
        {
            [Test]
            public void ManifestContainsRequiredUgsPackages()
            {
                ValidationResult result = new ValidationResult();
                ValidateManifestPackages(result);
                Assert.IsEmpty(result.Failures, string.Join("\n", result.Failures));
            }

            [Test]
            public void ExpectedUgsTypesExist()
            {
                ValidationResult result = new ValidationResult();
                ValidateExpectedTypes(result);
                Assert.IsEmpty(result.Failures, string.Join("\n", result.Failures));
            }

            [Test]
            public void UgsConfigDefaultsAndCloneAreValid()
            {
                ValidationResult result = new ValidationResult();
                ValidateUgsConfigDefaults(result);
                Assert.IsEmpty(result.Failures, string.Join("\n", result.Failures));
            }

            [Test]
            public void UgsBootstrapContractIsValid()
            {
                ValidationResult result = new ValidationResult();
                ValidateUgsBootstrapContract(result);
                Assert.IsEmpty(result.Failures, string.Join("\n", result.Failures));
            }

            [Test]
            public void NetworkServiceSelectorFallsBackToLegacy()
            {
                ValidationResult result = new ValidationResult();
                ValidateNetworkServiceSelector(result);
                Assert.IsEmpty(result.Failures, string.Join("\n", result.Failures));
            }

            [Test]
            public void MatchmakingQueueSchemasAreWellFormed()
            {
                ValidationResult result = new ValidationResult();
                ValidateMatchmakingQueueSchemaExporter(result);
                Assert.IsEmpty(result.Failures, string.Join("\n", result.Failures));
            }

            [Test]
            public void UgsServicesExposeExpectedContracts()
            {
                ValidationResult result = new ValidationResult();
                ValidateUgsAuthServiceContract(result);
                ValidateUgsMatchmakerServiceContract(result);
                Assert.IsEmpty(result.Failures, string.Join("\n", result.Failures));
            }
        }
#endif
    }
}
#endif