using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using CS2Prototype.AI;
using CS2Prototype.Audio;
using CS2Prototype.Combat;
using CS2Prototype.Core;
using CS2Prototype.Multiplayer;
using CS2Prototype.Player;
using CS2Prototype.UI;
using CS2Prototype.Weapons;

/// <summary>
/// Builds the entire playable CS2-style prototype scene, materials, bot prefab,
/// player rig, HUD, buy menu, and build settings via Unity CLI (-executeMethod AutoSceneBuilder.BuildAndSaveScene).
/// </summary>
public static class AutoSceneBuilder
{
    private const string ScenePath = "Assets/Scenes/CS2Prototype.unity";
    private const string BotPrefabPath = "Assets/Prefabs/EnemyBot.prefab";

    [MenuItem("CS2 Prototype/Build And Save Scene")]
    public static void BuildAndSaveScene()
    {
        if (Application.isPlaying)
            throw new System.InvalidOperationException("[AutoSceneBuilder] BuildAndSaveScene must run in Edit Mode, not Play Mode.");

        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;

        if (Application.isBatchMode)
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene openScene = SceneManager.GetSceneAt(i);
                if (openScene.isLoaded && openScene.isDirty)
                    throw new System.InvalidOperationException(
                        $"[AutoSceneBuilder] Scene '{openScene.path}' has unsaved changes in batch mode; refusing to discard it via NewScene(Single).");
            }
        }

        EnsureDirectories();
        ConfigureXboxInputAxes();

        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // 1. Realistic Procedural PBR Textures + Normal Maps (512x512)
        Texture2D texFloor = GenerateAndSaveTexture("Assets/Textures/Tex_SandstoneFloor.png", GenerateSandstoneFloorTex(512));
        Texture2D texFloorN = GenerateAndSaveNormalMap("Assets/Textures/Tex_SandstoneFloor_N.png", texFloor, 2.2f);
        Texture2D texWall = GenerateAndSaveTexture("Assets/Textures/Tex_SandstoneWall.png", GenerateSandstoneWallTex(512));
        Texture2D texWallN = GenerateAndSaveNormalMap("Assets/Textures/Tex_SandstoneWall_N.png", texWall, 2.0f);
        Texture2D texTrim = GenerateAndSaveTexture("Assets/Textures/Tex_TerracottaTrim.png", GenerateTerracottaTex(512));
        Texture2D texWood = GenerateAndSaveTexture("Assets/Textures/Tex_WoodCrate.png", GenerateWoodCrateTex(512));
        Texture2D texWoodN = GenerateAndSaveNormalMap("Assets/Textures/Tex_WoodCrate_N.png", texWood, 2.4f);
        Texture2D texMetal = GenerateAndSaveTexture("Assets/Textures/Tex_MetalCrate.png", GenerateMetalCrateTex(512));
        Texture2D texMetalN = GenerateAndSaveNormalMap("Assets/Textures/Tex_MetalCrate_N.png", texMetal, 2.0f);
        Texture2D texRug = GenerateAndSaveTexture("Assets/Textures/Tex_CarpetRug.png", GenerateMoroccanRugTex(256));

        // Vertigo & Cache Realistic Textures
        Texture2D texConcreteFloor = GenerateAndSaveTexture("Assets/Textures/Tex_ConcreteFloor.png", GenerateConcreteTex(512, false));
        Texture2D texConcreteFloorN = GenerateAndSaveNormalMap("Assets/Textures/Tex_ConcreteFloor_N.png", texConcreteFloor, 2.2f);
        Texture2D texConcreteWall = GenerateAndSaveTexture("Assets/Textures/Tex_ConcreteWall.png", GenerateConcreteTex(512, true));
        Texture2D texConcreteWallN = GenerateAndSaveNormalMap("Assets/Textures/Tex_ConcreteWall_N.png", texConcreteWall, 2.4f);
        Texture2D texHazard = GenerateAndSaveTexture("Assets/Textures/Tex_HazardTrim.png", GenerateHazardStripeTex(256));
        Texture2D texAsphalt = GenerateAndSaveTexture("Assets/Textures/Tex_AsphaltFloor.png", GenerateAsphaltTex(512));
        Texture2D texAsphaltN = GenerateAndSaveNormalMap("Assets/Textures/Tex_AsphaltFloor_N.png", texAsphalt, 2.6f);
        Texture2D texIndWall = GenerateAndSaveTexture("Assets/Textures/Tex_IndustrialWall.png", GenerateIndustrialWallTex(512));
        Texture2D texIndWallN = GenerateAndSaveNormalMap("Assets/Textures/Tex_IndustrialWall_N.png", texIndWall, 2.2f);
        Texture2D texContainer = GenerateAndSaveTexture("Assets/Textures/Tex_ContainerGreen.png", GenerateContainerTex(512, new Color(0.22f, 0.28f, 0.22f)));
        Texture2D texContainerRed = GenerateAndSaveTexture("Assets/Textures/Tex_ContainerRed.png", GenerateContainerTex(512, new Color(0.42f, 0.19f, 0.16f)));

        Material matFloor = CreateOrUpdateMaterial("Assets/Materials/Mat_SandstoneFloor.mat", new Color(0.90f, 0.83f, 0.72f), 0.10f, texFloor, new Vector2(24f, 24f), texFloorN, 0.0f);
        Material matWall = CreateOrUpdateMaterial("Assets/Materials/Mat_SandstoneWall.mat", new Color(0.93f, 0.86f, 0.74f), 0.06f, texWall, new Vector2(4f, 2f), texWallN, 0.0f);
        Material matTrim = CreateOrUpdateMaterial("Assets/Materials/Mat_TrimAccent.mat", new Color(0.78f, 0.66f, 0.54f), 0.12f, texTrim, new Vector2(3f, 2f), null, 0.0f);
        Material matWood = CreateOrUpdateMaterial("Assets/Materials/Mat_CrateWood.mat", new Color(0.86f, 0.74f, 0.58f), 0.12f, texWood, Vector2.one, texWoodN, 0.0f);
        Material matMetal = CreateOrUpdateMaterial("Assets/Materials/Mat_CrateMetal.mat", new Color(0.82f, 0.84f, 0.86f), 0.42f, texMetal, Vector2.one, texMetalN, 0.65f);
        Material matRug = CreateOrUpdateMaterial("Assets/Materials/Mat_CarpetRug.mat", new Color(0.88f, 0.78f, 0.70f), 0.04f, texRug, new Vector2(1f, 2f), null, 0.0f);

        Material matVertigoFloor = CreateOrUpdateMaterial("Assets/Materials/Mat_VertigoFloor.mat", Color.white, 0.14f, texConcreteFloor, new Vector2(22f, 22f), texConcreteFloorN, 0.0f);
        Material matVertigoWall = CreateOrUpdateMaterial("Assets/Materials/Mat_VertigoWall.mat", Color.white, 0.10f, texConcreteWall, new Vector2(4f, 2f), texConcreteWallN, 0.0f);
        Material matVertigoSteel = CreateOrUpdateMaterial("Assets/Materials/Mat_VertigoSteel.mat", new Color(0.24f, 0.26f, 0.29f), 0.48f, texMetal, new Vector2(2f, 2f), texMetalN, 0.78f);
        Material matVertigoHazard = CreateOrUpdateMaterial("Assets/Materials/Mat_VertigoHazard.mat", Color.white, 0.18f, texHazard, new Vector2(6f, 1f), null, 0.0f);

        Material matCacheFloor = CreateOrUpdateMaterial("Assets/Materials/Mat_CacheFloor.mat", Color.white, 0.12f, texAsphalt, new Vector2(20f, 20f), texAsphaltN, 0.0f);
        Material matCacheWall = CreateOrUpdateMaterial("Assets/Materials/Mat_CacheWall.mat", Color.white, 0.08f, texIndWall, new Vector2(4f, 2f), texIndWallN, 0.0f);
        Material matCacheContainerG = CreateOrUpdateMaterial("Assets/Materials/Mat_CacheContainerGreen.mat", Color.white, 0.36f, texContainer, Vector2.one, texMetalN, 0.55f);
        Material matCacheContainerR = CreateOrUpdateMaterial("Assets/Materials/Mat_CacheContainerRed.mat", Color.white, 0.36f, texContainerRed, Vector2.one, texMetalN, 0.55f);

        Material matBotBody = CreateOrUpdateMaterial("Assets/Materials/Mat_BotBody.mat", new Color(0.42f, 0.40f, 0.30f), 0.12f);
        Material matBotHead = CreateOrUpdateMaterial("Assets/Materials/Mat_BotHead.mat", new Color(0.62f, 0.24f, 0.20f), 0.14f);

        // 2. Realistic Lighting & Atmosphere
        Light sunLight = CreateLighting();

        // 3. Build All 3 Playable Maps with Fixed Clustered T/CT Spawn Areas
        // ---- MAP 0: DE_MIRAGE ----
        GameObject mirageRoot = new GameObject("Map_Mirage");
        BuildMirageArena(mirageRoot.transform, matFloor, matWall, matTrim, matWood, matMetal, matRug);
        MapDefinition mirageDef = mirageRoot.AddComponent<MapDefinition>();
        mirageDef.mapId = "mirage";
        mirageDef.displayName = "DE_MIRAGE";
        mirageDef.subtitle = "Marrocos • A Site • Palace • Mid • Window • B Apps • Market";
        mirageDef.ctSpawnPoint = CreateMarker("PlayerSpawn_CT", new Vector3(16f, 0.15f, -31f), Quaternion.identity, mirageRoot.transform);
        mirageDef.tSpawnPoint = CreateMarker("PlayerSpawn_T", new Vector3(16f, 0.15f, 31f), Quaternion.Euler(0, 180, 0), mirageRoot.transform);
        mirageDef.tBotSpawnPoints = CreateClusteredSpawns("TBotSpawn", new Vector3(16f, 0.15f, 31f), Quaternion.Euler(0, 180, 0), mirageRoot.transform);
        mirageDef.ctBotSpawnPoints = CreateClusteredSpawns("CTBotSpawn", new Vector3(16f, 0.15f, -31f), Quaternion.identity, mirageRoot.transform);
        mirageDef.waypoints = new Transform[]
        {
            CreateMarker("WP_TopMid", new Vector3(1f, 0.1f, 18f), Quaternion.identity, mirageRoot.transform),
            CreateMarker("WP_MidCenter", new Vector3(0f, 0.1f, 3f), Quaternion.identity, mirageRoot.transform),
            CreateMarker("WP_Connector", new Vector3(12f, 0.1f, -3f), Quaternion.identity, mirageRoot.transform),
            CreateMarker("WP_Jungle", new Vector3(11f, 0.1f, -13f), Quaternion.identity, mirageRoot.transform),
            CreateMarker("WP_ASite", new Vector3(25f, 0.1f, -12f), Quaternion.identity, mirageRoot.transform),
            CreateMarker("WP_ARamp", new Vector3(27f, 0.1f, 6f), Quaternion.identity, mirageRoot.transform),
            CreateMarker("WP_Ticket", new Vector3(21f, 0.1f, -25f), Quaternion.identity, mirageRoot.transform),
            CreateMarker("WP_Short", new Vector3(-14f, 0.9f, 5f), Quaternion.identity, mirageRoot.transform),
            CreateMarker("WP_BSite", new Vector3(-27f, 0.1f, -5f), Quaternion.identity, mirageRoot.transform),
            CreateMarker("WP_Market", new Vector3(-20f, 0.1f, -20f), Quaternion.identity, mirageRoot.transform),
            CreateMarker("WP_CTMid", new Vector3(2f, 0.1f, -29f), Quaternion.identity, mirageRoot.transform)
        };
        mirageDef.bombSiteA = CreateMarker("BombSite_A", new Vector3(25f, 0.1f, -10f), Quaternion.identity, mirageRoot.transform);
        mirageDef.bombSiteB = CreateMarker("BombSite_B", new Vector3(-28f, 0.1f, -4f), Quaternion.identity, mirageRoot.transform);
        mirageDef.menuCamCenter = new Vector3(10f, 3f, -4f);
        mirageDef.menuCamRadius = 28f;
        mirageDef.menuCamHeight = 13f;
        mirageDef.sunColor = new Color(1.0f, 0.91f, 0.78f);
        mirageDef.sunIntensity = 1.25f;
        mirageDef.sunEuler = new Vector3(44f, -36f, 0f);
        mirageDef.skyColor = new Color(0.58f, 0.67f, 0.76f);
        mirageDef.ambientSky = new Color(0.42f, 0.49f, 0.58f);
        mirageDef.ambientEquator = new Color(0.42f, 0.37f, 0.31f);
        mirageDef.ambientGround = new Color(0.18f, 0.16f, 0.13f);
        mirageDef.fogColor = new Color(0.70f, 0.65f, 0.58f);
        mirageDef.fogDensity = 0.0052f;

        // ---- MAP 1: DE_VERTIGO ----
        GameObject vertigoRoot = new GameObject("Map_Vertigo");
        MapDefinition vertigoDef = BuildVertigoMap(vertigoRoot.transform, matVertigoFloor, matVertigoWall, matVertigoSteel, matVertigoHazard, matWood, matMetal);
        vertigoRoot.SetActive(false);

        // ---- MAP 2: DE_CACHE ----
        GameObject cacheRoot = new GameObject("Map_Cache");
        MapDefinition cacheDef = BuildCacheMap(cacheRoot.transform, matCacheFloor, matCacheWall, matVertigoSteel, matCacheContainerG, matCacheContainerR, matWood, matMetal);
        cacheRoot.SetActive(false);

        // ---- MAP 3: TRAINING ARENA ----
        GameObject trainingRoot = new GameObject("Map_Training");
        MapDefinition trainingDef = BuildTrainingArenaMap(trainingRoot.transform, matVertigoFloor, matVertigoWall, matVertigoSteel, matVertigoHazard, matWood);
        trainingRoot.SetActive(false);

        // Add Reflection Probes & Light Probe Groups for realistic PBR depth across all maps
        AddLightingProbes(mirageRoot.transform, new Vector3(12f, 4f, -4f), new Vector3(90f, 20f, 86f));
        AddLightingProbes(vertigoRoot.transform, new Vector3(0f, 4f, -4f), new Vector3(90f, 20f, 86f));
        AddLightingProbes(cacheRoot.transform, new Vector3(0f, 4f, -4f), new Vector3(90f, 20f, 86f));
        AddLightingProbes(trainingRoot.transform, new Vector3(0f, 4f, 6f), new Vector3(60f, 16f, 60f));

        // 5. Bot Prefab (separate Head 4x and Body 1x hitboxes)
        GameObject botPrefab = CreateBotPrefab(matBotBody, matBotHead);

        // 6. Player Rig & Cinematic Menu Camera
        GameObject player = CreatePlayer(mirageDef.ctSpawnPoint);
        Camera playerCam = player.GetComponentInChildren<Camera>();
        playerCam.clearFlags = CameraClearFlags.SolidColor;
        playerCam.backgroundColor = mirageDef.skyColor;
        SpectatorController spec = player.AddComponent<SpectatorController>();
        spec.spectatorCamera = playerCam;

        GameObject menuCamObj = new GameObject("MenuCamera");
        Camera menuCam = menuCamObj.AddComponent<Camera>();
        menuCam.fieldOfView = 60f;
        menuCam.clearFlags = CameraClearFlags.SolidColor;
        menuCam.backgroundColor = mirageDef.skyColor;
        menuCamObj.AddComponent<AudioListener>();
        menuCamObj.transform.position = new Vector3(32f, 14f, 14f);
        menuCamObj.transform.LookAt(new Vector3(12f, 3f, -4f));

        // 7. HUD + Buy Menu + CS2 Main Menu + Pause Menu + EventSystem
        CreateUIAndEventSystem(playerCam, menuCam, out HUDController hud, out BuyMenuController buyMenu);

        // 8. GameManager + ProceduralAudio + Multi-Map Registry
        GameObject gmObj = new GameObject("GameManager");
        gmObj.AddComponent<ProceduralAudio>();
        gmObj.AddComponent<OnlineMultiplayerManager>();
        GameManager gm = gmObj.AddComponent<GameManager>();
        gm.maps = new MapDefinition[] { mirageDef, vertigoDef, cacheDef, trainingDef };
        gm.directionalSun = sunLight;
        gm.botPrefab = botPrefab;
        gm.playerSpawnPoint = mirageDef.ctSpawnPoint;
        gm.tSpawnPoint = mirageDef.tSpawnPoint;
        gm.botSpawnPoints = mirageDef.tBotSpawnPoints;
        gm.ctBotSpawnPoints = mirageDef.ctBotSpawnPoints;
        gm.waypoints = mirageDef.waypoints;
        gm.bombSiteA = mirageDef.bombSiteA;
        gm.bombSiteB = mirageDef.bombSiteB;

        // Save Scene & Register in Build Settings
        EditorSceneManager.SaveScene(scene, ScenePath);
        AddSceneToBuildSettings(ScenePath);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log("[AutoSceneBuilder] Cena CS2Prototype criada e salva com sucesso em " + ScenePath);
    }

    private static void EnsureDirectories()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Textures")) AssetDatabase.CreateFolder("Assets", "Textures");
        if (!AssetDatabase.IsValidFolder("Assets/Materials")) AssetDatabase.CreateFolder("Assets", "Materials");
        if (!AssetDatabase.IsValidFolder("Assets/Prefabs")) AssetDatabase.CreateFolder("Assets", "Prefabs");
        if (!AssetDatabase.IsValidFolder("Assets/Scenes")) AssetDatabase.CreateFolder("Assets", "Scenes");
    }

    private static Texture2D GenerateAndSaveTexture(string assetPath, Texture2D tex)
    {
        byte[] png = tex.EncodeToPNG();
        Object.DestroyImmediate(tex);
        File.WriteAllBytes(assetPath, png);
        AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
        TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (importer != null)
        {
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.filterMode = FilterMode.Bilinear;
            importer.anisoLevel = 4;
            importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
    }

    private static Texture2D GenerateSandstoneFloorTex(int size)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGB24, true);
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float n = Mathf.PerlinNoise(x * 0.06f, y * 0.06f) * 0.14f + Mathf.PerlinNoise(x * 0.22f, y * 0.22f) * 0.05f;
                int row = y / 64;
                int offsetX = (row % 2 == 0) ? x : (x + 32) % size;
                bool grout = (y % 64 < 3) || (offsetX % 64 < 3);
                Color baseCol = grout
                    ? new Color(0.56f, 0.49f, 0.38f)
                    : new Color(0.80f + n - 0.08f, 0.72f + n - 0.08f, 0.57f + n - 0.08f);
                tex.SetPixel(x, y, baseCol);
            }
        }
        tex.Apply();
        return tex;
    }

    private static Texture2D GenerateSandstoneWallTex(int size)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGB24, true);
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float plaster = Mathf.PerlinNoise(x * 0.04f + 5f, y * 0.04f + 5f) * 0.14f;
                float grit = Mathf.PerlinNoise(x * 0.28f, y * 0.28f) * 0.05f;
                float band = (y % 64 < 2) ? -0.07f : 0f;
                float bottomWear = y < 38 ? -0.08f * (1f - y / 38f) : 0f;
                float v = plaster + grit + band + bottomWear - 0.06f;
                tex.SetPixel(x, y, new Color(
                    Mathf.Clamp01(0.80f + v),
                    Mathf.Clamp01(0.69f + v),
                    Mathf.Clamp01(0.52f + v)));
            }
        }
        tex.Apply();
        return tex;
    }

    private static Texture2D GenerateTerracottaTex(int size)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGB24, true);
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float n = Mathf.PerlinNoise(x * 0.09f, y * 0.09f) * 0.10f;
                bool border = (x % 32 < 2) || (y % 32 < 2);
                bool diamond = Mathf.Abs((x % 32) - 16) + Mathf.Abs((y % 32) - 16) == 10;
                Color c = border
                    ? new Color(0.45f, 0.22f, 0.14f)
                    : (diamond ? new Color(0.84f, 0.65f, 0.42f) : new Color(0.70f + n, 0.37f + n * 0.7f, 0.24f + n * 0.5f));
                tex.SetPixel(x, y, c);
            }
        }
        tex.Apply();
        return tex;
    }

    private static Texture2D GenerateWoodCrateTex(int size)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGB24, true);
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float grain = Mathf.PerlinNoise(x * 0.03f, y * 0.22f) * 0.12f;
                bool frame = x < 22 || x > size - 23 || y < 22 || y > size - 23;
                bool diag = Mathf.Abs(x - y) < 12;
                bool plankGap = (y % 32 < 2) && !frame;
                Color c;
                if (plankGap) c = new Color(0.24f, 0.15f, 0.07f);
                else if (frame || diag) c = new Color(0.47f + grain, 0.31f + grain * 0.7f, 0.16f + grain * 0.4f);
                else c = new Color(0.58f + grain, 0.40f + grain * 0.7f, 0.22f + grain * 0.4f);
                tex.SetPixel(x, y, c);
            }
        }
        tex.Apply();
        return tex;
    }

    private static Texture2D GenerateMetalCrateTex(int size)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGB24, true);
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float rib = Mathf.Sin((x / (float)size) * Mathf.PI * 16f) * 0.07f;
                float wear = Mathf.PerlinNoise(x * 0.12f, y * 0.12f) * 0.07f;
                bool edge = x < 12 || x > size - 13 || y < 12 || y > size - 13;
                float b = edge ? -0.08f : rib + wear;
                tex.SetPixel(x, y, new Color(
                    Mathf.Clamp01(0.30f + b),
                    Mathf.Clamp01(0.35f + b),
                    Mathf.Clamp01(0.40f + b)));
            }
        }
        tex.Apply();
        return tex;
    }

    private static Texture2D GenerateMoroccanRugTex(int size)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGB24, true);
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                bool outerBorder = x < 18 || x > size - 19 || y < 18 || y > size - 19;
                bool goldTrim = (x >= 18 && x < 26) || (x <= size - 19 && x > size - 27) || (y >= 18 && y < 26) || (y <= size - 19 && y > size - 27);
                bool motif = ((x / 16 + y / 16) % 2 == 0) && (Mathf.Abs((x % 16) - 8) + Mathf.Abs((y % 16) - 8) < 5);
                Color c = outerBorder
                    ? new Color(0.32f, 0.08f, 0.08f)
                    : (goldTrim ? new Color(0.84f, 0.65f, 0.22f) : (motif ? new Color(0.76f, 0.56f, 0.20f) : new Color(0.56f, 0.13f, 0.12f)));
                tex.SetPixel(x, y, c);
            }
        }
        tex.Apply();
        return tex;
    }

    private static Texture2D GenerateAndSaveNormalMap(string assetPath, Texture2D sourceAlbedo, float strength)
    {
        // Read pixels from source asset file (sourceAlbedo may be non-readable after import)
        string fullSrcPath = AssetDatabase.GetAssetPath(sourceAlbedo);
        Texture2D readable = new Texture2D(2, 2, TextureFormat.RGB24, false);
        readable.LoadImage(File.ReadAllBytes(fullSrcPath));

        int w = readable.width;
        int h = readable.height;
        Texture2D normal = new Texture2D(w, h, TextureFormat.RGB24, true);

        for (int y = 0; y < h; y++)
        {
            int ym = (y - 1 + h) % h;
            int yp = (y + 1) % h;
            for (int x = 0; x < w; x++)
            {
                int xm = (x - 1 + w) % w;
                int xp = (x + 1) % w;
                float hL = readable.GetPixel(xm, y).grayscale;
                float hR = readable.GetPixel(xp, y).grayscale;
                float hD = readable.GetPixel(x, ym).grayscale;
                float hU = readable.GetPixel(x, yp).grayscale;

                Vector3 n = new Vector3((hL - hR) * strength, (hD - hU) * strength, 1f).normalized;
                normal.SetPixel(x, y, new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f));
            }
        }
        normal.Apply();
        byte[] png = normal.EncodeToPNG();
        Object.DestroyImmediate(normal);
        Object.DestroyImmediate(readable);

        File.WriteAllBytes(assetPath, png);
        AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
        TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (importer != null)
        {
            importer.textureType = TextureImporterType.NormalMap;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.filterMode = FilterMode.Bilinear;
            importer.anisoLevel = 4;
            importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
    }

    private static Texture2D GenerateConcreteTex(int size, bool wallPanels)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGB24, true);
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float n1 = Mathf.PerlinNoise(x * 0.025f + 3f, y * 0.025f + 7f) * 0.14f;
                float n2 = Mathf.PerlinNoise(x * 0.11f + 11f, y * 0.11f + 2f) * 0.07f;
                float grain = Mathf.PerlinNoise(x * 0.35f, y * 0.35f) * 0.04f;
                float stain = Mathf.PerlinNoise(x * 0.012f + 20f, y * 0.04f) * 0.08f;
                float seam = 0f;
                if (wallPanels)
                {
                    if ((x % 128 < 3) || (y % 128 < 3)) seam = -0.10f;
                    // Formwork tie holes
                    int lx = x % 128, ly = y % 128;
                    if ((lx > 28 && lx < 34 && ly > 28 && ly < 34) || (lx > 92 && lx < 98 && ly > 92 && ly < 98)) seam = -0.14f;
                }
                else
                {
                    if ((x % 128 < 2) || (y % 128 < 2)) seam = -0.07f;
                }
                float baseTone = wallPanels ? 0.50f : 0.44f;
                float v = Mathf.Clamp01(baseTone + n1 + n2 + grain - stain + seam - 0.08f);
                tex.SetPixel(x, y, new Color(v, v * 0.99f, v * 0.97f));
            }
        }
        tex.Apply();
        return tex;
    }

    private static Texture2D GenerateHazardStripeTex(int size)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGB24, true);
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float grit = Mathf.PerlinNoise(x * 0.15f, y * 0.15f) * 0.10f - 0.05f;
                bool yellow = ((x + y) / 28) % 2 == 0;
                Color c = yellow
                    ? new Color(Mathf.Clamp01(0.72f + grit), Mathf.Clamp01(0.56f + grit), Mathf.Clamp01(0.14f + grit))
                    : new Color(Mathf.Clamp01(0.15f + grit), Mathf.Clamp01(0.15f + grit), Mathf.Clamp01(0.16f + grit));
                tex.SetPixel(x, y, c);
            }
        }
        tex.Apply();
        return tex;
    }

    private static Texture2D GenerateAsphaltTex(int size)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGB24, true);
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float macro = Mathf.PerlinNoise(x * 0.02f + 1f, y * 0.02f + 4f) * 0.10f;
                float gravel = Mathf.PerlinNoise(x * 0.42f, y * 0.42f) * 0.09f;
                float crack = Mathf.Abs(Mathf.PerlinNoise(x * 0.05f + 9f, y * 0.05f + 9f) - 0.5f) < 0.012f ? -0.10f : 0f;
                float v = Mathf.Clamp01(0.26f + macro + gravel + crack - 0.05f);
                tex.SetPixel(x, y, new Color(v * 0.97f, v * 0.99f, v * 1.02f));
            }
        }
        tex.Apply();
        return tex;
    }

    private static Texture2D GenerateIndustrialWallTex(int size)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGB24, true);
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float plaster = Mathf.PerlinNoise(x * 0.03f + 2f, y * 0.03f + 8f) * 0.13f;
                float grime = Mathf.PerlinNoise(x * 0.18f, y * 0.18f) * 0.06f;
                float lowerBand = y < 140 ? -0.10f : 0f;
                bool stripe = y >= 140 && y < 152;
                float bottomDirt = y < 48 ? -0.09f * (1f - y / 48f) : 0f;
                if (stripe)
                {
                    tex.SetPixel(x, y, new Color(0.24f + grime, 0.30f + grime, 0.25f + grime));
                }
                else
                {
                    float v = Mathf.Clamp01(0.55f + plaster + grime + lowerBand + bottomDirt - 0.08f);
                    tex.SetPixel(x, y, new Color(v * 0.96f, v * 0.98f, v * 0.94f));
                }
            }
        }
        tex.Apply();
        return tex;
    }

    private static Texture2D GenerateContainerTex(int size, Color tint)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGB24, true);
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float rib = Mathf.Sin((x / (float)size) * Mathf.PI * 24f) * 0.06f;
                float rust = Mathf.PerlinNoise(x * 0.08f + 5f, y * 0.08f + 3f);
                bool frame = x < 16 || x > size - 17 || y < 16 || y > size - 17;
                float f = frame ? -0.07f : rib;
                Color c = new Color(
                    Mathf.Clamp01(tint.r + f + (rust > 0.72f ? 0.10f : 0f)),
                    Mathf.Clamp01(tint.g + f + (rust > 0.72f ? 0.03f : 0f)),
                    Mathf.Clamp01(tint.b + f));
                tex.SetPixel(x, y, c);
            }
        }
        tex.Apply();
        return tex;
    }

    private static Material CreateOrUpdateMaterial(string path, Color color, float smoothness, Texture2D mainTex = null, Vector2? tiling = null, Texture2D normalMap = null, float metallic = 0f)
    {
        Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");

        Material mat = existing != null ? existing : new Material(shader);
        mat.shader = shader;
        mat.color = color;
        mat.enableInstancing = true; // GPU Instancing for reduced draw calls
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
        if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", smoothness);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);

        Vector2 scale = tiling ?? Vector2.one;
        if (mainTex != null)
        {
            if (mat.HasProperty("_BaseMap"))
            {
                mat.SetTexture("_BaseMap", mainTex);
                mat.SetTextureScale("_BaseMap", scale);
            }
            if (mat.HasProperty("_MainTex"))
            {
                mat.SetTexture("_MainTex", mainTex);
                mat.SetTextureScale("_MainTex", scale);
            }
        }

        if (normalMap != null && mat.HasProperty("_BumpMap"))
        {
            mat.EnableKeyword("_NORMALMAP");
            mat.SetTexture("_BumpMap", normalMap);
            mat.SetTextureScale("_BumpMap", scale);
            if (mat.HasProperty("_BumpScale")) mat.SetFloat("_BumpScale", 0.85f);
        }

        if (existing != null)
        {
            EditorUtility.SetDirty(mat);
            return mat;
        }

        AssetDatabase.CreateAsset(mat, path);
        return mat;
    }

    private static Light CreateLighting()
    {
        GameObject lightObj = new GameObject("Directional Light");
        Light light = lightObj.AddComponent<Light>();
        light.type = LightType.Directional;
        light.color = new Color(1.0f, 0.91f, 0.78f);
        light.intensity = 1.25f;
        light.shadows = LightShadows.Soft;
        light.shadowStrength = 0.82f;
        lightObj.transform.rotation = Quaternion.Euler(44f, -36f, 0f);

        // Subtle cool sky-bounce fill light (no shadows) for grounded PBR depth
        GameObject fillObj = new GameObject("SkyFillLight");
        Light fill = fillObj.AddComponent<Light>();
        fill.type = LightType.Directional;
        fill.color = new Color(0.62f, 0.72f, 0.86f);
        fill.intensity = 0.28f;
        fill.shadows = LightShadows.None;
        fillObj.transform.rotation = Quaternion.Euler(35f, 145f, 0f);

        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.42f, 0.49f, 0.58f);
        RenderSettings.ambientEquatorColor = new Color(0.42f, 0.37f, 0.31f);
        RenderSettings.ambientGroundColor = new Color(0.18f, 0.16f, 0.13f);

        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = new Color(0.70f, 0.65f, 0.58f);
        RenderSettings.fogDensity = 0.0052f;
        return light;
    }

    private static Transform[] CreateClusteredSpawns(string prefix, Vector3 center, Quaternion rot, Transform parent)
    {
        // Fixed 2x3 tactical spawn formation inside the team's spawn zone (no scattered bots!)
        Vector3[] offsets = new Vector3[]
        {
            new Vector3(-3.0f, 0f, -1.4f),
            new Vector3( 0.0f, 0f, -1.4f),
            new Vector3( 3.0f, 0f, -1.4f),
            new Vector3(-3.0f, 0f,  1.4f),
            new Vector3( 0.0f, 0f,  1.4f),
            new Vector3( 3.0f, 0f,  1.4f)
        };
        Transform[] arr = new Transform[offsets.Length];
        for (int i = 0; i < offsets.Length; i++)
        {
            arr[i] = CreateMarker($"{prefix}_{i + 1}", center + offsets[i], rot, parent);
        }
        return arr;
    }

    private static void BuildMirageArena(Transform parent, Material matFloor, Material matWall, Material matTrim, Material matWood, Material matMetal, Material matRug)
    {
        // Main Ground (84m x 80m)
        CreateBox("Floor_Main", new Vector3(0f, -0.5f, 0f), new Vector3(84f, 1f, 80f), matFloor, parent);

        // Outer Perimeter Walls (6.5m high)
        CreateBox("Wall_North", new Vector3(0f, 3.25f, 40f), new Vector3(84f, 6.5f, 1.2f), matWall, parent);
        CreateBox("Wall_South", new Vector3(0f, 3.25f, -40f), new Vector3(84f, 6.5f, 1.2f), matWall, parent);
        CreateBox("Wall_East", new Vector3(42f, 3.25f, 0f), new Vector3(1.2f, 6.5f, 80f), matWall, parent);
        CreateBox("Wall_West", new Vector3(-42f, 3.25f, 0f), new Vector3(1.2f, 6.5f, 80f), matWall, parent);

        // ======================== A SITE & PALACE (EAST) ========================
        // A Site Floor Accent
        CreateBox("Trim_ASite", new Vector3(25f, 0.02f, -10f), new Vector3(14f, 0.04f, 16f), matTrim, parent);

        // Walls separating A Ramp / A Main from Mid
        CreateBox("Wall_ARamp_West", new Vector3(21f, 3.0f, 13f), new Vector3(1.5f, 6f, 16f), matWall, parent);
        // Palace Elevated Corridor (Y = 3.2m) + Ramp from T side
        CreateBox("Palace_Floor", new Vector3(35f, 3.0f, 5f), new Vector3(7f, 0.4f, 22f), matWall, parent);
        CreateBox("Palace_EastWall", new Vector3(38.5f, 4.8f, 5f), new Vector3(1f, 4f, 24f), matWall, parent);
        CreateBox("Palace_WestWall_North", new Vector3(31.5f, 4.8f, 11f), new Vector3(1f, 4f, 12f), matWall, parent);
        CreateRamp("Palace_Ramp", new Vector3(35f, 1.55f, 21f), new Vector3(6f, 0.4f, 11f), Quaternion.Euler(17f, 0f, 0f), matTrim, parent);
        // Palace Balcony railing overlooking A Site
        CreateBox("Palace_BalconyRailing", new Vector3(31.8f, 3.65f, -2f), new Vector3(0.4f, 0.9f, 8f), matTrim, parent);

        // A Site Iconic Cover: Triple Box, Firebox, Default, Tetris
        CreateBox("A_TripleBox_Base", new Vector3(25.5f, 0.9f, -10f), new Vector3(2.2f, 1.8f, 2.2f), matWood, parent);
        CreateBox("A_TripleBox_Top", new Vector3(25.5f, 2.3f, -10f), new Vector3(1.3f, 1.0f, 1.3f), matWood, parent);
        CreateBox("A_Firebox_1", new Vector3(32f, 0.8f, -17f), new Vector3(2.0f, 1.6f, 2.0f), matMetal, parent);
        CreateBox("A_Firebox_2", new Vector3(34.2f, 0.6f, -17f), new Vector3(1.8f, 1.2f, 1.8f), matWood, parent);
        CreateBox("A_DefaultBox", new Vector3(22.5f, 0.7f, -7.5f), new Vector3(1.7f, 1.4f, 1.7f), matWood, parent);
        CreateBox("A_Tetris", new Vector3(29.5f, 0.65f, 2.5f), new Vector3(2.4f, 1.3f, 2.0f), matTrim, parent);
        // A ramp / palace-exit readability (extra cover and lane cue)
        CreateBox("A_RampLane", new Vector3(27.5f, 0.02f, 10.5f), new Vector3(6.5f, 0.04f, 8.5f), matTrim, parent);
        CreateBox("A_RampSandbag", new Vector3(24.2f, 0.35f, 11.8f), new Vector3(2.2f, 0.7f, 1.0f), matTrim, parent);
        CreateBox("A_RampSandbagTop", new Vector3(24.2f, 0.78f, 11.8f), new Vector3(1.6f, 0.25f, 0.8f), matTrim, parent);
        CreateBox("A_ShadowBox", new Vector3(28.2f, 0.7f, -5.2f), new Vector3(1.7f, 1.4f, 1.7f), matWood, parent);

        // Ticket Booth (CT -> A) & CT-A Divider
        CreateBox("A_TicketBooth", new Vector3(21f, 1.5f, -23f), new Vector3(3.2f, 3.0f, 3.2f), matTrim, parent);
        CreateBox("Wall_CT_A_East", new Vector3(32f, 3.0f, -25f), new Vector3(12f, 6f, 1.5f), matWall, parent);

        // Stairs & Jungle (connecting A Site to Connector/Window/CT)
        CreateRamp("A_Stairs", new Vector3(17.5f, 0.55f, -8f), new Vector3(4.5f, 0.4f, 5.5f), Quaternion.Euler(0f, 0f, 14f), matTrim, parent);
        CreateBox("A_Stairs_Step1", new Vector3(16.7f, 0.24f, -8.0f), new Vector3(1.1f, 0.18f, 5.2f), matTrim, parent);
        CreateBox("A_Stairs_Step2", new Vector3(17.9f, 0.56f, -8.0f), new Vector3(1.0f, 0.18f, 5.2f), matTrim, parent);
        CreateBox("A_Stairs_Step3", new Vector3(19.0f, 0.88f, -8.0f), new Vector3(0.9f, 0.18f, 5.2f), matTrim, parent);
        CreateBox("A_Stairs_Rail", new Vector3(15.4f, 1.15f, -5.5f), new Vector3(0.2f, 0.9f, 0.2f), matMetal, parent);
        CreateBox("A_Stairs_RailTop", new Vector3(16.8f, 1.55f, -5.5f), new Vector3(3.0f, 0.12f, 0.18f), matMetal, parent);
        CreateBox("Jungle_Platform", new Vector3(12.5f, 0.6f, -11f), new Vector3(6f, 1.2f, 8f), matWall, parent);
        CreateBox("Jungle_Rail", new Vector3(9.6f, 1.45f, -11.0f), new Vector3(0.25f, 0.5f, 7.5f), matTrim, parent);
        CreateBox("Jungle_Ladder", new Vector3(10.2f, 1.55f, -15.2f), new Vector3(0.25f, 2.2f, 0.7f), matWood, parent);
        CreateBox("Jungle_Ladder_Rung1", new Vector3(10.35f, 0.8f, -15.2f), new Vector3(0.12f, 0.08f, 0.55f), matMetal, parent);
        CreateBox("Jungle_Ladder_Rung2", new Vector3(10.35f, 1.3f, -15.2f), new Vector3(0.12f, 0.08f, 0.55f), matMetal, parent);
        CreateBox("Jungle_Ladder_Rung3", new Vector3(10.35f, 1.8f, -15.2f), new Vector3(0.12f, 0.08f, 0.55f), matMetal, parent);
        CreateBox("Jungle_CornerBox", new Vector3(14.7f, 1.75f, -8.0f), new Vector3(1.4f, 1.1f, 1.4f), matWood, parent);
        CreateBox("Jungle_Sandbag", new Vector3(10.8f, 0.35f, -6.4f), new Vector3(2.0f, 0.7f, 1.0f), matTrim, parent);
        CreateBox("Wall_Jungle_South", new Vector3(11f, 3.0f, -19f), new Vector3(12f, 6f, 1.5f), matWall, parent);

        // ======================== MID, CONNECTOR & WINDOW ========================
        // Connector Corridor (Mid <-> A Site/Jungle)
        CreateBox("Wall_Connector_North", new Vector3(13f, 3.0f, 3f), new Vector3(9f, 6f, 1.5f), matWall, parent);
        CreateBox("Connector_Frame", new Vector3(8.8f, 2.2f, 3.0f), new Vector3(0.8f, 4.4f, 1.8f), matTrim, parent);
        CreateBox("Connector_FrameTop", new Vector3(10.6f, 4.2f, 3.0f), new Vector3(4.2f, 0.5f, 1.8f), matTrim, parent);
        CreateBox("Connector_FrameBase", new Vector3(10.6f, 0.15f, 3.0f), new Vector3(4.2f, 0.3f, 1.6f), matTrim, parent);
        CreateBox("Connector_EntryBox", new Vector3(12.8f, 0.6f, 1.2f), new Vector3(1.4f, 1.2f, 1.4f), matWood, parent);

        // Underpass (CT-mid to connector/jungle route) - low ceiling/readable lane
        CreateBox("Underpass_Ceiling", new Vector3(2.5f, 3.15f, -6.5f), new Vector3(10f, 0.5f, 5.5f), matWall, parent);
        CreateBox("Underpass_BackWall", new Vector3(-2.8f, 1.5f, -6.5f), new Vector3(0.8f, 3.0f, 5.5f), matWall, parent);
        CreateBox("Underpass_SidePillar", new Vector3(6.8f, 1.5f, -8.8f), new Vector3(1.0f, 3.0f, 1.0f), matTrim, parent);
        CreateBox("Underpass_EntryTrim", new Vector3(2.5f, 0.08f, -3.8f), new Vector3(9.5f, 0.16f, 0.5f), matTrim, parent);
        CreateBox("Underpass_ExitTrim", new Vector3(2.5f, 0.08f, -9.2f), new Vector3(9.5f, 0.16f, 0.5f), matTrim, parent);

        // Sniper's Nest (Window) overlooking Mid (Y = 2.2m)
        CreateBox("Window_Floor", new Vector3(-1f, 1.1f, -14f), new Vector3(10f, 2.2f, 6f), matWall, parent);
        CreateBox("Window_Ledge", new Vector3(-1f, 2.55f, -11.2f), new Vector3(10f, 0.7f, 0.6f), matTrim, parent);
        CreateBox("Window_TopArch", new Vector3(-1f, 5.2f, -11.2f), new Vector3(10f, 1.6f, 0.8f), matWall, parent);
        CreateRamp("Window_BackRamp", new Vector3(-1f, 1.1f, -19.5f), new Vector3(6f, 0.4f, 6f), Quaternion.Euler(-22f, 0f, 0f), matTrim, parent);
        CreateBox("Window_SidePillar_L", new Vector3(-5.8f, 3.2f, -11.2f), new Vector3(0.8f, 2.4f, 0.8f), matTrim, parent);
        CreateBox("Window_SidePillar_R", new Vector3(3.8f, 3.2f, -11.2f), new Vector3(0.8f, 2.4f, 0.8f), matTrim, parent);
        CreateBox("Window_RoomCrate", new Vector3(-3.8f, 2.85f, -15.2f), new Vector3(1.4f, 1.3f, 1.4f), matWood, parent);
        CreateBox("Window_FrameBottom", new Vector3(-1f, 2.18f, -11.0f), new Vector3(9.2f, 0.12f, 0.25f), matWood, parent);
        CreateBox("Window_FrameMid", new Vector3(-1f, 3.2f, -11.0f), new Vector3(0.2f, 2.0f, 0.2f), matWood, parent);

        // Mid Boxes / Cart & Top Mid Cover
        CreateBox("Mid_Boxes_1", new Vector3(-1.5f, 0.7f, 4f), new Vector3(2.2f, 1.4f, 2.2f), matWood, parent);
        CreateBox("Mid_Boxes_2", new Vector3(0.4f, 0.5f, 4.5f), new Vector3(1.5f, 1.0f, 1.5f), matMetal, parent);
        CreateBox("Mid_Cart", new Vector3(-2.8f, 0.45f, 6.2f), new Vector3(2.8f, 0.9f, 1.4f), matWood, parent);
        CreateBox("Mid_CartWheel_L", new Vector3(-3.8f, 0.22f, 5.6f), new Vector3(0.18f, 0.44f, 0.18f), matMetal, parent);
        CreateBox("Mid_CartWheel_R", new Vector3(-1.8f, 0.22f, 5.6f), new Vector3(0.18f, 0.44f, 0.18f), matMetal, parent);
        CreateBox("TopMid_Boxes", new Vector3(2.5f, 0.85f, 17f), new Vector3(2.5f, 1.7f, 2.0f), matWood, parent);
        CreateBox("TopMid_CornerCover", new Vector3(-4.5f, 0.8f, 20.5f), new Vector3(2.0f, 1.6f, 1.8f), matWood, parent);
        CreateBox("TopMid_Sandbag", new Vector3(6.2f, 0.35f, 15.5f), new Vector3(2.2f, 0.7f, 1.0f), matTrim, parent);
        CreateBox("Mid_SideSandbag", new Vector3(-7.5f, 0.35f, 10.5f), new Vector3(2.4f, 0.7f, 1.0f), matTrim, parent);

        // ======================== B SITE, SHORT & B APPS (WEST) ========================
        // Short / Catwalk (Mid <-> B Site)
        CreateBox("Short_Platform", new Vector3(-13.5f, 0.4f, 6f), new Vector3(10f, 0.8f, 6f), matWall, parent);
        CreateRamp("Short_EastRamp", new Vector3(-7.5f, 0.35f, 6f), new Vector3(3.5f, 0.4f, 5.5f), Quaternion.Euler(0f, 0f, -13f), matTrim, parent);
        CreateBox("Wall_Short_South", new Vector3(-12f, 3.0f, -1f), new Vector3(10f, 6f, 1.5f), matWall, parent);
        CreateBox("Short_Arches", new Vector3(-17.5f, 3.2f, 12f), new Vector3(1.5f, 6.4f, 8f), matWall, parent);
        CreateBox("Short_Ladder", new Vector3(-18.7f, 1.35f, 2.2f), new Vector3(0.25f, 2.4f, 0.7f), matWood, parent);
        CreateBox("Short_Ladder_Rung1", new Vector3(-18.55f, 0.6f, 2.2f), new Vector3(0.12f, 0.08f, 0.55f), matMetal, parent);
        CreateBox("Short_Ladder_Rung2", new Vector3(-18.55f, 1.1f, 2.2f), new Vector3(0.12f, 0.08f, 0.55f), matMetal, parent);
        CreateBox("Short_Ladder_Rung3", new Vector3(-18.55f, 1.6f, 2.2f), new Vector3(0.12f, 0.08f, 0.55f), matMetal, parent);
        CreateBox("Short_StackBox", new Vector3(-15.5f, 1.25f, 8.5f), new Vector3(1.6f, 0.9f, 1.6f), matWood, parent);
        CreateBox("Short_Rail", new Vector3(-10.8f, 1.1f, 8.8f), new Vector3(4.0f, 0.2f, 0.2f), matMetal, parent);
        CreateBox("Short_RailPost", new Vector3(-12.8f, 0.95f, 8.8f), new Vector3(0.2f, 0.9f, 0.2f), matMetal, parent);

        // B Apartments (Elevated Y = 2.6m)
        CreateBox("BApps_Floor", new Vector3(-33f, 2.4f, 18f), new Vector3(10f, 0.4f, 18f), matWall, parent);
        CreateBox("BApps_EastWall", new Vector3(-28f, 4.5f, 15.75f), new Vector3(1f, 4.2f, 13.5f), matWall, parent);
        CreateBox("BApps_BalconyLedge", new Vector3(-33f, 3.0f, 9.2f), new Vector3(10f, 0.8f, 0.6f), matTrim, parent);
        CreateRamp("BApps_TRamp", new Vector3(-23f, 1.1f, 25f), new Vector3(11f, 0.4f, 5f), Quaternion.Euler(0f, 0f, -14f), matTrim, parent);
        CreateBox("BApps_Ladder", new Vector3(-28.4f, 1.1f, 10.2f), new Vector3(0.25f, 2.2f, 0.7f), matWood, parent);
        CreateBox("BApps_Ladder_Rung1", new Vector3(-28.25f, 0.5f, 10.2f), new Vector3(0.12f, 0.08f, 0.55f), matMetal, parent);
        CreateBox("BApps_Ladder_Rung2", new Vector3(-28.25f, 1.0f, 10.2f), new Vector3(0.12f, 0.08f, 0.55f), matMetal, parent);
        CreateBox("BApps_Ladder_Rung3", new Vector3(-28.25f, 1.5f, 10.2f), new Vector3(0.12f, 0.08f, 0.55f), matMetal, parent);
        CreateBox("BApps_EntryCrate", new Vector3(-30.5f, 3.15f, 10.8f), new Vector3(1.5f, 1.1f, 1.5f), matWood, parent);
        CreateBox("BApps_DoorFrame_L", new Vector3(-28.2f, 3.9f, 9.6f), new Vector3(0.4f, 2.8f, 0.4f), matWood, parent);
        CreateBox("BApps_DoorFrame_R", new Vector3(-28.2f, 3.9f, 12.2f), new Vector3(0.4f, 2.8f, 0.4f), matWood, parent);
        CreateBox("BApps_DoorFrame_T", new Vector3(-28.2f, 5.25f, 10.9f), new Vector3(0.45f, 0.35f, 3.0f), matWood, parent);
        CreateBox("BApps_WindowSill", new Vector3(-37.8f, 3.8f, 14.5f), new Vector3(0.2f, 0.2f, 2.4f), matWood, parent);

        // B Site Cover: Van, Pillar, Default Boxes, Bench
        CreateBox("Trim_BSite", new Vector3(-28f, 0.02f, -4f), new Vector3(14f, 0.04f, 16f), matTrim, parent);
        CreateBox("B_Van", new Vector3(-33f, 0.9f, 4.5f), new Vector3(2.4f, 1.8f, 4.5f), matMetal, parent);
        CreateBox("B_Pillar", new Vector3(-27f, 2.2f, -3f), new Vector3(2.0f, 4.4f, 2.0f), matWall, parent);
        CreateBox("B_DefaultBox", new Vector3(-24.5f, 0.7f, -6.5f), new Vector3(1.8f, 1.4f, 1.8f), matWood, parent);
        CreateBox("B_Bench", new Vector3(-37.5f, 0.45f, -10f), new Vector3(1.5f, 0.9f, 4.0f), matWood, parent);
        CreateBox("B_BenchBack", new Vector3(-38.3f, 1.05f, -10f), new Vector3(0.2f, 0.8f, 3.8f), matWood, parent);
        CreateBox("B_SitePlantCrate", new Vector3(-23.8f, 0.65f, -2.8f), new Vector3(1.6f, 1.3f, 1.6f), matWood, parent);

        // Market / Kitchen (B Site <-> CT Spawn)
        CreateBox("Wall_Market_North", new Vector3(-25f, 3.0f, -16f), new Vector3(14f, 6f, 1.5f), matWall, parent);
        CreateBox("Wall_Market_East", new Vector3(-14f, 3.0f, -22f), new Vector3(1.5f, 6f, 12f), matWall, parent);
        CreateBox("Market_Counter", new Vector3(-23f, 0.6f, -22f), new Vector3(4.5f, 1.2f, 1.5f), matWood, parent);
        CreateBox("Market_Shelf", new Vector3(-27.5f, 1.0f, -25.5f), new Vector3(4.2f, 2.0f, 0.8f), matWood, parent);
        CreateBox("Market_ShelfTop", new Vector3(-27.5f, 1.75f, -24.8f), new Vector3(3.8f, 0.2f, 0.8f), matMetal, parent);
        CreateBox("Market_WindowFrame", new Vector3(-18.5f, 2.1f, -22.0f), new Vector3(0.2f, 1.6f, 3.2f), matWood, parent);

        // ======================== T SPAWN & CT SPAWN ACCENTS ========================
        CreateBox("Trim_TSpawn", new Vector3(16f, 0.02f, 32f), new Vector3(12f, 0.04f, 10f), matTrim, parent);
        CreateBox("Trim_CTSpawn", new Vector3(16f, 0.02f, -31f), new Vector3(12f, 0.04f, 10f), matTrim, parent);
        CreateBox("Wall_TSpawn_Divider", new Vector3(9f, 3.0f, 29f), new Vector3(1.5f, 6f, 9f), matWall, parent);

        // Extra spawn-side cover (keeps starts readable and less empty)
        CreateBox("TSpawn_Crate_A", new Vector3(11.5f, 0.7f, 28.5f), new Vector3(1.8f, 1.4f, 1.8f), matWood, parent);
        CreateBox("TSpawn_Crate_B", new Vector3(20.5f, 0.55f, 34.5f), new Vector3(1.6f, 1.1f, 1.6f), matMetal, parent);
        CreateBox("TSpawn_Barrel", new Vector3(14.8f, 0.55f, 35.2f), new Vector3(0.8f, 1.1f, 0.8f), matMetal, parent);
        CreateBox("TSpawn_LaneTrim", new Vector3(16f, 0.02f, 25.5f), new Vector3(2.2f, 0.04f, 6.0f), matTrim, parent);
        CreateBox("CTSpawn_Crate_A", new Vector3(10.8f, 0.7f, -34.5f), new Vector3(1.8f, 1.4f, 1.8f), matWood, parent);
        CreateBox("CTSpawn_Barrier", new Vector3(21.5f, 0.65f, -27.5f), new Vector3(2.4f, 1.3f, 1.2f), matMetal, parent);
        CreateBox("CTSpawn_Sandbag", new Vector3(13.5f, 0.35f, -35.8f), new Vector3(2.2f, 0.7f, 1.0f), matTrim, parent);
        CreateBox("CTSpawn_LaneTrim", new Vector3(16f, 0.02f, -24.5f), new Vector3(2.2f, 0.04f, 6.0f), matTrim, parent);

        // Mid/connector readability props
        CreateBox("Mid_Underpass_Block", new Vector3(-4.5f, 0.75f, -6.5f), new Vector3(2.0f, 1.5f, 1.6f), matWood, parent);
        CreateBox("Connector_Sandbag", new Vector3(8.0f, 0.35f, -2.5f), new Vector3(2.2f, 0.7f, 1.0f), matTrim, parent);
        CreateBox("Connector_SandbagTop", new Vector3(8.0f, 0.78f, -2.5f), new Vector3(1.6f, 0.25f, 0.8f), matTrim, parent);
        CreateBox("Connector_Crate", new Vector3(14.8f, 0.65f, -1.2f), new Vector3(1.5f, 1.3f, 1.5f), matWood, parent);

        // A site extra cover (keeps silhouette close to classic callouts without copying 1:1)
        CreateBox("A_StairsBox", new Vector3(17.5f, 0.65f, -15.5f), new Vector3(1.8f, 1.3f, 1.8f), matWood, parent);
        CreateBox("A_RampCorner", new Vector3(23.5f, 0.75f, 10.5f), new Vector3(1.6f, 1.5f, 1.6f), matMetal, parent);
        CreateBox("A_BalconyCrate", new Vector3(29.5f, 3.75f, 2.0f), new Vector3(1.2f, 1.1f, 1.2f), matWood, parent);
        CreateBox("A_PalaceExitCover", new Vector3(31.2f, 3.75f, -4.8f), new Vector3(1.4f, 1.1f, 1.4f), matWood, parent);
        CreateBox("A_SiteNinja", new Vector3(36.2f, 0.65f, -11.5f), new Vector3(1.6f, 1.3f, 1.6f), matWood, parent);
        CreateBox("A_CT_CrossCover", new Vector3(18.5f, 0.65f, -24.5f), new Vector3(1.6f, 1.3f, 2.2f), matMetal, parent);
        CreateBox("A_TicketCornerBox", new Vector3(23.8f, 0.65f, -20.8f), new Vector3(1.5f, 1.3f, 1.5f), matWood, parent);
        CreateBox("A_DefaultSandbag", new Vector3(20.2f, 0.35f, -12.5f), new Vector3(2.0f, 0.7f, 1.0f), matTrim, parent);

        // B site / apps extra cover
        CreateBox("B_SiteCrate", new Vector3(-31.5f, 0.65f, -7.5f), new Vector3(1.7f, 1.3f, 1.7f), matWood, parent);
        CreateBox("B_CarBoost", new Vector3(-36.5f, 0.45f, 2.0f), new Vector3(1.4f, 0.9f, 1.4f), matWood, parent);
        CreateBox("B_AppsCrate", new Vector3(-33.0f, 3.25f, 22.5f), new Vector3(1.6f, 1.3f, 1.6f), matWood, parent);
        CreateBox("B_AppsSandbag", new Vector3(-31.0f, 2.95f, 14.5f), new Vector3(2.0f, 0.7f, 1.0f), matTrim, parent);
        CreateBox("Short_CornerBox", new Vector3(-11.5f, 0.65f, 1.5f), new Vector3(1.5f, 1.3f, 1.5f), matWood, parent);
        CreateBox("B_MarketDoorCover", new Vector3(-16.8f, 0.7f, -17.5f), new Vector3(1.6f, 1.4f, 1.6f), matWood, parent);
        CreateBox("B_VanBoostCrate", new Vector3(-35.8f, 0.55f, 6.2f), new Vector3(1.3f, 1.1f, 1.3f), matWood, parent);
        CreateBox("B_ShortCornerSandbag", new Vector3(-20.2f, 0.35f, -12.8f), new Vector3(2.0f, 0.7f, 1.0f), matTrim, parent);

        // ======================== ARCHITECTURAL DETAILS & LANDMARKS ========================
        AddMirageArchitecturalDetails(parent, matWall, matTrim, matWood, matMetal, matRug);
    }

    private static void AddMirageArchitecturalDetails(Transform parent, Material matWall, Material matTrim, Material matWood, Material matMetal, Material matRug)
    {
        Material matPaintRed = CreateOrUpdateMaterial("Assets/Materials/Mat_SitePaintRed.mat", new Color(0.75f, 0.14f, 0.12f), 0.1f);
        Material matGlassDark = CreateOrUpdateMaterial("Assets/Materials/Mat_DarkGlass.mat", new Color(0.10f, 0.14f, 0.18f), 0.85f);
        Material matTire = CreateOrUpdateMaterial("Assets/Materials/Mat_TireBlack.mat", new Color(0.09f, 0.09f, 0.10f), 0.15f);
        Material matVanWhite = CreateOrUpdateMaterial("Assets/Materials/Mat_VanWhite.mat", new Color(0.84f, 0.82f, 0.78f), 0.35f);
        Material matFoliage = CreateOrUpdateMaterial("Assets/Materials/Mat_DesertFoliage.mat", new Color(0.24f, 0.42f, 0.18f), 0.15f);

        GameObject detailsRoot = new GameObject("Mirage_Details");
        detailsRoot.transform.SetParent(parent, false);

        // 1. Palace Columns, Overhead Beams & Moroccan Carpet
        CreateDecoBox("Palace_Carpet", new Vector3(35f, 3.22f, 5f), new Vector3(3.6f, 0.03f, 18f), matRug, detailsRoot.transform);
        for (float z = -3f; z <= 13f; z += 4f)
        {
            CreateColumn("Palace_Col_" + z, new Vector3(32f, 3.2f, z), 3.2f, matWall, matTrim, detailsRoot.transform);
            CreateDecoBox("Palace_Beam_" + z, new Vector3(35.2f, 6.2f, z), new Vector3(6.6f, 0.25f, 0.28f), matWood, detailsRoot.transform);
        }

        // 2. Overhead Wooden Pergolas (casts iconic Mirage striped shadows!)
        for (float z = 12f; z <= 22f; z += 1.8f)
            CreateDecoBox("Pergola_TopMid_" + z, new Vector3(4f, 5.2f, z), new Vector3(12f, 0.22f, 0.24f), matWood, detailsRoot.transform);
        for (float z = 5f; z <= 15f; z += 2.0f)
            CreateDecoBox("Pergola_ARamp_" + z, new Vector3(26.5f, 5.2f, z), new Vector3(9.5f, 0.22f, 0.24f), matWood, detailsRoot.transform);
        for (float x = -28f; x <= -16f; x += 2.0f)
            CreateDecoBox("Pergola_Market_" + x, new Vector3(x, 5.2f, -21f), new Vector3(0.24f, 0.22f, 9f), matWood, detailsRoot.transform);

        // 3. Detailed Ticket Booth (Roof overhang, dark glass window, counter)
        CreateDecoBox("Ticket_Roof", new Vector3(21f, 3.15f, -23f), new Vector3(4.0f, 0.30f, 4.0f), matWood, detailsRoot.transform);
        CreateDecoBox("Ticket_Window", new Vector3(21f, 2.05f, -21.35f), new Vector3(2.2f, 1.0f, 0.12f), matGlassDark, detailsRoot.transform);
        CreateDecoBox("Ticket_Sill", new Vector3(21f, 1.48f, -21.2f), new Vector3(2.5f, 0.14f, 0.38f), matWood, detailsRoot.transform);

        // 4. Detailed B-Site Van (Cargo box, cab, windshield, 4 wheels, bumper)
        CreateDecoBox("Van_CargoBody", new Vector3(-33f, 1.15f, 5.2f), new Vector3(2.35f, 1.55f, 3.1f), matVanWhite, detailsRoot.transform);
        CreateDecoBox("Van_Cab", new Vector3(-33f, 0.95f, 2.85f), new Vector3(2.25f, 1.15f, 1.55f), matVanWhite, detailsRoot.transform);
        CreateDecoBox("Van_Windshield", new Vector3(-33f, 1.25f, 2.1f), new Vector3(1.95f, 0.62f, 0.12f), matGlassDark, detailsRoot.transform);
        CreateDecoBox("Van_Bumper", new Vector3(-33f, 0.35f, 2.05f), new Vector3(2.35f, 0.25f, 0.25f), matMetal, detailsRoot.transform);
        CreateWheel("Van_Wheel_FL", new Vector3(-34.15f, 0.38f, 2.9f), matTire, detailsRoot.transform);
        CreateWheel("Van_Wheel_FR", new Vector3(-31.85f, 0.38f, 2.9f), matTire, detailsRoot.transform);
        CreateWheel("Van_Wheel_RL", new Vector3(-34.15f, 0.38f, 5.9f), matTire, detailsRoot.transform);
        CreateWheel("Van_Wheel_RR", new Vector3(-31.85f, 0.38f, 5.9f), matTire, detailsRoot.transform);

        // 5. B Apartments Carpet & Short Arches Columns
        CreateDecoBox("BApps_Carpet", new Vector3(-33f, 2.62f, 18f), new Vector3(4.2f, 0.03f, 14f), matRug, detailsRoot.transform);
        CreateColumn("Short_Col_1", new Vector3(-17.5f, 0.8f, 3.2f), 4.8f, matWall, matTrim, detailsRoot.transform);
        CreateColumn("Short_Col_2", new Vector3(-17.5f, 0.8f, 8.8f), 4.8f, matWall, matTrim, detailsRoot.transform);
        CreateDecoBox("Short_ArchTop", new Vector3(-17.5f, 5.4f, 6.0f), new Vector3(1.4f, 0.9f, 6.5f), matTrim, detailsRoot.transform);

        // 6. Painted Bombsite Markings ('A' and 'B' ground zones)
        CreateDecoBox("SiteA_Mark_L", new Vector3(24.0f, 0.05f, -13.5f), new Vector3(0.45f, 0.02f, 3.2f), matPaintRed, detailsRoot.transform);
        CreateDecoBox("SiteA_Mark_R", new Vector3(26.2f, 0.05f, -13.5f), new Vector3(0.45f, 0.02f, 3.2f), matPaintRed, detailsRoot.transform);
        CreateDecoBox("SiteA_Mark_Top", new Vector3(25.1f, 0.05f, -12.1f), new Vector3(2.4f, 0.02f, 0.45f), matPaintRed, detailsRoot.transform);
        CreateDecoBox("SiteA_Mark_Mid", new Vector3(25.1f, 0.05f, -13.6f), new Vector3(2.2f, 0.02f, 0.45f), matPaintRed, detailsRoot.transform);

        CreateDecoBox("SiteB_Mark_Outer", new Vector3(-28f, 0.05f, -8.5f), new Vector3(3.4f, 0.02f, 3.4f), matPaintRed, detailsRoot.transform);
        CreateDecoBox("SiteB_Mark_Inner", new Vector3(-28f, 0.06f, -8.5f), new Vector3(2.4f, 0.02f, 2.4f), matTrim, detailsRoot.transform);

        // 7. Decorative Pots, Barrels, Planters & Market Props
        CreatePlanter("Planter_CT_1", new Vector3(10.5f, 0f, -26.5f), matTrim, matFoliage, detailsRoot.transform);
        CreatePlanter("Planter_CT_2", new Vector3(21.5f, 0f, -35.5f), matTrim, matFoliage, detailsRoot.transform);
        CreatePlanter("Planter_Mid_1", new Vector3(-7.5f, 0f, 15.5f), matTrim, matFoliage, detailsRoot.transform);
        CreatePlanter("Planter_TSpawn", new Vector3(21f, 0f, 34f), matTrim, matFoliage, detailsRoot.transform);

        CreateDecoCylinder("Barrel_Mid_1", new Vector3(-2.6f, 0.55f, 3.2f), new Vector3(0.62f, 0.55f, 0.62f), matMetal, detailsRoot.transform);
        CreateDecoCylinder("Barrel_A_1", new Vector3(35.8f, 0.55f, -14.2f), new Vector3(0.62f, 0.55f, 0.62f), matMetal, detailsRoot.transform);
        CreateDecoCylinder("Barrel_B_1", new Vector3(-21f, 0.55f, -12f), new Vector3(0.62f, 0.55f, 0.62f), matMetal, detailsRoot.transform);

        // 8. Exterior Moroccan Cityscape Silhouette (Towers, Domes, Minarets outside perimeter)
        CreateTower("Skyline_Minaret_NE", new Vector3(52f, 0f, 38f), 7f, 24f, matWall, matTrim, detailsRoot.transform);
        CreateTower("Skyline_Tower_NW", new Vector3(-52f, 0f, 34f), 9f, 19f, matWall, matTrim, detailsRoot.transform);
        CreateTower("Skyline_Dome_North", new Vector3(0f, 0f, 52f), 12f, 16f, matWall, matTrim, detailsRoot.transform);
        CreateTower("Skyline_Tower_SE", new Vector3(50f, 0f, -44f), 10f, 21f, matWall, matTrim, detailsRoot.transform);
        CreateTower("Skyline_Tower_SW", new Vector3(-50f, 0f, -42f), 8f, 18f, matWall, matTrim, detailsRoot.transform);
        CreateTower("Skyline_Tower_East", new Vector3(56f, 0f, -6f), 9f, 17f, matWall, matTrim, detailsRoot.transform);
        CreateTower("Skyline_Tower_West", new Vector3(-56f, 0f, 2f), 8f, 15f, matWall, matTrim, detailsRoot.transform);

        // 9. Bombsite readability + route cues (procedural decals/props)
        Material matSiteYellow = CreateOrUpdateMaterial("Assets/Materials/Mat_SitePaintYellow.mat", new Color(0.92f, 0.74f, 0.18f), 0.08f);
        Material matCloth = CreateOrUpdateMaterial("Assets/Materials/Mat_MarketCloth.mat", new Color(0.58f, 0.24f, 0.18f), 0.06f);
        Material matClothBlue = CreateOrUpdateMaterial("Assets/Materials/Mat_MarketClothBlue.mat", new Color(0.20f, 0.36f, 0.52f), 0.06f);

        // A site plant zone border
        CreateDecoBox("SiteA_Border_N", new Vector3(25f, 0.04f, -6.2f), new Vector3(7.2f, 0.02f, 0.22f), matSiteYellow, detailsRoot.transform);
        CreateDecoBox("SiteA_Border_S", new Vector3(25f, 0.04f, -15.8f), new Vector3(7.2f, 0.02f, 0.22f), matSiteYellow, detailsRoot.transform);
        CreateDecoBox("SiteA_Border_E", new Vector3(28.5f, 0.04f, -11.0f), new Vector3(0.22f, 0.02f, 9.8f), matSiteYellow, detailsRoot.transform);
        CreateDecoBox("SiteA_Border_W", new Vector3(21.5f, 0.04f, -11.0f), new Vector3(0.22f, 0.02f, 9.8f), matSiteYellow, detailsRoot.transform);
        // B site plant zone border
        CreateDecoBox("SiteB_Border_N", new Vector3(-28f, 0.04f, -1.2f), new Vector3(7.2f, 0.02f, 0.22f), matSiteYellow, detailsRoot.transform);
        CreateDecoBox("SiteB_Border_S", new Vector3(-28f, 0.04f, -10.8f), new Vector3(7.2f, 0.02f, 0.22f), matSiteYellow, detailsRoot.transform);
        CreateDecoBox("SiteB_Border_E", new Vector3(-24.5f, 0.04f, -6.0f), new Vector3(0.22f, 0.02f, 9.8f), matSiteYellow, detailsRoot.transform);
        CreateDecoBox("SiteB_Border_W", new Vector3(-31.5f, 0.04f, -6.0f), new Vector3(0.22f, 0.02f, 9.8f), matSiteYellow, detailsRoot.transform);

        // Mid/CT/A route sandbags and utility clutter (visual landmarks)
        CreateDecoBox("Sandbag_CT_1", new Vector3(7.0f, 0.35f, -24.5f), new Vector3(2.4f, 0.7f, 0.9f), matTrim, detailsRoot.transform);
        CreateDecoBox("Sandbag_CT_2", new Vector3(7.0f, 0.78f, -24.5f), new Vector3(1.8f, 0.2f, 0.7f), matTrim, detailsRoot.transform);
        CreateDecoBox("Sandbag_A_1", new Vector3(30.0f, 0.35f, -4.5f), new Vector3(2.0f, 0.7f, 1.0f), matTrim, detailsRoot.transform);
        CreateDecoBox("Sandbag_A_2", new Vector3(30.0f, 0.78f, -4.5f), new Vector3(1.4f, 0.2f, 0.8f), matTrim, detailsRoot.transform);
        CreateDecoBox("AC_Unit_Window", new Vector3(-5.2f, 1.1f, -14.8f), new Vector3(1.1f, 0.8f, 0.8f), matMetal, detailsRoot.transform);
        CreateDecoBox("AC_Fan_Window", new Vector3(-4.7f, 1.1f, -14.8f), new Vector3(0.05f, 0.55f, 0.55f), matPaintRed, detailsRoot.transform);

        // Market stall awnings / cloth for color identity
        CreateDecoBox("Market_Awning_Frame_1", new Vector3(-23f, 2.35f, -22f), new Vector3(4.8f, 0.12f, 1.8f), matWood, detailsRoot.transform);
        CreateDecoBox("Market_Awning_Cloth_1", new Vector3(-23f, 2.28f, -22f), new Vector3(4.6f, 0.04f, 1.6f), matCloth, detailsRoot.transform);
        CreateDecoBox("Market_Awning_Frame_2", new Vector3(-29f, 2.35f, -22f), new Vector3(4.2f, 0.12f, 1.8f), matWood, detailsRoot.transform);
        CreateDecoBox("Market_Awning_Cloth_2", new Vector3(-29f, 2.28f, -22f), new Vector3(4.0f, 0.04f, 1.6f), matClothBlue, detailsRoot.transform);
        CreateDecoBox("Market_CrateStack", new Vector3(-31.5f, 0.55f, -20.5f), new Vector3(1.2f, 1.1f, 1.2f), matWood, detailsRoot.transform);
        CreateDecoBox("Market_CrateStackTop", new Vector3(-31.5f, 1.35f, -20.5f), new Vector3(0.9f, 0.5f, 0.9f), matWood, detailsRoot.transform);

        // Simple callout signs (colored panels, no text assets needed)
        CreateDecoBox("Sign_A_Site", new Vector3(38.2f, 2.4f, -10f), new Vector3(0.08f, 0.9f, 1.6f), matPaintRed, detailsRoot.transform);
        CreateDecoBox("Sign_A_SiteTrim", new Vector3(38.15f, 2.4f, -10f), new Vector3(0.06f, 1.05f, 1.8f), matTrim, detailsRoot.transform);
        CreateDecoBox("Sign_B_Site", new Vector3(-41.2f, 2.4f, -4f), new Vector3(0.08f, 0.9f, 1.6f), matSiteYellow, detailsRoot.transform);
        CreateDecoBox("Sign_B_SiteTrim", new Vector3(-41.15f, 2.4f, -4f), new Vector3(0.06f, 1.05f, 1.8f), matTrim, detailsRoot.transform);
        // Callout landmarks (color-coded props help orientation without external text assets)
        CreateDecoBox("Sign_Palace", new Vector3(31.2f, 5.1f, 9.5f), new Vector3(0.08f, 0.7f, 1.4f), matClothBlue, detailsRoot.transform);
        CreateDecoBox("Sign_Market", new Vector3(-18.5f, 2.2f, -18.5f), new Vector3(0.08f, 0.7f, 1.4f), matCloth, detailsRoot.transform);
        CreateDecoBox("Sign_Underpass", new Vector3(2.5f, 2.2f, -8.9f), new Vector3(1.2f, 0.45f, 0.08f), matSiteYellow, detailsRoot.transform);
        CreateDecoBox("Sign_Connector", new Vector3(10.8f, 2.4f, 2.2f), new Vector3(1.0f, 0.45f, 0.08f), matSiteYellow, detailsRoot.transform);
        CreateDecoBox("Sign_Window", new Vector3(-1.0f, 4.2f, -11.7f), new Vector3(1.2f, 0.45f, 0.08f), matClothBlue, detailsRoot.transform);
        CreateDecoBox("Sign_Jungle", new Vector3(9.0f, 2.0f, -12.5f), new Vector3(0.08f, 0.55f, 1.0f), matFoliage, detailsRoot.transform);
        CreateDecoBox("Sign_Short", new Vector3(-12.5f, 2.2f, -0.2f), new Vector3(1.0f, 0.45f, 0.08f), matSiteYellow, detailsRoot.transform);
        CreateDecoBox("Sign_BApps", new Vector3(-28.8f, 4.8f, 18.0f), new Vector3(0.08f, 0.55f, 1.1f), matClothBlue, detailsRoot.transform);

        // Palace / jungle / window / short readability props
        CreateDecoBox("Palace_Lantern", new Vector3(35.2f, 4.0f, -4.8f), new Vector3(0.35f, 0.5f, 0.35f), matMetal, detailsRoot.transform);
        CreateDecoBox("Palace_LanternGlow", new Vector3(35.2f, 3.95f, -4.8f), new Vector3(0.18f, 0.22f, 0.18f), matSiteYellow, detailsRoot.transform);
        CreateDecoBox("Jungle_CrateStack", new Vector3(13.8f, 1.7f, -13.8f), new Vector3(1.4f, 1.0f, 1.4f), matWood, detailsRoot.transform);
        CreateDecoBox("Jungle_CrateStackTop", new Vector3(13.8f, 2.45f, -13.8f), new Vector3(1.0f, 0.5f, 1.0f), matWood, detailsRoot.transform);
        CreateDecoBox("Window_Bench", new Vector3(1.8f, 2.45f, -15.6f), new Vector3(1.8f, 0.5f, 0.8f), matWood, detailsRoot.transform);
        CreateDecoBox("Short_BoostCrate", new Vector3(-16.8f, 1.35f, 4.2f), new Vector3(1.2f, 1.1f, 1.2f), matWood, detailsRoot.transform);
        CreateDecoCylinder("B_BenchBarrel", new Vector3(-39.2f, 0.55f, -11.8f), new Vector3(0.62f, 0.55f, 0.62f), matMetal, detailsRoot.transform);
        CreateDecoBox("Van_SideCrate", new Vector3(-30.8f, 0.55f, 6.6f), new Vector3(1.2f, 1.1f, 1.2f), matWood, detailsRoot.transform);
        CreateDecoBox("Market_DoorFrame_L", new Vector3(-17.2f, 1.35f, -18.8f), new Vector3(0.3f, 2.7f, 0.3f), matWood, detailsRoot.transform);
        CreateDecoBox("Market_DoorFrame_R", new Vector3(-17.2f, 1.35f, -16.2f), new Vector3(0.3f, 2.7f, 0.3f), matWood, detailsRoot.transform);
        CreateDecoBox("Market_DoorFrame_T", new Vector3(-17.2f, 2.75f, -17.5f), new Vector3(0.35f, 0.25f, 2.9f), matWood, detailsRoot.transform);

        // Small rubble/trim piles to break up flat ground silhouettes
        CreateDecoBox("Rubble_Mid_1", new Vector3(4.5f, 0.18f, 8.5f), new Vector3(1.6f, 0.36f, 1.0f), matTrim, detailsRoot.transform);
        CreateDecoBox("Rubble_Mid_2", new Vector3(5.2f, 0.12f, 9.1f), new Vector3(1.0f, 0.24f, 0.8f), matWall, detailsRoot.transform);
        CreateDecoBox("Rubble_B_1", new Vector3(-20.5f, 0.18f, -2.5f), new Vector3(1.4f, 0.36f, 1.0f), matTrim, detailsRoot.transform);
        CreateDecoBox("Rubble_B_2", new Vector3(-21.2f, 0.10f, -1.9f), new Vector3(0.9f, 0.20f, 0.7f), matWall, detailsRoot.transform);

        // Bombsite plant markers (readable from distance)
        CreateDecoBox("SiteA_PlantMarker", new Vector3(25f, 0.05f, -10f), new Vector3(1.4f, 0.02f, 1.4f), matSiteYellow, detailsRoot.transform);
        CreateDecoBox("SiteA_PlantMarkerInner", new Vector3(25f, 0.055f, -10f), new Vector3(0.7f, 0.02f, 0.7f), matPaintRed, detailsRoot.transform);
        CreateDecoBox("SiteB_PlantMarker", new Vector3(-28f, 0.05f, -4f), new Vector3(1.4f, 0.02f, 1.4f), matSiteYellow, detailsRoot.transform);
        CreateDecoBox("SiteB_PlantMarkerInner", new Vector3(-28f, 0.055f, -4f), new Vector3(0.7f, 0.02f, 0.7f), matPaintRed, detailsRoot.transform);

        // Warm local accents (subtle, readable landmarks; no external assets)
        CreatePointLight("Light_PalaceWarm", new Vector3(35f, 4.6f, 4f), new Color(1.0f, 0.86f, 0.62f), 1.1f, 10f, detailsRoot.transform);
        CreatePointLight("Light_ASiteWarm", new Vector3(25f, 3.6f, -10f), new Color(1.0f, 0.90f, 0.72f), 0.9f, 12f, detailsRoot.transform);
        CreatePointLight("Light_MarketWarm", new Vector3(-25f, 3.2f, -22f), new Color(1.0f, 0.82f, 0.58f), 1.0f, 10f, detailsRoot.transform);
        CreatePointLight("Light_BAppsCool", new Vector3(-33f, 4.2f, 18f), new Color(0.86f, 0.92f, 1.0f), 0.55f, 9f, detailsRoot.transform);
        CreatePointLight("Light_UnderpassWarm", new Vector3(2.5f, 2.3f, -6.5f), new Color(1.0f, 0.88f, 0.66f), 0.6f, 7f, detailsRoot.transform);
        CreatePointLight("Light_BSiteWarm", new Vector3(-28f, 3.2f, -4f), new Color(1.0f, 0.90f, 0.72f), 0.8f, 11f, detailsRoot.transform);
        CreatePointLight("Light_ConnectorWarm", new Vector3(11.5f, 2.6f, -1.5f), new Color(1.0f, 0.90f, 0.74f), 0.65f, 8f, detailsRoot.transform);
        CreatePointLight("Light_TopMidWarm", new Vector3(0f, 3.0f, 18f), new Color(1.0f, 0.92f, 0.78f), 0.55f, 9f, detailsRoot.transform);
    }

    private static void CreateDecoBox(string name, Vector3 pos, Vector3 scale, Material mat, Transform parent)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        go.transform.localScale = scale;
        go.GetComponent<Renderer>().sharedMaterial = mat;
    }

    private static void CreateDecoCylinder(string name, Vector3 pos, Vector3 scale, Material mat, Transform parent)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        go.name = name;
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        go.transform.localScale = scale;
        go.GetComponent<Renderer>().sharedMaterial = mat;
    }

    private static void CreatePointLight(string name, Vector3 pos, Color color, float intensity, float range, Transform parent)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        Light light = go.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = color;
        light.intensity = intensity;
        light.range = range;
        light.shadows = LightShadows.None;
        light.renderMode = LightRenderMode.Auto;
    }

    private static void CreateColumn(string name, Vector3 basePos, float height, Material matShaft, Material matTrim, Transform parent)
    {
        CreateDecoBox(name + "_Base", basePos + Vector3.up * 0.18f, new Vector3(0.75f, 0.36f, 0.75f), matTrim, parent);
        CreateDecoCylinder(name + "_Shaft", basePos + Vector3.up * (height * 0.5f), new Vector3(0.52f, height * 0.5f, 0.52f), matShaft, parent);
        CreateDecoBox(name + "_Cap", basePos + Vector3.up * (height - 0.15f), new Vector3(0.78f, 0.30f, 0.78f), matTrim, parent);
    }

    private static void CreateWheel(string name, Vector3 pos, Material matTire, Transform parent)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        go.name = name;
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        go.transform.rotation = Quaternion.Euler(0f, 0f, 90f);
        go.transform.localScale = new Vector3(0.72f, 0.16f, 0.72f);
        go.GetComponent<Renderer>().sharedMaterial = matTire;
    }

    private static void CreatePlanter(string name, Vector3 basePos, Material matPot, Material matFoliage, Transform parent)
    {
        CreateDecoCylinder(name + "_Pot", basePos + Vector3.up * 0.42f, new Vector3(0.95f, 0.42f, 0.95f), matPot, parent);
        GameObject bush = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        bush.name = name + "_Bush";
        Object.DestroyImmediate(bush.GetComponent<Collider>());
        bush.transform.SetParent(parent, false);
        bush.transform.position = basePos + Vector3.up * 1.15f;
        bush.transform.localScale = new Vector3(1.1f, 0.95f, 1.1f);
        bush.GetComponent<Renderer>().sharedMaterial = matFoliage;
    }

    private static void CreateTower(string name, Vector3 basePos, float width, float height, Material matWall, Material matTrim, Transform parent)
    {
        CreateDecoBox(name + "_Body", basePos + Vector3.up * (height * 0.5f), new Vector3(width, height, width), matWall, parent);
        CreateDecoBox(name + "_Band", basePos + Vector3.up * (height - 1.2f), new Vector3(width + 0.5f, 1.0f, width + 0.5f), matTrim, parent);
        GameObject dome = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        dome.name = name + "_Dome";
        Object.DestroyImmediate(dome.GetComponent<Collider>());
        dome.transform.SetParent(parent, false);
        dome.transform.position = basePos + Vector3.up * height;
        dome.transform.localScale = new Vector3(width * 0.75f, width * 0.65f, width * 0.75f);
        dome.GetComponent<Renderer>().sharedMaterial = matTrim;
    }

    private static MapDefinition BuildVertigoMap(Transform parent, Material matFloor, Material matWall, Material matSteel, Material matHazard, Material matWood, Material matMetal)
    {
        // High-altitude Skyscraper Construction Rooftop (84m x 80m)
        CreateBox("Vertigo_Deck", new Vector3(0f, -0.5f, 0f), new Vector3(84f, 1f, 80f), matFloor, parent);

        // Perimeter Concrete Parapets & Steel Safety Rails (keeps players on the skyscraper)
        CreateBox("Parapet_North", new Vector3(0f, 1.3f, 40f), new Vector3(84f, 2.6f, 1.0f), matWall, parent);
        CreateBox("Parapet_South", new Vector3(0f, 1.3f, -40f), new Vector3(84f, 2.6f, 1.0f), matWall, parent);
        CreateBox("Parapet_East", new Vector3(42f, 1.3f, 0f), new Vector3(1.0f, 2.6f, 80f), matWall, parent);
        CreateBox("Parapet_West", new Vector3(-42f, 1.3f, 0f), new Vector3(1.0f, 2.6f, 80f), matWall, parent);
        CreateBox("Hazard_North", new Vector3(0f, 0.08f, 39.2f), new Vector3(82f, 0.16f, 0.6f), matHazard, parent);
        CreateBox("Hazard_South", new Vector3(0f, 0.08f, -39.2f), new Vector3(82f, 0.16f, 0.6f), matHazard, parent);

        // Distant City Skyscrapers below the rooftop horizon for realistic high-altitude atmosphere
        Vector3[] towerPos = new Vector3[]
        {
            new Vector3(-78f, -14f, 65f), new Vector3(-35f, -10f, 88f), new Vector3(32f, -12f, 92f),
            new Vector3(82f, -16f, 55f), new Vector3(90f, -12f, -35f), new Vector3(-86f, -15f, -45f),
            new Vector3(-20f, -18f, -92f), new Vector3(42f, -14f, -86f)
        };
        for (int i = 0; i < towerPos.Length; i++)
        {
            float w = 16f + (i % 3) * 6f;
            float h = 38f + (i % 4) * 10f;
            CreateBox("SkylineTower_" + i, towerPos[i], new Vector3(w, h, w), i % 2 == 0 ? matSteel : matWall, parent);
        }

        // ======================== A SITE & A RAMP (EAST) ========================
        CreateBox("Vertigo_ASitePad", new Vector3(24f, 0.03f, -12f), new Vector3(16f, 0.06f, 16f), matHazard, parent);
        // Elevated A Ramp walkway from T side
        CreateBox("A_RampWall_West", new Vector3(16f, 2.6f, 10f), new Vector3(1.2f, 5.2f, 22f), matWall, parent);
        CreateBox("A_RampWall_East", new Vector3(36f, 2.6f, 10f), new Vector3(1.2f, 5.2f, 22f), matWall, parent);
        CreateBox("A_SandbagCover", new Vector3(26f, 0.75f, 4f), new Vector3(4.5f, 1.5f, 1.6f), matWood, parent);
        // Scaffolding & Concrete Columns on A Site
        CreateBox("A_ScaffoldingDeck", new Vector3(33f, 2.2f, -12f), new Vector3(5f, 0.35f, 12f), matSteel, parent);
        CreateRamp("A_ScaffoldingRamp", new Vector3(33f, 1.1f, -20.5f), new Vector3(4f, 0.35f, 7.5f), Quaternion.Euler(18f, 0f, 0f), matSteel, parent);
        CreateBox("A_DefaultCrate", new Vector3(23f, 0.9f, -11f), new Vector3(2.4f, 1.8f, 2.4f), matWood, parent);
        CreateBox("A_Generator", new Vector3(29f, 1.0f, -15f), new Vector3(2.8f, 2.0f, 2.0f), matMetal, parent);
        CreateBox("A_SteelBeam_1", new Vector3(20f, 2.8f, -18f), new Vector3(1.1f, 5.6f, 1.1f), matSteel, parent);
        CreateBox("A_SteelBeam_2", new Vector3(20f, 2.8f, -4f), new Vector3(1.1f, 5.6f, 1.1f), matSteel, parent);

        // ======================== MID & ELEVATOR CORE (CENTER) ========================
        // Central concrete elevator core dividing Mid from CT Spawn
        CreateBox("ElevatorCore_North", new Vector3(0f, 2.8f, -8f), new Vector3(10f, 5.6f, 1.2f), matWall, parent);
        CreateBox("ElevatorCore_East", new Vector3(8f, 2.8f, -16f), new Vector3(1.2f, 5.6f, 14f), matWall, parent);
        CreateBox("ElevatorCore_West", new Vector3(-8f, 2.8f, -16f), new Vector3(1.2f, 5.6f, 14f), matWall, parent);
        CreateBox("Mid_Drywall_1", new Vector3(-2f, 1.8f, 8f), new Vector3(6f, 3.6f, 0.9f), matWall, parent);
        CreateBox("Mid_MaterialStack", new Vector3(4f, 0.8f, 15f), new Vector3(3.2f, 1.6f, 2.2f), matWood, parent);
        CreateBox("Mid_SteelPillar", new Vector3(-11f, 2.8f, 2f), new Vector3(1.2f, 5.6f, 1.2f), matSteel, parent);

        // ======================== B SITE & B STAIRS (WEST) ========================
        CreateBox("Vertigo_BSitePad", new Vector3(-26f, 0.03f, -10f), new Vector3(15f, 0.06f, 15f), matHazard, parent);
        // Elevated B Stairs approach
        CreateBox("B_StairsPlatform", new Vector3(-29f, 1.8f, 12f), new Vector3(10f, 0.4f, 10f), matWall, parent);
        CreateRamp("B_StairsRamp_T", new Vector3(-29f, 0.9f, 21f), new Vector3(7f, 0.4f, 9f), Quaternion.Euler(12f, 0f, 0f), matWall, parent);
        // Extra site readability/cover
        CreateBox("B_DefaultCrate", new Vector3(-24f, 0.8f, -8f), new Vector3(2.0f, 1.6f, 2.0f), matWood, parent);
        CreateBox("B_Generator", new Vector3(-31f, 0.9f, -14f), new Vector3(2.6f, 1.8f, 1.8f), matMetal, parent);
        CreateBox("B_SiteMarker", new Vector3(-26f, 0.06f, -10f), new Vector3(4.0f, 0.02f, 0.35f), matHazard, parent);
        CreateBox("A_SiteMarker", new Vector3(24f, 0.06f, -12f), new Vector3(4.0f, 0.02f, 0.35f), matHazard, parent);
        CreateRamp("B_StairsRamp_Site", new Vector3(-29f, 0.9f, 3f), new Vector3(7f, 0.4f, 9f), Quaternion.Euler(-12f, 0f, 0f), matWall, parent);
        CreateBox("B_Wall_Divider", new Vector3(-17f, 2.6f, -10f), new Vector3(1.2f, 5.2f, 16f), matWall, parent);
        CreateBox("B_ElectricBox_1", new Vector3(-26f, 1.05f, -9f), new Vector3(2.2f, 2.1f, 1.8f), matMetal, parent);
        CreateBox("B_ElectricBox_2", new Vector3(-28.4f, 0.85f, -10f), new Vector3(1.8f, 1.7f, 1.8f), matMetal, parent);
        CreateBox("B_PillarCover", new Vector3(-34f, 2.6f, -13f), new Vector3(2.2f, 5.2f, 2.2f), matWall, parent);
        CreateBox("B_WoodCrate", new Vector3(-22f, 0.75f, -16f), new Vector3(2.2f, 1.5f, 2.0f), matWood, parent);

        // Crane Tower Mast Accent (iconic Vertigo landmark)
        CreateBox("Crane_Mast", new Vector3(-46f, 14f, -8f), new Vector3(3.2f, 34f, 3.2f), matHazard, parent);
        CreateBox("Crane_Boom", new Vector3(-22f, 26f, -8f), new Vector3(52f, 2.2f, 2.4f), matHazard, parent);

        // T Spawn & CT Spawn Divider Walls (clean cover at spawn)
        CreateBox("TSpawn_Barrier", new Vector3(0f, 1.6f, 26f), new Vector3(14f, 3.2f, 1.2f), matWall, parent);
        CreateBox("CTSpawn_Barrier", new Vector3(0f, 1.6f, -26f), new Vector3(14f, 3.2f, 1.2f), matWall, parent);

        MapDefinition def = parent.gameObject.AddComponent<MapDefinition>();
        def.mapId = "vertigo";
        def.displayName = "DE_VERTIGO";
        def.subtitle = "Arranha-Céu em Construção • Rampa A • Mid Elevador • Escadas B";
        def.ctSpawnPoint = CreateMarker("Vertigo_CTSpawn", new Vector3(0f, 0.15f, -33f), Quaternion.identity, parent);
        def.tSpawnPoint = CreateMarker("Vertigo_TSpawn", new Vector3(0f, 0.15f, 33f), Quaternion.Euler(0, 180, 0), parent);
        def.tBotSpawnPoints = CreateClusteredSpawns("Vertigo_TBot", new Vector3(0f, 0.15f, 33f), Quaternion.Euler(0, 180, 0), parent);
        def.ctBotSpawnPoints = CreateClusteredSpawns("Vertigo_CTBot", new Vector3(0f, 0.15f, -33f), Quaternion.identity, parent);
        def.waypoints = new Transform[]
        {
            CreateMarker("V_WP_MidNorth", new Vector3(0f, 0.1f, 18f), Quaternion.identity, parent),
            CreateMarker("V_WP_MidCenter", new Vector3(2f, 0.1f, 2f), Quaternion.identity, parent),
            CreateMarker("V_WP_ARamp", new Vector3(26f, 0.1f, 12f), Quaternion.identity, parent),
            CreateMarker("V_WP_ASite", new Vector3(24f, 0.1f, -11f), Quaternion.identity, parent),
            CreateMarker("V_WP_CTEast", new Vector3(18f, 0.1f, -26f), Quaternion.identity, parent),
            CreateMarker("V_WP_BStairs", new Vector3(-29f, 1.9f, 12f), Quaternion.identity, parent),
            CreateMarker("V_WP_BSite", new Vector3(-26f, 0.1f, -10f), Quaternion.identity, parent),
            CreateMarker("V_WP_CTWest", new Vector3(-18f, 0.1f, -26f), Quaternion.identity, parent)
        };
        def.bombSiteA = CreateMarker("Vertigo_BombSiteA", new Vector3(24f, 0.1f, -11f), Quaternion.identity, parent);
        def.bombSiteB = CreateMarker("Vertigo_BombSiteB", new Vector3(-26f, 0.1f, -10f), Quaternion.identity, parent);
        def.menuCamCenter = new Vector3(0f, 3f, -4f);
        def.menuCamRadius = 34f;
        def.menuCamHeight = 16f;
        def.sunColor = new Color(0.95f, 0.96f, 1.0f);
        def.sunIntensity = 1.28f;
        def.sunEuler = new Vector3(40f, 28f, 0f);
        def.skyColor = new Color(0.50f, 0.63f, 0.78f);
        def.ambientSky = new Color(0.42f, 0.52f, 0.64f);
        def.ambientEquator = new Color(0.38f, 0.41f, 0.46f);
        def.ambientGround = new Color(0.20f, 0.21f, 0.23f);
        def.fogColor = new Color(0.62f, 0.70f, 0.78f);
        def.fogDensity = 0.0042f;
        return def;
    }

    private static MapDefinition BuildCacheMap(Transform parent, Material matFloor, Material matWall, Material matSteel, Material matContainerG, Material matContainerR, Material matWood, Material matMetal)
    {
        // Chernobyl Industrial Yard & Warehouse Complex (84m x 80m)
        CreateBox("Cache_AsphaltGround", new Vector3(0f, -0.5f, 0f), new Vector3(84f, 1f, 80f), matFloor, parent);

        // Tall Industrial Concrete Perimeter Walls (6.5m)
        CreateBox("Cache_WallN", new Vector3(0f, 3.25f, 40f), new Vector3(84f, 6.5f, 1.4f), matWall, parent);
        CreateBox("Cache_WallS", new Vector3(0f, 3.25f, -40f), new Vector3(84f, 6.5f, 1.4f), matWall, parent);
        CreateBox("Cache_WallE", new Vector3(42f, 3.25f, 0f), new Vector3(1.4f, 6.5f, 80f), matWall, parent);
        CreateBox("Cache_WallW", new Vector3(-42f, 3.25f, 0f), new Vector3(1.4f, 6.5f, 80f), matWall, parent);

        // ======================== A SITE, A MAIN & SQUEAKY (EAST) ========================
        CreateBox("Cache_AMain_WallW", new Vector3(18f, 3.0f, 12f), new Vector3(1.4f, 6.0f, 22f), matWall, parent);
        CreateBox("Cache_AMain_Roof", new Vector3(30f, 6.0f, 14f), new Vector3(24f, 0.5f, 18f), matSteel, parent);
        // Iconic Red Shipping Container on A Site
        CreateBox("Cache_ARedContainer", new Vector3(27f, 1.5f, -12f), new Vector3(3.2f, 3.0f, 7.2f), matContainerR, parent);
        // Quad (A Site back corner cover) & Forklift
        CreateBox("Cache_AQuad_1", new Vector3(35f, 1.3f, -18f), new Vector3(3.4f, 2.6f, 2.2f), matWall, parent);
        CreateBox("Cache_AForklift", new Vector3(21f, 1.0f, -6f), new Vector3(2.2f, 2.0f, 3.0f), matMetal, parent);
        CreateBox("Cache_ForkliftMast", new Vector3(21f, 2.2f, -4.8f), new Vector3(0.25f, 2.2f, 0.25f), matSteel, parent);
        CreateBox("Cache_AHighwayWall", new Vector3(16f, 2.6f, -20f), new Vector3(1.4f, 5.2f, 14f), matWall, parent);
        CreateBox("Cache_ACrate", new Vector3(23f, 0.8f, -17f), new Vector3(2.0f, 1.6f, 2.0f), matWood, parent);
        CreateBox("Cache_ASiteMarker", new Vector3(27f, 0.06f, -12f), new Vector3(0.35f, 0.02f, 4.0f), matContainerR, parent);

        // ======================== MID, GARAGE & WHITE BOX (CENTER) ========================
        CreateBox("Cache_GarageWall_W", new Vector3(-12f, 3.0f, 14f), new Vector3(1.4f, 6.0f, 16f), matWall, parent);
        CreateBox("Cache_GarageRoof", new Vector3(2f, 5.8f, 16f), new Vector3(26f, 0.5f, 12f), matSteel, parent);
        // Iconic White Box & Mid Container
        CreateBox("Cache_MidWhiteBox", new Vector3(-3f, 0.95f, 2f), new Vector3(2.6f, 1.9f, 2.6f), matWall, parent);
        CreateBox("Cache_MidGreenContainer", new Vector3(7f, 1.4f, -3f), new Vector3(2.8f, 2.8f, 6.4f), matContainerG, parent);
        // Z Connector dividing Mid & CT Spawn
        CreateBox("Cache_ZWall_W", new Vector3(-6f, 2.8f, -16f), new Vector3(1.4f, 5.6f, 14f), matWall, parent);
        CreateBox("Cache_ZWall_E", new Vector3(6f, 2.8f, -16f), new Vector3(1.4f, 5.6f, 14f), matWall, parent);

        // ======================== B SITE, CHECKERS & HEAVEN (WEST) ========================
        CreateBox("Cache_BMain_WallE", new Vector3(-18f, 3.0f, 10f), new Vector3(1.4f, 6.0f, 22f), matWall, parent);
        // Heaven elevated balcony overlooking B Site
        CreateBox("Cache_BHeavenDeck", new Vector3(-22f, 3.0f, -21f), new Vector3(10f, 0.4f, 7f), matSteel, parent);
        CreateRamp("Cache_BHeavenRamp", new Vector3(-14f, 1.5f, -23f), new Vector3(7f, 0.4f, 4.5f), Quaternion.Euler(0f, 0f, -22f), matSteel, parent);
        CreateBox("Cache_BHeavenRail", new Vector3(-22f, 3.6f, -17.6f), new Vector3(10f, 0.9f, 0.35f), matSteel, parent);
        // B Site Center Boxes & Green Container
        CreateBox("Cache_BSiteBox_1", new Vector3(-28f, 1.0f, -10f), new Vector3(2.8f, 2.0f, 2.8f), matWood, parent);
        CreateBox("Cache_BSiteBox_2", new Vector3(-31f, 0.7f, -10f), new Vector3(2.0f, 1.4f, 2.0f), matWood, parent);
        CreateBox("Cache_BContainer", new Vector3(-35f, 1.4f, -3f), new Vector3(3.0f, 2.8f, 6.5f), matContainerG, parent);
        CreateBox("Cache_BHeadshotWall", new Vector3(-24f, 1.0f, -14f), new Vector3(5.0f, 2.0f, 1.0f), matWall, parent);
        CreateBox("Cache_BSiteMarker", new Vector3(-28f, 0.06f, -8f), new Vector3(0.35f, 0.02f, 4.0f), matContainerG, parent);
        CreateBox("Cache_BTireStack", new Vector3(-20.5f, 0.35f, -6.5f), new Vector3(1.2f, 0.7f, 1.2f), matSteel, parent);

        // Industrial Cooling Towers / Chimneys outside perimeter for authentic Chernobyl silhouette
        CreateBox("Chernobyl_Tower1", new Vector3(-56f, 14f, 25f), new Vector3(12f, 28f, 12f), matWall, parent);
        CreateBox("Chernobyl_Tower2", new Vector3(58f, 16f, -22f), new Vector3(10f, 32f, 10f), matSteel, parent);

        MapDefinition def = parent.gameObject.AddComponent<MapDefinition>();
        def.mapId = "cache";
        def.displayName = "DE_CACHE";
        def.subtitle = "Complexo Industrial • A Main • Mid Garage • B Checkers & Heaven";
        def.ctSpawnPoint = CreateMarker("Cache_CTSpawn", new Vector3(0f, 0.15f, -32f), Quaternion.identity, parent);
        def.tSpawnPoint = CreateMarker("Cache_TSpawn", new Vector3(0f, 0.15f, 32f), Quaternion.Euler(0, 180, 0), parent);
        def.tBotSpawnPoints = CreateClusteredSpawns("Cache_TBot", new Vector3(0f, 0.15f, 32f), Quaternion.Euler(0, 180, 0), parent);
        def.ctBotSpawnPoints = CreateClusteredSpawns("Cache_CTBot", new Vector3(0f, 0.15f, -32f), Quaternion.identity, parent);
        def.waypoints = new Transform[]
        {
            CreateMarker("C_WP_Garage", new Vector3(0f, 0.1f, 16f), Quaternion.identity, parent),
            CreateMarker("C_WP_Mid", new Vector3(0f, 0.1f, 1f), Quaternion.identity, parent),
            CreateMarker("C_WP_ZConn", new Vector3(0f, 0.1f, -15f), Quaternion.identity, parent),
            CreateMarker("C_WP_AMain", new Vector3(28f, 0.1f, 10f), Quaternion.identity, parent),
            CreateMarker("C_WP_ASite", new Vector3(26f, 0.1f, -12f), Quaternion.identity, parent),
            CreateMarker("C_WP_Highway", new Vector3(19f, 0.1f, -26f), Quaternion.identity, parent),
            CreateMarker("C_WP_BMain", new Vector3(-28f, 0.1f, 10f), Quaternion.identity, parent),
            CreateMarker("C_WP_BSite", new Vector3(-28f, 0.1f, -10f), Quaternion.identity, parent),
            CreateMarker("C_WP_Tree", new Vector3(-24f, 0.1f, -28f), Quaternion.identity, parent)
        };
        def.bombSiteA = CreateMarker("Cache_BombSiteA", new Vector3(26f, 0.1f, -12f), Quaternion.identity, parent);
        def.bombSiteB = CreateMarker("Cache_BombSiteB", new Vector3(-28f, 0.1f, -10f), Quaternion.identity, parent);
        def.menuCamCenter = new Vector3(0f, 3f, -4f);
        def.menuCamRadius = 32f;
        def.menuCamHeight = 14f;
        def.sunColor = new Color(0.88f, 0.90f, 0.86f);
        def.sunIntensity = 1.10f;
        def.sunEuler = new Vector3(38f, -52f, 0f);
        def.skyColor = new Color(0.46f, 0.50f, 0.49f);
        def.ambientSky = new Color(0.36f, 0.40f, 0.39f);
        def.ambientEquator = new Color(0.32f, 0.34f, 0.31f);
        def.ambientGround = new Color(0.16f, 0.17f, 0.15f);
        def.fogColor = new Color(0.52f, 0.55f, 0.52f);
        def.fogDensity = 0.0062f;
        return def;
    }

    private static void AddLightingProbes(Transform parent, Vector3 center, Vector3 size)
    {
        GameObject rpObj = new GameObject("ReflectionProbe");
        rpObj.transform.SetParent(parent, false);
        rpObj.transform.position = center;
        ReflectionProbe rp = rpObj.AddComponent<ReflectionProbe>();
        rp.mode = UnityEngine.Rendering.ReflectionProbeMode.Realtime;
        rp.refreshMode = UnityEngine.Rendering.ReflectionProbeRefreshMode.OnAwake;
        rp.resolution = 128;
        rp.size = size;
        rp.intensity = 0.75f;

        GameObject lpObj = new GameObject("LightProbeGroup");
        lpObj.transform.SetParent(parent, false);
        lpObj.transform.position = center;
        LightProbeGroup lpg = lpObj.AddComponent<LightProbeGroup>();
        Vector3[] positions = new Vector3[]
        {
            new Vector3(-18f, -1f, -18f), new Vector3(0f, -1f, -18f), new Vector3(18f, -1f, -18f),
            new Vector3(-18f, -1f,   0f), new Vector3(0f, -1f,   0f), new Vector3(18f, -1f,   0f),
            new Vector3(-18f, -1f,  18f), new Vector3(0f, -1f,  18f), new Vector3(18f, -1f,  18f),
            new Vector3(-12f,  4f, -12f), new Vector3(12f, 4f, -12f), new Vector3(-12f, 4f, 12f), new Vector3(12f, 4f, 12f)
        };
        lpg.probePositions = positions;
    }

    private static MapDefinition BuildTrainingArenaMap(Transform parent, Material matFloor, Material matWall, Material matSteel, Material matHazard, Material matWood)
    {
        // Clean Tactical Training Range & Movement Course (56m x 56m)
        CreateBox("Train_Floor", new Vector3(0f, -0.5f, 6f), new Vector3(56f, 1f, 56f), matFloor, parent);
        CreateBox("Train_WallN", new Vector3(0f, 3.25f, 34f), new Vector3(56f, 6.5f, 1.2f), matWall, parent);
        CreateBox("Train_WallS", new Vector3(0f, 3.25f, -22f), new Vector3(56f, 6.5f, 1.2f), matWall, parent);
        CreateBox("Train_WallE", new Vector3(28f, 3.25f, 6f), new Vector3(1.2f, 6.5f, 56f), matWall, parent);
        CreateBox("Train_WallW", new Vector3(-28f, 3.25f, 6f), new Vector3(1.2f, 6.5f, 56f), matWall, parent);

        // Shooting Bay Counter & Hazard Line
        CreateBox("Train_ShootingLine", new Vector3(0f, 0.05f, -6f), new Vector3(24f, 0.10f, 0.6f), matHazard, parent);
        CreateBox("Train_BayDividerL", new Vector3(-12f, 1.5f, -9f), new Vector3(0.6f, 3.0f, 6f), matSteel, parent);
        CreateBox("Train_BayDividerR", new Vector3(12f, 1.5f, -9f), new Vector3(0.6f, 3.0f, 6f), matSteel, parent);
        CreateBox("Train_Backstop", new Vector3(0f, 2.5f, 24f), new Vector3(28f, 5.0f, 0.8f), matSteel, parent);

        // Movement & Bhop Platform Course (East Side)
        CreateBox("Course_Plat1", new Vector3(18f, 0.4f, -4f), new Vector3(3.2f, 0.8f, 3.2f), matWood, parent);
        CreateBox("Course_Plat2", new Vector3(18f, 0.9f,  2f), new Vector3(3.0f, 1.8f, 3.0f), matWood, parent);
        CreateBox("Course_Plat3", new Vector3(18f, 1.3f,  8f), new Vector3(3.0f, 2.6f, 3.0f), matSteel, parent);
        CreateBox("Course_Plat4", new Vector3(18f, 1.3f, 15f), new Vector3(3.4f, 2.6f, 3.4f), matHazard, parent);

        // Counter-strafe Peek Walls (West Side)
        CreateBox("Peek_Wall1", new Vector3(-17f, 1.6f,  2f), new Vector3(3.2f, 3.2f, 0.8f), matWall, parent);
        CreateBox("Peek_Wall2", new Vector3(-21f, 1.6f, 10f), new Vector3(3.2f, 3.2f, 0.8f), matWall, parent);

        TrainingArenaController tac = parent.gameObject.AddComponent<TrainingArenaController>();
        tac.targetZoneCenter = CreateMarker("Training_TargetCenter", new Vector3(0f, 2.0f, 12f), Quaternion.identity, parent);
        tac.movementCheckpoints = new Transform[]
        {
            CreateMarker("Train_CP1", new Vector3(18f, 1.1f, -4f), Quaternion.identity, parent),
            CreateMarker("Train_CP2", new Vector3(18f, 2.0f,  2f), Quaternion.identity, parent),
            CreateMarker("Train_CP3", new Vector3(18f, 2.8f,  8f), Quaternion.identity, parent),
            CreateMarker("Train_CP4", new Vector3(18f, 2.8f, 15f), Quaternion.identity, parent)
        };

        MapDefinition def = parent.gameObject.AddComponent<MapDefinition>();
        def.mapId = "training";
        def.displayName = "ARENA DE TREINO";
        def.subtitle = "Reflexos • Precisão • Circuito de Movimento • Tutorial";
        def.ctSpawnPoint = CreateMarker("Train_Spawn", new Vector3(0f, 0.15f, -11f), Quaternion.identity, parent);
        def.tSpawnPoint = CreateMarker("Train_TSpawn", new Vector3(0f, 0.15f, 16f), Quaternion.Euler(0, 180, 0), parent);
        def.tBotSpawnPoints = CreateClusteredSpawns("Train_TBot", new Vector3(0f, 0.15f, 16f), Quaternion.Euler(0, 180, 0), parent);
        def.ctBotSpawnPoints = CreateClusteredSpawns("Train_CTBot", new Vector3(0f, 0.15f, -11f), Quaternion.identity, parent);
        def.waypoints = tac.movementCheckpoints;
        def.bombSiteA = tac.targetZoneCenter;
        def.bombSiteB = tac.targetZoneCenter;
        def.menuCamCenter = new Vector3(0f, 2.5f, 4f);
        def.menuCamRadius = 24f;
        def.menuCamHeight = 11f;
        def.sunColor = new Color(0.96f, 0.97f, 1.0f);
        def.sunIntensity = 1.22f;
        def.sunEuler = new Vector3(45f, -20f, 0f);
        def.skyColor = new Color(0.48f, 0.56f, 0.66f);
        def.ambientSky = new Color(0.40f, 0.48f, 0.58f);
        def.ambientEquator = new Color(0.35f, 0.37f, 0.40f);
        def.ambientGround = new Color(0.18f, 0.19f, 0.20f);
        def.fogColor = new Color(0.54f, 0.60f, 0.68f);
        def.fogDensity = 0.0035f;
        return def;
    }

    private static GameObject CreateRamp(string name, Vector3 pos, Vector3 scale, Quaternion rot, Material mat, Transform parent)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        go.transform.localScale = scale;
        go.transform.rotation = rot;
        go.GetComponent<Renderer>().sharedMaterial = mat;
        return go;
    }

    private static GameObject CreateBox(string name, Vector3 pos, Vector3 scale, Material mat, Transform parent)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        go.transform.localScale = scale;
        go.GetComponent<Renderer>().sharedMaterial = mat;
        return go;
    }

    private static Transform CreateMarker(string name, Vector3 pos, Quaternion rot, Transform parent)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        go.transform.rotation = rot;
        return go.transform;
    }

    private static GameObject CreateBotPrefab(Material matBody, Material matHead)
    {
        // Tactical enemy silhouette (procedural, no external assets). Palette is readable at FPS distances.
        Material matPants = CreateOrUpdateMaterial("Assets/Materials/Mat_BotPants.mat", new Color(0.28f, 0.30f, 0.24f), 0.10f);
        Material matVest = CreateOrUpdateMaterial("Assets/Materials/Mat_BotVest.mat", new Color(0.16f, 0.18f, 0.20f), 0.22f);
        Material matVestAccent = CreateOrUpdateMaterial("Assets/Materials/Mat_BotVestAccent.mat", new Color(0.32f, 0.34f, 0.28f), 0.18f);
        Material matSkin = CreateOrUpdateMaterial("Assets/Materials/Mat_BotSkin.mat", new Color(0.82f, 0.65f, 0.52f), 0.15f);
        Material matBalaclava = CreateOrUpdateMaterial("Assets/Materials/Mat_BotBalaclava.mat", new Color(0.12f, 0.12f, 0.13f), 0.10f);
        Material matBoot = CreateOrUpdateMaterial("Assets/Materials/Mat_BotBoot.mat", new Color(0.10f, 0.10f, 0.11f), 0.12f);
        Material matArmor = CreateOrUpdateMaterial("Assets/Materials/Mat_BotArmor.mat", new Color(0.22f, 0.23f, 0.25f), 0.28f);
        Material matGoggle = CreateOrUpdateMaterial("Assets/Materials/Mat_BotGoggle.mat", new Color(0.35f, 0.42f, 0.46f), 0.65f);
        Material matWoodGun = CreateOrUpdateMaterial("Assets/Materials/Mat_BotGunWood.mat", new Color(0.46f, 0.27f, 0.13f), 0.25f);
        Material matSteelGun = CreateOrUpdateMaterial("Assets/Materials/Mat_BotGunSteel.mat", new Color(0.16f, 0.17f, 0.19f), 0.62f);

        GameObject botRoot = new GameObject("EnemyBot");
        CharacterController cc = botRoot.AddComponent<CharacterController>();
        cc.height = 1.8f;
        cc.radius = 0.35f;
        cc.stepOffset = 0.45f;
        cc.center = new Vector3(0f, 0.9f, 0f);

        HealthSystem health = botRoot.AddComponent<HealthSystem>();
        health.maxHealth = 100f;
        botRoot.AddComponent<BotAI>();

        // Body Hitbox (1x) - covers legs + torso up to neck (kept below head hitbox).
        GameObject bodyHitObj = new GameObject("Body");
        bodyHitObj.transform.SetParent(botRoot.transform, false);
        bodyHitObj.transform.localPosition = new Vector3(0f, 0.72f, 0f);
        BoxCollider bodyCol = bodyHitObj.AddComponent<BoxCollider>();
        bodyCol.size = new Vector3(0.60f, 1.42f, 0.40f);
        Hitbox bodyHitbox = bodyHitObj.AddComponent<Hitbox>();
        bodyHitbox.targetHealth = health;
        bodyHitbox.isHead = false;
        bodyHitbox.damageMultiplier = 1f;

        // Torso / vest / belt (layered for a readable tactical silhouette)
        CreateBotPart(PrimitiveType.Cube, "Torso_Shirt", botRoot.transform, new Vector3(0f, 1.12f, 0f), new Vector3(0.44f, 0.56f, 0.24f), Quaternion.identity, matBody);
        CreateBotPart(PrimitiveType.Cube, "Torso_Shoulders", botRoot.transform, new Vector3(0f, 1.33f, 0f), new Vector3(0.56f, 0.16f, 0.28f), Quaternion.identity, matBody);
        CreateBotPart(PrimitiveType.Cube, "TacticalVest", botRoot.transform, new Vector3(0f, 1.16f, 0.015f), new Vector3(0.50f, 0.44f, 0.31f), Quaternion.identity, matVest);
        CreateBotPart(PrimitiveType.Cube, "VestCollar", botRoot.transform, new Vector3(0f, 1.36f, 0.05f), new Vector3(0.34f, 0.10f, 0.24f), Quaternion.identity, matArmor);
        CreateBotPart(PrimitiveType.Cube, "VestPlate", botRoot.transform, new Vector3(0f, 1.18f, 0.17f), new Vector3(0.28f, 0.24f, 0.04f), Quaternion.identity, matArmor);
        CreateBotPart(PrimitiveType.Cube, "VestPouch_L", botRoot.transform, new Vector3(-0.13f, 1.03f, 0.17f), new Vector3(0.11f, 0.13f, 0.06f), Quaternion.identity, matVestAccent);
        CreateBotPart(PrimitiveType.Cube, "VestPouch_R", botRoot.transform, new Vector3(0.13f, 1.03f, 0.17f), new Vector3(0.11f, 0.13f, 0.06f), Quaternion.identity, matVestAccent);
        CreateBotPart(PrimitiveType.Cube, "Belt", botRoot.transform, new Vector3(0f, 0.86f, 0f), new Vector3(0.48f, 0.08f, 0.29f), Quaternion.identity, matBalaclava);
        CreateBotPart(PrimitiveType.Cube, "BeltBuckle", botRoot.transform, new Vector3(0f, 0.86f, 0.15f), new Vector3(0.08f, 0.06f, 0.02f), Quaternion.identity, matSteelGun);
        CreateBotPart(PrimitiveType.Cube, "Backpack", botRoot.transform, new Vector3(0f, 1.14f, -0.17f), new Vector3(0.28f, 0.34f, 0.12f), Quaternion.identity, matArmor);

        // Legs / knees / boots (separated for better proportions)
        CreateBotPart(PrimitiveType.Cube, "Hip", botRoot.transform, new Vector3(0f, 0.82f, 0f), new Vector3(0.42f, 0.14f, 0.24f), Quaternion.identity, matPants);
        CreateBotPart(PrimitiveType.Cube, "Leg_L_Upper", botRoot.transform, new Vector3(-0.12f, 0.60f, 0f), new Vector3(0.16f, 0.34f, 0.18f), Quaternion.identity, matPants);
        CreateBotPart(PrimitiveType.Cube, "Leg_R_Upper", botRoot.transform, new Vector3(0.12f, 0.60f, 0f), new Vector3(0.16f, 0.34f, 0.18f), Quaternion.identity, matPants);
        CreateBotPart(PrimitiveType.Cube, "KneePad_L", botRoot.transform, new Vector3(-0.12f, 0.41f, 0.06f), new Vector3(0.12f, 0.10f, 0.06f), Quaternion.identity, matArmor);
        CreateBotPart(PrimitiveType.Cube, "KneePad_R", botRoot.transform, new Vector3(0.12f, 0.41f, 0.06f), new Vector3(0.12f, 0.10f, 0.06f), Quaternion.identity, matArmor);
        CreateBotPart(PrimitiveType.Cube, "Leg_L_Lower", botRoot.transform, new Vector3(-0.12f, 0.24f, 0f), new Vector3(0.15f, 0.30f, 0.17f), Quaternion.identity, matPants);
        CreateBotPart(PrimitiveType.Cube, "Leg_R_Lower", botRoot.transform, new Vector3(0.12f, 0.24f, 0f), new Vector3(0.15f, 0.30f, 0.17f), Quaternion.identity, matPants);
        CreateBotPart(PrimitiveType.Cube, "Boot_L", botRoot.transform, new Vector3(-0.12f, 0.07f, 0.05f), new Vector3(0.17f, 0.14f, 0.30f), Quaternion.identity, matBoot);
        CreateBotPart(PrimitiveType.Cube, "Boot_R", botRoot.transform, new Vector3(0.12f, 0.07f, 0.05f), new Vector3(0.17f, 0.14f, 0.30f), Quaternion.identity, matBoot);

        // Arms in a weapon-hold pose (upper arm + forearm + glove) for clearer silhouette.
        CreateBotPart(PrimitiveType.Cube, "ShoulderPad_L", botRoot.transform, new Vector3(-0.31f, 1.31f, 0.02f), new Vector3(0.14f, 0.10f, 0.18f), Quaternion.identity, matArmor);
        CreateBotPart(PrimitiveType.Cube, "ShoulderPad_R", botRoot.transform, new Vector3(0.31f, 1.31f, 0.02f), new Vector3(0.14f, 0.10f, 0.18f), Quaternion.identity, matArmor);
        CreateBotPart(PrimitiveType.Cube, "Arm_R_Upper", botRoot.transform, new Vector3(0.33f, 1.18f, 0.06f), new Vector3(0.12f, 0.12f, 0.28f), Quaternion.Euler(18f, -18f, 0f), matBody);
        CreateBotPart(PrimitiveType.Cube, "Arm_R_Lower", botRoot.transform, new Vector3(0.22f, 1.12f, 0.28f), new Vector3(0.11f, 0.11f, 0.28f), Quaternion.Euler(10f, -8f, 0f), matBody);
        CreateBotPart(PrimitiveType.Cube, "Glove_R", botRoot.transform, new Vector3(0.18f, 1.09f, 0.42f), new Vector3(0.11f, 0.10f, 0.12f), Quaternion.identity, matBalaclava);
        CreateBotPart(PrimitiveType.Cube, "Arm_L_Upper", botRoot.transform, new Vector3(-0.28f, 1.20f, 0.10f), new Vector3(0.12f, 0.12f, 0.28f), Quaternion.Euler(18f, 28f, 0f), matBody);
        CreateBotPart(PrimitiveType.Cube, "Arm_L_Lower", botRoot.transform, new Vector3(-0.10f, 1.14f, 0.34f), new Vector3(0.11f, 0.11f, 0.30f), Quaternion.Euler(8f, 42f, 0f), matBody);
        CreateBotPart(PrimitiveType.Cube, "Glove_L", botRoot.transform, new Vector3(0.03f, 1.11f, 0.48f), new Vector3(0.11f, 0.10f, 0.12f), Quaternion.identity, matBalaclava);

        // Neck + head (balaclava/helmet silhouette, readable at range)
        CreateBotPart(PrimitiveType.Cylinder, "Neck", botRoot.transform, new Vector3(0f, 1.44f, 0.01f), new Vector3(0.12f, 0.07f, 0.12f), Quaternion.identity, matSkin);

        GameObject head = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        head.name = "Head";
        head.transform.SetParent(botRoot.transform, false);
        head.transform.localPosition = new Vector3(0f, 1.60f, 0.01f);
        head.transform.localScale = new Vector3(0.31f, 0.34f, 0.31f);
        head.GetComponent<Renderer>().sharedMaterial = matBalaclava;
        SphereCollider headCol = head.GetComponent<SphereCollider>();
        if (headCol != null) headCol.radius = 0.62f; // keeps ~0.20m world radius feel
        Hitbox headHitbox = head.AddComponent<Hitbox>();
        headHitbox.targetHealth = health;
        headHitbox.isHead = true;
        headHitbox.damageMultiplier = 4f;

        // Face/helmet details (no external textures; purely geometric).
        CreateBotPart(PrimitiveType.Cube, "HelmetCap", head.transform, new Vector3(0f, 0.34f, -0.02f), new Vector3(0.96f, 0.30f, 0.98f), Quaternion.identity, matArmor);
        CreateBotPart(PrimitiveType.Cube, "Headband", head.transform, new Vector3(0f, 0.22f, 0.02f), new Vector3(1.06f, 0.16f, 1.06f), Quaternion.identity, matHead);
        CreateBotPart(PrimitiveType.Cube, "Face_EyeSlit", head.transform, new Vector3(0f, 0.06f, 0.40f), new Vector3(0.72f, 0.18f, 0.30f), Quaternion.identity, matSkin);
        CreateBotPart(PrimitiveType.Cube, "Goggles", head.transform, new Vector3(0f, 0.10f, 0.46f), new Vector3(0.62f, 0.14f, 0.10f), Quaternion.identity, matGoggle);
        CreateBotPart(PrimitiveType.Cube, "GoggleStrap", head.transform, new Vector3(0f, 0.10f, -0.02f), new Vector3(1.04f, 0.08f, 0.98f), Quaternion.identity, matBalaclava);
        CreateBotPart(PrimitiveType.Cube, "Headset", head.transform, new Vector3(0.54f, 0.02f, 0.0f), new Vector3(0.14f, 0.34f, 0.34f), Quaternion.identity, matArmor);
        CreateBotPart(PrimitiveType.Cube, "Headset_Mic", head.transform, new Vector3(0.24f, -0.10f, 0.46f), new Vector3(0.28f, 0.05f, 0.05f), Quaternion.Euler(0f, 18f, 0f), matArmor);

        // AK-47 in hands (kept procedural but more readable).
        GameObject gunRoot = new GameObject("BotAK47");
        gunRoot.transform.SetParent(botRoot.transform, false);
        gunRoot.transform.localPosition = new Vector3(0.16f, 1.16f, 0.42f);
        gunRoot.transform.localRotation = Quaternion.Euler(0f, -8f, 0f);
        CreateBotPart(PrimitiveType.Cube, "Receiver", gunRoot.transform, Vector3.zero, new Vector3(0.06f, 0.09f, 0.34f), Quaternion.identity, matSteelGun);
        CreateBotPart(PrimitiveType.Cube, "DustCover", gunRoot.transform, new Vector3(0f, 0.045f, 0.02f), new Vector3(0.05f, 0.02f, 0.26f), Quaternion.identity, matSteelGun);
        CreateBotPart(PrimitiveType.Cube, "Stock", gunRoot.transform, new Vector3(0f, -0.02f, -0.25f), new Vector3(0.05f, 0.10f, 0.22f), Quaternion.Euler(6f, 0f, 0f), matWoodGun);
        CreateBotPart(PrimitiveType.Cube, "StockButt", gunRoot.transform, new Vector3(0f, -0.03f, -0.36f), new Vector3(0.055f, 0.11f, 0.04f), Quaternion.identity, matArmor);
        CreateBotPart(PrimitiveType.Cube, "Handguard", gunRoot.transform, new Vector3(0f, 0.01f, 0.24f), new Vector3(0.058f, 0.075f, 0.22f), Quaternion.identity, matWoodGun);
        CreateBotPart(PrimitiveType.Cube, "Grip", gunRoot.transform, new Vector3(0f, -0.10f, -0.05f), new Vector3(0.04f, 0.11f, 0.07f), Quaternion.Euler(-12f, 0f, 0f), matArmor);
        CreateBotPart(PrimitiveType.Cube, "Mag", gunRoot.transform, new Vector3(0f, -0.14f, 0.08f), new Vector3(0.042f, 0.20f, 0.075f), Quaternion.Euler(18f, 0f, 0f), matSteelGun);
        CreateBotPart(PrimitiveType.Cylinder, "Barrel", gunRoot.transform, new Vector3(0f, 0.025f, 0.46f), new Vector3(0.024f, 0.19f, 0.024f), Quaternion.Euler(90f, 0f, 0f), matSteelGun);
        CreateBotPart(PrimitiveType.Cube, "FrontSight", gunRoot.transform, new Vector3(0f, 0.07f, 0.36f), new Vector3(0.02f, 0.06f, 0.02f), Quaternion.identity, matSteelGun);
        CreateBotPart(PrimitiveType.Cube, "RearSight", gunRoot.transform, new Vector3(0f, 0.07f, -0.02f), new Vector3(0.03f, 0.03f, 0.02f), Quaternion.identity, matSteelGun);

        GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(botRoot, BotPrefabPath);
        Object.DestroyImmediate(botRoot);
        return savedPrefab;
    }

    private static void CreateBotPart(PrimitiveType type, string name, Transform parent, Vector3 localPos, Vector3 localScale, Quaternion localRot, Material mat)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        go.name = name;
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = localScale;
        go.transform.localRotation = localRot;
        go.GetComponent<Renderer>().sharedMaterial = mat;
    }

    private static GameObject CreatePlayer(Transform spawn)
    {
        GameObject player = new GameObject("Player");
        player.tag = "Player";
        player.transform.position = spawn.position;
        player.transform.rotation = spawn.rotation;

        CharacterController cc = player.AddComponent<CharacterController>();
        cc.height = 1.8f;
        cc.radius = 0.35f;
        cc.stepOffset = 0.45f;
        cc.center = new Vector3(0f, 0.9f, 0f);

        GameObject camObj = new GameObject("Main Camera");
        camObj.tag = "MainCamera";
        camObj.transform.SetParent(player.transform, false);
        camObj.transform.localPosition = new Vector3(0f, 1.58f, 0f);
        Camera cam = camObj.AddComponent<Camera>();
        cam.fieldOfView = 75f;
        cam.nearClipPlane = 0.05f;
        camObj.AddComponent<AudioListener>();

        GameObject weaponHolder = new GameObject("WeaponHolder");
        weaponHolder.transform.SetParent(camObj.transform, false);
        weaponHolder.transform.localPosition = new Vector3(0.24f, -0.22f, 0.42f);

        PlayerMovement pm = player.AddComponent<PlayerMovement>();
        pm.cameraTransform = camObj.transform;

        HealthSystem health = player.AddComponent<HealthSystem>();
        health.maxHealth = 100f;

        WeaponController wc = player.AddComponent<WeaponController>();
        wc.playerCamera = cam;
        wc.weaponHolder = weaponHolder.transform;

        return player;
    }

    private static void CreateUIAndEventSystem(Camera playerCam, Camera menuCam, out HUDController hud, out BuyMenuController buyMenu)
    {
        Font uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (uiFont == null) uiFont = Resources.GetBuiltinResource<Font>("Arial.ttf");

        GameObject canvasObj = new GameObject("HUD_Canvas");
        Canvas canvas = canvasObj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        canvasObj.AddComponent<GraphicRaycaster>();

        hud = canvasObj.AddComponent<HUDController>();
        buyMenu = canvasObj.AddComponent<BuyMenuController>();
        MainMenuController mainMenu = canvasObj.AddComponent<MainMenuController>();
        canvasObj.AddComponent<XboxMenuNavigator>();
        mainMenu.menuCamera = menuCam;
        mainMenu.playerCamera = playerCam;

        // ==================== GAMEPLAY HUD ROOT ====================
        GameObject gameplayHud = new GameObject("GameplayHUD");
        gameplayHud.transform.SetParent(canvasObj.transform, false);
        RectTransform ghRt = gameplayHud.AddComponent<RectTransform>();
        ghRt.anchorMin = Vector2.zero;
        ghRt.anchorMax = Vector2.one;
        ghRt.offsetMin = Vector2.zero;
        ghRt.offsetMax = Vector2.zero;
        mainMenu.gameplayHudRoot = gameplayHud;

        // Red Damage Vignette (invisible until hit)
        GameObject dmgVig = CreatePanel("DamageVignette", gameplayHud.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Color(0.85f, 0.05f, 0.05f, 0f));
        Image dmgImg = dmgVig.GetComponent<Image>();
        dmgImg.raycastTarget = false;
        hud.damageVignetteImage = dmgImg;

        // Scope Overlay (AWP)
        GameObject scopeObj = CreatePanel("ScopeOverlay", gameplayHud.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Color(0, 0, 0, 0.35f));
        CreateUIImage("ScopeLineH", scopeObj.transform, new Vector2(0.5f, 0.5f), new Vector2(1920, 2), Vector2.zero, Color.black);
        CreateUIImage("ScopeLineV", scopeObj.transform, new Vector2(0.5f, 0.5f), new Vector2(2, 1080), Vector2.zero, Color.black);
        scopeObj.SetActive(false);
        hud.scopeOverlay = scopeObj;

        // Dynamic Crosshair + Hitmarker
        GameObject chRoot = new GameObject("Crosshair");
        chRoot.transform.SetParent(gameplayHud.transform, false);
        RectTransform chRt = chRoot.AddComponent<RectTransform>();
        chRt.anchorMin = new Vector2(0.5f, 0.5f);
        chRt.anchorMax = new Vector2(0.5f, 0.5f);
        chRt.sizeDelta = Vector2.zero;

        Color chColor = new Color(0.15f, 1f, 0.25f, 0.95f);
        hud.crosshairRoot = chRoot;
        hud.crosshairTop = CreateUIImage("CH_Top", chRoot.transform, new Vector2(0.5f, 0.5f), new Vector2(2, 10), new Vector2(0, 8), chColor);
        hud.crosshairBottom = CreateUIImage("CH_Bottom", chRoot.transform, new Vector2(0.5f, 0.5f), new Vector2(2, 10), new Vector2(0, -8), chColor);
        hud.crosshairLeft = CreateUIImage("CH_Left", chRoot.transform, new Vector2(0.5f, 0.5f), new Vector2(10, 2), new Vector2(-8, 0), chColor);
        hud.crosshairRight = CreateUIImage("CH_Right", chRoot.transform, new Vector2(0.5f, 0.5f), new Vector2(10, 2), new Vector2(8, 0), chColor);
        hud.crosshairDot = CreateUIImage("CH_Dot", chRoot.transform, new Vector2(0.5f, 0.5f), new Vector2(3, 3), Vector2.zero, chColor);
        hud.crosshairDot.gameObject.SetActive(false);

        hud.fpsCounterText = CreateUIText("FpsCounter", gameplayHud.transform, uiFont, "FPS: 144", 18, TextAnchor.UpperRight,
            new Vector2(1, 1), new Vector2(1, 1), new Vector2(-24, -6), new Vector2(160, 24), new Color(0.45f, 0.95f, 0.45f));

        RectTransform hmRt = CreateUIImage("Hitmarker", gameplayHud.transform, new Vector2(0.5f, 0.5f), new Vector2(14, 14), Vector2.zero, Color.white);
        hmRt.localRotation = Quaternion.Euler(0f, 0f, 45f);
        Image hmImg = hmRt.GetComponent<Image>();
        hmImg.raycastTarget = false;
        hmRt.gameObject.SetActive(false);
        hud.hitmarkerImage = hmImg;

        // Top-Left CS2 Radar (Full Top-Down Mirage Map Overview)
        GameObject radarBox = CreatePanel("CS2_Radar", gameplayHud.transform, new Vector2(0, 1), new Vector2(0, 1),
            new Vector2(22, -234), new Vector2(234, -22), new Color(0.08f, 0.11f, 0.15f, 0.90f));
        CreatePanel("RadarBorderTop", radarBox.transform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -3), Vector2.zero, new Color(0.90f, 0.58f, 0.12f, 0.95f));

        // Crisp Top-Down Mirage Map Layout Silhouettes inside Radar (212x212 => scale ~2.4px per meter)
        Color mapWalkable = new Color(0.24f, 0.28f, 0.34f, 0.85f);
        Color mapSite = new Color(0.55f, 0.22f, 0.18f, 0.72f);
        Color mapWall = new Color(0.11f, 0.13f, 0.16f, 0.95f);

        CreateUIImage("Map_ArenaBase", radarBox.transform, new Vector2(0.5f, 0.5f), new Vector2(190, 182), Vector2.zero, mapWalkable);
        // Key Mirage Walls on Radar
        CreateUIImage("Map_W_ARamp", radarBox.transform, new Vector2(0.5f, 0.5f), new Vector2(5, 38), new Vector2(48, 30), mapWall);
        CreateUIImage("Map_W_Jungle", radarBox.transform, new Vector2(0.5f, 0.5f), new Vector2(28, 5), new Vector2(26, -44), mapWall);
        CreateUIImage("Map_W_Conn", radarBox.transform, new Vector2(0.5f, 0.5f), new Vector2(22, 5), new Vector2(30, 7), mapWall);
        CreateUIImage("Map_W_Short", radarBox.transform, new Vector2(0.5f, 0.5f), new Vector2(24, 5), new Vector2(-28, -2), mapWall);
        CreateUIImage("Map_W_MarketN", radarBox.transform, new Vector2(0.5f, 0.5f), new Vector2(34, 5), new Vector2(-58, -37), mapWall);
        CreateUIImage("Map_W_MarketE", radarBox.transform, new Vector2(0.5f, 0.5f), new Vector2(5, 28), new Vector2(-33, -51), mapWall);
        CreateUIImage("Map_W_BApps", radarBox.transform, new Vector2(0.5f, 0.5f), new Vector2(4, 42), new Vector2(-65, 42), mapWall);
        // Bombsites A & B Highlights + Labels
        CreateUIImage("Map_SiteA", radarBox.transform, new Vector2(0.5f, 0.5f), new Vector2(36, 38), new Vector2(58, -23), mapSite);
        CreateUIImage("Map_SiteB", radarBox.transform, new Vector2(0.5f, 0.5f), new Vector2(36, 38), new Vector2(-64, -9), mapSite);
        CreateUIText("Map_LblA", radarBox.transform, uiFont, "A", 16, TextAnchor.MiddleCenter,
            new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(58, -23), new Vector2(24, 24), new Color(1f, 0.85f, 0.35f));
        CreateUIText("Map_LblB", radarBox.transform, uiFont, "B", 16, TextAnchor.MiddleCenter,
            new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-64, -9), new Vector2(24, 24), new Color(1f, 0.85f, 0.35f));
        CreateUIText("Map_LblMid", radarBox.transform, uiFont, "MID", 11, TextAnchor.MiddleCenter,
            new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 8), new Vector2(36, 18), new Color(1f, 1f, 1f, 0.45f));

        hud.radarContainer = radarBox.GetComponent<RectTransform>();

        // Planted C4 Marker on Radar
        RectTransform bombIcon = CreateUIImage("RadarBombC4", radarBox.transform, new Vector2(0.5f, 0.5f), new Vector2(13, 13), Vector2.zero, new Color(1f, 0.78f, 0.12f, 1f));
        bombIcon.localRotation = Quaternion.Euler(0f, 0f, 45f);
        bombIcon.gameObject.SetActive(false);
        hud.radarBombIcon = bombIcon;

        // Player Directional Marker (Green square + white facing tip)
        RectTransform pArrow = CreateUIImage("RadarPlayer", radarBox.transform, new Vector2(0.5f, 0.5f), new Vector2(10, 10), Vector2.zero, new Color(0.22f, 0.98f, 0.45f, 1f));
        CreateUIImage("RadarPlayerNose", pArrow.transform, new Vector2(0.5f, 0.5f), new Vector2(4, 7), new Vector2(0, 7), Color.white);
        hud.radarPlayerArrow = pArrow;

        hud.radarBotDots = new RectTransform[6];
        for (int i = 0; i < 6; i++)
        {
            RectTransform dot = CreateUIImage("RadarBot_" + i, radarBox.transform, new Vector2(0.5f, 0.5f), new Vector2(9, 9), Vector2.zero, new Color(1f, 0.22f, 0.20f, 1f));
            dot.gameObject.SetActive(false);
            hud.radarBotDots[i] = dot;
        }
        CreateUIText("RadarLabel", radarBox.transform, uiFont, "DE_MIRAGE", 12, TextAnchor.LowerCenter,
            new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 3), new Vector2(160, 18), new Color(0.90f, 0.58f, 0.12f, 0.95f));

        // Bottom Left: Money Badge
        GameObject moneyBox = CreatePanel("MoneyCard", gameplayHud.transform, new Vector2(0, 0), new Vector2(0, 0),
            new Vector2(28, 28), new Vector2(220, 86), new Color(0.06f, 0.08f, 0.11f, 0.78f));
        CreatePanel("MoneyBar", moneyBox.transform, new Vector2(0, 0), new Vector2(0, 1), Vector2.zero, new Vector2(4, 0), new Color(0.35f, 0.90f, 0.45f, 1f));
        hud.moneyText = CreateUIText("MoneyText", moneyBox.transform, uiFont, "$800", 34, TextAnchor.MiddleLeft,
            new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(18, 0), new Vector2(170, 50), new Color(0.45f, 0.95f, 0.45f));

        // ==================== CS2 BOTTOM-CENTER WEAPON / HP / ARMOR / SPEED CARD ====================
        GameObject cs2Bar = CreatePanel("CS2_BottomCenterHUD", gameplayHud.transform, new Vector2(0.5f, 0), new Vector2(0.5f, 0),
            new Vector2(-300, 22), new Vector2(300, 114), new Color(0.06f, 0.08f, 0.11f, 0.84f));
        CreatePanel("CS2_BarTopLine", cs2Bar.transform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -3), Vector2.zero, new Color(0.90f, 0.58f, 0.12f, 0.95f));

        // HP Section (Left of card)
        CreateUIText("HPLabel", cs2Bar.transform, uiFont, "HP", 15, TextAnchor.UpperLeft,
            new Vector2(0, 1), new Vector2(0, 1), new Vector2(22, -12), new Vector2(50, 22), new Color(0.7f, 0.75f, 0.82f));
        hud.healthText = CreateUIText("HealthText", cs2Bar.transform, uiFont, "100", 36, TextAnchor.MiddleLeft,
            new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(22, 4), new Vector2(105, 48), Color.white);
        hud.healthBarFill = CreateFilledBar("HPBar", cs2Bar.transform, new Vector2(0, 0), new Vector2(22, 16), new Vector2(118, 8), new Color(0.28f, 0.88f, 0.45f, 1f));

        // Armor Section
        CreateUIText("ArmorLabel", cs2Bar.transform, uiFont, "ARMOR", 15, TextAnchor.UpperLeft,
            new Vector2(0, 1), new Vector2(0, 1), new Vector2(158, -12), new Vector2(80, 22), new Color(0.6f, 0.82f, 1f));
        hud.armorText = CreateUIText("ArmorText", cs2Bar.transform, uiFont, "0", 30, TextAnchor.MiddleLeft,
            new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(158, 4), new Vector2(90, 44), new Color(0.65f, 0.88f, 1f));
        hud.armorBarFill = CreateFilledBar("ArmorBar", cs2Bar.transform, new Vector2(0, 0), new Vector2(158, 16), new Vector2(95, 8), new Color(0.32f, 0.72f, 1f, 1f));

        // Center Speedometer (Bhop u/s)
        hud.speedText = CreateUIText("SpeedText", cs2Bar.transform, uiFont, "0 u/s", 20, TextAnchor.MiddleCenter,
            new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(12, -2), new Vector2(120, 34), new Color(0.95f, 0.72f, 0.22f));

        // Right Section: Active Weapon & Ammo Bar
        hud.weaponNameText = CreateUIText("WeaponNameText", cs2Bar.transform, uiFont, "GLOCK-18", 16, TextAnchor.UpperRight,
            new Vector2(1, 1), new Vector2(1, 1), new Vector2(-22, -12), new Vector2(200, 24), new Color(0.90f, 0.58f, 0.12f));
        hud.ammoText = CreateUIText("AmmoText", cs2Bar.transform, uiFont, "20 / 120", 32, TextAnchor.MiddleRight,
            new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-22, 4), new Vector2(210, 46), Color.white);
        hud.ammoBarFill = CreateFilledBar("AmmoBar", cs2Bar.transform, new Vector2(1, 0), new Vector2(-182, 16), new Vector2(160, 8), new Color(0.90f, 0.58f, 0.12f, 1f));

        // Floating Round Kill Stars above Bottom-Center card
        hud.roundKillsText = CreateUIText("RoundKillsText", gameplayHud.transform, uiFont, "", 32, TextAnchor.LowerCenter,
            new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 122), new Vector2(420, 44), Color.white);

        // ==================== CS2 BOTTOM-RIGHT WEAPON SLOT CARDS ====================
        hud.slotCardBgs = new Image[3];
        hud.slotCardTexts = new Text[3];
        for (int i = 0; i < 3; i++)
        {
            float yBottom = 148f - i * 56f;
            GameObject card = CreatePanel("SlotCard_" + (i + 1), gameplayHud.transform, new Vector2(1, 0), new Vector2(1, 0),
                new Vector2(-250, yBottom), new Vector2(-28, yBottom + 46f), new Color(0.06f, 0.08f, 0.11f, 0.72f));
            hud.slotCardBgs[i] = card.GetComponent<Image>();
            hud.slotCardTexts[i] = CreateUIText("SlotTxt_" + (i + 1), card.transform, uiFont, $"[{i + 1}]", 19, TextAnchor.MiddleRight,
                new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-16, 0), new Vector2(195, 36), Color.white);
        }

        hud.reloadPromptText = CreateUIText("ReloadText", gameplayHud.transform, uiFont, "RELOADING...", 24, TextAnchor.MiddleCenter,
            new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, -60), new Vector2(300, 40), Color.yellow);
        hud.reloadPromptText.gameObject.SetActive(false);

        // ==================== TOP-CENTER CS2 SCOREBOARD ====================
        GameObject topScore = CreatePanel("CS2_TopScoreboard", gameplayHud.transform, new Vector2(0.5f, 1), new Vector2(0.5f, 1),
            new Vector2(-210, -96), new Vector2(210, -14), new Color(0.06f, 0.08f, 0.11f, 0.86f));

        // Left Blue CT Side
        GameObject ctSide = CreatePanel("CT_Box", topScore.transform, new Vector2(0, 0), new Vector2(0, 1), Vector2.zero, new Vector2(130, 0), new Color(0.14f, 0.34f, 0.58f, 0.85f));
        CreateUIText("CT_Tag", ctSide.transform, uiFont, "CT", 15, TextAnchor.UpperCenter,
            new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -6), new Vector2(110, 20), new Color(0.75f, 0.90f, 1f));
        hud.ctScoreText = CreateUIText("CT_Score", ctSide.transform, uiFont, "0", 34, TextAnchor.MiddleCenter,
            new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 2), new Vector2(110, 42), Color.white);
        hud.ctAliveText = CreateUIText("CT_Alive", ctSide.transform, uiFont, "1 ALIVE", 13, TextAnchor.LowerCenter,
            new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 5), new Vector2(110, 18), new Color(0.75f, 0.92f, 1f));

        // Center Timer & Round
        hud.roundText = CreateUIText("RoundText", topScore.transform, uiFont, "ROUND 1", 14, TextAnchor.UpperCenter,
            new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -6), new Vector2(150, 20), new Color(0.85f, 0.88f, 0.92f));
        hud.timerText = CreateUIText("TimerText", topScore.transform, uiFont, "01:55", 32, TextAnchor.MiddleCenter,
            new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, -2), new Vector2(150, 44), Color.white);

        // Bomb Planted Red Badge
        GameObject bombBadge = CreatePanel("BombPlantedBadge", topScore.transform, new Vector2(0.5f, 0), new Vector2(0.5f, 0),
            new Vector2(-78, -28), new Vector2(78, -2), new Color(0.85f, 0.14f, 0.12f, 0.95f));
        CreateUIText("BombBadgeTxt", bombBadge.transform, uiFont, "C4 PLANTED!", 15, TextAnchor.MiddleCenter,
            new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(150, 24), Color.white);
        bombBadge.SetActive(false);
        hud.bombPlantedBadge = bombBadge;

        // Right Amber T Side
        GameObject tSide = CreatePanel("T_Box", topScore.transform, new Vector2(1, 0), new Vector2(1, 1), new Vector2(-130, 0), Vector2.zero, new Color(0.68f, 0.42f, 0.10f, 0.88f));
        CreateUIText("T_Tag", tSide.transform, uiFont, "T", 15, TextAnchor.UpperCenter,
            new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -6), new Vector2(110, 20), new Color(1f, 0.88f, 0.65f));
        hud.tScoreText = CreateUIText("T_Score", tSide.transform, uiFont, "0", 34, TextAnchor.MiddleCenter,
            new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 2), new Vector2(110, 42), Color.white);
        hud.tAliveText = CreateUIText("T_Alive", tSide.transform, uiFont, "5 ALIVE", 13, TextAnchor.LowerCenter,
            new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 5), new Vector2(110, 18), new Color(1f, 0.88f, 0.65f));

        // ==================== ON-SCREEN WARNINGS, BANNERS & DEFUSE BAR ====================
        hud.roundBannerText = CreateUIText("RoundBanner", gameplayHud.transform, uiFont, "", 38, TextAnchor.MiddleCenter,
            new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 175), new Vector2(1300, 80), Color.white);
        hud.roundBannerText.gameObject.SetActive(false);

        hud.warningToastText = CreateUIText("WarningToast", gameplayHud.transform, uiFont, "", 24, TextAnchor.MiddleCenter,
            new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -148), new Vector2(1100, 45), new Color(1f, 0.82f, 0.25f));
        hud.warningToastText.gameObject.SetActive(false);

        hud.interactionPromptText = CreateUIText("InteractionPrompt", gameplayHud.transform, uiFont, "", 24, TextAnchor.MiddleCenter,
            new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, -110), new Vector2(720, 44), new Color(1f, 0.92f, 0.40f));
        hud.interactionPromptText.gameObject.SetActive(false);

        GameObject defuseRoot = CreatePanel("DefuseBarRoot", gameplayHud.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(-170, -162), new Vector2(170, -138), new Color(0.06f, 0.08f, 0.11f, 0.90f));
        hud.defuseBarFill = CreateFilledBar("DefuseFill", defuseRoot.transform, new Vector2(0, 0.5f), new Vector2(6, 0), new Vector2(328, 14), new Color(0.25f, 0.82f, 1f, 1f));
        defuseRoot.SetActive(false);
        hud.defuseBarRoot = defuseRoot;

        // ==================== HOLD [TAB] FULL SCOREBOARD ====================
        GameObject tabRoot = CreatePanel("TAB_Scoreboard", gameplayHud.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(-420, -250), new Vector2(420, 250), new Color(0.05f, 0.07f, 0.10f, 0.94f));
        CreatePanel("TabTopAmber", tabRoot.transform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -5), Vector2.zero, new Color(0.90f, 0.58f, 0.12f, 1f));
        hud.tabScoreboardRoot = tabRoot;

        hud.tabScoreboardHeaderText = CreateUIText("TabHeader", tabRoot.transform, uiFont, "DE_MIRAGE  —  BOMB DEFUSAL   |   CT 0 : 0 T", 24, TextAnchor.UpperCenter,
            new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -20), new Vector2(780, 40), Color.white);

        CreateUIText("TabCTHeader", tabRoot.transform, uiFont, "COUNTER-TERRORISTS", 18, TextAnchor.UpperLeft,
            new Vector2(0, 1), new Vector2(0, 1), new Vector2(36, -78), new Vector2(400, 28), new Color(0.45f, 0.78f, 1f));
        hud.tabCtRowsText = CreateUIText("TabCTRows", tabRoot.transform, uiFont, "", 19, TextAnchor.UpperLeft,
            new Vector2(0, 1), new Vector2(0, 1), new Vector2(36, -110), new Vector2(760, 70), Color.white);

        CreateUIText("TabTHeader", tabRoot.transform, uiFont, "TERRORISTS", 18, TextAnchor.UpperLeft,
            new Vector2(0, 1), new Vector2(0, 1), new Vector2(36, -195), new Vector2(400, 28), new Color(0.95f, 0.65f, 0.22f));
        hud.tabTRowsText = CreateUIText("TabTRows", tabRoot.transform, uiFont, "", 19, TextAnchor.UpperLeft,
            new Vector2(0, 1), new Vector2(0, 1), new Vector2(36, -228), new Vector2(760, 240), Color.white);

        tabRoot.SetActive(false);

        // Top Right: Killfeed + Controls Hint
        hud.killfeedText = CreateUIText("KillfeedText", gameplayHud.transform, uiFont, "", 20, TextAnchor.UpperRight,
            new Vector2(1, 1), new Vector2(1, 1), new Vector2(-30, -25), new Vector2(520, 220), Color.white);
        CreateUIText("BuyHint", gameplayHud.transform, uiFont, "[B] Buy | [G] Drop | [E] Pickup / Defuse | [TAB] Scoreboard | [F] Inspect | [ESC] Pause", 15, TextAnchor.UpperLeft,
            new Vector2(0, 1), new Vector2(0, 1), new Vector2(240, -18), new Vector2(760, 28), new Color(1f, 1f, 1f, 0.75f));

        // ==================== UPGRADED CS2 BUY MENU PANEL ====================
        GameObject buyPanel = CreatePanel("BuyMenuPanel", gameplayHud.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(-410, -285), new Vector2(410, 285), new Color(0.06f, 0.08f, 0.11f, 0.96f));
        CreatePanel("BuyTopAmber", buyPanel.transform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -5), Vector2.zero, new Color(0.90f, 0.58f, 0.12f, 1f));
        buyMenu.panelRoot = buyPanel;

        CreateUIText("BuyTitle", buyPanel.transform, uiFont, "MENU DE COMPRA  [B]", 28, TextAnchor.MiddleLeft,
            new Vector2(0, 1), new Vector2(0, 1), new Vector2(30, -36), new Vector2(420, 42), Color.white);
        buyMenu.balanceText = CreateUIText("BuyBalance", buyPanel.transform, uiFont, "$800", 30, TextAnchor.MiddleRight,
            new Vector2(1, 1), new Vector2(1, 1), new Vector2(-30, -36), new Vector2(240, 42), new Color(0.42f, 0.94f, 0.48f));
        buyMenu.loadoutSummaryText = CreateUIText("BuyLoadoutSummary", buyPanel.transform, uiFont, "EQUIPADO: Glock-18   |   COLETE: 0%", 16, TextAnchor.MiddleLeft,
            new Vector2(0, 1), new Vector2(0, 1), new Vector2(30, -74), new Vector2(740, 26), new Color(0.76f, 0.82f, 0.88f));

        // Column headers
        Color catAmber = new Color(0.90f, 0.62f, 0.20f, 1f);
        CreateUIText("CatLeft", buyPanel.transform, uiFont, "PISTOLAS & RIFLES", 16, TextAnchor.MiddleLeft,
            new Vector2(0, 1), new Vector2(0, 1), new Vector2(30, -112), new Vector2(360, 24), catAmber);
        CreateUIText("CatRight", buyPanel.transform, uiFont, "SNIPERS & EQUIPAMENTO", 16, TextAnchor.MiddleLeft,
            new Vector2(0, 1), new Vector2(0, 1), new Vector2(425, -112), new Vector2(360, 24), catAmber);

        // Left Column Cards: [1] Deagle, [2] M4A4, [3] AK-47
        buyMenu.buyDeagleBtn = CreateBuyCard("Btn_Deagle", buyPanel.transform, uiFont, "[1] DESERT EAGLE", "$700", "58 DMG • Pistola Pesada • 7 Balas", new Vector2(-195, 72), new Vector2(368, 78));
        buyMenu.buyM4a4Btn = CreateBuyCard("Btn_M4A4", buyPanel.transform, uiFont, "[2] M4A4", "$3100", "33 DMG • Rifle Auto • Precisão CT", new Vector2(-195, -18), new Vector2(368, 78));
        buyMenu.buyAk47Btn = CreateBuyCard("Btn_AK47", buyPanel.transform, uiFont, "[3] AK-47", "$2700", "36 DMG • 1-Tap HS • Rifle T", new Vector2(-195, -108), new Vector2(368, 78));

        // Right Column Cards: [4] Scout, [5] AWP, [6] Armor
        buyMenu.buyScoutBtn = CreateBuyCard("Btn_Scout", buyPanel.transform, uiFont, "[4] SSG 08 (SCOUT)", "$1700", "65 DMG (2 Tiros) • Leve • Mira 2x", new Vector2(195, 72), new Vector2(368, 78));
        buyMenu.buyAwpBtn = CreateBuyCard("Btn_AWP", buyPanel.transform, uiFont, "[5] AWP", "$4750", "115 DMG (1 Tiro) • Sniper Pesada", new Vector2(195, -18), new Vector2(368, 78));
        buyMenu.buyArmorBtn = CreateBuyCard("Btn_Armor", buyPanel.transform, uiFont, "[6] COLETE KEVLAR", "$650", "+100 Armadura • Reduz Dano", new Vector2(195, -108), new Vector2(368, 78));

        buyMenu.closeBtn = CreateStyledButton("Btn_Close", buyPanel.transform, uiFont, "FECHAR MENU (B / ESC)", new Vector2(0.5f, 0), new Vector2(0, 62), new Vector2(280, 42), new Color(0.20f, 0.24f, 0.30f, 1f), 17);

        buyMenu.statusText = CreateUIText("BuyStatus", buyPanel.transform, uiFont, "", 18, TextAnchor.LowerCenter,
            new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 14), new Vector2(740, 28), new Color(1f, 0.85f, 0.35f));

        buyPanel.SetActive(false);

        // ==================== MOBILE TOUCH CONTROLS OVERLAY ====================
        BuildMobileTouchUI(gameplayHud.transform, uiFont);

        // ==================== CS2 MAIN MENU ====================
        BuildMainMenuUI(canvasObj.transform, uiFont, mainMenu);

        // ==================== CS2 TEAM SELECT SCREEN ====================
        BuildTeamSelectUI(canvasObj.transform, uiFont, mainMenu);

        // ==================== PAUSE MENU ====================
        BuildPauseMenuUI(canvasObj.transform, uiFont, mainMenu);

        // EventSystem
        GameObject esObj = new GameObject("EventSystem");
        esObj.AddComponent<EventSystem>();
        esObj.AddComponent<StandaloneInputModule>();
    }

    private static void BuildMainMenuUI(Transform canvasTransform, Font uiFont, MainMenuController mainMenu)
    {
        Color csAmber = new Color(0.92f, 0.60f, 0.14f, 1f);
        Color csBlue = new Color(0.24f, 0.66f, 0.96f, 1f);
        Color csGreen = new Color(0.16f, 0.68f, 0.36f, 1f);
        Color darkGlass = new Color(0.04f, 0.06f, 0.09f, 0.92f);
        Color darkPanel = new Color(0.06f, 0.08f, 0.12f, 0.94f);
        Color borderLine = new Color(0.26f, 0.34f, 0.44f, 0.48f);

        // Fullscreen subtle cinematic scrim over live 3D orbiting map camera
        GameObject menuRoot = CreatePanel("MainMenuRoot", canvasTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Color(0.02f, 0.03f, 0.05f, 0.34f));
        mainMenu.mainMenuRoot = menuRoot;

        // Top Navigation Bar (Sleek CS2 Header)
        GameObject topBar = CreatePanel("TopNavBar", menuRoot.transform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -88), Vector2.zero, darkGlass);
        CreatePanel("TopAmberLine", topBar.transform, new Vector2(0, 0), new Vector2(1, 0), Vector2.zero, new Vector2(0, 3), csAmber);

        // CS2 Logo Badge
        CreatePanel("LogoAccent", topBar.transform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(28, -22), new Vector2(36, 22), csAmber);
        CreateUIText("BrandTitle", topBar.transform, uiFont, "COUNTER-STRIKE 2", 30, TextAnchor.MiddleLeft,
            new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(52, 8), new Vector2(380, 38), Color.white);
        CreateUIText("BrandSub", topBar.transform, uiFont, "TACTICAL EDITION  •  MIRAGE / VERTIGO / CACHE", 13, TextAnchor.MiddleLeft,
            new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(52, -18), new Vector2(400, 22), csAmber);

        // Navigation Tabs
        Color tabIdle = new Color(0.11f, 0.14f, 0.19f, 0.92f);
        mainMenu.tabPlayBtn = CreateStyledButton("Tab_Play", topBar.transform, uiFont, "JOGAR", new Vector2(0.5f, 0.5f), new Vector2(-180, 0), new Vector2(126, 48), csAmber, 18);
        mainMenu.tabOnlineBtn = CreateStyledButton("Tab_Online", topBar.transform, uiFont, "ONLINE", new Vector2(0.5f, 0.5f), new Vector2(-42, 0), new Vector2(132, 48), tabIdle, 18);
        mainMenu.tabSkinsBtn = CreateStyledButton("Tab_Skins", topBar.transform, uiFont, "SKINS", new Vector2(0.5f, 0.5f), new Vector2(96, 0), new Vector2(124, 48), tabIdle, 18);
        mainMenu.tabSettingsBtn = CreateStyledButton("Tab_Settings", topBar.transform, uiFont, "CONFIG", new Vector2(0.5f, 0.5f), new Vector2(236, 0), new Vector2(136, 48), tabIdle, 18);
        mainMenu.tabControlsBtn = CreateStyledButton("Tab_Controls", topBar.transform, uiFont, "TECLAS", new Vector2(0.5f, 0.5f), new Vector2(380, 0), new Vector2(136, 48), tabIdle, 18);

        // Bottom Cinematic Info Bar
        GameObject bottomBar = CreatePanel("BottomStatusBar", menuRoot.transform, new Vector2(0, 0), new Vector2(1, 0), Vector2.zero, new Vector2(0, 38), darkGlass);
        CreatePanel("BottomTopLine", bottomBar.transform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -1), Vector2.zero, borderLine);
        CreateUIText("BottomHints", bottomBar.transform, uiFont, "WASD Mover  •  B Comprar  •  E Plantar/Desarmar  •  G Dropar  •  F Inspecionar  •  TAB Placar  •  ESC Pausa", 13, TextAnchor.MiddleLeft,
            new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(28, 0), new Vector2(960, 26), new Color(0.72f, 0.78f, 0.86f));
        CreateUIText("BottomVersion", bottomBar.transform, uiFont, "BUILD 2.0  |  PC & ANDROID", 13, TextAnchor.MiddleRight,
            new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-28, 0), new Vector2(320, 26), csAmber);

        // Right-Side Floating CS2 Patch/Feature Card (leaves center 3D map open!)
        GameObject newsCard = CreatePanel("NewsFeatureCard", menuRoot.transform, new Vector2(1, 0), new Vector2(1, 0), new Vector2(-430, 58), new Vector2(-32, 265), new Color(0.05f, 0.07f, 0.10f, 0.84f));
        CreatePanel("NewsTopBar", newsCard.transform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -3), Vector2.zero, csBlue);
        CreateUIText("NewsTitle", newsCard.transform, uiFont, "NOVIDADES — CS2 TACTICAL 2.0", 16, TextAnchor.UpperLeft,
            new Vector2(0, 1), new Vector2(0, 1), new Vector2(18, -16), new Vector2(360, 24), csBlue);
        CreateUIText("NewsBody", newsCard.transform, uiFont,
            "• 3 Mapas jogáveis: Mirage, Vertigo e Cache\n" +
            "• Online Defuse por código AB-XXXXXX (sem VPN/IP)\n" +
            "• Nova SSG 08 (Scout) + Menu de Compra em cards\n" +
            "• Gunplay CS2: spray AK/M4, counter-strafe 34%\n" +
            "• Bots em spawn fixo + texturas PBR realistas", 14, TextAnchor.UpperLeft,
            new Vector2(0, 1), new Vector2(0, 1), new Vector2(18, -48), new Vector2(364, 148), new Color(0.84f, 0.88f, 0.93f));

        // ---- TAB 1: PLAY ----
        GameObject playPanel = CreatePanel("PlayTabPanel", menuRoot.transform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(46, -335), new Vector2(626, 285), darkPanel);
        CreatePanel("PlayLeftAccent", playPanel.transform, new Vector2(0, 0), new Vector2(0, 1), Vector2.zero, new Vector2(5, 0), csAmber);
        CreatePanel("PlayTopBorder", playPanel.transform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -1), Vector2.zero, borderLine);
        CreatePanel("PlayRightBorder", playPanel.transform, new Vector2(1, 0), new Vector2(1, 1), new Vector2(-1, 0), Vector2.zero, borderLine);
        mainMenu.playTabPanel = playPanel;

        CreateUIText("PlayHeader", playPanel.transform, uiFont, "PARTIDA COMPETITIVA", 28, TextAnchor.UpperLeft,
            new Vector2(0, 1), new Vector2(0, 1), new Vector2(30, -24), new Vector2(520, 40), Color.white);
        CreateUIText("PlaySub", playPanel.transform, uiFont, "MODO DEFUSE  •  BOTS EM SPAWN FIXO", 13, TextAnchor.UpperLeft,
            new Vector2(0, 1), new Vector2(0, 1), new Vector2(30, -60), new Vector2(480, 22), csAmber);

        // Map Card + Map Selector (Mirage / Vertigo / Cache)
        GameObject mapCard = CreatePanel("MapCard", playPanel.transform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(-260, -184), new Vector2(260, -90), new Color(0.11f, 0.14f, 0.19f, 0.96f));
        CreatePanel("MapBadgeBar", mapCard.transform, new Vector2(0, 0), new Vector2(1, 0), Vector2.zero, new Vector2(0, 3), csAmber);
        mainMenu.playMapNameText = CreateUIText("MapName", mapCard.transform, uiFont, "DE_MIRAGE", 25, TextAnchor.UpperLeft,
            new Vector2(0, 1), new Vector2(0, 1), new Vector2(18, -12), new Vector2(360, 32), csAmber);
        mainMenu.playMapInfoText = CreateUIText("MapInfo", mapCard.transform, uiFont, "Marrocos • A Site • Palace • Mid • Window • B Apps • Market", 15, TextAnchor.UpperLeft,
            new Vector2(0, 1), new Vector2(0, 1), new Vector2(18, -46), new Vector2(484, 40), new Color(0.84f, 0.88f, 0.92f));

        mainMenu.playMapButtons = new Button[]
        {
            CreateStyledButton("Btn_PlayMap_Mirage", playPanel.transform, uiFont, "MIRAGE", new Vector2(0.5f, 1), new Vector2(-175, -216), new Vector2(164, 40), csAmber, 17),
            CreateStyledButton("Btn_PlayMap_Vertigo", playPanel.transform, uiFont, "VERTIGO", new Vector2(0.5f, 1), new Vector2(0, -216), new Vector2(164, 40), new Color(0.14f, 0.18f, 0.24f, 0.95f), 17),
            CreateStyledButton("Btn_PlayMap_Cache", playPanel.transform, uiFont, "CACHE", new Vector2(0.5f, 1), new Vector2(175, -216), new Vector2(164, 40), new Color(0.14f, 0.18f, 0.24f, 0.95f), 17)
        };

        CreatePanel("PlayDivider", playPanel.transform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(-260, -248), new Vector2(260, -247), borderLine);

        CreateUIText("DiffLabel", playPanel.transform, uiFont, "DIFICULDADE DOS BOTS", 15, TextAnchor.UpperLeft,
            new Vector2(0, 1), new Vector2(0, 1), new Vector2(30, -262), new Vector2(400, 24), new Color(0.75f, 0.80f, 0.86f));

        mainMenu.diffEasyBtn = CreateStyledButton("Btn_Easy", playPanel.transform, uiFont, "FÁCIL", new Vector2(0.5f, 1), new Vector2(-175, -314), new Vector2(164, 44), new Color(0.14f, 0.18f, 0.24f, 1f), 18);
        mainMenu.diffNormalBtn = CreateStyledButton("Btn_Normal", playPanel.transform, uiFont, "NORMAL", new Vector2(0.5f, 1), new Vector2(0, -314), new Vector2(164, 44), csAmber, 18);
        mainMenu.diffHardBtn = CreateStyledButton("Btn_Hard", playPanel.transform, uiFont, "PRO", new Vector2(0.5f, 1), new Vector2(175, -314), new Vector2(164, 44), new Color(0.14f, 0.18f, 0.24f, 1f), 18);

        mainMenu.difficultyDescText = CreateUIText("DiffDesc", playPanel.transform, uiFont, "NORMAL: 5 Bots | Combate equilibrado", 15, TextAnchor.MiddleCenter,
            new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -362), new Vector2(520, 26), new Color(0.82f, 0.86f, 0.90f));

        mainMenu.competitiveRankText = CreateUIText("CompetitiveRankBadge", playPanel.transform, uiFont, "TEMP 1  •  POSICIONAMENTO (0/5)  •  1000 MMR", 14, TextAnchor.MiddleCenter,
            new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 174), new Vector2(520, 26), csBlue);

        mainMenu.startMatchBtn = CreateStyledButton("Btn_StartMatch", playPanel.transform, uiFont, "JOGAR PARTIDA (MR12)", new Vector2(0.5f, 0), new Vector2(0, 128), new Vector2(520, 56), csGreen, 23);
        mainMenu.trainingArenaBtn = CreateStyledButton("Btn_TrainingArena", playPanel.transform, uiFont, "ARENA DE TREINO (REFLEXO / MOVIMENTO)", new Vector2(0.5f, 0), new Vector2(0, 74), new Vector2(520, 40), new Color(0.16f, 0.42f, 0.68f, 0.96f), 16);
        mainMenu.quitGameBtn = CreateStyledButton("Btn_Quit", playPanel.transform, uiFont, "SAIR DO JOGO", new Vector2(0.5f, 0), new Vector2(0, 28), new Vector2(520, 36), new Color(0.42f, 0.15f, 0.15f, 0.95f), 16);

        // ---- TAB 1B: ONLINE MULTIPLAYER (MODO DEFUSE — CÓDIGO DE SALA + MAPA) ----
        GameObject onlinePanel = CreatePanel("OnlineTabPanel", menuRoot.transform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(46, -365), new Vector2(706, 315), darkPanel);
        CreatePanel("OnlineLeftAccent", onlinePanel.transform, new Vector2(0, 0), new Vector2(0, 1), Vector2.zero, new Vector2(5, 0), csBlue);
        CreatePanel("OnlineTopBorder", onlinePanel.transform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -1), Vector2.zero, borderLine);
        CreatePanel("OnlineRightBorder", onlinePanel.transform, new Vector2(1, 0), new Vector2(1, 1), new Vector2(-1, 0), Vector2.zero, borderLine);
        mainMenu.onlineTabPanel = onlinePanel;

        CreateUIText("OnlineHeader", onlinePanel.transform, uiFont, "ONLINE DEFUSE — SALA POR CÓDIGO", 24, TextAnchor.UpperLeft,
            new Vector2(0, 1), new Vector2(0, 1), new Vector2(30, -18), new Vector2(600, 34), Color.white);
        CreateUIText("OnlineTip", onlinePanel.transform, uiFont, "Unity Relay: crie a sala ou entre com o convite do anfitrião.", 14, TextAnchor.UpperLeft,
            new Vector2(0, 1), new Vector2(0, 1), new Vector2(30, -54), new Vector2(600, 24), new Color(0.72f, 0.86f, 1f));

        CreateUIText("LblName", onlinePanel.transform, uiFont, "SEU NOME", 13, TextAnchor.UpperLeft,
            new Vector2(0, 1), new Vector2(0, 1), new Vector2(30, -86), new Vector2(220, 20), csAmber);
        mainMenu.onlineNameInput = CreateUIInputField("Input_Name", onlinePanel.transform, uiFont, "Player", new Vector2(0, 1), new Vector2(180, -124), new Vector2(300, 38));

        mainMenu.onlineTeamToggleBtn = CreateStyledButton("Btn_OnlineTeam", onlinePanel.transform, uiFont, "TIME: COUNTER-TERRORIST (CT)",
            new Vector2(0, 1), new Vector2(486, -124), new Vector2(280, 38), new Color(0.14f, 0.30f, 0.52f, 1f), 14);

        // Online Map Selector (Mirage / Vertigo / Cache)
        CreateUIText("LblOnlineMap", onlinePanel.transform, uiFont, "MAPA DA SALA (HOST)", 13, TextAnchor.UpperLeft,
            new Vector2(0, 1), new Vector2(0, 1), new Vector2(30, -154), new Vector2(300, 20), csAmber);
        mainMenu.onlineMapButtons = new Button[]
        {
            CreateStyledButton("Btn_OnlineMap_Mirage", onlinePanel.transform, uiFont, "MIRAGE", new Vector2(0.5f, 1), new Vector2(-198, -192), new Vector2(188, 36), csAmber, 16),
            CreateStyledButton("Btn_OnlineMap_Vertigo", onlinePanel.transform, uiFont, "VERTIGO", new Vector2(0.5f, 1), new Vector2(0, -192), new Vector2(188, 36), new Color(0.14f, 0.18f, 0.24f, 0.95f), 16),
            CreateStyledButton("Btn_OnlineMap_Cache", onlinePanel.transform, uiFont, "CACHE", new Vector2(0.5f, 1), new Vector2(198, -192), new Vector2(188, 36), new Color(0.14f, 0.18f, 0.24f, 0.95f), 16)
        };

        // HOST SECTION
        mainMenu.hostOnlineBtn = CreateStyledButton("Btn_HostOnline", onlinePanel.transform, uiFont, "CRIAR SALA ONLINE (MODO DEFUSE)",
            new Vector2(0.5f, 1), new Vector2(0, -248), new Vector2(596, 46), csGreen, 19);

        CreateUIText("LblRoomCode", onlinePanel.transform, uiFont, "CÓDIGO DA SUA SALA (COPIADO AUTOMATICAMENTE)", 13, TextAnchor.UpperLeft,
            new Vector2(0, 1), new Vector2(0, 1), new Vector2(30, -284), new Vector2(440, 20), csAmber);
        mainMenu.onlineRoomCodeDisplay = CreateUIInputField("Input_RoomCodeDisplay", onlinePanel.transform, uiFont, "", new Vector2(0, 1), new Vector2(240, -324), new Vector2(420, 38));
        mainMenu.onlineRoomCodeDisplay.readOnly = true;
        mainMenu.onlineCopyCodeBtn = CreateStyledButton("Btn_CopyCode", onlinePanel.transform, uiFont, "COPIAR",
            new Vector2(0, 1), new Vector2(544, -324), new Vector2(156, 38), new Color(0.16f, 0.48f, 0.76f, 1f), 15);

        CreatePanel("OnlineDivider", onlinePanel.transform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(-298, -354), new Vector2(298, -353), borderLine);

        // JOIN SECTION
        CreateUIText("LblJoinCode", onlinePanel.transform, uiFont, "ENTRAR NA SALA DE UM AMIGO — COLE O CÓDIGO ABAIXO", 13, TextAnchor.UpperLeft,
            new Vector2(0, 1), new Vector2(0, 1), new Vector2(30, -366), new Vector2(560, 20), csAmber);
        mainMenu.onlineJoinCodeInput = CreateUIInputField("Input_JoinCode", onlinePanel.transform, uiFont, "", new Vector2(0, 1), new Vector2(240, -406), new Vector2(420, 40));
        mainMenu.onlinePasteCodeBtn = CreateStyledButton("Btn_PasteCode", onlinePanel.transform, uiFont, "COLAR",
            new Vector2(0, 1), new Vector2(544, -406), new Vector2(156, 40), new Color(0.20f, 0.24f, 0.32f, 1f), 15);

        mainMenu.joinOnlineBtn = CreateStyledButton("Btn_JoinOnline", onlinePanel.transform, uiFont, "ENTRAR COM ESTE CÓDIGO",
            new Vector2(0.5f, 1), new Vector2(0, -470), new Vector2(596, 46), csAmber, 19);

        mainMenu.onlineStatusText = CreateUIText("OnlineStatus", onlinePanel.transform, uiFont, "Pronto — crie uma sala ou cole o código de um amigo.", 14, TextAnchor.MiddleCenter,
            new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 30), new Vector2(600, 42), new Color(0.90f, 0.92f, 0.95f));

        onlinePanel.SetActive(false);

        // ---- TAB 2: SKINS / LOADOUT ----
        GameObject skinsPanel = CreatePanel("SkinsTabPanel", menuRoot.transform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(60, -330), new Vector2(660, 290), darkPanel);
        CreatePanel("SkinsLeftAccent", skinsPanel.transform, new Vector2(0, 0), new Vector2(0, 1), Vector2.zero, new Vector2(6, 0), csAmber);
        mainMenu.skinsTabPanel = skinsPanel;

        CreateUIText("SkinsHeader", skinsPanel.transform, uiFont, "WEAPON & KARAMBIT SKINS", 30, TextAnchor.UpperLeft,
            new Vector2(0, 1), new Vector2(0, 1), new Vector2(34, -26), new Vector2(520, 44), Color.white);
        mainMenu.activeSkinLabel = CreateUIText("ActiveSkinLabel", skinsPanel.transform, uiFont, "Equipped Skin: Default", 20, TextAnchor.UpperLeft,
            new Vector2(0, 1), new Vector2(0, 1), new Vector2(34, -76), new Vector2(520, 32), csAmber);

        string[] skinNames = { "Default (Factory New)", "Doppler Sapphire", "Fade (100%)", "Asiimov", "Crimson Web", "Gold Arabesque" };
        Color[] swatchColors = {
            new Color(0.45f, 0.48f, 0.52f),
            new Color(0.10f, 0.38f, 0.95f),
            new Color(0.95f, 0.28f, 0.55f),
            new Color(0.98f, 0.45f, 0.08f),
            new Color(0.75f, 0.08f, 0.08f),
            new Color(0.92f, 0.74f, 0.20f)
        };
        mainMenu.skinButtons = new Button[skinNames.Length];
        for (int i = 0; i < skinNames.Length; i++)
        {
            float y = -155f - i * 74f;
            Button sb = CreateStyledButton("Btn_Skin_" + i, skinsPanel.transform, uiFont, skinNames[i], new Vector2(0.5f, 1), new Vector2(8, y), new Vector2(510, 58), new Color(0.16f, 0.20f, 0.26f, 0.95f), 21);
            CreatePanel("Swatch_" + i, sb.transform, new Vector2(0, 0), new Vector2(0, 1), Vector2.zero, new Vector2(18, 0), swatchColors[i]);
            mainMenu.skinButtons[i] = sb;
        }
        skinsPanel.SetActive(false);

        // ---- TAB 3: FULL SETTINGS (VIDEO + GAMEPLAY + LIVE CROSSHAIR EDITOR) ----
        GameObject settingsPanel = CreatePanel("SettingsTabPanel", menuRoot.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-560, -355), new Vector2(560, 325), darkPanel);
        CreatePanel("SetLeftAccent", settingsPanel.transform, new Vector2(0, 0), new Vector2(0, 1), Vector2.zero, new Vector2(6, 0), csAmber);
        mainMenu.settingsTabPanel = settingsPanel;

        CreateUIText("SetHeader", settingsPanel.transform, uiFont, "SETTINGS  —  VIDEO, GAMEPLAY & CROSSHAIR", 28, TextAnchor.UpperLeft,
            new Vector2(0, 1), new Vector2(0, 1), new Vector2(32, -20), new Vector2(780, 42), Color.white);

        // LEFT COLUMN: VIDEO, AUDIO & EXTRAS
        CreateUIText("ColVideoHdr", settingsPanel.transform, uiFont, "VIDEO & GAMEPLAY", 18, TextAnchor.UpperLeft,
            new Vector2(0, 1), new Vector2(0, 1), new Vector2(32, -74), new Vector2(300, 26), csAmber);

        CreateUIText("SensLabel", settingsPanel.transform, uiFont, "Mouse Sensitivity", 17, TextAnchor.MiddleLeft,
            new Vector2(0, 1), new Vector2(0, 1), new Vector2(32, -108), new Vector2(220, 26), Color.white);
        mainMenu.sensitivityValueText = CreateUIText("SensVal", settingsPanel.transform, uiFont, "2.0", 17, TextAnchor.MiddleRight,
            new Vector2(0, 1), new Vector2(0, 1), new Vector2(400, -108), new Vector2(100, 26), csAmber);
        mainMenu.sensitivitySlider = CreateUISlider("SensSlider", settingsPanel.transform, new Vector2(0, 1), new Vector2(266, -142), new Vector2(468, 22), csAmber);

        CreateUIText("FovLabel", settingsPanel.transform, uiFont, "Field of View (FOV)", 17, TextAnchor.MiddleLeft,
            new Vector2(0, 1), new Vector2(0, 1), new Vector2(32, -168), new Vector2(220, 26), Color.white);
        mainMenu.fovValueText = CreateUIText("FovVal", settingsPanel.transform, uiFont, "75°", 17, TextAnchor.MiddleRight,
            new Vector2(0, 1), new Vector2(0, 1), new Vector2(400, -168), new Vector2(100, 26), csAmber);
        mainMenu.fovSlider = CreateUISlider("FovSlider", settingsPanel.transform, new Vector2(0, 1), new Vector2(266, -202), new Vector2(468, 22), csAmber);

        CreateUIText("VolLabel", settingsPanel.transform, uiFont, "Master Volume", 17, TextAnchor.MiddleLeft,
            new Vector2(0, 1), new Vector2(0, 1), new Vector2(32, -228), new Vector2(220, 26), Color.white);
        mainMenu.volumeValueText = CreateUIText("VolVal", settingsPanel.transform, uiFont, "100%", 17, TextAnchor.MiddleRight,
            new Vector2(0, 1), new Vector2(0, 1), new Vector2(400, -228), new Vector2(100, 26), csAmber);
        mainMenu.volumeSlider = CreateUISlider("VolSlider", settingsPanel.transform, new Vector2(0, 1), new Vector2(266, -262), new Vector2(468, 22), csAmber);

        Color toggleBg = new Color(0.16f, 0.20f, 0.27f, 1f);
        mainMenu.qualityBtn = CreateStyledButton("Btn_Quality", settingsPanel.transform, uiFont, "QUALITY: HIGH", new Vector2(0, 1), new Vector2(146, -322), new Vector2(226, 44), toggleBg, 16);
        mainMenu.shadowsBtn = CreateStyledButton("Btn_Shadows", settingsPanel.transform, uiFont, "SHADOWS: ON", new Vector2(0, 1), new Vector2(386, -322), new Vector2(226, 44), toggleBg, 16);
        mainMenu.vsyncBtn = CreateStyledButton("Btn_VSync", settingsPanel.transform, uiFont, "VSYNC: OFF", new Vector2(0, 1), new Vector2(146, -378), new Vector2(226, 44), toggleBg, 16);
        mainMenu.fpsCapBtn = CreateStyledButton("Btn_FpsCap", settingsPanel.transform, uiFont, "FPS LIMIT: 240 FPS", new Vector2(0, 1), new Vector2(386, -378), new Vector2(226, 44), toggleBg, 16);
        mainMenu.fullscreenBtn = CreateStyledButton("Btn_Fullscreen", settingsPanel.transform, uiFont, "DISPLAY: FULLSCREEN", new Vector2(0, 1), new Vector2(146, -434), new Vector2(226, 44), toggleBg, 16);
        mainMenu.showFpsBtn = CreateStyledButton("Btn_ShowFps", settingsPanel.transform, uiFont, "SHOW FPS: ON", new Vector2(0, 1), new Vector2(386, -434), new Vector2(226, 44), toggleBg, 16);
        mainMenu.leftHandBtn = CreateStyledButton("Btn_LeftHand", settingsPanel.transform, uiFont, "VIEWMODEL: RIGHT HAND", new Vector2(0, 1), new Vector2(146, -490), new Vector2(226, 44), toggleBg, 15);
        mainMenu.showSpeedBtn = CreateStyledButton("Btn_ShowSpeed", settingsPanel.transform, uiFont, "SPEEDOMETER: ON", new Vector2(0, 1), new Vector2(386, -490), new Vector2(226, 44), toggleBg, 16);
        mainMenu.touchControlsBtn = CreateStyledButton("Btn_TouchUI", settingsPanel.transform, uiFont, "TOUCH UI: AUTO (MOBILE)", new Vector2(0, 1), new Vector2(266, -546), new Vector2(468, 44), toggleBg, 16);

        // RIGHT COLUMN: LIVE CROSSHAIR EDITOR
        CreateUIText("ColChHdr", settingsPanel.transform, uiFont, "CROSSHAIR EDITOR (LIVE)", 18, TextAnchor.UpperLeft,
            new Vector2(0, 1), new Vector2(0, 1), new Vector2(560, -74), new Vector2(360, 26), csAmber);

        // Crosshair Preview Box
        GameObject chPreview = CreatePanel("CrosshairPreviewBox", settingsPanel.transform, new Vector2(0, 1), new Vector2(0, 1),
            new Vector2(560, -245), new Vector2(1080, -108), new Color(0.18f, 0.21f, 0.24f, 0.95f));
        mainMenu.previewChTop = CreateUIImage("PrevCH_Top", chPreview.transform, new Vector2(0.5f, 0.5f), new Vector2(2, 10), new Vector2(0, 10), Color.green);
        mainMenu.previewChBottom = CreateUIImage("PrevCH_Bot", chPreview.transform, new Vector2(0.5f, 0.5f), new Vector2(2, 10), new Vector2(0, -10), Color.green);
        mainMenu.previewChLeft = CreateUIImage("PrevCH_L", chPreview.transform, new Vector2(0.5f, 0.5f), new Vector2(10, 2), new Vector2(-10, 0), Color.green);
        mainMenu.previewChRight = CreateUIImage("PrevCH_R", chPreview.transform, new Vector2(0.5f, 0.5f), new Vector2(10, 2), new Vector2(10, 0), Color.green);
        mainMenu.previewChDot = CreateUIImage("PrevCH_Dot", chPreview.transform, new Vector2(0.5f, 0.5f), new Vector2(3, 3), Vector2.zero, Color.green);

        mainMenu.chColorBtn = CreateStyledButton("Btn_CHColor", settingsPanel.transform, uiFont, "COLOR: GREEN", new Vector2(0, 1), new Vector2(685, -286), new Vector2(250, 42), toggleBg, 16);
        mainMenu.chDynamicBtn = CreateStyledButton("Btn_CHDyn", settingsPanel.transform, uiFont, "STYLE: DYNAMIC", new Vector2(0, 1), new Vector2(955, -286), new Vector2(250, 42), toggleBg, 16);

        CreateUIText("ChSizeLbl", settingsPanel.transform, uiFont, "Crosshair Size", 17, TextAnchor.MiddleLeft,
            new Vector2(0, 1), new Vector2(0, 1), new Vector2(560, -328), new Vector2(220, 26), Color.white);
        mainMenu.chSizeValueText = CreateUIText("ChSizeVal", settingsPanel.transform, uiFont, "10", 17, TextAnchor.MiddleRight,
            new Vector2(0, 1), new Vector2(0, 1), new Vector2(980, -328), new Vector2(100, 26), csAmber);
        mainMenu.chSizeSlider = CreateUISlider("ChSizeSlider", settingsPanel.transform, new Vector2(0, 1), new Vector2(820, -362), new Vector2(520, 22), csAmber);

        CreateUIText("ChThickLbl", settingsPanel.transform, uiFont, "Crosshair Thickness", 17, TextAnchor.MiddleLeft,
            new Vector2(0, 1), new Vector2(0, 1), new Vector2(560, -388), new Vector2(220, 26), Color.white);
        mainMenu.chThickValueText = CreateUIText("ChThickVal", settingsPanel.transform, uiFont, "2", 17, TextAnchor.MiddleRight,
            new Vector2(0, 1), new Vector2(0, 1), new Vector2(980, -388), new Vector2(100, 26), csAmber);
        mainMenu.chThickSlider = CreateUISlider("ChThickSlider", settingsPanel.transform, new Vector2(0, 1), new Vector2(820, -422), new Vector2(520, 22), csAmber);

        CreateUIText("ChGapLbl", settingsPanel.transform, uiFont, "Crosshair Gap", 17, TextAnchor.MiddleLeft,
            new Vector2(0, 1), new Vector2(0, 1), new Vector2(560, -448), new Vector2(220, 26), Color.white);
        mainMenu.chGapValueText = CreateUIText("ChGapVal", settingsPanel.transform, uiFont, "6", 17, TextAnchor.MiddleRight,
            new Vector2(0, 1), new Vector2(0, 1), new Vector2(980, -448), new Vector2(100, 26), csAmber);
        mainMenu.chGapSlider = CreateUISlider("ChGapSlider", settingsPanel.transform, new Vector2(0, 1), new Vector2(820, -482), new Vector2(520, 22), csAmber);

        mainMenu.chDotBtn = CreateStyledButton("Btn_CHDot", settingsPanel.transform, uiFont, "CENTER DOT: OFF", new Vector2(0, 1), new Vector2(685, -538), new Vector2(250, 42), toggleBg, 16);

        // Close button shown only when Settings is opened from in-game Pause Menu
        mainMenu.settingsCloseFromPauseBtn = CreateStyledButton("Btn_CloseSettingsPause", settingsPanel.transform, uiFont, "BACK TO PAUSE", new Vector2(1, 0), new Vector2(-150, 44), new Vector2(230, 46), csGreen, 18);
        mainMenu.settingsCloseFromPauseBtn.gameObject.SetActive(false);

        settingsPanel.SetActive(false);

        // ---- TAB 4: EDITABLE KEYBINDS ----
        GameObject controlsPanel = CreatePanel("ControlsTabPanel", menuRoot.transform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(60, -350), new Vector2(760, 310), darkPanel);
        CreatePanel("CtrlLeftAccent", controlsPanel.transform, new Vector2(0, 0), new Vector2(0, 1), Vector2.zero, new Vector2(6, 0), csAmber);
        mainMenu.controlsTabPanel = controlsPanel;

        CreateUIText("CtrlHeader", controlsPanel.transform, uiFont, "EDITABLE KEYBINDS", 30, TextAnchor.UpperLeft,
            new Vector2(0, 1), new Vector2(0, 1), new Vector2(34, -22), new Vector2(460, 42), Color.white);
        mainMenu.keybindHintText = CreateUIText("KBHint", controlsPanel.transform, uiFont, "Click any keybind button, then press a new key", 17, TextAnchor.UpperLeft,
            new Vector2(0, 1), new Vector2(0, 1), new Vector2(34, -66), new Vector2(580, 28), csAmber);

        string[] actionLabels = { "Jump", "Crouch", "Silent Walk", "Reload", "Buy Menu", "Quick-Switch", "Inspect", "Primary Slot", "Pistol Slot", "Karambit Slot" };
        mainMenu.keybindButtons = new Button[actionLabels.Length];
        mainMenu.keybindValueTexts = new Text[actionLabels.Length];

        for (int i = 0; i < actionLabels.Length; i++)
        {
            int col = i / 5;
            int row = i % 5;
            float xPos = col == 0 ? 34f : 368f;
            float yPos = -120f - row * 68f;

            CreateUIText("KBLabel_" + i, controlsPanel.transform, uiFont, actionLabels[i], 19, TextAnchor.MiddleLeft,
                new Vector2(0, 1), new Vector2(0, 1), new Vector2(xPos, yPos), new Vector2(150, 42), Color.white);

            Button kbBtn = CreateStyledButton("KBBtn_" + i, controlsPanel.transform, uiFont, "Key", new Vector2(0, 1),
                new Vector2(xPos + 225f, yPos - 21f), new Vector2(145, 42), new Color(0.18f, 0.22f, 0.28f, 1f), 17);
            mainMenu.keybindButtons[i] = kbBtn;
            mainMenu.keybindValueTexts[i] = kbBtn.GetComponentInChildren<Text>();
        }

        mainMenu.scrollJumpToggleBtn = CreateStyledButton("Btn_ScrollJump", controlsPanel.transform, uiFont, "SCROLL WHEEL DOWN = JUMP (BHOP): ON",
            new Vector2(0.5f, 0), new Vector2(0, 118), new Vector2(610, 48), csGreen, 19);
        mainMenu.scrollJumpToggleText = mainMenu.scrollJumpToggleBtn.GetComponentInChildren<Text>();

        mainMenu.resetKeybindsBtn = CreateStyledButton("Btn_ResetKB", controlsPanel.transform, uiFont, "RESET DEFAULTS",
            new Vector2(0.5f, 0), new Vector2(-150, 54), new Vector2(260, 42), new Color(0.45f, 0.16f, 0.16f, 0.95f), 18);

        mainMenu.keybindsCloseFromPauseBtn = CreateStyledButton("Btn_CloseKBPause", controlsPanel.transform, uiFont, "BACK TO PAUSE",
            new Vector2(0.5f, 0), new Vector2(150, 54), new Vector2(260, 42), csGreen, 18);
        mainMenu.keybindsCloseFromPauseBtn.gameObject.SetActive(false);

        controlsPanel.SetActive(false);

        // Bottom Footer Version Badge
        CreateUIText("FooterText", menuRoot.transform, uiFont, "CS2 PROTOTYPE  •  UNITY 6 CLI BUILD  •  DE_MIRAGE", 16, TextAnchor.LowerRight,
            new Vector2(1, 0), new Vector2(1, 0), new Vector2(-35, 22), new Vector2(600, 30), new Color(1f, 1f, 1f, 0.65f));
    }

    private static void BuildTeamSelectUI(Transform canvasTransform, Font uiFont, MainMenuController mainMenu)
    {
        GameObject teamRoot = CreatePanel("TeamSelectRoot", canvasTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Color(0.03f, 0.05f, 0.08f, 0.80f));
        mainMenu.teamSelectRoot = teamRoot;

        CreateUIText("TeamSelectTitle", teamRoot.transform, uiFont, "CHOOSE YOUR TEAM  —  DE_MIRAGE", 36, TextAnchor.MiddleCenter,
            new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -110), new Vector2(900, 60), Color.white);
        CreateUIText("TeamSelectSub", teamRoot.transform, uiFont, "Select your side before the match begins", 20, TextAnchor.MiddleCenter,
            new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -155), new Vector2(700, 36), new Color(0.75f, 0.82f, 0.90f));

        // Left Card: COUNTER-TERRORISTS (CT)
        GameObject ctCard = CreatePanel("CT_SelectCard", teamRoot.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(-430, -160), new Vector2(-30, 170), new Color(0.08f, 0.14f, 0.24f, 0.95f));
        CreatePanel("CT_TopBar", ctCard.transform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -6), Vector2.zero, new Color(0.25f, 0.65f, 1.0f, 1f));
        CreateUIText("CT_CardTitle", ctCard.transform, uiFont, "COUNTER-TERRORISTS", 26, TextAnchor.UpperCenter,
            new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -28), new Vector2(360, 40), new Color(0.45f, 0.80f, 1f));
        CreateUIText("CT_CardDesc", ctCard.transform, uiFont, "• Spawn at CT Base\n• Defend Bombsites A & B\n• Defuse C4 with [E] / [X]", 19, TextAnchor.UpperLeft,
            new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -90), new Vector2(320, 120), new Color(0.88f, 0.92f, 0.96f));
        mainMenu.chooseCtBtn = CreateStyledButton("Btn_JoinCT", ctCard.transform, uiFont, "JOIN CT",
            new Vector2(0.5f, 0), new Vector2(0, 52), new Vector2(320, 60), new Color(0.16f, 0.44f, 0.78f, 1f), 24);

        // Right Card: TERRORISTS (T)
        GameObject tCard = CreatePanel("T_SelectCard", teamRoot.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(30, -160), new Vector2(430, 170), new Color(0.20f, 0.13f, 0.06f, 0.95f));
        CreatePanel("T_TopBar", tCard.transform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -6), Vector2.zero, new Color(0.95f, 0.60f, 0.12f, 1f));
        CreateUIText("T_CardTitle", tCard.transform, uiFont, "TERRORISTS", 26, TextAnchor.UpperCenter,
            new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -28), new Vector2(360, 40), new Color(1f, 0.72f, 0.25f));
        CreateUIText("T_CardDesc", tCard.transform, uiFont, "• Spawn at T Base\n• Attack Bombsites A & B\n• Plant C4 with [E] / [X]", 19, TextAnchor.UpperLeft,
            new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -90), new Vector2(320, 120), new Color(0.95f, 0.90f, 0.85f));
        mainMenu.chooseTBtn = CreateStyledButton("Btn_JoinT", tCard.transform, uiFont, "JOIN T",
            new Vector2(0.5f, 0), new Vector2(0, 52), new Vector2(320, 60), new Color(0.85f, 0.50f, 0.10f, 1f), 24);

        mainMenu.teamSelectBackBtn = CreateStyledButton("Btn_TeamBack", teamRoot.transform, uiFont, "BACK TO MENU",
            new Vector2(0.5f, 0), new Vector2(0, 72), new Vector2(260, 46), new Color(0.20f, 0.24f, 0.30f, 1f), 18);

        teamRoot.SetActive(false);
    }

    private static void BuildPauseMenuUI(Transform canvasTransform, Font uiFont, MainMenuController mainMenu)
    {
        GameObject pauseRoot = CreatePanel("PauseMenuRoot", canvasTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Color(0.03f, 0.04f, 0.06f, 0.72f));
        mainMenu.pauseMenuRoot = pauseRoot;

        GameObject box = CreatePanel("PauseBox", pauseRoot.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(-230, -275), new Vector2(230, 275), new Color(0.09f, 0.11f, 0.15f, 0.96f));
        CreatePanel("PauseTopAccent", box.transform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -5), Vector2.zero, new Color(0.90f, 0.58f, 0.12f, 1f));

        CreateUIText("PauseTitle", box.transform, uiFont, "GAME PAUSED", 32, TextAnchor.UpperCenter,
            new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -20), new Vector2(380, 48), Color.white);

        mainMenu.resumeBtn = CreateStyledButton("Btn_Resume", box.transform, uiFont, "RESUME MATCH", new Vector2(0.5f, 0.5f), new Vector2(0, 138), new Vector2(360, 48), new Color(0.18f, 0.65f, 0.32f, 1f), 20);
        mainMenu.pauseCopyCodeBtn = CreateStyledButton("Btn_PauseCopyCode", box.transform, uiFont, "COPIAR CÓDIGO DA SALA", new Vector2(0.5f, 0.5f), new Vector2(0, 80), new Vector2(360, 44), new Color(0.16f, 0.52f, 0.78f, 1f), 17);
        mainMenu.pauseCopyCodeBtn.gameObject.SetActive(false);
        mainMenu.pauseSettingsBtn = CreateStyledButton("Btn_PauseSettings", box.transform, uiFont, "SETTINGS & CROSSHAIR", new Vector2(0.5f, 0.5f), new Vector2(0, 22), new Vector2(360, 44), new Color(0.90f, 0.58f, 0.12f, 1f), 18);
        mainMenu.pauseKeybindsBtn = CreateStyledButton("Btn_PauseKeybinds", box.transform, uiFont, "EDIT KEYBINDS", new Vector2(0.5f, 0.5f), new Vector2(0, -34), new Vector2(360, 44), new Color(0.20f, 0.36f, 0.58f, 1f), 18);
        mainMenu.backToMenuBtn = CreateStyledButton("Btn_BackMenu", box.transform, uiFont, "MAIN MENU", new Vector2(0.5f, 0.5f), new Vector2(0, -90), new Vector2(360, 44), new Color(0.18f, 0.23f, 0.31f, 1f), 18);
        mainMenu.pauseQuitBtn = CreateStyledButton("Btn_PauseQuit", box.transform, uiFont, "QUIT GAME", new Vector2(0.5f, 0.5f), new Vector2(0, -146), new Vector2(360, 42), new Color(0.45f, 0.16f, 0.16f, 1f), 18);

        pauseRoot.SetActive(false);
    }

    private static InputField CreateUIInputField(string name, Transform parent, Font font, string defaultText, Vector2 anchor, Vector2 anchoredPos, Vector2 size)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.anchorMin = anchor;
        rt.anchorMax = anchor;
        rt.sizeDelta = size;
        rt.anchoredPosition = anchoredPos;

        Image img = go.AddComponent<Image>();
        img.color = new Color(0.14f, 0.17f, 0.22f, 1f);

        InputField input = go.AddComponent<InputField>();

        GameObject txtObj = new GameObject("Text");
        txtObj.transform.SetParent(go.transform, false);
        RectTransform tRt = txtObj.AddComponent<RectTransform>();
        tRt.anchorMin = Vector2.zero;
        tRt.anchorMax = Vector2.one;
        tRt.offsetMin = new Vector2(14, 4);
        tRt.offsetMax = new Vector2(-14, -4);

        Text txt = txtObj.AddComponent<Text>();
        txt.font = font;
        txt.fontSize = 20;
        txt.color = Color.white;
        txt.alignment = TextAnchor.MiddleLeft;
        txt.supportRichText = false;

        input.textComponent = txt;
        input.text = defaultText;
        return input;
    }

    private static Button CreateBuyCard(string name, Transform parent, Font font, string title, string price, string stats, Vector2 anchoredPos, Vector2 size)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = size;
        rt.anchoredPosition = anchoredPos;

        Image bg = go.AddComponent<Image>();
        bg.color = new Color(0.14f, 0.18f, 0.24f, 0.98f);
        Button btn = go.AddComponent<Button>();
        ColorBlock cb = btn.colors;
        cb.normalColor = Color.white;
        cb.highlightedColor = new Color(1.22f, 1.15f, 1.0f, 1f);
        cb.pressedColor = new Color(0.85f, 0.85f, 0.85f, 1f);
        cb.disabledColor = new Color(0.55f, 0.55f, 0.55f, 0.55f);
        btn.colors = cb;

        // Left amber accent bar
        CreatePanel("Accent", go.transform, new Vector2(0, 0), new Vector2(0, 1), Vector2.zero, new Vector2(5, 0), new Color(0.90f, 0.58f, 0.12f, 1f));

        CreateUIText("CardTitle", go.transform, font, title, 20, TextAnchor.UpperLeft,
            new Vector2(0, 1), new Vector2(0, 1), new Vector2(18, -10), new Vector2(245, 28), Color.white);
        CreateUIText("CardPrice", go.transform, font, price, 21, TextAnchor.UpperRight,
            new Vector2(1, 1), new Vector2(1, 1), new Vector2(-14, -10), new Vector2(95, 28), new Color(0.45f, 0.95f, 0.48f));
        CreateUIText("CardStats", go.transform, font, stats, 14, TextAnchor.LowerLeft,
            new Vector2(0, 0), new Vector2(0, 0), new Vector2(18, 10), new Vector2(335, 24), new Color(0.75f, 0.80f, 0.86f));

        return btn;
    }

    private static Button CreateStyledButton(string name, Transform parent, Font font, string label, Vector2 anchor, Vector2 anchoredPos, Vector2 size, Color bgColor, int fontSize)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.anchorMin = anchor;
        rt.anchorMax = anchor;
        rt.sizeDelta = size;
        rt.anchoredPosition = anchoredPos;

        Image img = go.AddComponent<Image>();
        img.color = bgColor;
        Button btn = go.AddComponent<Button>();
        ColorBlock cb = btn.colors;
        cb.highlightedColor = new Color(1f, 0.90f, 0.60f, 1f);
        cb.selectedColor = new Color(1f, 0.78f, 0.25f, 1f);
        cb.pressedColor = new Color(0.8f, 0.5f, 0.1f, 1f);
        btn.colors = cb;

        GameObject txtObj = new GameObject("Text");
        txtObj.transform.SetParent(go.transform, false);
        RectTransform txtRt = txtObj.AddComponent<RectTransform>();
        txtRt.anchorMin = Vector2.zero;
        txtRt.anchorMax = Vector2.one;
        txtRt.offsetMin = Vector2.zero;
        txtRt.offsetMax = Vector2.zero;

        Text txt = txtObj.AddComponent<Text>();
        txt.font = font;
        txt.text = label;
        txt.fontSize = fontSize;
        txt.fontStyle = FontStyle.Bold;
        txt.alignment = TextAnchor.MiddleCenter;
        txt.color = Color.white;

        return btn;
    }

    private static Slider CreateUISlider(string name, Transform parent, Vector2 anchor, Vector2 anchoredPos, Vector2 size, Color fillColor)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.anchorMin = anchor;
        rt.anchorMax = anchor;
        rt.sizeDelta = size;
        rt.anchoredPosition = anchoredPos;

        Slider slider = go.AddComponent<Slider>();

        // Background
        GameObject bg = CreatePanel("Background", go.transform, new Vector2(0, 0.25f), new Vector2(1, 0.75f), Vector2.zero, Vector2.zero, new Color(0.18f, 0.21f, 0.27f, 1f));

        // Fill Area
        GameObject fillArea = new GameObject("Fill Area");
        fillArea.transform.SetParent(go.transform, false);
        RectTransform faRt = fillArea.AddComponent<RectTransform>();
        faRt.anchorMin = new Vector2(0, 0.25f);
        faRt.anchorMax = new Vector2(1, 0.75f);
        faRt.offsetMin = Vector2.zero;
        faRt.offsetMax = Vector2.zero;

        GameObject fill = CreatePanel("Fill", fillArea.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, fillColor);

        // Handle Area
        GameObject handleArea = new GameObject("Handle Slide Area");
        handleArea.transform.SetParent(go.transform, false);
        RectTransform haRt = handleArea.AddComponent<RectTransform>();
        haRt.anchorMin = Vector2.zero;
        haRt.anchorMax = Vector2.one;
        haRt.offsetMin = Vector2.zero;
        haRt.offsetMax = Vector2.zero;

        GameObject handle = new GameObject("Handle");
        handle.transform.SetParent(handleArea.transform, false);
        RectTransform hRt = handle.AddComponent<RectTransform>();
        hRt.sizeDelta = new Vector2(20, 28);
        Image hImg = handle.AddComponent<Image>();
        hImg.color = Color.white;

        slider.fillRect = fill.GetComponent<RectTransform>();
        slider.handleRect = hRt;
        slider.targetGraphic = hImg;
        slider.direction = Slider.Direction.LeftToRight;

        return slider;
    }

    private static Sprite GetOrCreateWhiteSprite()
    {
        const string path = "Assets/Textures/Tex_WhiteUI.png";
        Sprite existing = AssetDatabase.LoadAssetAtPath<Sprite>(path);
        if (existing != null) return existing;

        Texture2D tex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
        Color[] cols = new Color[16];
        for (int i = 0; i < 16; i++) cols[i] = Color.white;
        tex.SetPixels(cols);
        tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);

        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        TextureImporter imp = AssetImporter.GetAtPath(path) as TextureImporter;
        if (imp != null)
        {
            imp.textureType = TextureImporterType.Sprite;
            imp.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    private static Image CreateFilledBar(string name, Transform parent, Vector2 anchor, Vector2 pos, Vector2 size, Color fillColor)
    {
        GameObject bg = new GameObject(name + "_BG");
        bg.transform.SetParent(parent, false);
        RectTransform bgRt = bg.AddComponent<RectTransform>();
        bgRt.anchorMin = anchor;
        bgRt.anchorMax = anchor;
        bgRt.pivot = new Vector2(0, 0.5f);
        bgRt.anchoredPosition = pos;
        bgRt.sizeDelta = size;
        Image bgImg = bg.AddComponent<Image>();
        bgImg.color = new Color(1f, 1f, 1f, 0.14f);

        GameObject fill = new GameObject(name + "_Fill");
        fill.transform.SetParent(bg.transform, false);
        RectTransform fRt = fill.AddComponent<RectTransform>();
        fRt.anchorMin = Vector2.zero;
        fRt.anchorMax = Vector2.one;
        fRt.offsetMin = Vector2.zero;
        fRt.offsetMax = Vector2.zero;

        Image fImg = fill.AddComponent<Image>();
        fImg.sprite = GetOrCreateWhiteSprite();
        fImg.type = Image.Type.Filled;
        fImg.fillMethod = Image.FillMethod.Horizontal;
        fImg.fillOrigin = (int)Image.OriginHorizontal.Left;
        fImg.fillAmount = 1f;
        fImg.color = fillColor;
        return fImg;
    }

    private static GameObject CreatePanel(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax, Color color)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.offsetMin = offsetMin;
        rt.offsetMax = offsetMax;
        Image img = go.AddComponent<Image>();
        img.color = color;
        return go;
    }

    private static RectTransform CreateUIImage(string name, Transform parent, Vector2 anchor, Vector2 size, Vector2 pos, Color color)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.anchorMin = anchor;
        rt.anchorMax = anchor;
        rt.sizeDelta = size;
        rt.anchoredPosition = pos;
        Image img = go.AddComponent<Image>();
        img.color = color;
        return rt;
    }

    private static Text CreateUIText(string name, Transform parent, Font font, string content, int fontSize, TextAnchor alignment,
        Vector2 anchorMin, Vector2 anchorMax, Vector2 anchoredPos, Vector2 size, Color color)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = anchorMin;
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = size;

        Text txt = go.AddComponent<Text>();
        txt.font = font;
        txt.text = content;
        txt.fontSize = fontSize;
        txt.alignment = alignment;
        txt.color = color;
        txt.supportRichText = true;
        return txt;
    }

    private static Button CreateUIButton(string name, Transform parent, Font font, string label, Vector2 anchoredPos, Vector2 size)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = size;
        rt.anchoredPosition = anchoredPos;

        Image img = go.AddComponent<Image>();
        img.color = new Color(0.18f, 0.24f, 0.34f, 1f);
        Button btn = go.AddComponent<Button>();

        GameObject txtObj = new GameObject("Text");
        txtObj.transform.SetParent(go.transform, false);
        RectTransform txtRt = txtObj.AddComponent<RectTransform>();
        txtRt.anchorMin = Vector2.zero;
        txtRt.anchorMax = Vector2.one;
        txtRt.offsetMin = Vector2.zero;
        txtRt.offsetMax = Vector2.zero;

        Text txt = txtObj.AddComponent<Text>();
        txt.font = font;
        txt.text = label;
        txt.fontSize = 22;
        txt.alignment = TextAnchor.MiddleCenter;
        txt.color = Color.white;

        return btn;
    }

    private static void ConfigureXboxInputAxes()
    {
        UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/InputManager.asset");
        if (assets == null || assets.Length == 0) return;

        SerializedObject inputManager = new SerializedObject(assets[0]);
        SerializedProperty axesProp = inputManager.FindProperty("m_Axes");
        if (axesProp == null) return;

        AddJoystickAxisIfMissing(axesProp, "XboxLookX", 3, 0.15f, 1.0f);  // Axis 4 (0-indexed = 3)
        AddJoystickAxisIfMissing(axesProp, "XboxLookY", 4, 0.15f, 1.0f);  // Axis 5 (0-indexed = 4)
        AddJoystickAxisIfMissing(axesProp, "XboxLT", 8, 0.05f, 1.0f);     // Axis 9 (0-indexed = 8)
        AddJoystickAxisIfMissing(axesProp, "XboxRT", 9, 0.05f, 1.0f);     // Axis 10 (0-indexed = 9)

        inputManager.ApplyModifiedProperties();
    }

    private static void AddJoystickAxisIfMissing(SerializedProperty axesProp, string axisName, int axisIndex, float deadzone, float sensitivity)
    {
        for (int i = 0; i < axesProp.arraySize; i++)
        {
            SerializedProperty entry = axesProp.GetArrayElementAtIndex(i);
            if (entry.FindPropertyRelative("m_Name").stringValue == axisName) return;
        }

        int idx = axesProp.arraySize;
        axesProp.InsertArrayElementAtIndex(idx);
        SerializedProperty prop = axesProp.GetArrayElementAtIndex(idx);
        prop.FindPropertyRelative("m_Name").stringValue = axisName;
        prop.FindPropertyRelative("descriptiveName").stringValue = "";
        prop.FindPropertyRelative("descriptiveNegativeName").stringValue = "";
        prop.FindPropertyRelative("negativeButton").stringValue = "";
        prop.FindPropertyRelative("positiveButton").stringValue = "";
        prop.FindPropertyRelative("altNegativeButton").stringValue = "";
        prop.FindPropertyRelative("altPositiveButton").stringValue = "";
        prop.FindPropertyRelative("gravity").floatValue = 0f;
        prop.FindPropertyRelative("dead").floatValue = deadzone;
        prop.FindPropertyRelative("sensitivity").floatValue = sensitivity;
        prop.FindPropertyRelative("snap").boolValue = false;
        prop.FindPropertyRelative("invert").boolValue = false;
        prop.FindPropertyRelative("type").intValue = 2; // Joystick Axis
        prop.FindPropertyRelative("axis").intValue = axisIndex;
        prop.FindPropertyRelative("joyNum").intValue = 0; // All joysticks
    }

    private static Sprite GenerateAndSaveCircleSprite(string assetPath, int size, bool ringOnly)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        float half = size * 0.5f;
        float outerR = half - 2f;
        float innerR = ringOnly ? outerR - (size * 0.08f) : 0f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = x + 0.5f - half;
                float dy = y + 0.5f - half;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float alpha;
                if (ringOnly)
                {
                    float outerA = Mathf.Clamp01((outerR - d) * 0.8f);
                    float innerA = Mathf.Clamp01((d - innerR) * 0.8f);
                    float fill = (d < innerR) ? 0.28f : 0f;
                    alpha = Mathf.Max(outerA * innerA, fill * outerA);
                }
                else
                {
                    alpha = Mathf.Clamp01((outerR - d) * 0.85f);
                }
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }
        tex.Apply();
        byte[] png = tex.EncodeToPNG();
        Object.DestroyImmediate(tex);

        File.WriteAllBytes(assetPath, png);
        AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
        TextureImporter imp = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (imp != null)
        {
            imp.textureType = TextureImporterType.Sprite;
            imp.spriteImportMode = SpriteImportMode.Single;
            imp.alphaIsTransparency = true;
            imp.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
    }

    private static void BuildMobileTouchUI(Transform gameplayHud, Font uiFont)
    {
        Sprite circleSprite = GenerateAndSaveCircleSprite("Assets/Textures/Tex_TouchCircle.png", 128, false);
        Sprite ringSprite = GenerateAndSaveCircleSprite("Assets/Textures/Tex_TouchRing.png", 128, true);

        GameObject touchRoot = new GameObject("MobileTouchRoot");
        touchRoot.transform.SetParent(gameplayHud, false);
        RectTransform rt = touchRoot.AddComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        touchRoot.transform.SetAsFirstSibling();

        MobileTouchControls ctrl = gameplayHud.gameObject.AddComponent<MobileTouchControls>();
        ctrl.touchRoot = touchRoot;

        // 1. Right-half Multi-Touch Drag Look Pad (sits behind buttons)
        GameObject lookPad = CreatePanel("TouchLookPad", touchRoot.transform, new Vector2(0.45f, 0f), Vector2.one, Vector2.zero, Vector2.zero, new Color(0, 0, 0, 0f));
        lookPad.AddComponent<TouchLookPad>();

        // 2. Left-half Full Dynamic Floating Joystick Touch Zone
        GameObject moveZone = CreatePanel("TouchMoveZone", touchRoot.transform, new Vector2(0f, 0f), new Vector2(0.45f, 0.78f), Vector2.zero, Vector2.zero, new Color(0, 0, 0, 0f));
        GameObject joyBg = new GameObject("Touch_Joystick");
        joyBg.transform.SetParent(moveZone.transform, false);
        RectTransform joyBgRt = joyBg.AddComponent<RectTransform>();
        joyBgRt.anchorMin = new Vector2(0.5f, 0.5f);
        joyBgRt.anchorMax = new Vector2(0.5f, 0.5f);
        joyBgRt.sizeDelta = new Vector2(180, 180);
        joyBgRt.anchoredPosition = new Vector2(-120, -140);
        Image joyBgImg = joyBg.AddComponent<Image>();
        joyBgImg.sprite = ringSprite;
        joyBgImg.color = new Color(0.92f, 0.95f, 1f, 0.75f);
        joyBgImg.raycastTarget = false;
        CanvasGroup joyCg = joyBg.AddComponent<CanvasGroup>();
        joyCg.alpha = 0.42f;

        GameObject joyHandleObj = new GameObject("VirtualJoystick_Handle");
        joyHandleObj.transform.SetParent(joyBg.transform, false);
        RectTransform joyHandle = joyHandleObj.AddComponent<RectTransform>();
        joyHandle.anchorMin = new Vector2(0.5f, 0.5f);
        joyHandle.anchorMax = new Vector2(0.5f, 0.5f);
        joyHandle.sizeDelta = new Vector2(72, 72);
        joyHandle.anchoredPosition = Vector2.zero;
        Image handleImg = joyHandleObj.AddComponent<Image>();
        handleImg.sprite = circleSprite;
        handleImg.color = new Color(0.92f, 0.60f, 0.14f, 0.92f);
        handleImg.raycastTarget = false;

        VirtualJoystick vj = moveZone.AddComponent<VirtualJoystick>();
        vj.background = joyBgRt;
        vj.handle = joyHandle;
        vj.visualGroup = joyCg;
        vj.dynamicMode = true;

        // 3. Circular Tactical Touch Buttons (all draggable/resizable in HUD Editor!)
        Color fireCol = new Color(0.88f, 0.24f, 0.16f, 0.86f);
        Color actCol = new Color(0.08f, 0.11f, 0.16f, 0.78f);
        Color amberCol = new Color(0.90f, 0.58f, 0.12f, 0.86f);
        Color blueCol = new Color(0.16f, 0.48f, 0.78f, 0.85f);

        List<RectTransform> editables = new List<RectTransform>();
        editables.Add(joyBgRt);

        // Right FIRE (with drag-to-aim!) + Left Claw FIRE (no drag-to-aim)
        editables.Add(CreateTouchBtn("Touch_Fire", touchRoot.transform, uiFont, "FIRE", TouchButtonAction.Fire, new Vector2(1, 0), new Vector2(-148, 250), new Vector2(138, 138), fireCol, 22, circleSprite, true));
        editables.Add(CreateTouchBtn("Touch_FireLeft", touchRoot.transform, uiFont, "FIRE", TouchButtonAction.Fire, new Vector2(0, 0.5f), new Vector2(108, 70), new Vector2(96, 96), fireCol, 17, circleSprite, false));
        editables.Add(CreateTouchBtn("Touch_Scope", touchRoot.transform, uiFont, "MIRA", TouchButtonAction.AltFire, new Vector2(1, 0), new Vector2(-296, 300), new Vector2(92, 92), actCol, 16, ringSprite, false));
        editables.Add(CreateTouchBtn("Touch_Jump", touchRoot.transform, uiFont, "PULO", TouchButtonAction.Jump, new Vector2(1, 0), new Vector2(-296, 192), new Vector2(92, 92), actCol, 16, ringSprite, false));
        editables.Add(CreateTouchBtn("Touch_Crouch", touchRoot.transform, uiFont, "AGACHAR", TouchButtonAction.CrouchToggle, new Vector2(1, 0), new Vector2(-404, 192), new Vector2(90, 90), actCol, 13, ringSprite, false));
        editables.Add(CreateTouchBtn("Touch_Reload", touchRoot.transform, uiFont, "RECARR.", TouchButtonAction.Reload, new Vector2(1, 0), new Vector2(-148, 404), new Vector2(88, 88), actCol, 13, ringSprite, false));
        editables.Add(CreateTouchBtn("Touch_Use", touchRoot.transform, uiFont, "USAR / C4", TouchButtonAction.Interact, new Vector2(1, 0), new Vector2(-286, 412), new Vector2(116, 62), amberCol, 14, null, false));
        editables.Add(CreateTouchBtn("Touch_Swap", touchRoot.transform, uiFont, "TROCAR", TouchButtonAction.Swap, new Vector2(1, 0), new Vector2(-404, 300), new Vector2(90, 90), actCol, 14, ringSprite, false));
        editables.Add(CreateTouchBtn("Touch_Drop", touchRoot.transform, uiFont, "DROP", TouchButtonAction.Drop, new Vector2(1, 0), new Vector2(-404, 412), new Vector2(82, 58), actCol, 14, null, false));
        editables.Add(CreateTouchBtn("Touch_Inspect", touchRoot.transform, uiFont, "SPIN", TouchButtonAction.Inspect, new Vector2(1, 0), new Vector2(-504, 192), new Vector2(76, 76), actCol, 14, ringSprite, false));

        // Top Buy, Pause & HUD Customizer Toggle Buttons
        editables.Add(CreateTouchBtn("Touch_Buy", touchRoot.transform, uiFont, "COMPRAR", TouchButtonAction.Buy, new Vector2(1, 1), new Vector2(-95, -90), new Vector2(118, 50), amberCol, 16, null, false));
        editables.Add(CreateTouchBtn("Touch_Pause", touchRoot.transform, uiFont, "PAUSA", TouchButtonAction.Pause, new Vector2(0, 1), new Vector2(288, -76), new Vector2(96, 46), actCol, 15, null, false));
        CreateTouchBtn("Touch_EditHud", touchRoot.transform, uiFont, "HUD", TouchButtonAction.EditHud, new Vector2(0, 1), new Vector2(394, -76), new Vector2(82, 46), blueCol, 15, null, false);

        // 4. Floating Mobile HUD Customizer Toolbar (top-center when editing!)
        GameObject toolbar = CreatePanel("MobileHudEditorToolbar", touchRoot.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
            new Vector2(-370, -148), new Vector2(370, -16), new Color(0.05f, 0.07f, 0.11f, 0.95f));
        CreatePanel("HudEdTopLine", toolbar.transform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -3), Vector2.zero, amberCol);

        MobileHudCustomizer customizer = touchRoot.AddComponent<MobileHudCustomizer>();
        customizer.editorToolbarRoot = toolbar;
        customizer.joystick = vj;
        customizer.editableControls = editables.ToArray();

        customizer.selectedLabelText = CreateUIText("HudEdSelected", toolbar.transform, uiFont, "EDITAR HUD: Arraste qualquer botão!", 16, TextAnchor.MiddleCenter,
            new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -24), new Vector2(710, 26), Color.white);

        customizer.sizeMinusBtn = CreateStyledButton("HudEd_SizeMinus", toolbar.transform, uiFont, "TAM -", new Vector2(0.5f, 0), new Vector2(-300, 38), new Vector2(82, 42), actCol, 14);
        customizer.sizePlusBtn = CreateStyledButton("HudEd_SizePlus", toolbar.transform, uiFont, "TAM +", new Vector2(0.5f, 0), new Vector2(-210, 38), new Vector2(82, 42), actCol, 14);
        customizer.alphaMinusBtn = CreateStyledButton("HudEd_AlphaMinus", toolbar.transform, uiFont, "OPAC -", new Vector2(0.5f, 0), new Vector2(-115, 38), new Vector2(86, 42), actCol, 14);
        customizer.alphaPlusBtn = CreateStyledButton("HudEd_AlphaPlus", toolbar.transform, uiFont, "OPAC +", new Vector2(0.5f, 0), new Vector2(-22, 38), new Vector2(86, 42), actCol, 14);
        customizer.joystickModeBtn = CreateStyledButton("HudEd_JoyMode", toolbar.transform, uiFont, "JOYSTICK: DINÂMICO", new Vector2(0.5f, 0), new Vector2(102, 38), new Vector2(146, 42), blueCol, 12);
        customizer.resetBtn = CreateStyledButton("HudEd_Reset", toolbar.transform, uiFont, "RESET", new Vector2(0.5f, 0), new Vector2(222, 38), new Vector2(78, 42), new Color(0.48f, 0.16f, 0.16f, 1f), 13);
        customizer.saveCloseBtn = CreateStyledButton("HudEd_Save", toolbar.transform, uiFont, "SALVAR", new Vector2(0.5f, 0), new Vector2(308, 38), new Vector2(82, 42), new Color(0.16f, 0.66f, 0.34f, 1f), 14);

        toolbar.SetActive(false);
        touchRoot.SetActive(false);
    }

    private static RectTransform CreateTouchBtn(string name, Transform parent, Font font, string label, TouchButtonAction action, Vector2 anchor, Vector2 pos, Vector2 size, Color bgColor, int fontSize, Sprite customSprite = null, bool allowDragLook = false)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.anchorMin = anchor;
        rt.anchorMax = anchor;
        rt.sizeDelta = size;
        rt.anchoredPosition = pos;
        CanvasGroup cg = go.AddComponent<CanvasGroup>();
        cg.alpha = 0.88f;

        Image img = go.AddComponent<Image>();
        if (customSprite != null) img.sprite = customSprite;
        img.color = bgColor;

        TouchActionButton tab = go.AddComponent<TouchActionButton>();
        tab.action = action;
        tab.allowDragLook = allowDragLook;

        GameObject txtObj = new GameObject("Text");
        txtObj.transform.SetParent(go.transform, false);
        RectTransform tRt = txtObj.AddComponent<RectTransform>();
        tRt.anchorMin = Vector2.zero;
        tRt.anchorMax = Vector2.one;
        tRt.offsetMin = Vector2.zero;
        tRt.offsetMax = Vector2.zero;
        Text t = txtObj.AddComponent<Text>();
        t.font = font;
        t.text = label;
        t.fontSize = fontSize;
        t.fontStyle = FontStyle.Bold;
        t.alignment = TextAnchor.MiddleCenter;
        t.color = Color.white;
        t.raycastTarget = false;
        return rt;
    }

    private static void AddSceneToBuildSettings(string scenePath)
    {
        List<EditorBuildSettingsScene> scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
        bool exists = false;
        for (int i = 0; i < scenes.Count; i++)
        {
            if (scenes[i].path == scenePath)
            {
                scenes[i] = new EditorBuildSettingsScene(scenePath, true);
                exists = true;
                break;
            }
        }
        if (!exists)
        {
            scenes.Insert(0, new EditorBuildSettingsScene(scenePath, true));
        }
        EditorBuildSettings.scenes = scenes.ToArray();
    }

    [MenuItem("CS2 Prototype/Build Scene + Windows + Android")]
    public static void BuildAllWindowsAndAndroid()
    {
        BuildAndSaveScene();
        BuildForWindows();
        BuildForAndroid();
    }

    [MenuItem("CS2 Prototype/Build For Windows (x64)")]
    public static void BuildForWindows()
    {
        string outputDir = Path.GetFullPath("Builds/Windows");
        if (!Directory.Exists(outputDir)) Directory.CreateDirectory(outputDir);
        string exePath = Path.Combine(outputDir, "CS2Tactical.exe");

        if (!EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64))
            throw new System.Exception("SwitchActiveBuildTarget failed for StandaloneWindows64 (build module not installed?).");
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
        if (PlayerSettings.GetScriptingBackend(NamedBuildTarget.Standalone) != ScriptingImplementation.Mono2x)
            throw new System.InvalidOperationException("Windows x64 requer o backend Mono.");
        PlayerSettings.productName = "CS2 Tactical";
        PlayerSettings.companyName = "CS2Prototype";

        BuildPlayerOptions opts = new BuildPlayerOptions
        {
            scenes = new[] { ScenePath },
            locationPathName = exePath,
            target = BuildTarget.StandaloneWindows64,
            targetGroup = BuildTargetGroup.Standalone,
            options = BuildOptions.None
        };

        BuildReport report = BuildPipeline.BuildPlayer(opts);
        if (report.summary.result != BuildResult.Succeeded)
        {
            Debug.LogError("[AutoSceneBuilder] Windows build FAILED: " + report.summary.result);
            throw new System.Exception("Windows build failed: " + report.summary.result);
        }
        Debug.Log("[AutoSceneBuilder] Windows build SUCCEEDED: " + exePath);
    }

    [MenuItem("CS2 Prototype/Build For Android (APK)")]
    public static void BuildForAndroid()
    {
        string outputDir = Path.GetFullPath("Builds/Android");
        if (!Directory.Exists(outputDir)) Directory.CreateDirectory(outputDir);
        string apkPath = Path.Combine(outputDir, "CS2Tactical.apk");

        if (!EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android))
            throw new System.Exception("SwitchActiveBuildTarget failed for Android (build module not installed?).");
        EditorUserBuildSettings.buildAppBundle = false;
        PlayerSettings.productName = "CS2 Tactical";
        PlayerSettings.companyName = "CS2Prototype";
        PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.cs2prototype.tactical");
        PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
        PlayerSettings.Android.forceInternetPermission = true;
        PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel24;

        BuildPlayerOptions opts = new BuildPlayerOptions
        {
            scenes = new[] { ScenePath },
            locationPathName = apkPath,
            target = BuildTarget.Android,
            targetGroup = BuildTargetGroup.Android,
            options = BuildOptions.None
        };

        BuildReport report = BuildPipeline.BuildPlayer(opts);
        if (report.summary.result != BuildResult.Succeeded)
        {
            Debug.LogError("[AutoSceneBuilder] Android build FAILED: " + report.summary.result);
            throw new System.Exception("Android build failed: " + report.summary.result);
        }
        Debug.Log("[AutoSceneBuilder] Android APK build SUCCEEDED: " + apkPath);
    }

    [MenuItem("CS2 Prototype/Build For Xbox One (UWP x64)")]
    public static void BuildForXboxOneUWP()
    {
        string outputDir = Path.GetFullPath("Builds/XboxOne_UWP");
        if (!Directory.Exists(outputDir)) Directory.CreateDirectory(outputDir);

        if (!EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.WSA, BuildTarget.WSAPlayer))
            throw new System.Exception("SwitchActiveBuildTarget failed for WSAPlayer (build module not installed?).");
        EditorUserBuildSettings.wsaSubtarget = WSASubtarget.AnyDevice;
        EditorUserBuildSettings.wsaUWPBuildType = WSAUWPBuildType.D3D;
        EditorUserBuildSettings.wsaArchitecture = "x64";

        PlayerSettings.productName = "CS2 Mirage Prototype";
        PlayerSettings.companyName = "CS2Prototype";
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.WindowsStoreApps, ScriptingImplementation.IL2CPP);

        BuildPlayerOptions opts = new BuildPlayerOptions
        {
            scenes = new[] { ScenePath },
            locationPathName = outputDir,
            target = BuildTarget.WSAPlayer,
            targetGroup = BuildTargetGroup.WSA,
            options = BuildOptions.None
        };

        BuildReport report = BuildPipeline.BuildPlayer(opts);
        BuildSummary summary = report.summary;

        if (summary.result == BuildResult.Succeeded)
        {
            Debug.Log($"[AutoSceneBuilder] Xbox One (UWP x64 D3D) build SUCCEEDED! Output: {outputDir} ({summary.totalSize / (1024 * 1024)} MB)");
        }
        else
        {
            Debug.LogError($"[AutoSceneBuilder] Xbox One (UWP) build FAILED: {summary.result} (Errors: {summary.totalErrors})");
            throw new System.Exception($"Xbox One (UWP) build failed: {summary.result} (Errors: {summary.totalErrors})");
        }
    }
}
