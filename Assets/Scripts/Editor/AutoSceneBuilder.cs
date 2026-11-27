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
        EnsureDirectories();
        ConfigureXboxInputAxes();

        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // 1. Procedural Textures & Materials
        Texture2D texFloor = GenerateAndSaveTexture("Assets/Textures/Tex_SandstoneFloor.png", GenerateSandstoneFloorTex(256));
        Texture2D texWall = GenerateAndSaveTexture("Assets/Textures/Tex_SandstoneWall.png", GenerateSandstoneWallTex(256));
        Texture2D texTrim = GenerateAndSaveTexture("Assets/Textures/Tex_TerracottaTrim.png", GenerateTerracottaTex(256));
        Texture2D texWood = GenerateAndSaveTexture("Assets/Textures/Tex_WoodCrate.png", GenerateWoodCrateTex(256));
        Texture2D texMetal = GenerateAndSaveTexture("Assets/Textures/Tex_MetalCrate.png", GenerateMetalCrateTex(256));
        Texture2D texRug = GenerateAndSaveTexture("Assets/Textures/Tex_CarpetRug.png", GenerateMoroccanRugTex(256));

        Material matFloor = CreateOrUpdateMaterial("Assets/Materials/Mat_SandstoneFloor.mat", Color.white, 0.12f, texFloor, new Vector2(24f, 24f));
        Material matWall = CreateOrUpdateMaterial("Assets/Materials/Mat_SandstoneWall.mat", Color.white, 0.08f, texWall, new Vector2(4f, 2f));
        Material matTrim = CreateOrUpdateMaterial("Assets/Materials/Mat_TrimAccent.mat", Color.white, 0.18f, texTrim, new Vector2(3f, 2f));
        Material matWood = CreateOrUpdateMaterial("Assets/Materials/Mat_CrateWood.mat", Color.white, 0.18f, texWood, Vector2.one);
        Material matMetal = CreateOrUpdateMaterial("Assets/Materials/Mat_CrateMetal.mat", Color.white, 0.55f, texMetal, Vector2.one);
        Material matRug = CreateOrUpdateMaterial("Assets/Materials/Mat_CarpetRug.mat", Color.white, 0.05f, texRug, new Vector2(1f, 2f));
        Material matBotBody = CreateOrUpdateMaterial("Assets/Materials/Mat_BotBody.mat", new Color(0.18f, 0.24f, 0.34f), 0.25f);
        Material matBotHead = CreateOrUpdateMaterial("Assets/Materials/Mat_BotHead.mat", new Color(0.82f, 0.25f, 0.22f), 0.3f);

        // 2. Lighting & Atmospheric Desert Fog
        CreateLighting();

        // 3. Full de_mirage-inspired Map + Architectural Details
        GameObject mapRoot = new GameObject("Map_Mirage");
        BuildMirageArena(mapRoot.transform, matFloor, matWall, matTrim, matWood, matMetal, matRug);

        // 4. Spawn Points (CT Spawn, T Spawn, Bot Spawns) & Waypoints
        Transform playerSpawn = CreateMarker("PlayerSpawn_CT", new Vector3(16f, 0.15f, -31f), Quaternion.identity, mapRoot.transform);
        Transform tSpawn = CreateMarker("PlayerSpawn_T", new Vector3(16f, 0.15f, 31f), Quaternion.Euler(0, 180, 0), mapRoot.transform);
        Transform[] botSpawns = new Transform[]
        {
            CreateMarker("BotSpawn_TopMid", new Vector3(2f, 0.15f, 20f), Quaternion.Euler(0, 180, 0), mapRoot.transform),
            CreateMarker("BotSpawn_ARamp", new Vector3(27f, 0.15f, 12f), Quaternion.Euler(0, 180, 0), mapRoot.transform),
            CreateMarker("BotSpawn_Palace", new Vector3(34f, 3.35f, 4f), Quaternion.Euler(0, -90, 0), mapRoot.transform),
            CreateMarker("BotSpawn_BApps", new Vector3(-33f, 2.75f, 12f), Quaternion.Euler(0, 180, 0), mapRoot.transform),
            CreateMarker("BotSpawn_Short", new Vector3(-13f, 0.95f, 7f), Quaternion.Euler(0, 160, 0), mapRoot.transform),
            CreateMarker("BotSpawn_TSpawn", new Vector3(16f, 0.15f, 31f), Quaternion.Euler(0, 180, 0), mapRoot.transform)
        };
        Transform[] ctBotSpawns = new Transform[]
        {
            CreateMarker("CTBotSpawn_Ticket", new Vector3(21f, 0.15f, -20f), Quaternion.identity, mapRoot.transform),
            CreateMarker("CTBotSpawn_ASite", new Vector3(27f, 0.15f, -12f), Quaternion.identity, mapRoot.transform),
            CreateMarker("CTBotSpawn_Jungle", new Vector3(11f, 0.70f, -11f), Quaternion.identity, mapRoot.transform),
            CreateMarker("CTBotSpawn_Window", new Vector3(-1f, 2.35f, -14f), Quaternion.identity, mapRoot.transform),
            CreateMarker("CTBotSpawn_BSite", new Vector3(-28f, 0.15f, -4f), Quaternion.identity, mapRoot.transform),
            CreateMarker("CTBotSpawn_Market", new Vector3(-20f, 0.15f, -20f), Quaternion.identity, mapRoot.transform)
        };

        Transform[] waypoints = new Transform[]
        {
            CreateMarker("WP_TopMid", new Vector3(1f, 0.1f, 18f), Quaternion.identity, mapRoot.transform),
            CreateMarker("WP_MidCenter", new Vector3(0f, 0.1f, 3f), Quaternion.identity, mapRoot.transform),
            CreateMarker("WP_Connector", new Vector3(12f, 0.1f, -3f), Quaternion.identity, mapRoot.transform),
            CreateMarker("WP_Jungle", new Vector3(11f, 0.1f, -13f), Quaternion.identity, mapRoot.transform),
            CreateMarker("WP_ASite", new Vector3(25f, 0.1f, -12f), Quaternion.identity, mapRoot.transform),
            CreateMarker("WP_ARamp", new Vector3(27f, 0.1f, 6f), Quaternion.identity, mapRoot.transform),
            CreateMarker("WP_Ticket", new Vector3(21f, 0.1f, -25f), Quaternion.identity, mapRoot.transform),
            CreateMarker("WP_Short", new Vector3(-14f, 0.9f, 5f), Quaternion.identity, mapRoot.transform),
            CreateMarker("WP_BSite", new Vector3(-27f, 0.1f, -5f), Quaternion.identity, mapRoot.transform),
            CreateMarker("WP_Market", new Vector3(-20f, 0.1f, -20f), Quaternion.identity, mapRoot.transform),
            CreateMarker("WP_CTMid", new Vector3(2f, 0.1f, -29f), Quaternion.identity, mapRoot.transform)
        };

        // 5. Bot Prefab (separate Head 4x and Body 1x hitboxes)
        GameObject botPrefab = CreateBotPrefab(matBotBody, matBotHead);

        // 6. Player Rig & Cinematic Menu Camera
        GameObject player = CreatePlayer(playerSpawn);
        Camera playerCam = player.GetComponentInChildren<Camera>();

        GameObject menuCamObj = new GameObject("MenuCamera");
        Camera menuCam = menuCamObj.AddComponent<Camera>();
        menuCam.fieldOfView = 60f;
        menuCamObj.AddComponent<AudioListener>();
        menuCamObj.transform.position = new Vector3(32f, 14f, 14f);
        menuCamObj.transform.LookAt(new Vector3(12f, 3f, -4f));

        // 7. HUD + Buy Menu + CS2 Main Menu + Pause Menu + EventSystem
        CreateUIAndEventSystem(playerCam, menuCam, out HUDController hud, out BuyMenuController buyMenu);

        // 8. GameManager + ProceduralAudio + Defuse Bombsite Markers
        Transform bombSiteA = CreateMarker("BombSite_A", new Vector3(25f, 0.1f, -10f), Quaternion.identity, mapRoot.transform);
        Transform bombSiteB = CreateMarker("BombSite_B", new Vector3(-28f, 0.1f, -4f), Quaternion.identity, mapRoot.transform);

        GameObject gmObj = new GameObject("GameManager");
        gmObj.AddComponent<ProceduralAudio>();
        gmObj.AddComponent<OnlineMultiplayerManager>();
        GameManager gm = gmObj.AddComponent<GameManager>();
        gm.botPrefab = botPrefab;
        gm.playerSpawnPoint = playerSpawn;
        gm.tSpawnPoint = tSpawn;
        gm.botSpawnPoints = botSpawns;
        gm.ctBotSpawnPoints = ctBotSpawns;
        gm.waypoints = waypoints;
        gm.bombSiteA = bombSiteA;
        gm.bombSiteB = bombSiteB;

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

    private static Material CreateOrUpdateMaterial(string path, Color color, float smoothness, Texture2D mainTex = null, Vector2? tiling = null)
    {
        Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");

        Material mat = existing != null ? existing : new Material(shader);
        mat.shader = shader;
        mat.color = color;
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
        if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", smoothness);

        if (mainTex != null)
        {
            Vector2 scale = tiling ?? Vector2.one;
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

        if (existing != null)
        {
            EditorUtility.SetDirty(mat);
            return mat;
        }

        AssetDatabase.CreateAsset(mat, path);
        return mat;
    }

    private static void CreateLighting()
    {
        GameObject lightObj = new GameObject("Directional Light");
        Light light = lightObj.AddComponent<Light>();
        light.type = LightType.Directional;
        light.color = new Color(1.0f, 0.92f, 0.78f);
        light.intensity = 1.35f;
        light.shadows = LightShadows.Soft;
        lightObj.transform.rotation = Quaternion.Euler(46f, -34f, 0f);

        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.60f, 0.73f, 0.88f);
        RenderSettings.ambientEquatorColor = new Color(0.58f, 0.51f, 0.42f);
        RenderSettings.ambientGroundColor = new Color(0.32f, 0.27f, 0.21f);

        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = new Color(0.84f, 0.77f, 0.66f);
        RenderSettings.fogDensity = 0.0045f;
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

        // Ticket Booth (CT -> A) & CT-A Divider
        CreateBox("A_TicketBooth", new Vector3(21f, 1.5f, -23f), new Vector3(3.2f, 3.0f, 3.2f), matTrim, parent);
        CreateBox("Wall_CT_A_East", new Vector3(32f, 3.0f, -25f), new Vector3(12f, 6f, 1.5f), matWall, parent);

        // Stairs & Jungle (connecting A Site to Connector/Window/CT)
        CreateRamp("A_Stairs", new Vector3(17.5f, 0.55f, -8f), new Vector3(4.5f, 0.4f, 5.5f), Quaternion.Euler(0f, 0f, 14f), matTrim, parent);
        CreateBox("Jungle_Platform", new Vector3(12.5f, 0.6f, -11f), new Vector3(6f, 1.2f, 8f), matWall, parent);
        CreateBox("Wall_Jungle_South", new Vector3(11f, 3.0f, -19f), new Vector3(12f, 6f, 1.5f), matWall, parent);

        // ======================== MID, CONNECTOR & WINDOW ========================
        // Connector Corridor (Mid <-> A Site/Jungle)
        CreateBox("Wall_Connector_North", new Vector3(13f, 3.0f, 3f), new Vector3(9f, 6f, 1.5f), matWall, parent);

        // Sniper's Nest (Window) overlooking Mid (Y = 2.2m)
        CreateBox("Window_Floor", new Vector3(-1f, 1.1f, -14f), new Vector3(10f, 2.2f, 6f), matWall, parent);
        CreateBox("Window_Ledge", new Vector3(-1f, 2.55f, -11.2f), new Vector3(10f, 0.7f, 0.6f), matTrim, parent);
        CreateBox("Window_TopArch", new Vector3(-1f, 5.2f, -11.2f), new Vector3(10f, 1.6f, 0.8f), matWall, parent);
        CreateRamp("Window_BackRamp", new Vector3(-1f, 1.1f, -19.5f), new Vector3(6f, 0.4f, 6f), Quaternion.Euler(-22f, 0f, 0f), matTrim, parent);

        // Mid Boxes / Cart & Top Mid Cover
        CreateBox("Mid_Boxes_1", new Vector3(-1.5f, 0.7f, 4f), new Vector3(2.2f, 1.4f, 2.2f), matWood, parent);
        CreateBox("Mid_Boxes_2", new Vector3(0.4f, 0.5f, 4.5f), new Vector3(1.5f, 1.0f, 1.5f), matMetal, parent);
        CreateBox("TopMid_Boxes", new Vector3(2.5f, 0.85f, 17f), new Vector3(2.5f, 1.7f, 2.0f), matWood, parent);

        // ======================== B SITE, SHORT & B APPS (WEST) ========================
        // Short / Catwalk (Mid <-> B Site)
        CreateBox("Short_Platform", new Vector3(-13.5f, 0.4f, 6f), new Vector3(10f, 0.8f, 6f), matWall, parent);
        CreateRamp("Short_EastRamp", new Vector3(-7.5f, 0.35f, 6f), new Vector3(3.5f, 0.4f, 5.5f), Quaternion.Euler(0f, 0f, -13f), matTrim, parent);
        CreateBox("Wall_Short_South", new Vector3(-12f, 3.0f, -1f), new Vector3(10f, 6f, 1.5f), matWall, parent);
        CreateBox("Short_Arches", new Vector3(-17.5f, 3.2f, 12f), new Vector3(1.5f, 6.4f, 8f), matWall, parent);

        // B Apartments (Elevated Y = 2.6m)
        CreateBox("BApps_Floor", new Vector3(-33f, 2.4f, 18f), new Vector3(10f, 0.4f, 18f), matWall, parent);
        CreateBox("BApps_EastWall", new Vector3(-28f, 4.5f, 18f), new Vector3(1f, 4.2f, 18f), matWall, parent);
        CreateBox("BApps_BalconyLedge", new Vector3(-33f, 3.0f, 9.2f), new Vector3(10f, 0.8f, 0.6f), matTrim, parent);
        CreateRamp("BApps_TRamp", new Vector3(-23f, 1.3f, 25f), new Vector3(11f, 0.4f, 5f), Quaternion.Euler(0f, 0f, 14f), matTrim, parent);

        // B Site Cover: Van, Pillar, Default Boxes, Bench
        CreateBox("Trim_BSite", new Vector3(-28f, 0.02f, -4f), new Vector3(14f, 0.04f, 16f), matTrim, parent);
        CreateBox("B_Van", new Vector3(-33f, 0.9f, 4.5f), new Vector3(2.4f, 1.8f, 4.5f), matMetal, parent);
        CreateBox("B_Pillar", new Vector3(-27f, 2.2f, -3f), new Vector3(2.0f, 4.4f, 2.0f), matWall, parent);
        CreateBox("B_DefaultBox", new Vector3(-24.5f, 0.7f, -6.5f), new Vector3(1.8f, 1.4f, 1.8f), matWood, parent);
        CreateBox("B_Bench", new Vector3(-37.5f, 0.45f, -10f), new Vector3(1.5f, 0.9f, 4.0f), matWood, parent);

        // Market / Kitchen (B Site <-> CT Spawn)
        CreateBox("Wall_Market_North", new Vector3(-25f, 3.0f, -16f), new Vector3(14f, 6f, 1.5f), matWall, parent);
        CreateBox("Wall_Market_East", new Vector3(-14f, 3.0f, -22f), new Vector3(1.5f, 6f, 12f), matWall, parent);
        CreateBox("Market_Counter", new Vector3(-23f, 0.6f, -22f), new Vector3(4.5f, 1.2f, 1.5f), matWood, parent);

        // ======================== T SPAWN & CT SPAWN ACCENTS ========================
        CreateBox("Trim_TSpawn", new Vector3(16f, 0.02f, 32f), new Vector3(12f, 0.04f, 10f), matTrim, parent);
        CreateBox("Trim_CTSpawn", new Vector3(16f, 0.02f, -31f), new Vector3(12f, 0.04f, 10f), matTrim, parent);
        CreateBox("Wall_TSpawn_Divider", new Vector3(9f, 3.0f, 29f), new Vector3(1.5f, 6f, 9f), matWall, parent);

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
        Material matPants = CreateOrUpdateMaterial("Assets/Materials/Mat_BotPants.mat", new Color(0.35f, 0.34f, 0.25f), 0.1f);
        Material matVest = CreateOrUpdateMaterial("Assets/Materials/Mat_BotVest.mat", new Color(0.16f, 0.17f, 0.19f), 0.2f);
        Material matSkin = CreateOrUpdateMaterial("Assets/Materials/Mat_BotSkin.mat", new Color(0.82f, 0.65f, 0.52f), 0.15f);
        Material matBalaclava = CreateOrUpdateMaterial("Assets/Materials/Mat_BotBalaclava.mat", new Color(0.14f, 0.13f, 0.13f), 0.1f);
        Material matWoodGun = CreateOrUpdateMaterial("Assets/Materials/Mat_BotGunWood.mat", new Color(0.50f, 0.27f, 0.12f), 0.25f);
        Material matSteelGun = CreateOrUpdateMaterial("Assets/Materials/Mat_BotGunSteel.mat", new Color(0.14f, 0.15f, 0.17f), 0.6f);

        GameObject botRoot = new GameObject("EnemyBot");
        CharacterController cc = botRoot.AddComponent<CharacterController>();
        cc.height = 1.8f;
        cc.radius = 0.35f;
        cc.stepOffset = 0.45f;
        cc.center = new Vector3(0f, 0.9f, 0f);

        HealthSystem health = botRoot.AddComponent<HealthSystem>();
        health.maxHealth = 100f;
        botRoot.AddComponent<BotAI>();

        // Body Hitbox (1x) - clean BoxCollider covering legs + torso up to neck (never overlaps Head!)
        GameObject bodyHitObj = new GameObject("Body");
        bodyHitObj.transform.SetParent(botRoot.transform, false);
        bodyHitObj.transform.localPosition = new Vector3(0f, 0.70f, 0f);
        BoxCollider bodyCol = bodyHitObj.AddComponent<BoxCollider>();
        bodyCol.size = new Vector3(0.56f, 1.38f, 0.36f);
        Hitbox bodyHitbox = bodyHitObj.AddComponent<Hitbox>();
        bodyHitbox.targetHealth = health;
        bodyHitbox.isHead = false;
        bodyHitbox.damageMultiplier = 1f;

        // Visual Torso & Tactical Vest
        CreateBotPart(PrimitiveType.Cube, "Torso_Shirt", botRoot.transform, new Vector3(0f, 1.12f, 0f), new Vector3(0.46f, 0.54f, 0.26f), Quaternion.identity, matBody);
        CreateBotPart(PrimitiveType.Cube, "TacticalVest", botRoot.transform, new Vector3(0f, 1.15f, 0.01f), new Vector3(0.49f, 0.42f, 0.30f), Quaternion.identity, matVest);
        CreateBotPart(PrimitiveType.Cube, "VestPouch_L", botRoot.transform, new Vector3(-0.12f, 1.03f, 0.16f), new Vector3(0.11f, 0.13f, 0.06f), Quaternion.identity, matPants);
        CreateBotPart(PrimitiveType.Cube, "VestPouch_R", botRoot.transform, new Vector3(0.12f, 1.03f, 0.16f), new Vector3(0.11f, 0.13f, 0.06f), Quaternion.identity, matPants);
        CreateBotPart(PrimitiveType.Cube, "Belt", botRoot.transform, new Vector3(0f, 0.86f, 0f), new Vector3(0.47f, 0.08f, 0.28f), Quaternion.identity, matBalaclava);

        // Legs & Combat Boots
        CreateBotPart(PrimitiveType.Cube, "Leg_L", botRoot.transform, new Vector3(-0.13f, 0.48f, 0f), new Vector3(0.18f, 0.72f, 0.20f), Quaternion.identity, matPants);
        CreateBotPart(PrimitiveType.Cube, "Leg_R", botRoot.transform, new Vector3(0.13f, 0.48f, 0f), new Vector3(0.18f, 0.72f, 0.20f), Quaternion.identity, matPants);
        CreateBotPart(PrimitiveType.Cube, "Boot_L", botRoot.transform, new Vector3(-0.13f, 0.08f, 0.04f), new Vector3(0.17f, 0.16f, 0.28f), Quaternion.identity, matBalaclava);
        CreateBotPart(PrimitiveType.Cube, "Boot_R", botRoot.transform, new Vector3(0.13f, 0.08f, 0.04f), new Vector3(0.17f, 0.16f, 0.28f), Quaternion.identity, matBalaclava);

        // Posed Arms holding rifle
        CreateBotPart(PrimitiveType.Cube, "Arm_R", botRoot.transform, new Vector3(0.28f, 1.22f, 0.16f), new Vector3(0.13f, 0.13f, 0.42f), Quaternion.Euler(14f, -18f, 0f), matBody);
        CreateBotPart(PrimitiveType.Cube, "Arm_L", botRoot.transform, new Vector3(-0.20f, 1.20f, 0.24f), new Vector3(0.12f, 0.12f, 0.48f), Quaternion.Euler(12f, 34f, 0f), matBody);
        CreateBotPart(PrimitiveType.Cube, "Glove_R", botRoot.transform, new Vector3(0.20f, 1.15f, 0.34f), new Vector3(0.11f, 0.11f, 0.12f), Quaternion.identity, matBalaclava);
        CreateBotPart(PrimitiveType.Cube, "Glove_L", botRoot.transform, new Vector3(0.02f, 1.14f, 0.44f), new Vector3(0.11f, 0.11f, 0.12f), Quaternion.identity, matBalaclava);

        // Neck & Head Hitbox (4x) - Phoenix-style balaclava + red bandana accent
        CreateBotPart(PrimitiveType.Cylinder, "Neck", botRoot.transform, new Vector3(0f, 1.42f, 0f), new Vector3(0.13f, 0.08f, 0.13f), Quaternion.identity, matSkin);

        GameObject head = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        head.name = "Head";
        head.transform.SetParent(botRoot.transform, false);
        head.transform.localPosition = new Vector3(0f, 1.58f, 0f);
        head.transform.localScale = new Vector3(0.30f, 0.33f, 0.30f);
        head.GetComponent<Renderer>().sharedMaterial = matBalaclava;
        SphereCollider headCol = head.GetComponent<SphereCollider>();
        if (headCol != null) headCol.radius = 0.65f; // Crisp CS2 head hitbox (~0.20m world radius)
        Hitbox headHitbox = head.AddComponent<Hitbox>();
        headHitbox.targetHealth = health;
        headHitbox.isHead = true;
        headHitbox.damageMultiplier = 4f;

        // Eye slit & tactical bandana/visor so head silhouette reads clearly as CS2 Terrorist
        CreateBotPart(PrimitiveType.Cube, "Face_EyeSlit", head.transform, new Vector3(0f, 0.08f, 0.38f), new Vector3(0.68f, 0.22f, 0.35f), Quaternion.identity, matSkin);
        CreateBotPart(PrimitiveType.Cube, "Headband", head.transform, new Vector3(0f, 0.32f, 0.02f), new Vector3(1.04f, 0.22f, 1.04f), Quaternion.identity, matHead);

        // Detailed AK-47 in Bot Hands
        GameObject gunRoot = new GameObject("BotAK47");
        gunRoot.transform.SetParent(botRoot.transform, false);
        gunRoot.transform.localPosition = new Vector3(0.16f, 1.16f, 0.40f);
        gunRoot.transform.localRotation = Quaternion.Euler(0f, -8f, 0f);
        CreateBotPart(PrimitiveType.Cube, "Receiver", gunRoot.transform, Vector3.zero, new Vector3(0.06f, 0.09f, 0.32f), Quaternion.identity, matSteelGun);
        CreateBotPart(PrimitiveType.Cube, "Stock", gunRoot.transform, new Vector3(0f, -0.02f, -0.24f), new Vector3(0.05f, 0.09f, 0.22f), Quaternion.Euler(6f, 0f, 0f), matWoodGun);
        CreateBotPart(PrimitiveType.Cube, "Handguard", gunRoot.transform, new Vector3(0f, 0.01f, 0.24f), new Vector3(0.055f, 0.07f, 0.20f), Quaternion.identity, matWoodGun);
        CreateBotPart(PrimitiveType.Cylinder, "Barrel", gunRoot.transform, new Vector3(0f, 0.02f, 0.44f), new Vector3(0.025f, 0.18f, 0.025f), Quaternion.Euler(90f, 0f, 0f), matSteelGun);
        CreateBotPart(PrimitiveType.Cube, "Mag", gunRoot.transform, new Vector3(0f, -0.11f, 0.08f), new Vector3(0.04f, 0.18f, 0.07f), Quaternion.Euler(18f, 0f, 0f), matWoodGun);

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

        // Buy Menu Panel
        GameObject buyPanel = CreatePanel("BuyMenuPanel", gameplayHud.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(-290, -265), new Vector2(290, 265), new Color(0.08f, 0.10f, 0.14f, 0.94f));
        CreatePanel("BuyTopAmber", buyPanel.transform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -4), Vector2.zero, new Color(0.90f, 0.58f, 0.12f, 1f));
        buyMenu.panelRoot = buyPanel;

        CreateUIText("BuyTitle", buyPanel.transform, uiFont, "MENU DE COMPRA (B)", 30, TextAnchor.UpperCenter,
            new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -18), new Vector2(460, 45), Color.white);
        buyMenu.balanceText = CreateUIText("BuyBalance", buyPanel.transform, uiFont, "Saldo: $800", 24, TextAnchor.UpperCenter,
            new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -64), new Vector2(460, 35), new Color(0.45f, 0.95f, 0.45f));

        buyMenu.buyDeagleBtn = CreateUIButton("Btn_Deagle", buyPanel.transform, uiFont, "[1] Desert Eagle  -  $700", new Vector2(0, 110), new Vector2(440, 48));
        buyMenu.buyM4a4Btn = CreateUIButton("Btn_M4A4", buyPanel.transform, uiFont, "[2] M4A4  -  $3100", new Vector2(0, 52), new Vector2(440, 48));
        buyMenu.buyAk47Btn = CreateUIButton("Btn_AK47", buyPanel.transform, uiFont, "[3] AK-47  -  $2700", new Vector2(0, -6), new Vector2(440, 48));
        buyMenu.buyAwpBtn = CreateUIButton("Btn_AWP", buyPanel.transform, uiFont, "[4] AWP  -  $4750", new Vector2(0, -64), new Vector2(440, 48));
        buyMenu.buyArmorBtn = CreateUIButton("Btn_Armor", buyPanel.transform, uiFont, "[5] Colete Kevlar  -  $650", new Vector2(0, -122), new Vector2(440, 48));
        buyMenu.closeBtn = CreateUIButton("Btn_Close", buyPanel.transform, uiFont, "Fechar (B / ESC)", new Vector2(0, -190), new Vector2(260, 42));

        buyMenu.statusText = CreateUIText("BuyStatus", buyPanel.transform, uiFont, "", 20, TextAnchor.LowerCenter,
            new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 14), new Vector2(460, 30), new Color(1f, 0.85f, 0.35f));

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
        Color csAmber = new Color(0.90f, 0.58f, 0.12f, 1f);
        Color csGreen = new Color(0.18f, 0.65f, 0.32f, 1f);
        Color darkGlass = new Color(0.06f, 0.08f, 0.11f, 0.86f);
        Color darkPanel = new Color(0.09f, 0.11f, 0.15f, 0.92f);

        // Fullscreen translucent backdrop over live 3D Mirage camera
        GameObject menuRoot = CreatePanel("MainMenuRoot", canvasTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Color(0.04f, 0.06f, 0.09f, 0.42f));
        mainMenu.mainMenuRoot = menuRoot;

        // Top Navigation Bar
        GameObject topBar = CreatePanel("TopNavBar", menuRoot.transform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -96), Vector2.zero, darkGlass);
        CreatePanel("TopAmberLine", topBar.transform, new Vector2(0, 0), new Vector2(1, 0), Vector2.zero, new Vector2(0, 4), csAmber);

        CreateUIText("BrandTitle", topBar.transform, uiFont, "COUNTER-STRIKE 2", 34, TextAnchor.MiddleLeft,
            new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(45, 0), new Vector2(420, 60), Color.white);
        CreateUIText("BrandSub", topBar.transform, uiFont, "MIRAGE EDITION", 18, TextAnchor.MiddleLeft,
            new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(435, -3), new Vector2(220, 40), csAmber);

        mainMenu.tabPlayBtn = CreateStyledButton("Tab_Play", topBar.transform, uiFont, "PLAY", new Vector2(0.5f, 0.5f), new Vector2(-280, 0), new Vector2(130, 54), csAmber, 19);
        mainMenu.tabOnlineBtn = CreateStyledButton("Tab_Online", topBar.transform, uiFont, "ONLINE", new Vector2(0.5f, 0.5f), new Vector2(-135, 0), new Vector2(140, 54), new Color(0.14f, 0.17f, 0.22f, 0.9f), 19);
        mainMenu.tabSkinsBtn = CreateStyledButton("Tab_Skins", topBar.transform, uiFont, "SKINS", new Vector2(0.5f, 0.5f), new Vector2(10, 0), new Vector2(130, 54), new Color(0.14f, 0.17f, 0.22f, 0.9f), 19);
        mainMenu.tabSettingsBtn = CreateStyledButton("Tab_Settings", topBar.transform, uiFont, "SETTINGS", new Vector2(0.5f, 0.5f), new Vector2(160, 0), new Vector2(150, 54), new Color(0.14f, 0.17f, 0.22f, 0.9f), 19);
        mainMenu.tabControlsBtn = CreateStyledButton("Tab_Controls", topBar.transform, uiFont, "KEYBINDS", new Vector2(0.5f, 0.5f), new Vector2(325, 0), new Vector2(155, 54), new Color(0.14f, 0.17f, 0.22f, 0.9f), 19);

        // ---- TAB 1: PLAY ----
        GameObject playPanel = CreatePanel("PlayTabPanel", menuRoot.transform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(60, -340), new Vector2(640, 290), darkPanel);
        CreatePanel("PlayLeftAccent", playPanel.transform, new Vector2(0, 0), new Vector2(0, 1), Vector2.zero, new Vector2(6, 0), csAmber);
        mainMenu.playTabPanel = playPanel;

        CreateUIText("PlayHeader", playPanel.transform, uiFont, "PARTIDA COMPETITIVA", 32, TextAnchor.UpperLeft,
            new Vector2(0, 1), new Vector2(0, 1), new Vector2(34, -28), new Vector2(520, 45), Color.white);

        // Map Card
        GameObject mapCard = CreatePanel("MapCard", playPanel.transform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(-255, -210), new Vector2(255, -90), new Color(0.14f, 0.17f, 0.22f, 0.95f));
        CreatePanel("MapBadgeBar", mapCard.transform, new Vector2(0, 0), new Vector2(1, 0), Vector2.zero, new Vector2(0, 5), csAmber);
        CreateUIText("MapName", mapCard.transform, uiFont, "DE_MIRAGE", 30, TextAnchor.UpperLeft,
            new Vector2(0, 1), new Vector2(0, 1), new Vector2(22, -16), new Vector2(360, 42), csAmber);
        CreateUIText("MapInfo", mapCard.transform, uiFont, "Mapa Clássico 3 Rotas  |  CT vs Bots Terroristas\nA Site • Palace • Mid • Window • B Apps • Market", 18, TextAnchor.UpperLeft,
            new Vector2(0, 1), new Vector2(0, 1), new Vector2(22, -58), new Vector2(470, 55), new Color(0.85f, 0.88f, 0.92f));

        CreateUIText("DiffLabel", playPanel.transform, uiFont, "DIFICULDADE DOS BOTS", 20, TextAnchor.UpperLeft,
            new Vector2(0, 1), new Vector2(0, 1), new Vector2(34, -238), new Vector2(400, 32), new Color(0.75f, 0.80f, 0.86f));

        mainMenu.diffEasyBtn = CreateStyledButton("Btn_Easy", playPanel.transform, uiFont, "FÁCIL", new Vector2(0.5f, 1), new Vector2(-172, -305), new Vector2(158, 48), new Color(0.18f, 0.22f, 0.28f, 1f), 20);
        mainMenu.diffNormalBtn = CreateStyledButton("Btn_Normal", playPanel.transform, uiFont, "NORMAL", new Vector2(0.5f, 1), new Vector2(0, -305), new Vector2(158, 48), csAmber, 20);
        mainMenu.diffHardBtn = CreateStyledButton("Btn_Hard", playPanel.transform, uiFont, "PRO", new Vector2(0.5f, 1), new Vector2(172, -305), new Vector2(158, 48), new Color(0.18f, 0.22f, 0.28f, 1f), 20);

        mainMenu.difficultyDescText = CreateUIText("DiffDesc", playPanel.transform, uiFont, "NORMAL: 5 Bots | Combate equilibrado", 17, TextAnchor.MiddleCenter,
            new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -356), new Vector2(510, 32), new Color(0.85f, 0.85f, 0.85f));

        mainMenu.startMatchBtn = CreateStyledButton("Btn_StartMatch", playPanel.transform, uiFont, "JOGAR PARTIDA", new Vector2(0.5f, 0), new Vector2(0, 128), new Vector2(510, 68), csGreen, 28);
        mainMenu.quitGameBtn = CreateStyledButton("Btn_Quit", playPanel.transform, uiFont, "SAIR DO JOGO", new Vector2(0.5f, 0), new Vector2(0, 48), new Vector2(510, 46), new Color(0.45f, 0.16f, 0.16f, 0.95f), 20);

        // ---- TAB 1B: ONLINE MULTIPLAYER ----
        GameObject onlinePanel = CreatePanel("OnlineTabPanel", menuRoot.transform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(60, -350), new Vector2(690, 300), darkPanel);
        CreatePanel("OnlineLeftAccent", onlinePanel.transform, new Vector2(0, 0), new Vector2(0, 1), Vector2.zero, new Vector2(6, 0), new Color(0.25f, 0.78f, 1f, 1f));
        mainMenu.onlineTabPanel = onlinePanel;

        CreateUIText("OnlineHeader", onlinePanel.transform, uiFont, "ONLINE MULTIPLAYER (HOST / JOIN)", 28, TextAnchor.UpperLeft,
            new Vector2(0, 1), new Vector2(0, 1), new Vector2(34, -24), new Vector2(560, 42), Color.white);
        CreateUIText("OnlineTip", onlinePanel.transform, uiFont, "Play with distant friends via Port Forward (TCP 7777), Radmin VPN, ZeroTier, or Playit.gg!", 15, TextAnchor.UpperLeft,
            new Vector2(0, 1), new Vector2(0, 1), new Vector2(34, -68), new Vector2(560, 34), new Color(0.75f, 0.88f, 1f));

        CreateUIText("LblName", onlinePanel.transform, uiFont, "PLAYER NAME", 16, TextAnchor.UpperLeft,
            new Vector2(0, 1), new Vector2(0, 1), new Vector2(34, -112), new Vector2(240, 24), csAmber);
        mainMenu.onlineNameInput = CreateUIInputField("Input_Name", onlinePanel.transform, uiFont, "Player", new Vector2(0, 1), new Vector2(304, -158), new Vector2(540, 44));

        CreateUIText("LblIp", onlinePanel.transform, uiFont, "HOST IP / ADDRESS (e.g. 26.x.x.x or playit.gg)", 16, TextAnchor.UpperLeft,
            new Vector2(0, 1), new Vector2(0, 1), new Vector2(34, -196), new Vector2(380, 24), csAmber);
        mainMenu.onlineIpInput = CreateUIInputField("Input_IP", onlinePanel.transform, uiFont, "127.0.0.1", new Vector2(0, 1), new Vector2(214, -242), new Vector2(360, 44));

        CreateUIText("LblPort", onlinePanel.transform, uiFont, "PORT", 16, TextAnchor.UpperLeft,
            new Vector2(0, 1), new Vector2(0, 1), new Vector2(414, -196), new Vector2(140, 24), csAmber);
        mainMenu.onlinePortInput = CreateUIInputField("Input_Port", onlinePanel.transform, uiFont, "7777", new Vector2(0, 1), new Vector2(494, -242), new Vector2(160, 44));

        mainMenu.onlineTeamToggleBtn = CreateStyledButton("Btn_OnlineTeam", onlinePanel.transform, uiFont, "TEAM: COUNTER-TERRORIST (CT)",
            new Vector2(0.5f, 1), new Vector2(0, -315), new Vector2(540, 48), new Color(0.16f, 0.30f, 0.50f, 1f), 18);

        mainMenu.hostOnlineBtn = CreateStyledButton("Btn_HostOnline", onlinePanel.transform, uiFont, "HOST ONLINE MATCH",
            new Vector2(0.5f, 1), new Vector2(0, -390), new Vector2(540, 60), csGreen, 24);
        mainMenu.joinOnlineBtn = CreateStyledButton("Btn_JoinOnline", onlinePanel.transform, uiFont, "JOIN FRIEND'S MATCH",
            new Vector2(0.5f, 1), new Vector2(0, -464), new Vector2(540, 56), csAmber, 22);

        mainMenu.onlineStatusText = CreateUIText("OnlineStatus", onlinePanel.transform, uiFont, "Ready — Host a match or enter your friend's IP to join.", 17, TextAnchor.MiddleCenter,
            new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 42), new Vector2(560, 44), new Color(0.90f, 0.92f, 0.95f));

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
            new Vector2(-230, -245), new Vector2(230, 245), new Color(0.09f, 0.11f, 0.15f, 0.96f));
        CreatePanel("PauseTopAccent", box.transform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -5), Vector2.zero, new Color(0.90f, 0.58f, 0.12f, 1f));

        CreateUIText("PauseTitle", box.transform, uiFont, "GAME PAUSED", 32, TextAnchor.UpperCenter,
            new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -24), new Vector2(380, 48), Color.white);

        mainMenu.resumeBtn = CreateStyledButton("Btn_Resume", box.transform, uiFont, "RESUME MATCH", new Vector2(0.5f, 0.5f), new Vector2(0, 108), new Vector2(360, 50), new Color(0.18f, 0.65f, 0.32f, 1f), 20);
        mainMenu.pauseSettingsBtn = CreateStyledButton("Btn_PauseSettings", box.transform, uiFont, "SETTINGS & CROSSHAIR", new Vector2(0.5f, 0.5f), new Vector2(0, 46), new Vector2(360, 46), new Color(0.90f, 0.58f, 0.12f, 1f), 18);
        mainMenu.pauseKeybindsBtn = CreateStyledButton("Btn_PauseKeybinds", box.transform, uiFont, "EDIT KEYBINDS", new Vector2(0.5f, 0.5f), new Vector2(0, -14), new Vector2(360, 46), new Color(0.20f, 0.36f, 0.58f, 1f), 18);
        mainMenu.backToMenuBtn = CreateStyledButton("Btn_BackMenu", box.transform, uiFont, "MAIN MENU", new Vector2(0.5f, 0.5f), new Vector2(0, -74), new Vector2(360, 46), new Color(0.18f, 0.23f, 0.31f, 1f), 18);
        mainMenu.pauseQuitBtn = CreateStyledButton("Btn_PauseQuit", box.transform, uiFont, "QUIT GAME", new Vector2(0.5f, 0.5f), new Vector2(0, -134), new Vector2(360, 44), new Color(0.45f, 0.16f, 0.16f, 1f), 18);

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

    private static void BuildMobileTouchUI(Transform gameplayHud, Font uiFont)
    {
        GameObject touchRoot = new GameObject("MobileTouchRoot");
        touchRoot.transform.SetParent(gameplayHud, false);
        RectTransform rt = touchRoot.AddComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        MobileTouchControls ctrl = gameplayHud.gameObject.AddComponent<MobileTouchControls>();
        ctrl.touchRoot = touchRoot;

        // Right-half invisible Touch-Drag Look Pad (sits behind buttons)
        GameObject lookPad = CreatePanel("TouchLookPad", touchRoot.transform, new Vector2(0.45f, 0f), Vector2.one, Vector2.zero, Vector2.zero, new Color(0, 0, 0, 0f));
        lookPad.AddComponent<TouchLookPad>();

        // Left Virtual Joystick
        GameObject joyBg = CreatePanel("VirtualJoystick_BG", touchRoot.transform, new Vector2(0, 0), new Vector2(0, 0),
            new Vector2(65, 130), new Vector2(245, 310), new Color(0.08f, 0.10f, 0.14f, 0.55f));
        RectTransform joyHandle = CreateUIImage("VirtualJoystick_Handle", joyBg.transform, new Vector2(0.5f, 0.5f), new Vector2(64, 64), Vector2.zero, new Color(0.90f, 0.58f, 0.12f, 0.85f));
        VirtualJoystick vj = joyBg.AddComponent<VirtualJoystick>();
        vj.background = joyBg.GetComponent<RectTransform>();
        vj.handle = joyHandle;

        // Right-Side Tactical Touch Buttons
        Color fireCol = new Color(0.88f, 0.25f, 0.18f, 0.80f);
        Color actCol = new Color(0.10f, 0.13f, 0.18f, 0.72f);
        Color amberCol = new Color(0.90f, 0.58f, 0.12f, 0.82f);

        CreateTouchBtn("Touch_Fire", touchRoot.transform, uiFont, "FIRE", TouchButtonAction.Fire, new Vector2(1, 0), new Vector2(-145, 255), new Vector2(130, 130), fireCol, 24);
        CreateTouchBtn("Touch_Scope", touchRoot.transform, uiFont, "SCOPE", TouchButtonAction.AltFire, new Vector2(1, 0), new Vector2(-285, 295), new Vector2(96, 72), actCol, 17);
        CreateTouchBtn("Touch_Jump", touchRoot.transform, uiFont, "JUMP", TouchButtonAction.Jump, new Vector2(1, 0), new Vector2(-285, 205), new Vector2(96, 72), actCol, 17);
        CreateTouchBtn("Touch_Crouch", touchRoot.transform, uiFont, "CROUCH", TouchButtonAction.CrouchToggle, new Vector2(1, 0), new Vector2(-395, 205), new Vector2(96, 72), actCol, 16);
        CreateTouchBtn("Touch_Reload", touchRoot.transform, uiFont, "RELOAD", TouchButtonAction.Reload, new Vector2(1, 0), new Vector2(-145, 395), new Vector2(105, 62), actCol, 16);
        CreateTouchBtn("Touch_Use", touchRoot.transform, uiFont, "USE / DEFUSE", TouchButtonAction.Interact, new Vector2(1, 0), new Vector2(-285, 395), new Vector2(130, 62), amberCol, 15);
        CreateTouchBtn("Touch_Swap", touchRoot.transform, uiFont, "SWAP", TouchButtonAction.Swap, new Vector2(1, 0), new Vector2(-395, 295), new Vector2(96, 72), actCol, 17);
        CreateTouchBtn("Touch_Drop", touchRoot.transform, uiFont, "DROP", TouchButtonAction.Drop, new Vector2(1, 0), new Vector2(-395, 395), new Vector2(88, 62), actCol, 16);

        // Top Buy & Pause Touch Buttons
        CreateTouchBtn("Touch_Buy", touchRoot.transform, uiFont, "BUY (B)", TouchButtonAction.Buy, new Vector2(1, 1), new Vector2(-95, -90), new Vector2(115, 52), amberCol, 18);
        CreateTouchBtn("Touch_Pause", touchRoot.transform, uiFont, "PAUSE", TouchButtonAction.Pause, new Vector2(0, 1), new Vector2(290, -76), new Vector2(105, 48), actCol, 16);

        touchRoot.SetActive(false);
    }

    private static void CreateTouchBtn(string name, Transform parent, Font font, string label, TouchButtonAction action, Vector2 anchor, Vector2 pos, Vector2 size, Color bgColor, int fontSize)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.anchorMin = anchor;
        rt.anchorMax = anchor;
        rt.sizeDelta = size;
        rt.anchoredPosition = pos;
        Image img = go.AddComponent<Image>();
        img.color = bgColor;

        TouchActionButton tab = go.AddComponent<TouchActionButton>();
        tab.action = action;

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
    }

    private static void AddSceneToBuildSettings(string scenePath)
    {
        List<EditorBuildSettingsScene> scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
        bool exists = false;
        foreach (var s in scenes)
        {
            if (s.path == scenePath)
            {
                s.enabled = true;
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

    [MenuItem("CS2 Prototype/Build For Xbox One (UWP x64)")]
    public static void BuildForXboxOneUWP()
    {
        string outputDir = Path.GetFullPath("Builds/XboxOne_UWP");
        if (!Directory.Exists(outputDir)) Directory.CreateDirectory(outputDir);

        EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.WSA, BuildTarget.WSAPlayer);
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
            EditorApplication.Exit(1);
        }
    }
}
