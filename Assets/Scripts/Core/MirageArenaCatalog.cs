using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CS2Prototype.Core
{
    /// <summary>Original local arenas. Geometry is created only when first selected.</summary>
    public sealed class MirageArenaCatalog : MonoBehaviour
    {
        internal enum Arena { Astrolabio, DocaNove, Prisma, Horizonte, Torre, Expresso, Circuito, Fundicao, Mirante }
        public const int Count = 9;
        public const int BuiltInArenaCount = 9;
        private static readonly string[] Ids = { "astrolabio", "doca9", "prisma", "horizonte", "torre", "expresso", "circuito", "fundicao", "mirante" };
        private static readonly string[] ImportIds = { "astrolabio", "doca-nove", "prisma", "estacao-horizonte", "torre-solar", "expresso", "circuito", "fundicao", "mirante" };
        private static readonly string[] Titles = { "ASTROLÁBIO", "DOCA NOVE", "PRISMA", "ESTAÇÃO HORIZONTE", "TORRE SOLAR", "EXPRESSO", "CIRCUITO", "FUNDIÇÃO", "MIRANTE" };
        private static readonly string[] Details = {
            "Placas trocam os três atalhos do observatório.",
            "A maré fecha o túnel. As duas docas ficam abertas.",
            "Sincronize duas placas para girar o labirinto.",
            "A composição ferroviária alterna a cobertura no pátio.",
            "Suba ao A pelo elevador central ou pelas duas rampas.",
            "Cruze os vagões pelas portas laterais e pelas plataformas.",
            "Duas plataformas móveis cruzam o pátio central em ciclos alternados.",
            "Correias e passarelas dividem a fundição entre calor e cobertura.",
            "Mirante alto com rampas laterais e rotas seguras pelo terraço."
        };
        private static readonly string[][] AliasSets = {
            new[] { "astro", "astrolabio" },
            new[] { "doca9", "doca_nove", "doca-nove" },
            new[] { "prisma" },
            new[] { "horizonte", "estacao_horizonte", "estacao-horizonte" },
            new[] { "torre", "torre_solar", "torre-solar" },
            new[] { "expresso" },
            new[] { "circuito", "circuit" },
            new[] { "fundicao", "fundição", "foundry" },
            new[] { "mirante", "overlook" }
        };

        internal Arena Kind { get; private set; }
        private MapDefinition map;
        private Material source, floor, wall, trim, accent, second, emit, emit2, dark;
        private Material[] owned;
        private Texture2D surfacePattern;
        private Transform solids, decor, generatedRoot;
        private MirageArenaMechanism generatedMechanism;
        private bool generated;
        private readonly Queue<Decoration> pendingDecoration = new Queue<Decoration>(64);
        private int pendingSurfaceStyle = -1;

        private readonly struct Decoration
        {
            internal readonly string Name;
            internal readonly Vector3 Position, Size;
            internal readonly Material Material;
            internal Decoration(string name, Vector3 position, Vector3 size, Material material)
            {
                Name = name; Position = position; Size = size; Material = material;
            }
        }

        public static bool IsLocalArena(string mapId)
        {
            if (string.IsNullOrWhiteSpace(mapId)) return false;
            string normalized = MapDefinition.NormalizeId(mapId);
            if (normalized == MapDefinition.NormalizeId(MirageReactorMap.MapId)) return true;
            for (int i = 0; i < Ids.Length; i++)
            {
                if (normalized == MapDefinition.NormalizeId(Ids[i]) || normalized == MapDefinition.NormalizeId(ImportIds[i]))
                    return true;
                string[] aliases = AliasSets[i];
                for (int a = 0; a < aliases.Length; a++)
                    if (normalized == MapDefinition.NormalizeId(aliases[a])) return true;
            }
            return false;
        }

        public static string ResolveBuiltInId(string mapId)
        {
            if (string.IsNullOrWhiteSpace(mapId)) return string.Empty;
            string normalized = MapDefinition.NormalizeId(mapId);
            if (normalized == MapDefinition.NormalizeId(MirageReactorMap.MapId)) return MirageReactorMap.MapId;
            for (int i = 0; i < Ids.Length; i++)
            {
                if (normalized == MapDefinition.NormalizeId(Ids[i]) || normalized == MapDefinition.NormalizeId(ImportIds[i]))
                    return Ids[i];
                string[] aliases = AliasSets[i];
                for (int a = 0; a < aliases.Length; a++)
                    if (normalized == MapDefinition.NormalizeId(aliases[a])) return Ids[i];
            }
            return string.Empty;
        }
        public static MapDefinition[] Extend(MapDefinition[] original, Transform parent)
        {
            if (original == null || original.Length == 0 || original[0] == null) return original;
            Material basis = null;
            foreach (var r in original[0].GetComponentsInChildren<Renderer>(true))
            {
                if (r is MeshRenderer && r.sharedMaterial != null &&
                    (r.sharedMaterial.HasProperty("_BaseColor") || r.sharedMaterial.HasProperty("_Color")))
                {
                    basis = r.sharedMaterial;
                    break;
                }
            }

            var result = new MapDefinition[original.Length + Count];
            Array.Copy(original, result, original.Length);
            for (int i = 0; i < Count; i++)
            {
                var g = new GameObject(Titles[i]);
                g.SetActive(false);
                g.transform.SetParent(parent, false);
                // All maps use the same local origin. Only one root is active at a time.
                var arena = g.AddComponent<MirageArenaCatalog>();
                arena.Kind = (Arena)i;
                arena.source = basis;
                var def = g.AddComponent<MapDefinition>();
                arena.map = def;
                arena.Configure(def);
                result[original.Length + i] = def;
            }
            return result;
        }

        public static void EnsureBuilt(MapDefinition def)
        {
            if (def != null && def.TryGetComponent<MirageReactorMap>(out var reactor)) reactor.EnsureBuilt();
            if (def != null && def.TryGetComponent<MirageArenaCatalog>(out var arena))
                arena.Build();
        }

        internal static void TrimInactive(MapDefinition[] maps, MapDefinition current, MapDefinition previous)
        {
            // Keep the current and at most its preceding preview warm. Older
            // procedural geometry, its bitmaps and materials are not resident.
            foreach (MapDefinition def in maps)
                if (def != null && def != current && def != previous && def.TryGetComponent<MirageArenaCatalog>(out var arena))
                    arena.ReleaseBuiltGeometry();
        }

        private void Configure(MapDefinition def)
        {
            int i = (int)Kind;
            def.mapId = Ids[i];
            def.displayName = Titles[i];
            def.subtitle = Details[i];
            def.importId = ImportIds[i];
            def.aliases = AliasSets[i];
            def.author = "Mirage Team";
            def.version = "1.0.0";
            def.sourceKind = "built-in";
            def.workshopId = string.Empty;
            def.importSource = "mirage://arena/" + ImportIds[i];
            def.workshopCompatible = true;
            def.tags = BuildTags(Kind);
            Vector3 center = def.transform.position;
            def.radarBounds = new Rect(center.x - 32f, center.z - 36f, 64f, 72f);
            def.menuCamCenter = new Vector3(0, 2, 0);
            def.menuCamRadius = 41;
            def.menuCamHeight = 21;
            def.sunEuler = new Vector3(32, 130 + i * 38, 0);
            def.sunIntensity = i == 3 ? 1.15f : .85f;
            def.sunColor = new[] { C(255, 195, 133), C(170, 225, 244), C(198, 202, 255), C(255, 148, 98), C(255, 214, 160), C(255, 170, 120) }[i % 6];
            def.skyColor = new[] { C(41, 54, 90), C(45, 92, 117), C(51, 45, 90), C(124, 66, 67), C(54, 72, 92), C(92, 58, 52) }[i % 6];
            def.ambientSky = Color.Lerp(def.skyColor, C(205, 222, 251), .37f);
            def.ambientEquator = Color.Lerp(def.skyColor, C(189, 173, 176), .22f);
            def.ambientGround = C(51, 53, 65);
            def.fogColor = def.skyColor;
            def.fogDensity = i == 1 ? .011f : .006f;
        }

        private static string[] BuildTags(Arena kind)
        {
            switch (kind)
            {
                case Arena.Astrolabio: return new[] { "arena", "competitive", "mechanism", "mid" };
                case Arena.DocaNove: return new[] { "arena", "competitive", "water", "flanks" };
                case Arena.Prisma: return new[] { "arena", "competitive", "puzzle", "mid" };
                case Arena.Horizonte: return new[] { "arena", "competitive", "moving-cover", "rail" };
                case Arena.Torre: return new[] { "arena", "competitive", "vertical", "lift" };
                case Arena.Expresso: return new[] { "arena", "competitive", "lanes", "train" };
                case Arena.Circuito: return new[] { "arena", "competitive", "moving-platform", "workshop-ready" };
                case Arena.Fundicao: return new[] { "arena", "competitive", "industrial", "workshop-ready" };
                case Arena.Mirante: return new[] { "arena", "competitive", "vertical", "workshop-ready" };
                default: return new[] { "arena", "competitive" };
            }
        }

        private void Build()
        {
            if (generated) return;
            generated = true;
            Transform root = generatedRoot = Marker("Geometria da arena", Vector3.zero, transform);
            solids = Marker("Arquitetura", Vector3.zero, root);
            decor = Marker("Detalhes sem colisão", Vector3.zero, root);

            int i = (int)Kind;
            Color main = new[] { C(164,107,78), C(44,108,118), C(108,99,159), C(133,82,78) }[i % 4];
            Color light = new[] { C(255,183,98), C(73,241,208), C(127,205,255), C(255,172,64) }[i % 4];
            Color alt = new[] { C(83,171,244), C(235,189,112), C(255,123,203), C(94,213,237) }[i % 4];
            floor = Mat("Basalto", Color.Lerp(main, C(34,40,55), .72f));
            wall = Mat("Estrutura", main);
            trim = Mat("Revestimento", Color.Lerp(main, C(42,48,60), .35f));
            accent = Mat("A / principal", light, .1f);
            second = Mat("B / secundário", alt, .1f);
            emit = Mat("Sinalização A", light, .72f);
            emit2 = Mat("Sinalização B", alt, .72f);
            dark = Mat("Painel escuro", C(28,34,48));
            owned = new[] { floor, wall, trim, accent, second, emit, emit2, dark };
            pendingSurfaceStyle = i;

            Box("Fundação", new Vector3(0,-.55f,0), new Vector3(64,1,72), floor);
            for (int x=-3; x<=3; x++)
            {
                // Insets are recessed below the standing surface; markings don't snag movement.
                Cosmetic("Junta longitudinal", new Vector3(x*8, -.047f, 0), new Vector3(.05f,.018f,63), trim);
            }
            for (int side=-1; side<=1; side+=2)
            {
                Box("Perímetro lateral", new Vector3(side*31,2,0), new Vector3(1.2f,4.25f,71), wall);
                Box("Perímetro de fundo", new Vector3(0,2,side*35), new Vector3(62,4.25f,1.2f), trim);
                for (int z=-30; z<=30; z+=10)
                {
                    float offset = Kind == Arena.Horizonte ? 2.4f : 1.25f;
                    Box("Pilar externo", new Vector3(side*29.9f,offset,z), new Vector3(1.03f,offset*2,1.3f), trim);
                    Cosmetic("Luz de pilar", new Vector3(side*29.29f,1.7f,z), new Vector3(.06f,.19f,.56f), side < 0 ? emit2 : emit);
                }
                // Permanent exterior routes. The headline mechanic never seals either flank.
                for (int z=-18; z<=18; z+=12)
                    Crate("Abrigo lateral", new Vector3(side*(24f + (z%12 == 0 ? .8f : -.4f)),0,z), new Vector3(2.2f,1.65f,2.4f));
                Box("Parede de spawn", new Vector3(side*8,1.75f,side*26), new Vector3(1.3f,3.6f,11), wall);
            }

            map.ctSpawnPoint = Marker("CT", new Vector3(0,.15f,-30), root);
            map.tSpawnPoint = Marker("T", new Vector3(0,.15f,30), root,180);
            map.ctBotSpawnPoints = SpawnCluster(-1);
            map.tBotSpawnPoints = SpawnCluster(1);
            Vector3[] siteA = {new Vector3(19,.15f,-13), new Vector3(21,.15f,15), new Vector3(17,.15f,12),new Vector3(18,.15f,-17), new Vector3(12,4.15f,0), new Vector3(15,.15f,-10)};
            Vector3[] siteB = {new Vector3(-19,.15f,13), new Vector3(-21,.15f,-15), new Vector3(-17,.15f,-12),new Vector3(-18,.15f,17), new Vector3(-15,.15f,0), new Vector3(-15,.15f,10)};
            map.bombSiteA = Site("A", siteA[i], true);
            map.bombSiteB = Site("B", siteB[i], false);
            BuildWaypoints(root);
            BuildOpeningCover();
            Sign("CT   /   A →", new Vector3(0,2.5f,-33.8f), 180, C(110,201,255));
            Sign("← B   /   T", new Vector3(0,2.5f,33.8f), 0, C(255,182,104));
            Sign(map.displayName, new Vector3(0,3.23f,-33.8f),180,Color.white,.105f);
            Sign(map.displayName, new Vector3(0,3.23f,33.8f),0,Color.white,.105f);

            var mechanism = generatedMechanism = gameObject.AddComponent<MirageArenaMechanism>();
            mechanism.Owner = this;
            switch (Kind)
            {
                case Arena.Astrolabio: BuildAstrolabio(mechanism); break;
                case Arena.DocaNove: BuildDoca(mechanism); break;
                case Arena.Prisma: BuildPrisma(mechanism); break;
                case Arena.Horizonte: BuildHorizonte(mechanism); break;
                case Arena.Torre: BuildTower(mechanism); break;
                case Arena.Expresso: BuildExpress(); break;
                case Arena.Circuito: BuildCircuito(mechanism); break;
                case Arena.Fundicao: BuildFundicao(mechanism); break;
                case Arena.Mirante: BuildMirante(mechanism); break;
            }
        }

        // Stagger the first protected stop on the long flanks. It doesn't touch
        // the spawn exits, the gate volumes, or the two outer through routes.
        private void BuildOpeningCover()
        {
            float x = Kind is Arena.Astrolabio or Arena.Prisma ? 22.5f : 20.5f;
            float z = Kind is Arena.DocaNove or Arena.Horizonte ? 25.5f : 23.5f;
            Vector3 size = Kind is Arena.Horizonte or Arena.Prisma
                ? new Vector3(2.3f, 1.45f, 2.6f) : new Vector3(2.6f, 1.62f, 2.25f);
            for (int sign = -1; sign <= 1; sign += 2)
            {
                Crate("Cobertura de abertura no flanco CT", new Vector3(sign * x, 0, -z), size);
                Crate("Cobertura de abertura no flanco T", new Vector3(sign * (x + 1), 0, z), size);
            }
        }

        private Transform[] SpawnCluster(int side)
        {
            var result = new Transform[5];
            for (int n=0;n<5;n++)
            {
                float x = (n-2) * 1.8f;
                result[n] = Marker("Bot " + n, new Vector3(x,.15f,side * (32f - .35f * Mathf.Abs(n - 2))), generatedRoot, side > 0 ? 180 : 0);
            }
            return result;
        }

        private Transform Site(string id, Vector3 p, bool warm)
        {
            float level = p.y - .15f;
            Material marker = warm ? accent : second;
            for (int side=-1;side<=1;side+=2)
            {
                Cosmetic("Limite de " + id, new Vector3(p.x+side*3.3f,level + (level > 0 ? .015f : -.035f),p.z), new Vector3(.13f,.023f,6.6f), marker);
                Cosmetic("Limite de " + id, new Vector3(p.x,level + (level > 0 ? .015f : -.035f),p.z+side*3.3f), new Vector3(6.6f,.023f,.13f), marker);
            }
            Crate("Abrigo do objetivo", new Vector3(p.x+(warm ? 2.6f : -2.6f),level,p.z+(warm ? -2.3f : 2.3f)), new Vector3(1.8f,1.9f,1.7f));
            Sign(id, new Vector3(p.x,level+3.5f,p.z), warm ? 180 : 0, warm ? C(255,187,108) : C(139,224,255), .22f);
            return Marker("Objetivo " + id,p,generatedRoot);
        }

        private void BuildWaypoints(Transform root)
        {
            var points = new[] {
                new Vector2(0,-28), new Vector2(13,-23), new Vector2(22,-21),
                new Vector2(19,-13), new Vector2(26,-6), new Vector2(27,6),
                new Vector2(20,18), new Vector2(12,24), new Vector2(0,28),
                new Vector2(-13,23), new Vector2(-22,21), new Vector2(-19,13),
                new Vector2(-26,6), new Vector2(-27,-6), new Vector2(-20,-18),
                new Vector2(-12,-24), new Vector2(-12,0), new Vector2(12,0),
                new Vector2(0,-18), new Vector2(0,18)
            };
            map.waypoints = new Transform[points.Length + 2];
            for (int i=0;i<points.Length;i++)
                map.waypoints[i] = Marker("Rota " + (i+1), new Vector3(points[i].x,.13f,points[i].y),root);
            map.waypoints[points.Length] = map.bombSiteA;
            map.waypoints[points.Length+1] = map.bombSiteB;
        }

        private void Route(Vector3 point)
        {
            int index = map.waypoints.Length;
            Array.Resize(ref map.waypoints, index + 1);
            map.waypoints[index] = Marker("Rota " + index, point, generatedRoot);
        }

        private void BuildCircuito(MirageArenaMechanism m)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                Box("Pilar de circuito", new Vector3(side * 10, 2.1f, side * 8), new Vector3(1.8f, 4.2f, 1.8f), wall);
                Box("Bancada de controle", new Vector3(side * 6, .75f, -side * 14), new Vector3(3.2f, 1.5f, 1.8f), trim);
                Cosmetic("Faixa de pista", new Vector3(0, -.045f, side * 18), new Vector3(18f, .02f, .35f), side < 0 ? emit2 : emit);
                Crate("Caixa de serviço", new Vector3(side * 18, 0, side * 4), new Vector3(2.2f, 1.6f, 2.2f));
                Sign(side < 0 ? "PÁTIO A" : "PÁTIO B", new Vector3(side * 18, 2.7f, side * 2), side < 0 ? 90 : -90, Color.white, .07f);
            }
            for (int i = -2; i <= 2; i++)
            {
                Box("Barreira central", new Vector3(i * 4.5f, 1.1f, 0), new Vector3(2.2f, 2.2f, 1.1f), i % 2 == 0 ? wall : trim);
            }
            m.Gates = new[] { Gate(-11, 0, 4.2f), Gate(11, 0, 4.2f) };
            m.Pads = new[] { Pad(-4, -16, emit), Pad(4, 16, emit2) };
            m.Caption = Sign("CIRCUITO   /   PLACAS ALTERNAM AS PASSAGENS", new Vector3(0, 3.5f, -5), 180, C(255, 214, 147), .07f);
            Sign("PLACA ÂMBAR", new Vector3(-4, 1.1f, -17.5f), 180, C(255, 214, 147), .055f);
            Sign("PLACA AZUL", new Vector3(4, 1.1f, 17.5f), 0, C(141, 211, 255), .055f);
            Route(new Vector3(-18, .1f, 0)); Route(new Vector3(18, .1f, 0));
            Route(new Vector3(0, .1f, -8)); Route(new Vector3(0, .1f, 8));
        }

        private void BuildFundicao(MirageArenaMechanism m)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                Box("Parede de fundição", new Vector3(side * 14, 2f, 0), new Vector3(1.4f, 4f, 18f), wall);
                Box("Passarela", new Vector3(side * 20, 1.1f, side * 10), new Vector3(6f, .25f, 8f), trim);
                Box("Guarda da passarela", new Vector3(side * 23.1f, 1.7f, side * 10), new Vector3(.25f, 1.1f, 8f), dark);
                Cosmetic("Tubo quente", new Vector3(side * 9, 2.6f, side * 12), new Vector3(8f, .35f, .35f), side < 0 ? emit2 : emit);
                Crate("Lingoteira", new Vector3(side * 17, 0, -side * 18), new Vector3(2.8f, 1.8f, 2.2f));
            }
            Box("Plataforma central", new Vector3(0, .35f, 0), new Vector3(8f, .7f, 8f), trim);
            Box("Núcleo da fornalha", new Vector3(0, 1.5f, 0), new Vector3(2.8f, 3f, 2.8f), dark);
            Cosmetic("Brasa", new Vector3(0, .72f, 0), new Vector3(2.2f, .05f, 2.2f), emit);
            m.Gates = new[] { Gate(0, -10, 5.6f), Gate(0, 10, 5.6f) };
            m.Pads = new[] { Pad(-6, -18, emit), Pad(6, 18, emit2) };
            m.Caption = Sign("FUNDIÇÃO   /   CONTROLE AS PORTAS TÉRMICAS", new Vector3(0, 3.6f, -6), 180, C(255, 180, 120), .07f);
            Route(new Vector3(-20, .1f, 0)); Route(new Vector3(20, .1f, 0));
            Route(new Vector3(0, .1f, -18)); Route(new Vector3(0, .1f, 18));
        }

        private void BuildMirante(MirageArenaMechanism m)
        {
            map.radarDeckHeight = 4f;
            Box("Terraço mirante", new Vector3(0, 3.75f, 0), new Vector3(12f, .5f, 14f), wall);
            Box("Parede do mirante", new Vector3(0, 4.75f, -6.5f), new Vector3(12f, 1.5f, .8f), trim);
            for (int side = -1; side <= 1; side += 2)
            {
                var ramp = Box("Rampa do mirante", new Vector3(side * 10, 1.85f, side * 10), new Vector3(4.6f, .4f, 12.8f), trim);
                ramp.localRotation = Quaternion.Euler(side * 18.435f, side > 0 ? 90 : -90, 0);
                Box("Torre de apoio", new Vector3(side * 10, 1.9f, 0), new Vector3(2.2f, 3.8f, 2.2f), dark);
                Box("Cabine", new Vector3(side * 18, 1.2f, -side * 12), new Vector3(4.8f, 2.4f, 3.2f), wall);
                Cosmetic("Janela de cabine", new Vector3(side * 18, 1.6f, -side * 10.35f), new Vector3(3.6f, .8f, .1f), emit2);
                Crate("Suprimentos", new Vector3(side * 5, 0, side * 20), new Vector3(2.1f, 1.6f, 2.1f));
                Route(new Vector3(side * 10, .1f, side * 20));
                Route(new Vector3(side * 10, 2.1f, side * 10));
                Route(new Vector3(side * 4, 4.1f, side * 4));
            }
            m.Lift = Box("Elevador de serviço", new Vector3(0, -2.25f, 12), new Vector3(3.6f, 4.5f, 3.6f), accent);
            m.Pads = new[] { Pad(0, 16, second), Plate("Chamar no terraço", new Vector3(0, 4.02f, 4.5f), new Vector3(2.6f, .04f, 2.6f), second) };
            m.Caption = Sign("MIRANTE   /   CHAME O ELEVADOR OU USE AS RAMPAS", new Vector3(0, 5.8f, -2), 180, C(180, 225, 255), .065f);
        }

        private void BuildTower(MirageArenaMechanism mechanism)
        {
            map.radarDeckHeight = 4;
            Box("Terraço solar", new Vector3(12,3.75f,0), new Vector3(16,.5f,16), wall);
            mechanism.Lift = Box("Elevador", new Vector3(2,-2.25f,0), new Vector3(3.96f,4.5f,4), accent);
            mechanism.Pads = new[] { Pad(-1.6f,0,second),
                Plate("Chamar no terraço", new Vector3(5.6f,4.02f,0),new Vector3(2.6f,.04f,2.6f),second) };
            for (int side = -1; side <= 1; side += 2)
            {
                var ramp = Box("Rampa", new Vector3(12,1.8f,14*side), new Vector3(5,.4f,12.65f), trim);
                ramp.localRotation = Quaternion.Euler(side * 18.435f,0,0);
                Box("Suporte", new Vector3(18,1.75f,6*side), new Vector3(2,3.5f,2), dark);
                Box("Cobertura superior", new Vector3(8,4.8f,5*side), new Vector3(3,1.6f,1), trim);
                Box("Painel solar", new Vector3(-10,1.55f,10*side),new Vector3(8,3.2f,1),wall);
                Crate("Bateria", new Vector3(-4,0,18*side),new Vector3(5,2,2));
                Sign("A  /  RAMPA",new Vector3(12,3,19*side),side > 0 ? 180 : 0,Color.white);
                Sign("PISO AZUL CHAMA  /  EMBARQUE NO LARANJA",new Vector3(2,5.8f,2.2f*side),
                    side > 0 ? 0 : 180, Color.white,.055f);
                Route(new Vector3(12,.1f,20*side));
                Route(new Vector3(12,2.1f,14*side));
                Route(new Vector3(12,4.1f,8*side));
                Route(new Vector3(-18,.1f,10*side));
            }
        }

        private void BuildExpress()
        {
            for (int line = -1; line <= 1; line++)
            {
                float x = line * 8;
                for (int car = -1; car <= 1; car++)
                {
                    float z = car * 13;
                    Material paint = line == 0 ? accent : second;
                    Box("Piso do vagão", new Vector3(x,0,z),new Vector3(4,.16f,11),trim);
                    Box("Teto curvo", new Vector3(x,3.1f,z),new Vector3(4.2f,.25f,11),dark);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        Cosmetic("Trilho",new Vector3(x+side*1.2f,-.04f,z),new Vector3(.14f,.03f,13),dark);
                        for (int end = -1; end <= 1; end += 2)
                        {
                            Vector3 panel = new Vector3(x+side*1.92f,1.5f,z+end*3.4f);
                            Box("Porta lateral aberta",panel,new Vector3(.18f,3,4.2f),paint);
                            Cosmetic("Vidro fumê",panel+Vector3.up*.4f,new Vector3(.21f,.8f,3.6f),dark);
                            Box("Banco",new Vector3(x+side*1.45f,.38f,z+end*3.5f),new Vector3(.72f,.6f,3),trim);
                        }
                        Sign("V" + (5 + line*3 + car), new Vector3(x,2.57f,z+side*5.55f),
                            side > 0 ? 180 : 0,Color.white);
                    }
                    Route(new Vector3(x,.18f,z));
                    if (line < 1) Route(new Vector3(x+4,.12f,z));
                }
                Crate("Bagagem",new Vector3(x,0,line == 0 ? 3 : -3),new Vector3(1.3f,1.6f,1));
            }
        }

        private void BuildAstrolabio(MirageArenaMechanism m)
        {
            for (int s=-1;s<=1;s+=2)
            {
                for (int a=-2;a<=2;a++)
                {
                    if (a == 0) continue;
                    float z = a*7f;
                    Box("Muralha de arenito", new Vector3(s*8,2.25f,z), new Vector3(1.5f,4.6f,4), wall);
                    Cosmetic("Friso de cobre", new Vector3(s*8,3.4f,z), new Vector3(1.64f,.14f,4.15f), trim);
                }
                for (int n=0;n<4;n++)
                {
                    var p = new Vector3(s*(13+n*3), 5.3f, s*6);
                    Plate("Anel do observatório", p,new Vector3(1.4f,.25f,5), n%2==0 ? emit : emit2).rotation = Quaternion.Euler(0,n*23,0);
                }
                Box("Pilar da luneta",new Vector3(s*15,2.45f,s*6),new Vector3(1.4f,5,1.4f),trim);
            }
            for (int j=-3;j<=3;j+=2)
                Box("Pilastro de obturador",new Vector3(j*3,1.8f,2),new Vector3(2.8f,3.65f,.72f),wall);
            m.Gates = new[] { Gate(-6,2), Gate(0,2), Gate(6,2) };
            m.Pads = new[] { Pad(-4,-10,emit), Pad(4,10,emit2) };
            m.Caption = Sign("ASTROLÁBIO   /   PLACAS DE FASE", new Vector3(0,4,-4),180,C(255,214,147));
            Sign("PLACA ÂMBAR   /   ABRE O EIXO CENTRAL", new Vector3(-4,1.2f,-12),180,C(255,214,147),.055f);
            Sign("PLACA AZUL   /   ABRE AS ROTAS LATERAIS", new Vector3(4,1.2f,12),0,C(141,211,255),.055f);
        }

        private void BuildDoca(MirageArenaMechanism m)
        {
            for(int side=-1;side<=1;side+=2)
            {
                Box("Doca de concreto",new Vector3(side*15,.25f,0),new Vector3(4,.54f,25),trim);
                for(int n=0;n<5;n++)
                {
                    Box("Coluna de mangueira",new Vector3(side*10,1.25f,-10+n*5),new Vector3(.72f,2.6f,.72f),wall);
                    Cosmetic("Faixa refletiva",new Vector3(side*10,1.58f,-10+n*5),new Vector3(.74f,.16f,.74f),n%2==0?emit:emit2);
                }
                Crate("Contêiner marítimo",new Vector3(side*18,0,side*6),new Vector3(4.4f,3,7));
            }
            Box("Parede esquerda do canal",new Vector3(-4,1.45f,0),new Vector3(1.4f,3,15),wall);
            Box("Parede direita do canal",new Vector3(4,1.45f,0),new Vector3(1.4f,3,15),wall);
            m.Gates = new[] { Gate(0,-9,5.2f), Gate(0,9,5.2f) };
            m.Water = Plate("Nível de maré", new Vector3(0,-.22f,0),new Vector3(6.4f,.03f,16),emit2);
            m.Caption = Sign("TÚNEL DE MARÉ   /   ROTAS SECAS NAS LATERAIS",new Vector3(0,3.4f,-8.5f),180,C(138,247,224),.07f);
        }

        private void BuildPrisma(MirageArenaMechanism m)
        {
            for(int side=-1;side<=1;side+=2)
                for(int n=0;n<4;n++)
                {
                    float z = -12+n*8;
                    var column = Box("Pilar prismático", new Vector3(side*(11+n%2),2.3f,z), new Vector3(2.3f,4.7f,2.3f),wall);
                    column.rotation = Quaternion.Euler(0,45,0);
                    var top = Plate("Difusor",column.position+Vector3.up*2.42f,new Vector3(2.44f,.19f,2.44f),n%2==0?emit:emit2);
                    top.rotation = column.rotation;
                }
            for (int s=-1;s<=1;s+=2)
            {
                Box("Divisória prismática",new Vector3(0,1.65f,s*4),new Vector3(6.65f,3.35f,.84f),trim);
                for(int x=-1;x<=1;x+=2)
                    Box("Divisória externa",new Vector3(x*9,1.65f,s*4),new Vector3(4.65f,3.35f,.84f),wall);
            }
            m.Gates = new[] { Gate(-5,-4), Gate(5,-4), Gate(-5,4), Gate(5,4) };
            m.Pads = new[] { Pad(-4,-13,emit), Pad(4,13,emit2) };
            m.Caption = Sign("PRISMA   /   ACIONE AS DUAS PLACAS",new Vector3(0,3.35f,-4),180,C(223,203,255),.08f);
            Sign("ATIVAÇÃO 1   /   A OUTRA EM 12 SEGUNDOS",new Vector3(-4,1.1f,-14.8f),180,C(158,225,255),.055f);
            Sign("ATIVAÇÃO 2   /   A OUTRA EM 12 SEGUNDOS",new Vector3(4,1.1f,14.8f),0,C(255,166,223),.055f);
        }

        private void BuildHorizonte(MirageArenaMechanism m)
        {
            for(int s=-1;s<=1;s+=2)
            {
                Cosmetic("Trilho",new Vector3(0,-.032f,s*1.2f),new Vector3(43,.028f,.11f),accent);
                for(int x=-20;x<=20;x+=2)
                    Cosmetic("Travessa do trilho",new Vector3(x,-.029f,0),new Vector3(.27f,.03f,3.15f),dark);
                Box("Plataforma da estação",new Vector3(s*14,.23f,s*12),new Vector3(13,.55f,4),trim);
                Cosmetic("Faixa amarela de plataforma",new Vector3(s*14,.514f,s*11),new Vector3(12,.02f,.13f),accent);
                for(int n=0;n<4;n++)
                {
                    Box("Pilar da estação",new Vector3(s*(8+n*3),2.5f,s*13),new Vector3(.44f,5,.58f),wall);
                    Cosmetic("Teto de metal",new Vector3(s*(8+n*3),5.07f,s*13),new Vector3(2.9f,.18f,3),trim);
                }
            }
            var train = Box("Vagão / cobertura móvel",new Vector3(-16,1.3f,0),new Vector3(7,2.7f,2.38f),wall);
            var rb = train.gameObject.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            for(int s=-1;s<=1;s+=2)
            {
                var strip = Plate("Faixa / vagão",Vector3.zero,new Vector3(6.9f,.16f,.025f),emit);
                strip.SetParent(train,true);
                strip.localPosition = new Vector3(0,.29f,s*.51f);
                strip.localScale = new Vector3(.985f,.052f,.015f);
            }
            m.Wagon = rb;
            m.Caption = Sign("HORIZONTE   /   AGUARDE O VAGÃO",new Vector3(0,3.25f,-6),180,C(250,207,158),.08f);
        }

        private Transform Gate(float x,float z,float width=3.25f)
        {
            var gate=Box("Obturador",new Vector3(x,1.44f,z),new Vector3(width,3,.58f),dark);
            var strip=Plate("Faixa luminosa",Vector3.zero,new Vector3(1,.2f,.02f),emit);
            strip.SetParent(gate,false);
            strip.localPosition=new Vector3(0,.2f,-.51f);
            strip.localScale=new Vector3(.96f,.075f,.02f);
            return gate;
        }

        private Transform Pad(float x,float z,Material tint)
        {
            return Plate("Placa de controle",new Vector3(x,-.012f,z),new Vector3(2.6f,.065f,2.6f),tint);
        }

        private void Crate(string name,Vector3 root,Vector3 size)
        {
            Box(name,root+Vector3.up*(size.y*.5f),size,trim);
            for(int k=-1;k<=1;k+=2)
                Cosmetic("Cinta",root + new Vector3(size.x*.26f*k,size.y*.52f,0),new Vector3(.085f,size.y*1.02f,size.z+.03f),dark);
            Cosmetic("Tampa",root+Vector3.up*(size.y+.052f),new Vector3(size.x+.08f,.097f,size.z+.08f),wall);
        }

        private void CreateSurfaceVariation(int style)
        {
            // A small original texture per arena keeps silhouettes readable without heavy assets.
            const int size = 64;
            surfacePattern = new Texture2D(size,size,TextureFormat.RGBA32,true) {
                name="Arena surface detail", wrapMode=TextureWrapMode.Repeat, filterMode=FilterMode.Trilinear
            };
            var pixels = new Color32[size*size];
            for (int y=0;y<size;y++)
                for (int x=0;x<size;x++)
                {
                    float fine = Mathf.PerlinNoise(x*.39f+style*11f,y*.39f);
                    float coarse = Mathf.PerlinNoise(x*.087f+style*5f,y*.081f+6f);
                    int join = style == 0 ? (y%16==0||((x+(y/16%2)*16)%32==0)?25:0)
                        : style == 1 ? (x%8==0?13:0)
                        : style == 2 ? ((x+y)%32<2?18:0)
                        : (y%16==0?20:0);
                    byte shade = (byte)Mathf.Clamp(Mathf.RoundToInt(225f+fine*19f+coarse*16f-join),0,255);
                    pixels[y*size+x]=new Color32(shade,shade,shade,255);
                }
            surfacePattern.SetPixels32(pixels);
            surfacePattern.Apply(true,true);
            foreach (Material mat in new[]{ floor,wall,trim })
            {
                string prop = mat.HasProperty("_BaseMap") ? "_BaseMap" : "_MainTex";
                if (!mat.HasProperty(prop)) continue;
                mat.SetTexture(prop,surfacePattern);
                mat.SetTextureScale(prop, mat == floor ? new Vector2(18,18) : new Vector2(3,2));
            }
        }

        private Material Mat(string label, Color tint, float glow=0)
        {
            var mat = source != null ? new Material(source.shader) : new Material(Shader.Find("Standard") ?? Shader.Find("Universal Render Pipeline/Lit"));
            mat.name = "Mirage Arena: " + label;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor",tint);
            else if (mat.HasProperty("_Color")) mat.SetColor("_Color",tint);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", .27f);
            if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", .27f);
            if (glow > 0 && mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor",tint*glow);
            }
            mat.enableInstancing = true;
            return mat;
        }

        private Transform Box(string label,Vector3 p,Vector3 size,Material mat,bool collision=true)
        {
            GameObject g=GameObject.CreatePrimitive(PrimitiveType.Cube);
            g.name=label;
            g.transform.SetParent(collision?solids:decor,false);
            g.transform.localPosition=p;
            g.transform.localScale=size;
            var r=g.GetComponent<Renderer>();
            r.sharedMaterial=mat;
            if (!collision)
            {
                r.shadowCastingMode=ShadowCastingMode.Off;
                g.GetComponent<Collider>().enabled=false;
            }
            return g.transform;
        }

        // Keep collision, spawn markers and moving mechanism parts immediate;
        // stage only trim that never participates in rules or physics.
        private void Cosmetic(string name, Vector3 position, Vector3 size, Material mat) =>
            pendingDecoration.Enqueue(new Decoration(name, position, size, mat));

        private void Update()
        {
            if (!generated) return;
            if (pendingSurfaceStyle >= 0)
            {
                int style = pendingSurfaceStyle;
                pendingSurfaceStyle = -1;
                CreateSurfaceVariation(style);
                return; // texture upload and geometry creation use different frames
            }
            for (int i = 0; i < 10 && pendingDecoration.Count > 0; i++)
            {
                Decoration part = pendingDecoration.Dequeue();
                Plate(part.Name, part.Position, part.Size, part.Material);
            }
        }

        private Transform Plate(string label,Vector3 p,Vector3 size,Material mat) => Box(label,p,size,mat,false);

        private TextMesh Sign(string text,Vector3 p,float yaw,Color color,float scale=.088f)
        {
            var node=Marker("Placa: " + text,p,decor,yaw);
            var mesh=node.gameObject.AddComponent<TextMesh>();
            mesh.richText=false; mesh.text=text; mesh.color=color; mesh.characterSize=scale; mesh.fontSize=39;
            mesh.anchor=TextAnchor.MiddleCenter; mesh.alignment=TextAlignment.Center;
            return mesh;
        }

        private static Transform Marker(string label,Vector3 p,Transform parent,float yaw=0)
        {
            Transform t=new GameObject(label).transform;
            t.SetParent(parent,false);
            t.localPosition=p;
            t.localRotation=Quaternion.Euler(0,yaw,0);
            return t;
        }

        internal static Color C(int r,int g,int b) => new Color32((byte)r,(byte)g,(byte)b,255);

        private void OnDestroy()
        {
            ReleaseMaterials();
        }

        private void ReleaseBuiltGeometry()
        {
            if (!generated) return;
            generated = false;
            pendingDecoration.Clear();
            pendingSurfaceStyle = -1;
            if (generatedRoot != null)
            {
                generatedRoot.gameObject.SetActive(false);
                Destroy(generatedRoot.gameObject);
            }
            if (generatedMechanism != null)
            {
                generatedMechanism.enabled = false;
                Destroy(generatedMechanism);
            }
            generatedRoot = solids = decor = null;
            generatedMechanism = null;
            map.ctSpawnPoint = map.tSpawnPoint = map.bombSiteA = map.bombSiteB = null;
            map.ctBotSpawnPoints = map.tBotSpawnPoints = map.waypoints = null;
            ReleaseMaterials();
        }

        private void ReleaseMaterials()
        {
            if (surfacePattern != null) Destroy(surfacePattern);
            surfacePattern = null;
            if (owned == null) return;
            foreach (Material mat in owned)
            {
                if (mat == null) continue;
                if (Application.isPlaying) Destroy(mat);
                else DestroyImmediate(mat);
            }
            owned = null;
            floor = wall = trim = accent = second = emit = emit2 = dark = null;
        }
    }
}
