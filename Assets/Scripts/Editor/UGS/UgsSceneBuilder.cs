#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using CS2Prototype.Core;
using CS2Prototype.Network.UGS.Core;
using CS2Prototype.Network.UGS.Matchmaking;
using CS2Prototype.Network.UGS.Sessions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CS2Prototype.Editor.UGS
{
    /// <summary>
    /// Editor utility that creates and wires UGS runtime objects into the active scene
    /// and optionally into prefabs. Safe to run repeatedly (idempotent).
    /// </summary>
    public static class UgsSceneBuilder
    {
        private const string MenuRoot = "CS2 Prototype/UGS/Scene Builder/";
        private const string RuntimeRootName = "UGS_Runtime";
        private const string RuntimePrefabFolder = "Assets/Prefabs/UGS";
        private const string RuntimePrefabPath = RuntimePrefabFolder + "/UGS_Runtime.prefab";

        [MenuItem(MenuRoot + "Create Or Wire Runtime In Scene")]
        public static void CreateOrWireRuntimeInScene()
        {
            Scene activeScene = SceneManager.GetActiveScene();
            if (!activeScene.IsValid() || !activeScene.isLoaded)
            {
                Debug.LogError("[UgsSceneBuilder] No valid active scene is loaded.");
                EditorUtility.DisplayDialog("UGS Scene Builder", "No valid active scene is loaded.", "OK");
                return;
            }

            int addedComponents = 0;
            int wiredReferences = 0;
            var warnings = new List<string>();

            GameObject root = FindOrCreateRuntimeRoot(out bool createdRoot);
            Undo.RegisterFullObjectHierarchyUndo(root, createdRoot ? "Create UGS Runtime Root" : "Wire UGS Runtime Root");

            // Core bootstrap/installer
            UgsBootstrap bootstrap = GetOrAddComponent<UgsBootstrap>(root, ref addedComponents);
            UgsRuntimeInstaller installer = GetOrAddComponent<UgsRuntimeInstaller>(root, ref addedComponents);

            // Matchmaking / session runtime services
            GameManagerMatchmakingBridge matchmakingBridge = GetOrAddComponent<GameManagerMatchmakingBridge>(root, ref addedComponents);
            UgsMatchResultReporter matchResultReporter = GetOrAddComponent<UgsMatchResultReporter>(root, ref addedComponents);
            UgsWarmupQueueBridge warmupQueueBridge = GetOrAddComponent<UgsWarmupQueueBridge>(root, ref addedComponents);
            UgsHostMigrationService hostMigrationService = GetOrAddComponent<UgsHostMigrationService>(root, ref addedComponents);

            // Wire references safely.
            wiredReferences += WireGameManagerReferences(matchmakingBridge, warnings);
            wiredReferences += WireHostMigrationReferences(hostMigrationService, warnings);

            // Ensure deterministic ordering/name (best effort).
            root.name = RuntimeRootName;
            root.transform.SetAsFirstSibling();

            EditorSceneManager.MarkSceneDirty(activeScene);
            EditorUtility.SetDirty(root);
            if (bootstrap != null) EditorUtility.SetDirty(bootstrap);
            if (installer != null) EditorUtility.SetDirty(installer);
            if (matchmakingBridge != null) EditorUtility.SetDirty(matchmakingBridge);
            if (matchResultReporter != null) EditorUtility.SetDirty(matchResultReporter);
            if (warmupQueueBridge != null) EditorUtility.SetDirty(warmupQueueBridge);
            if (hostMigrationService != null) EditorUtility.SetDirty(hostMigrationService);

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

            EditorUtility.DisplayDialog("UGS Scene Builder", summary, "OK");
        }

        [MenuItem(MenuRoot + "Wire References In Scene")]
        public static void WireReferencesInScene()
        {
            Scene activeScene = SceneManager.GetActiveScene();
            if (!activeScene.IsValid() || !activeScene.isLoaded)
            {
                Debug.LogError("[UgsSceneBuilder] No valid active scene is loaded.");
                EditorUtility.DisplayDialog("UGS Scene Builder", "No valid active scene is loaded.", "OK");
                return;
            }

            int wiredReferences = 0;
            int scannedComponents = 0;
            var warnings = new List<string>();

            GameManagerMatchmakingBridge[] bridges = FindAllInScene<GameManagerMatchmakingBridge>();
            for (int i = 0; i < bridges.Length; i++)
            {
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
            GameObject runtimeRoot = GameObject.Find(RuntimeRootName);
            if (runtimeRoot != null)
            {
                var rootBridges = runtimeRoot.GetComponentsInChildren<GameManagerMatchmakingBridge>(true);
                for (int i = 0; i < rootBridges.Length; i++)
                {
                    scannedComponents++;
                    wiredReferences += WireGameManagerReferences(rootBridges[i], warnings);
                }
            }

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

            EditorUtility.DisplayDialog("UGS Scene Builder", summary, "OK");
        }

        [MenuItem(MenuRoot + "Create Or Update Runtime Prefab")]
        public static void CreateOrUpdateRuntimePrefab()
        {
            Scene activeScene = SceneManager.GetActiveScene();
            if (!activeScene.IsValid() || !activeScene.isLoaded)
            {
                Debug.LogError("[UgsSceneBuilder] No valid active scene is loaded.");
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
                EditorUtility.DisplayDialog("UGS Scene Builder", "Unable to locate or create UGS runtime root.", "OK");
                return;
            }

            EnsureFolder(RuntimePrefabFolder);

            GameObject existingPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(RuntimePrefabPath);
            GameObject prefabAsset;
            bool created;
            if (existingPrefab == null)
            {
                prefabAsset = PrefabUtility.SaveAsPrefabAssetAndConnect(runtimeRoot, RuntimePrefabPath, InteractionMode.UserAction);
                created = true;
            }
            else
            {
                prefabAsset = PrefabUtility.SaveAsPrefabAssetAndConnect(runtimeRoot, RuntimePrefabPath, InteractionMode.UserAction);
                created = false;
            }

            if (prefabAsset == null)
            {
                Debug.LogError($"[UgsSceneBuilder] Failed to create/update prefab at {RuntimePrefabPath}.");
                EditorUtility.DisplayDialog("UGS Scene Builder", $"Failed to create/update prefab:\n{RuntimePrefabPath}", "OK");
                return;
            }

            EditorUtility.SetDirty(prefabAsset);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            string action = created ? "Created" : "Updated";
            Debug.Log($"[UgsSceneBuilder] {action} UGS runtime prefab: {RuntimePrefabPath}");
            EditorUtility.DisplayDialog("UGS Scene Builder", $"{action} UGS runtime prefab:\n{RuntimePrefabPath}", "OK");
            Selection.activeObject = prefabAsset;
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
            // Prefer exact-name object at scene root/anywhere.
            GameObject byName = GameObject.Find(RuntimeRootName);
            if (byName != null)
            {
                return byName;
            }

            // Fallback: any object that already hosts a core UGS bootstrap component.
            UgsBootstrap bootstrap = FindFirstInScene<UgsBootstrap>();
            if (bootstrap != null)
            {
                return bootstrap.gameObject;
            }

            UgsRuntimeInstaller installer = FindFirstInScene<UgsRuntimeInstaller>();
            if (installer != null)
            {
                return installer.gameObject;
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

        private static int SetObjectReferenceIfDifferent(SerializedObject so, UnityEngine.Object target, string propertyName, UnityEngine.Object value, string undoName)
        {
            if (so == null || target == null || string.IsNullOrEmpty(propertyName))
            {
                return 0;
            }

            SerializedProperty prop = so.FindProperty(propertyName);
            if (prop == null || prop.propertyType != SerializedPropertyType.ObjectReference)
            {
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
