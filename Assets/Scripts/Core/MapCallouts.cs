using System;
using System.Collections.Generic;
using UnityEngine;

namespace CS2Prototype.Core
{
    public sealed class MapCalloutRegion
    {
        public string Name { get; }
        public Bounds LocalBounds { get; }
        public Vector3 LabelPosition { get; }
        public int Priority { get; }
        internal MapCalloutRegion(string name, float x, float z, float width, float depth,
            float low, float high, int priority = 10, float? labelY = null)
        {
            Name = name; Priority = priority;
            LocalBounds = new Bounds(new Vector3(x, (low + high) * .5f, z), new Vector3(width, high - low, depth));
            LabelPosition = new Vector3(x, labelY ?? (low + .2f), z);
        }
        public bool Contains(Vector3 local) => MapCallouts.Finite(local) && LocalBounds.Contains(local);
    }

    /// <summary>Authored against AutoSceneBuilder, MirageArenaCatalog and MirageReactorMap, not CS overviews.
    /// No nearest-region guessing and no actor/enemy queries. Regions stay valid when geometry is rebuilt.</summary>
    public static class MapCallouts
    {
        private static readonly Dictionary<string, IReadOnlyList<MapCalloutRegion>> Catalog = Build();
        private static readonly Dictionary<string, MapDefinition> Maps = new Dictionary<string, MapDefinition>(StringComparer.Ordinal);
        private static readonly IReadOnlyList<MapCalloutRegion> Empty = Array.AsReadOnly(Array.Empty<MapCalloutRegion>());

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetBindings() => Maps.Clear();

        public static void RegisterMap(MapDefinition map)
        {
            if (map == null || string.IsNullOrEmpty(map.mapId)) return;
            Maps[map.mapId] = map;
            string canonical = MapDefinition.NormalizeId(map.mapId);
            if (!string.IsNullOrEmpty(canonical)) Maps[canonical] = map;
            string importId = MapDefinition.NormalizeId(map.importId);
            if (!string.IsNullOrEmpty(importId)) Maps[importId] = map;
            if (map.aliases != null)
            {
                for (int i = 0; i < map.aliases.Length; i++)
                {
                    string alias = MapDefinition.NormalizeId(map.aliases[i]);
                    if (!string.IsNullOrEmpty(alias)) Maps[alias] = map;
                }
            }
        }

        /// <summary>World-position API for radar/ping callers. HUD registers the active map.
        /// If no map is bound, coordinates are NOT assumed to be local: returns the explicit fallback.</summary>
        public static string Resolve(string mapId, Vector3 worldPosition)
        {
            if (mapId != null && Finite(worldPosition))
            {
                if (TryGetRegisteredMap(mapId, out var map))
                    return ResolveLocal(map.mapId, map.transform.InverseTransformPoint(worldPosition));
                // A map id alone is not enough to convert an arbitrary world coordinate to
                // authored local space. Do not silently assume an origin or reveal a guessed label.
            }
            return Fallback(mapId);
        }

        private static bool TryGetRegisteredMap(string mapId, out MapDefinition map)
        {
            if (Maps.TryGetValue(mapId, out map) && map != null) return true;
            string normalized = MapDefinition.NormalizeId(mapId);
            if (!string.IsNullOrEmpty(normalized) && Maps.TryGetValue(normalized, out map) && map != null) return true;
            map = null;
            return false;
        }

        public static string Resolve(MapDefinition map, Vector3 worldPosition)
        {
            if (map == null) return Fallback(null);
            RegisterMap(map);
            return Finite(worldPosition) ? ResolveLocal(map.mapId, map.transform.InverseTransformPoint(worldPosition)) : Fallback(map.mapId);
        }

        public static string ResolveLocal(string mapId, Vector3 localPosition)
        {
            MapCalloutRegion best = null;
            foreach (var region in Regions(mapId))
            {
                if (!region.Contains(localPosition)) continue;
                if (best == null || region.Priority > best.Priority ||
                    (region.Priority == best.Priority && Volume(region.LocalBounds) < Volume(best.LocalBounds))) best = region;
            }
            return best != null ? best.Name : Fallback(mapId);
        }

        public static IReadOnlyList<MapCalloutRegion> Regions(string mapId)
        {
            if (string.IsNullOrEmpty(mapId)) return Empty;
            if (Catalog.TryGetValue(mapId, out var regions)) return regions;
            string normalized = MapDefinition.NormalizeId(mapId);
            if (Catalog.TryGetValue(normalized, out regions)) return regions;
            switch (normalized)
            {
                case "doca-nove": return Catalog.TryGetValue("doca9", out regions) ? regions : Empty;
                case "estacao-horizonte": return Catalog.TryGetValue("horizonte", out regions) ? regions : Empty;
                case "torre-solar": return Catalog.TryGetValue("torre", out regions) ? regions : Empty;
                default: return Empty;
            }
        }
        public static string Fallback(string mapId) => MapName(mapId) + " · sem callout";
        public static string MapName(string id) => MapDefinition.NormalizeId(id) switch
        {
            "mirage" => "Mirage", "vertigo" => "Vertigo", "cache" => "Cache", "training" => "Treino",
            "reactor" => "Reator", "astrolabio" => "Astrolábio", "doca9" => "Doca Nove", "doca-nove" => "Doca Nove",
            "torre" => "Torre Solar", "torre-solar" => "Torre Solar", "expresso" => "Expresso",
            "prisma" => "Prisma", "horizonte" => "Estação Horizonte", "estacao-horizonte" => "Estação Horizonte",
            "circuito" => "Circuito", "fundicao" => "Fundição", "mirante" => "Mirante",
            _ => "Mapa"
        };
        public static Rect LocalRadarBounds(string id)
        {
            switch (MapDefinition.NormalizeId(id))
            {
                case "reactor": return new Rect(-34, -38, 68, 76);
                case "training": return new Rect(-28, -22, 56, 56);
                case "astrolabio":
                case "doca9":
                case "doca-nove":
                case "prisma":
                case "horizonte":
                case "estacao-horizonte":
                case "torre":
                case "torre-solar":
                case "expresso":
                case "circuito":
                case "fundicao":
                case "mirante":
                    return new Rect(-32, -36, 64, 72);
                default:
                    return new Rect(-42, -40, 84, 80);
            }
        }
        public static bool Finite(Vector3 p) => CrosshairProfile.IsFinite(p.x) && CrosshairProfile.IsFinite(p.y) && CrosshairProfile.IsFinite(p.z);
        public static int FloorForLocal(string mapId, Vector3 feet)
        {
            string id = MapDefinition.NormalizeId(mapId);
            if (id == "torre" || id == "torre-solar" || id == "mirante")
                return feet.y > 2.55f ? 1 : 0;
            if (id == "reactor")
                return feet.y < 2.5f ? -1 : feet.y >= 7.5f ? 1 : 0;
            return feet.y > 1.55f ? 1 : feet.y < -1.55f ? -1 : 0;
        }
        private static float Volume(Bounds b) => b.size.x * b.size.y * b.size.z;

        private static Dictionary<string, IReadOnlyList<MapCalloutRegion>> Build()
        {
            var result = new Dictionary<string, IReadOnlyList<MapCalloutRegion>>(StringComparer.Ordinal);
            void Add(string id, params MapCalloutRegion[] regions)
            {
                Array.Sort(regions, (a, b) => b.Priority != a.Priority ? b.Priority.CompareTo(a.Priority) :
                    string.Compare(a.Name, b.Name, StringComparison.Ordinal));
                result.Add(id, Array.AsReadOnly(regions));
            }
            MapCalloutRegion R(string name, float x, float z, float w, float d, float low = -.7f, float high = 2.2f,
                int priority = 10, float? labelY = null) => new MapCalloutRegion(name, x, z, w, d, low, high, priority, labelY);

            Add("mirage",
                R("Palace", 35, 5, 7, 22, 2.5f, 5.7f, 35, 3.2f), R("Window", -1, -14, 7, 7, 1.7f, 4.8f, 35, 2.4f),
                R("Apartamentos B", -33, 18, 10, 18, 2.1f, 5.5f, 30, 2.6f), R("Short", -15, 5, 17, 5, .4f, 3, 25, .9f),
                R("Jungle", 11, -16, 10, 10), R("Connector", 12, -3, 7, 15),
                R("Rampa A", 27, 9, 10, 22), R("Ticket", 22, -25, 9, 8),
                R("Mercado", -23, -22, 18, 11), R("Topo do meio", 1, 18, 16, 12), R("Meio", 0, 2, 16, 20),
                R("A", 25, -10, 17, 17, -.7f, 2.2f, 20), R("B", -28, -4, 21, 20, -.7f, 2.2f, 20),
                R("Base CT", 16, -31, 13, 10, -.7f, 2.2f, 25), R("Base T", 16, 31, 13, 10, -.7f, 2.2f, 25));
            Add("vertigo", R("Andaime A", 33, -12, 5, 12, 1.7f, 4.5f, 35, 2.4f),
                R("Escadas B", -29, 12, 10, 27, -.5f, 4, 25, 2), R("Rampa A", 26, 10, 18, 23),
                R("Elevador", 0, -16, 15, 14), R("Meio", 0, 10, 26, 26),
                R("A", 24, -12, 16, 16, -.7f, 2.2f, 20), R("B", -26, -10, 15, 15, -.7f, 2.2f, 20),
                R("Base CT", 0, -33, 16, 10, -.7f, 2.2f, 25), R("Base T", 0, 33, 16, 10, -.7f, 2.2f, 25));
            Add("cache", R("Heaven B", -22, -21, 10, 7, 2.5f, 5.5f, 35, 3.2f),
                R("Quad", 35, -18, 7, 8, -.7f, 3, 25), R("Highway", 19, -26, 9, 10),
                R("A Main", 29, 13, 20, 20), R("Garagem", 1, 16, 25, 12), R("Meio", 0, 1, 24, 16),
                R("Z", 0, -16, 10, 14), R("B Main / Checkers", -28, 10, 18, 23),
                R("A", 26, -12, 20, 19, -.7f, 2.2f, 20), R("B", -28, -10, 22, 16, -.7f, 2.2f, 20),
                R("Base CT", 0, -32, 17, 11, -.7f, 2.2f, 25), R("Base T", 0, 32, 17, 11, -.7f, 2.2f, 25));
            // Stacked A/B share X/Z, never Y. Heaven is 8.5 m, NOT another 5 m deck.
            Add("reactor", R("Heaven", 10, 0, 3.4f, 24, 7.6f, 11, 50, 8.5f),
                R("Acesso Heaven", 10, -19, 4, 14, 4.5f, 9, 45, 6.5f),
                R("Ventilação", -10, 4, 2.8f, 17, -.5f, 6.8f, 45, 5),
                R("Rampa", -22, 13, 8, 24, -.5f, 7.4f, 40, 5), R("Secreto", 22, -9, 8, 24, -.5f, 7.4f, 40, 5),
                R("Cabana", -.5f, 10, 5.4f, 5.2f, 4.3f, 7.4f, 35, 5), R("Lobby", 0, 22, 14, 10, 4.3f, 8, 30, 5),
                R("A · superior", 0, 0, 28, 28, 4.3f, 7.5f, 20, 5),
                R("B · inferior", 0, 0, 28, 28, -.6f, 2.4f, 20, 0),
                R("Descontaminação", -16, 0, 5, 7, -.6f, 2.4f, 30, 0),
                R("Exterior oeste", -29, 0, 6, 53, 4.3f, 7.5f, 10, 5),
                R("Exterior leste", 29, 7, 6, 51, 4.3f, 7.5f, 10, 5),
                R("Base CT", 22, -30, 17, 11, 4.3f, 7.5f, 35, 5), R("Base T", -18, 30, 20, 10, 4.3f, 7.5f, 35, 5));
            Add("training", R("Estande", 0, 4, 43, 22), R("Base de treino", 0, -14, 20, 12),
                R("Percurso", 0, 25, 48, 15, -.7f, 6));

            Add("torre", R("A · terraço",12,0,16,16,3.5f,8,35,4), R("B · térreo",-15,0,10,10),
                R("Elevador",2,0,4,4,-.7f,7,40), R("Rampa CT",12,-14,5,12,-.7f,6),
                R("Rampa T",12,14,5,12,-.7f,6), R("Sob o A",12,0,16,16,-.7f,3.4f));
            Add("expresso", R("A · plataforma",15,-10,9,9), R("B · plataforma",-15,10,9,9),
                R("Trem oeste",-8,0,4,37), R("Trem central",0,0,4,37), R("Trem leste",8,0,4,37));
            Add("mirante", R("A · terraço", 0, 0, 12, 14, 3.5f, 8, 35, 4), R("B · térreo", -15, 10, 10, 10),
                R("Elevador", 0, 12, 4, 4, -.7f, 7, 40), R("Rampa oeste", -10, 10, 5, 12, -.7f, 6),
                R("Rampa leste", 10, -10, 5, 12, -.7f, 6), R("Sob o mirante", 0, 0, 12, 14, -.7f, 3.4f));
            string[] ids = { "astrolabio", "doca9", "prisma", "horizonte", "circuito", "fundicao" };
            float[] ax = { 19, 21, 17, 18, 19, 21 }, az = { -13, 15, 12, -17, -13, 15 };
            string[] centers = { "Obturadores", "Túnel de maré", "Labirinto", "Trilhos", "Pátio central", "Fornalha" };
            for (int i = 0; i < ids.Length; i++)
            {
                var list = new List<MapCalloutRegion> {
                    R("Base CT", 0, -30, 14, 10, -.7f, 3, 25), R("Base T", 0, 30, 14, 10, -.7f, 3, 25),
                    R("A", ax[i], az[i], 9, 9, -.7f, 3, 30), R("B", -ax[i], -az[i], 9, 9, -.7f, 3, 30),
                    R(centers[i], 0, 0, i == 3 ? 43 : 14, i == 3 ? 5 : 18, -.7f, 3),
                    R("Flanco oeste", -27, 0, 7, 47), R("Flanco leste", 27, 0, 7, 47)
                };
                if (i == 0 || i == 2)
                {
                    float z = i == 0 ? 10 : 13;
                    list.Add(R(i == 0 ? "Placa âmbar" : "Placa 1", -4, -z, 4, 4, -.7f, 2, 35));
                    list.Add(R(i == 0 ? "Placa azul" : "Placa 2", 4, z, 4, 4, -.7f, 2, 35));
                }
                if (i == 1) { list.Add(R("Doca oeste", -15, 0, 4, 25, -.7f, 3, 20)); list.Add(R("Doca leste", 15, 0, 4, 25, -.7f, 3, 20)); }
                if (i == 3) { list.Add(R("Plataforma norte", 14, 12, 13, 4, -.7f, 3, 20)); list.Add(R("Plataforma sul", -14, -12, 13, 4, -.7f, 3, 20)); }
                if (i == 4) { list.Add(R("Placa âmbar", -4, -16, 4, 4, -.7f, 2, 35)); list.Add(R("Placa azul", 4, 16, 4, 4, -.7f, 2, 35)); list.Add(R("Passagem oeste", -11, 0, 4, 4, -.7f, 3, 25)); list.Add(R("Passagem leste", 11, 0, 4, 4, -.7f, 3, 25)); }
                if (i == 5) { list.Add(R("Passarela oeste", -20, 10, 6, 8, .8f, 3, 25)); list.Add(R("Passarela leste", 20, -10, 6, 8, .8f, 3, 25)); list.Add(R("Porta norte", 0, -10, 6, 2, -.7f, 3, 35)); list.Add(R("Porta sul", 0, 10, 6, 2, -.7f, 3, 35)); }
                Add(ids[i], list.ToArray());
            }
            return result;
        }
    }
}
