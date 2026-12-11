#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using CS2Prototype.Core;
using CS2Prototype.Multiplayer;
using CS2Prototype.Network.UGS.Core;
using CS2Prototype.Network.UGS.Matchmaking;
using CS2Prototype.Network.UGS.Security;
using CS2Prototype.Network.UGS.Sessions;
using CS2Prototype.Network.UGS.Vivox;
using CS2Prototype.UI;
using CS2Prototype.UI.UGS;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace CS2Prototype.Editor.UGS
{
    /// <summary>
    /// Editor utility that creates and wires UGS runtime objects into the active scene
    /// and optionally into prefabs. Safe to run repeatedly (idempotent).
    /// </summary>
    public static class UgsSceneBuilder
    {
        private const string MenuRoot = "CS2 Prototype/UGS/Scene Builder/";
        private const string DefaultScenePath = "Assets/Scenes/CS2Prototype.unity";
        private const string RuntimeRootName = "UGS_Runtime";
        private const string RuntimePrefabFolder = "Assets/Prefabs/UGS";
        private const string RuntimePrefabPath = RuntimePrefabFolder + "/UGS_Runtime.prefab";

        [MenuItem("CS2 Prototype/UGS/Run Full Batch Setup And Tests")]
        public static void RunFullBatchSetupAndTests()
        {
            Debug.Log("=== [UgsSceneBuilder] Starting RunFullBatchSetupAndTests ===");

            UgsLobbyUiBuilder.BuildAll();
            UgsVoiceUiBuilder.BuildAll();
            CreateOrWireRuntimeInScene();
            WireReferencesInScene();
            CreateOrUpdateRuntimePrefab();
            UgsSetupValidator.ValidateUgsSetup();

            var integrationResult = UgsIntegrationTests.RunValidation();
            Debug.Log(integrationResult.BuildReport());
            if (!integrationResult.Success)
                throw new Exception($"UgsIntegrationTests failed ({integrationResult.Failures.Count} failures).");

            CompetitiveTestSuite.RunAllTests();
            Debug.Log("=== [UgsSceneBuilder] Finished RunFullBatchSetupAndTests (GREEN) ===");
        }

        [MenuItem(MenuRoot + "Create Or Wire Runtime In Scene")]
        public static void CreateOrWireRuntimeInScene()
        {
            Scene activeScene = EnsurePrototypeSceneLoaded();
            if (!activeScene.IsValid() || !activeScene.isLoaded)
            {
                Debug.LogError("[UgsSceneBuilder] No valid active scene is loaded.");
                if (!Application.isBatchMode)
                    EditorUtility.DisplayDialog("UGS Scene Builder", "No valid active scene is loaded.", "OK");
                return;
            }

            int addedComponents = 0;
            int wiredReferences = 0;
            var warnings = new List<string>();

            GameObject root = FindOrCreateRuntimeRoot(out bool createdRoot);
            Undo.RegisterFullObjectHierarchyUndo(root, createdRoot ? "Create UGS Runtime Root" : "Wire UGS Runtime Root");

            // Core bootstrap/installer & NGO/Relay transport
            UgsBootstrap bootstrap = GetOrAddComponent<UgsBootstrap>(root, ref addedComponents);
            UgsRuntimeInstaller installer = GetOrAddComponent<UgsRuntimeInstaller>(root, ref addedComponents);
            UnityTransport unityTransport = GetOrAddComponent<UnityTransport>(root, ref addedComponents);
            NetworkManager networkManager = GetOrAddComponent<NetworkManager>(root, ref addedComponents);
            if (networkManager != null && unityTransport != null)
            {
                if (networkManager.NetworkConfig == null)
                    networkManager.NetworkConfig = new NetworkConfig();
                if (networkManager.NetworkConfig.NetworkTransport != unityTransport)
                {
                    networkManager.NetworkConfig.NetworkTransport = unityTransport;
                    wiredReferences++;
                }
            }
            HostAuthorityValidator authorityValidator = GetOrAddComponent<HostAuthorityValidator>(root, ref addedComponents);
            UgsNetworkGameService ugsNetworkService = GetOrAddComponent<UgsNetworkGameService>(root, ref addedComponents);

            // Matchmaking / session / vivox runtime services
            GameManagerMatchmakingBridge matchmakingBridge = GetOrAddComponent<GameManagerMatchmakingBridge>(root, ref addedComponents);
            UgsMatchResultReporter matchResultReporter = GetOrAddComponent<UgsMatchResultReporter>(root, ref addedComponents);
            UgsWarmupQueueBridge warmupQueueBridge = GetOrAddComponent<UgsWarmupQueueBridge>(root, ref addedComponents);
            UgsHostMigrationService hostMigrationService = GetOrAddComponent<UgsHostMigrationService>(root, ref addedComponents);
            UgsLegacyNetworkBridge legacyBridge = GetOrAddComponent<UgsLegacyNetworkBridge>(root, ref addedComponents);
            UgsLobbyFlowCoordinator lobbyCoordinator = GetOrAddComponent<UgsLobbyFlowCoordinator>(root, ref addedComponents);
            UgsVivoxCoordinator vivoxCoordinator = GetOrAddComponent<UgsVivoxCoordinator>(root, ref addedComponents);

            // Enable UGS networking on GameManager (keeping legacy fallback enabled)
            GameManager gm = FindFirstInScene<GameManager>();
            if (gm != null && !gm.useUgsNetworking)
            {
                Undo.RecordObject(gm, "Enable UGS Networking on GameManager");
                gm.useUgsNetworking = true;
                EditorUtility.SetDirty(gm);
                wiredReferences++;
            }

            // Wire references safely.
            wiredReferences += WireGameManagerReferences(matchmakingBridge, warnings);
            wiredReferences += WireHostMigrationReferences(hostMigrationService, warnings);
            wiredReferences += WireLegacyNetworkBridgeReferences(legacyBridge, warnings);
            wiredReferences += WireSceneUiPanels(warnings);

            if (!PlayerSettings.runInBackground)
            {
                PlayerSettings.runInBackground = true;
            }

            // Ensure deterministic ordering/name only for our own root; never
            // rename/reorder a foreign object adopted via the Bootstrap fallback.
            if (createdRoot || root.name == RuntimeRootName)
            {
                root.name = RuntimeRootName;
                root.transform.SetAsFirstSibling();
            }

            EditorSceneManager.MarkSceneDirty(activeScene);
            EditorUtility.SetDirty(root);
            if (bootstrap != null) EditorUtility.SetDirty(bootstrap);
            if (installer != null) EditorUtility.SetDirty(installer);
            if (matchmakingBridge != null) EditorUtility.SetDirty(matchmakingBridge);
            if (matchResultReporter != null) EditorUtility.SetDirty(matchResultReporter);
            if (warmupQueueBridge != null) EditorUtility.SetDirty(warmupQueueBridge);
            if (hostMigrationService != null) EditorUtility.SetDirty(hostMigrationService);
            if (legacyBridge != null) EditorUtility.SetDirty(legacyBridge);

            string summary =
                $"UGS runtime wired in scene '{activeScene.name}'.\n\n" +
                $"Root: {RuntimeRootName}\n" +
                $"Components added: {addedComponents}\n" +
                $"References wired: {wiredReferences}\n" +
                $"Warnings: {warnings.Count}";

            Debug.Log("[UgsSceneBuilder] " + summary.Replace("\n", " | "));
            for (int i = 0; i < warnings.Count; i++)
            {
                Debug.LogWarning("[UgsSceneBuilder] " + warnings[i]);
            }

            if (warnings.Count > 0)
            {
                summary += "\n\n" + string.Join("\n- ", PrependDash(warnings));
            }

            if (Application.isBatchMode)
                EditorSceneManager.SaveScene(activeScene);

            if (!Application.isBatchMode)
                EditorUtility.DisplayDialog("UGS Scene Builder", summary, "OK");
        }

        [MenuItem(MenuRoot + "Wire References In Scene")]
        public static void WireReferencesInScene()
        {
            Scene activeScene = EnsurePrototypeSceneLoaded();
            if (!activeScene.IsValid() || !activeScene.isLoaded)
            {
                Debug.LogError("[UgsSceneBuilder] No valid active scene is loaded.");
                if (!Application.isBatchMode)
                    EditorUtility.DisplayDialog("UGS Scene Builder", "No valid active scene is loaded.", "OK");
                return;
            }

            int wiredReferences = 0;
            int scannedComponents = 0;
            var warnings = new List<string>();

            var seenBridges = new HashSet<GameManagerMatchmakingBridge>();
            GameManagerMatchmakingBridge[] bridges = FindAllInScene<GameManagerMatchmakingBridge>();
            for (int i = 0; i < bridges.Length; i++)
            {
                if (!seenBridges.Add(bridges[i]))
                    continue;
                scannedComponents++;
                wiredReferences += WireGameManagerReferences(bridges[i], warnings);
            }

            UgsHostMigrationService[] migrationServices = FindAllInScene<UgsHostMigrationService>();
            for (int i = 0; i < migrationServices.Length; i++)
            {
                scannedComponents++;
                wiredReferences += WireHostMigrationReferences(migrationServices[i], warnings);
            }

            // Also wire GameManager reference on any bridge discovered through runtime root children.
            GameObject runtimeRoot = FindRuntimeRoot();
            if (runtimeRoot != null)
            {
                var rootBridges = runtimeRoot.GetComponentsInChildren<GameManagerMatchmakingBridge>(true);
                for (int i = 0; i < rootBridges.Length; i++)
                {
                    if (!seenBridges.Add(rootBridges[i]))
                        continue;
                    scannedComponents++;
                    wiredReferences += WireGameManagerReferences(rootBridges[i], warnings);
                }

                var seenLegacyBridges = new HashSet<UgsLegacyNetworkBridge>();
                var legacyBridges = runtimeRoot.GetComponentsInChildren<UgsLegacyNetworkBridge>(true);
                for (int i = 0; i < legacyBridges.Length; i++)
                {
                    if (!seenLegacyBridges.Add(legacyBridges[i]))
                        continue;
                    scannedComponents++;
                    wiredReferences += WireLegacyNetworkBridgeReferences(legacyBridges[i], warnings);
                }
            }

            wiredReferences += WireSceneUiPanels(warnings);

            if (wiredReferences > 0)
            {
                EditorSceneManager.MarkSceneDirty(activeScene);
            }

            string summary =
                $"UGS references wired in scene '{activeScene.name}'.\n\n" +
                $"Components scanned: {scannedComponents}\n" +
                $"References wired: {wiredReferences}\n" +
                $"Warnings: {warnings.Count}";

            Debug.Log("[UgsSceneBuilder] " + summary.Replace("\n", " | "));
            for (int i = 0; i < warnings.Count; i++)
            {
                Debug.LogWarning("[UgsSceneBuilder] " + warnings[i]);
            }

            if (warnings.Count > 0)
            {
                summary += "\n\n" + string.Join("\n- ", PrependDash(warnings));
            }

            if (Application.isBatchMode && activeScene.isDirty)
                EditorSceneManager.SaveScene(activeScene);

            if (!Application.isBatchMode)
                EditorUtility.DisplayDialog("UGS Scene Builder", summary, "OK");
        }

        [MenuItem(MenuRoot + "Create Or Update Runtime Prefab")]
        public static void CreateOrUpdateRuntimePrefab()
        {
            Scene activeScene = EnsurePrototypeSceneLoaded();
            if (!activeScene.IsValid() || !activeScene.isLoaded)
            {
                Debug.LogError("[UgsSceneBuilder] No valid active scene is loaded.");
                if (!Application.isBatchMode)
                    EditorUtility.DisplayDialog("UGS Scene Builder", "No valid active scene is loaded.", "OK");
                return;
            }

            GameObject runtimeRoot = FindRuntimeRoot();
            if (runtimeRoot == null)
            {
                // Create in scene first so prefab reflects the expected runtime wiring.
                CreateOrWireRuntimeInScene();
                runtimeRoot = FindRuntimeRoot();
            }

            if (runtimeRoot == null)
            {
                Debug.LogError("[UgsSceneBuilder] Unable to locate or create UGS runtime root for prefab creation.");
                if (!Application.isBatchMode)
                    EditorUtility.DisplayDialog("UGS Scene Builder", "Unable to locate or create UGS runtime root.", "OK");
                return;
            }

            EnsureFolder(RuntimePrefabFolder);

            GameObject existingPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(RuntimePrefabPath);
            bool created = existingPrefab == null;
            InteractionMode interactionMode = Application.isBatchMode
                ? InteractionMode.AutomatedAction
                : InteractionMode.UserAction;
            GameObject prefabAsset = PrefabUtility.SaveAsPrefabAssetAndConnect(runtimeRoot, RuntimePrefabPath, interactionMode);

            if (prefabAsset == null)
            {
                Debug.LogError($"[UgsSceneBuilder] Failed to create/update prefab at {RuntimePrefabPath}.");
                if (!Application.isBatchMode)
                    EditorUtility.DisplayDialog("UGS Scene Builder", $"Failed to create/update prefab:\n{RuntimePrefabPath}", "OK");
                return;
            }

            EditorUtility.SetDirty(prefabAsset);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            if (Application.isBatchMode)
                EditorSceneManager.SaveScene(activeScene);

            string action = created ? "Created" : "Updated";
            Debug.Log($"[UgsSceneBuilder] {action} UGS runtime prefab: {RuntimePrefabPath}");
            if (!Application.isBatchMode)
                EditorUtility.DisplayDialog("UGS Scene Builder", $"{action} UGS runtime prefab:\n{RuntimePrefabPath}", "OK");
            Selection.activeObject = prefabAsset;
        }

        private static Scene EnsurePrototypeSceneLoaded()
        {
            Scene activeScene = SceneManager.GetActiveScene();
            if (activeScene.IsValid() && activeScene.isLoaded && activeScene.path == DefaultScenePath)
            {
                return activeScene;
            }

            if (Application.isPlaying)
                throw new InvalidOperationException("[UgsSceneBuilder] Must run in Edit Mode; cannot switch scenes while playing.");

            string defaultSceneFullPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", DefaultScenePath));
            if (!File.Exists(defaultSceneFullPath))
            {
                // Never silently wire/save a different scene: signal "no valid scene"
                // so callers show their existing dialog/error and save nothing.
                Debug.LogError($"[UgsSceneBuilder] Default scene not found at '{DefaultScenePath}'; refusing to use scene '{activeScene.path}'.");
                return default;
            }

            if (Application.isBatchMode)
            {
                for (int i = 0; i < SceneManager.sceneCount; i++)
                {
                    Scene openScene = SceneManager.GetSceneAt(i);
                    if (openScene.isLoaded && openScene.isDirty)
                        throw new InvalidOperationException(
                            $"[UgsSceneBuilder] Scene '{openScene.path}' has unsaved changes in batch mode; refusing to discard it.");
                }
            }
            else if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return default;
            }

            return EditorSceneManager.OpenScene(DefaultScenePath, OpenSceneMode.Single);
        }

        private static GameObject FindOrCreateRuntimeRoot(out bool created)
        {
            GameObject root = FindRuntimeRoot();
            if (root != null)
            {
                created = false;
                return root;
            }

            root = new GameObject(RuntimeRootName);
            Undo.RegisterCreatedObjectUndo(root, "Create UGS Runtime Root");
            created = true;
            return root;
        }

        private static GameObject FindRuntimeRoot()
        {
            // Prefer an exact-name object anywhere in the active scene, including
            // inactive roots (GameObject.Find only sees active objects).
            Scene activeScene = SceneManager.GetActiveScene();
            if (activeScene.IsValid() && activeScene.isLoaded)
            {
                foreach (GameObject sceneRoot in activeScene.GetRootGameObjects())
                {
                    if (sceneRoot.name == RuntimeRootName)
                        return sceneRoot;

                    foreach (Transform child in sceneRoot.GetComponentsInChildren<Transform>(true))
                    {
                        if (child.name == RuntimeRootName)
                            return child.gameObject;
                    }
                }
            }

            // Fallback: any object that already hosts a core UGS bootstrap component
            // (adopted as-is; callers must not rename/reorder it).
            UgsBootstrap bootstrap = FindFirstInSceneIncludingInactive<UgsBootstrap>();
            if (bootstrap != null)
            {
                return bootstrap.gameObject;
            }

            UgsRuntimeInstaller installer = FindFirstInSceneIncludingInactive<UgsRuntimeInstaller>();
            if (installer != null)
            {
                return installer.gameObject;
            }

            return null;
        }

        private static T FindFirstInSceneIncludingInactive<T>() where T : Component
        {
            Scene activeScene = SceneManager.GetActiveScene();
#if UNITY_2023_1_OR_NEWER
            T[] found = UnityEngine.Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None);
#else
            T[] found = UnityEngine.Object.FindObjectsOfType<T>(true);
#endif
            for (int i = 0; i < found.Length; i++)
            {
                if (found[i] != null && found[i].gameObject.scene == activeScene)
                    return found[i];
            }
            return null;
        }

        private static T GetOrAddComponent<T>(GameObject target, ref int addedComponents) where T : Component
        {
            if (target == null)
            {
                return null;
            }

            T existing = target.GetComponent<T>();
            if (existing != null)
            {
                return existing;
            }

            T added = Undo.AddComponent<T>(target);
            if (added != null)
            {
                addedComponents++;
            }

            return added;
        }

        private static int WireGameManagerReferences(GameManagerMatchmakingBridge bridge, List<string> warnings)
        {
            if (bridge == null)
            {
                return 0;
            }

            int wired = 0;
            GameManager gm = bridge.gameManager != null ? bridge.gameManager : FindFirstInScene<GameManager>();
            if (gm == null)
            {
                warnings?.Add("GameManager not found in scene; GameManagerMatchmakingBridge.gameManager was not wired.");
                return 0;
            }

            SerializedObject so = new SerializedObject(bridge);
            SerializedProperty gmProp = so.FindProperty("gameManager");
            if (gmProp != null && gmProp.propertyType == SerializedPropertyType.ObjectReference)
            {
                if (gmProp.objectReferenceValue != gm)
                {
                    Undo.RecordObject(bridge, "Wire UGS Matchmaking Bridge GameManager");
                    gmProp.objectReferenceValue = gm;
                    so.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(bridge);
                    wired++;
                }
            }

            // If bridge is on a different object than GameManager, keep it near runtime root but don't move scene objects around.
            return wired;
        }

        private static int WireHostMigrationReferences(UgsHostMigrationService migrationService, List<string> warnings)
        {
            if (migrationService == null)
            {
                return 0;
            }

            int wired = 0;
            SerializedObject so = new SerializedObject(migrationService);

            GameManager gm = FindFirstInScene<GameManager>();
            if (gm != null)
            {
                wired += SetObjectReferenceIfDifferent(so, migrationService, "GameManagerObject", gm.gameObject, "Wire UGS Host Migration GameManagerObject");
            }
            else
            {
                warnings?.Add("GameManager not found in scene; UgsHostMigrationService.GameManagerObject was not wired.");
            }

            // Optional legacy/online manager. Wire by type name to avoid hard dependency on assembly naming issues.
            GameObject onlineManagerGo = FindOnlineManagerGameObject();
            if (onlineManagerGo != null)
            {
                wired += SetObjectReferenceIfDifferent(so, migrationService, "OnlineManagerObject", onlineManagerGo, "Wire UGS Host Migration OnlineManagerObject");
            }

            if (wired > 0)
            {
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(migrationService);
            }

            return wired;
        }

        private static int WireLegacyNetworkBridgeReferences(UgsLegacyNetworkBridge bridge, List<string> warnings)
        {
            if (bridge == null)
                return 0;

            OnlineMultiplayerManager legacy = FindFirstInScene<OnlineMultiplayerManager>();
            if (legacy == null)
            {
                warnings?.Add("OnlineMultiplayerManager not found in scene; UgsLegacyNetworkBridge.legacyManager was not wired.");
                return 0;
            }

            SerializedObject so = new SerializedObject(bridge);
            int wired = SetObjectReferenceIfDifferent(so, bridge, "legacyManager", legacy, "Wire UGS LegacyNetworkBridge legacyManager");
            if (wired > 0)
            {
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(bridge);
            }

            return wired;
        }

        private static int WireSceneUiPanels(List<string> warnings)
        {
            const string uiPrefabDir = "Assets/Prefabs/UI/UGS";
            int wired = 0;

            MainMenuController mainMenu = FindFirstInScene<MainMenuController>();
            if (mainMenu != null)
            {
                Transform menuParent = mainMenu.mainMenuRoot != null
                    ? mainMenu.mainMenuRoot.transform
                    : (mainMenu.GetComponentInParent<Canvas>()?.transform ?? mainMenu.transform);

                GameObject ugsLobbyRoot = FindOrCreateChild(menuParent, "UGS_LobbyPanels");
                if (ugsLobbyRoot.activeSelf)
                    ugsLobbyRoot.SetActive(false);

                EnsureUiPanelInstance(ugsLobbyRoot.transform, uiPrefabDir + "/AuthPanel.prefab", "AuthPanel", false);
                GameObject roomListGo = EnsureUiPanelInstance(ugsLobbyRoot.transform, uiPrefabDir + "/LobbyRoomListPanel.prefab", "LobbyRoomListPanel", true);
                GameObject createRoomGo = EnsureUiPanelInstance(ugsLobbyRoot.transform, uiPrefabDir + "/CreateRoomPanel.prefab", "CreateRoomPanel", false);
                GameObject joinRoomGo = EnsureUiPanelInstance(ugsLobbyRoot.transform, uiPrefabDir + "/JoinRoomPanel.prefab", "JoinRoomPanel", false);
                GameObject partyGo = EnsureUiPanelInstance(ugsLobbyRoot.transform, uiPrefabDir + "/PartyLobbyPanel.prefab", "PartyLobbyPanel", false);
                EnsureUiPanelInstance(ugsLobbyRoot.transform, uiPrefabDir + "/MatchmakingPanel.prefab", "MatchmakingPanel", false);
                EnsureUiPanelInstance(ugsLobbyRoot.transform, uiPrefabDir + "/MatchFoundPanel.prefab", "MatchFoundPanel", false);
                EnsureUiPanelInstance(ugsLobbyRoot.transform, uiPrefabDir + "/VoiceSettingsPanel.prefab", "VoiceSettingsPanel", false);

                SerializedObject menuSo = new SerializedObject(mainMenu);
                int menuWired = 0;
                menuWired += SetObjectReferenceIfDifferent(menuSo, mainMenu, "ugsLobbyPanelRoot", ugsLobbyRoot, "Wire MainMenu ugsLobbyPanelRoot");
                if (roomListGo != null)
                    menuWired += SetObjectReferenceIfDifferent(menuSo, mainMenu, "lobbyRoomListPresenter", roomListGo.GetComponent<LobbyRoomListPresenter>(), "Wire MainMenu lobbyRoomListPresenter");
                if (createRoomGo != null)
                    menuWired += SetObjectReferenceIfDifferent(menuSo, mainMenu, "createRoomPanelController", createRoomGo.GetComponent<CreateRoomPanelController>(), "Wire MainMenu createRoomPanelController");
                if (joinRoomGo != null)
                    menuWired += SetObjectReferenceIfDifferent(menuSo, mainMenu, "joinRoomPanelController", joinRoomGo.GetComponent<JoinRoomPanelController>(), "Wire MainMenu joinRoomPanelController");
                if (partyGo != null)
                    menuWired += SetObjectReferenceIfDifferent(menuSo, mainMenu, "partyLobbyPanelController", partyGo.GetComponent<PartyLobbyPanelController>(), "Wire MainMenu partyLobbyPanelController");

                if (mainMenu.onlineTabPanel != null)
                {
                    GameObject quickBar = FindOrCreateChild(mainMenu.onlineTabPanel.transform, "UGS_QuickBar");
                    RectTransform qbRect = quickBar.GetComponent<RectTransform>();
                    qbRect.anchorMin = new Vector2(0f, 0f);
                    qbRect.anchorMax = new Vector2(1f, 0f);
                    qbRect.pivot = new Vector2(0.5f, 0f);
                    qbRect.sizeDelta = new Vector2(-40f, 44f);
                    qbRect.anchoredPosition = new Vector2(0f, 14f);
                    if (quickBar.GetComponent<HorizontalLayoutGroup>() == null)
                    {
                        var hlg = quickBar.AddComponent<HorizontalLayoutGroup>();
                        hlg.spacing = 8f;
                        hlg.childControlWidth = true;
                        hlg.childControlHeight = true;
                        hlg.childForceExpandWidth = true;
                        hlg.childForceExpandHeight = true;
                    }

                    Button createBtn = FindOrCreateQuickButton(quickBar.transform, "UgsCreateRoomBtn", "UGS Create Room");
                    Button joinBtn = FindOrCreateQuickButton(quickBar.transform, "UgsJoinRoomBtn", "UGS Join Room");
                    Button refreshBtn = FindOrCreateQuickButton(quickBar.transform, "UgsRefreshLobbyBtn", "UGS Refresh");
                    Button leaveBtn = FindOrCreateQuickButton(quickBar.transform, "UgsLeaveLobbyBtn", "UGS Leave");

                    menuWired += SetObjectReferenceIfDifferent(menuSo, mainMenu, "ugsCreateRoomBtn", createBtn, "Wire MainMenu ugsCreateRoomBtn");
                    menuWired += SetObjectReferenceIfDifferent(menuSo, mainMenu, "ugsJoinRoomBtn", joinBtn, "Wire MainMenu ugsJoinRoomBtn");
                    menuWired += SetObjectReferenceIfDifferent(menuSo, mainMenu, "ugsRefreshLobbyBtn", refreshBtn, "Wire MainMenu ugsRefreshLobbyBtn");
                    menuWired += SetObjectReferenceIfDifferent(menuSo, mainMenu, "ugsLeaveLobbyBtn", leaveBtn, "Wire MainMenu ugsLeaveLobbyBtn");
                }

                if (menuWired > 0)
                {
                    menuSo.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(mainMenu);
                    wired += menuWired;
                }
            }
            else
            {
                warnings?.Add("MainMenuController not found in scene; UGS lobby UI panels were not wired.");
            }

            HUDController hud = FindFirstInScene<HUDController>();
            if (hud != null)
            {
                Transform hudParent = hud.GetComponentInParent<Canvas>()?.transform ?? hud.transform;
                GameObject ugsHudRoot = FindOrCreateChild(hudParent, "UGS_HudPanels");

                GameObject voiceHudGo = EnsureUiPanelInstance(ugsHudRoot.transform, uiPrefabDir + "/VoiceHudPanel.prefab", "VoiceHudPanel", true);
                GameObject scoreboardVoiceGo = EnsureUiPanelInstance(ugsHudRoot.transform, uiPrefabDir + "/ScoreboardVoicePanel.prefab", "ScoreboardVoicePanel", false);
                GameObject chatPanelGo = EnsureUiPanelInstance(ugsHudRoot.transform, uiPrefabDir + "/ChatPanel.prefab", "ChatPanel", false);

                SerializedObject hudSo = new SerializedObject(hud);
                int hudWired = 0;
                if (voiceHudGo != null)
                    hudWired += SetObjectReferenceIfDifferent(hudSo, hud, "voiceHudController", voiceHudGo.GetComponent<VoiceHudController>(), "Wire HUD voiceHudController");
                if (scoreboardVoiceGo != null)
                    hudWired += SetObjectReferenceIfDifferent(hudSo, hud, "scoreboardVoiceController", scoreboardVoiceGo.GetComponent<ScoreboardVoiceController>(), "Wire HUD scoreboardVoiceController");
                if (chatPanelGo != null)
                    hudWired += SetObjectReferenceIfDifferent(hudSo, hud, "chatPanelController", chatPanelGo.GetComponent<ChatPanelController>(), "Wire HUD chatPanelController");

                if (hudWired > 0)
                {
                    hudSo.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(hud);
                    wired += hudWired;
                }
            }
            else
            {
                warnings?.Add("HUDController not found in scene; UGS voice/chat HUD panels were not wired.");
            }

            return wired;
        }

        private static GameObject FindOrCreateChild(Transform parent, string name)
        {
            if (parent != null)
            {
                Transform existing = parent.Find(name);
                if (existing != null)
                    return existing.gameObject;
            }

            GameObject go = new GameObject(name, typeof(RectTransform));
            if (parent != null)
            {
                go.transform.SetParent(parent, false);
            }

            RectTransform rect = go.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            Undo.RegisterCreatedObjectUndo(go, "Create " + name);
            return go;
        }

        private static Button FindOrCreateQuickButton(Transform parent, string name, string label)
        {
            Transform existing = parent.Find(name);
            if (existing != null)
            {
                Button existingBtn = existing.GetComponent<Button>();
                if (existingBtn != null) return existingBtn;
            }

            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            Image img = go.GetComponent<Image>();
            img.color = new Color(0.18f, 0.36f, 0.54f, 0.95f);

            GameObject textGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
            textGo.transform.SetParent(go.transform, false);
            RectTransform tRect = textGo.GetComponent<RectTransform>();
            tRect.anchorMin = Vector2.zero;
            tRect.anchorMax = Vector2.one;
            tRect.offsetMin = Vector2.zero;
            tRect.offsetMax = Vector2.zero;
            Text t = textGo.GetComponent<Text>();
            t.text = label;
            t.alignment = TextAnchor.MiddleCenter;
            t.color = Color.white;
            t.fontSize = 14;
            t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            Undo.RegisterCreatedObjectUndo(go, "Create " + name);
            return go.GetComponent<Button>();
        }

        private static GameObject EnsureUiPanelInstance(Transform parent, string prefabPath, string objectName, bool activeByDefault)
        {
            if (parent != null)
            {
                Transform existing = parent.Find(objectName);
                if (existing != null)
                    return existing.gameObject;
            }

            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab == null)
            {
                Debug.LogWarning($"[UgsSceneBuilder] Missing UI prefab at '{prefabPath}'. Run Lobby/Voice UI builders first.");
                return null;
            }

            GameObject instance = PrefabUtility.InstantiatePrefab(prefab, parent) as GameObject;
            if (instance != null)
            {
                instance.name = objectName;
                instance.SetActive(activeByDefault);
                Undo.RegisterCreatedObjectUndo(instance, "Instantiate " + objectName);
            }

            return instance;
        }

        private static int SetObjectReferenceIfDifferent(SerializedObject so, UnityEngine.Object target, string propertyName, UnityEngine.Object value, string undoName)
        {
            if (so == null || target == null || string.IsNullOrEmpty(propertyName))
            {
                return 0;
            }

            SerializedProperty prop = so.FindProperty(propertyName);
            if (prop == null || prop.propertyType != SerializedPropertyType.ObjectReference)
            {
                Debug.LogWarning($"[UgsSceneBuilder] Serialized property '{propertyName}' on {target.GetType().Name} was not found or is not an ObjectReference; reference not wired.");
                return 0;
            }

            if (prop.objectReferenceValue == value)
            {
                return 0;
            }

            Undo.RecordObject(target, undoName);
            prop.objectReferenceValue = value;
            return 1;
        }

        private static GameObject FindOnlineManagerGameObject()
        {
            // Try direct type first (common case in this project).
            Type directType = Type.GetType("CS2Prototype.Multiplayer.OnlineMultiplayerManager, Assembly-CSharp")
                ?? Type.GetType("CS2Prototype.Multiplayer.OnlineMultiplayerManager");
            if (directType != null)
            {
                Component c = FindFirstComponentInScene(directType);
                if (c != null)
                {
                    return c.gameObject;
                }
            }

            // Fallback scan for a component type name match.
            Component[] allComponents = GetAllSceneComponents();
            for (int i = 0; i < allComponents.Length; i++)
            {
                Component c = allComponents[i];
                if (c == null) continue;
                Type t = c.GetType();
                if (t != null && t.Name == "OnlineMultiplayerManager")
                {
                    return c.gameObject;
                }
            }

            return null;
        }

        private static Component FindFirstComponentInScene(Type type)
        {
            if (type == null) return null;

#if UNITY_2023_1_OR_NEWER
            UnityEngine.Object found = UnityEngine.Object.FindFirstObjectByType(type);
            return found as Component;
#else
            UnityEngine.Object found = UnityEngine.Object.FindObjectOfType(type);
            return found as Component;
#endif
        }

        private static T FindFirstInScene<T>() where T : UnityEngine.Object
        {
#if UNITY_2023_1_OR_NEWER
            return UnityEngine.Object.FindFirstObjectByType<T>();
#else
            return UnityEngine.Object.FindObjectOfType<T>();
#endif
        }

        private static T[] FindAllInScene<T>() where T : UnityEngine.Object
        {
#if UNITY_2023_1_OR_NEWER
            return UnityEngine.Object.FindObjectsByType<T>(FindObjectsSortMode.None);
#else
            return UnityEngine.Object.FindObjectsOfType<T>();
#endif
        }

        private static Component[] GetAllSceneComponents()
        {
#if UNITY_2023_1_OR_NEWER
            return UnityEngine.Object.FindObjectsByType<Component>(FindObjectsSortMode.None);
#else
            return UnityEngine.Object.FindObjectsOfType<Component>();
#endif
        }

        private static void EnsureFolder(string assetFolderPath)
        {
            if (string.IsNullOrWhiteSpace(assetFolderPath))
            {
                return;
            }

            string normalized = assetFolderPath.Replace("\\", "/").TrimEnd('/');
            if (AssetDatabase.IsValidFolder(normalized))
            {
                return;
            }

            string[] parts = normalized.Split('/');
            if (parts.Length == 0 || parts[0] != "Assets")
            {
                return;
            }

            string current = "Assets";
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

        private static List<string> PrependDash(List<string> items)
        {
            var result = new List<string>(items?.Count ?? 0);
            if (items == null)
            {
                return result;
            }

            for (int i = 0; i < items.Count; i++)
            {
                result.Add("- " + items[i]);
            }

            return result;
        }
    }
}
#endif
