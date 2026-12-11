using System;
using System.Collections.Generic;
using System.Reflection;
using CS2Prototype.Core;
using CS2Prototype.UI;
using UnityEditor;
using UnityEngine;

/// <summary>Batch entry: -executeMethod RadarCalloutTests.RunAll. No map builders or scene regeneration.</summary>
public static class RadarCalloutTests
{
    private static int _passed;
    [MenuItem("CS2 Prototype/Tests/Radar Callouts")]
    public static void RunAll()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Execute as regressões fora de Play Mode.");
        _passed = 0;
        Check(MapCallouts.ResolveLocal("mirage", new Vector3(25, .1f, -10)) == "A", "Mirage site matches actual scene coordinates");
        Check(MapCallouts.ResolveLocal("mirage", new Vector3(35, 3.2f, 5)) == "Palace", "Mirage elevated Palace");
        Check(MapCallouts.ResolveLocal("vertigo", new Vector3(-29, 2, 12)) == "Escadas B", "Vertigo stairs match authored geometry");
        Check(MapCallouts.ResolveLocal("cache", new Vector3(-22, 3.2f, -21)) == "Heaven B", "Cache upper gallery");
        Check(MapCallouts.ResolveLocal("reactor", new Vector3(0, .1f, 2)) == "B · inferior", "Stacked Reactor lower B");
        Check(MapCallouts.ResolveLocal("reactor", new Vector3(0, 5.1f, 2)) == "A · superior", "Stacked Reactor upper A");
        Check(MapCallouts.ResolveLocal("reactor", new Vector3(10, 8.6f, 0)) == "Heaven", "Reactor Heaven is 8.5 m, not a 10 m slice");
        Check(MapCallouts.ResolveLocal("reactor", new Vector3(-22, 3, 13)) == "Rampa", "Ramp priority overrides overlapping areas");
        Check(MapCallouts.ResolveLocal("reactor", new Vector3(22, 2, -9)) == "Secreto", "Secret stair vertical band");
        Check(MapCallouts.ResolveLocal("reactor", new Vector3(0, 3.4f, 2)) == MapCallouts.Fallback("reactor"), "Gap between decks never guesses A/B");
        Check(MapCallouts.ResolveLocal("mirage", new Vector3(1000, 0, 1000)) == MapCallouts.Fallback("mirage"), "No nearest-region guessing");
        Check(MapCallouts.Resolve("unknown", Vector3.zero) == MapCallouts.Fallback("unknown"), "Unknown map safe fallback");
        Check(MapCallouts.ResolveLocal("reactor", new Vector3(float.NaN, 5, 2)) == MapCallouts.Fallback("reactor"), "Non-finite coordinate rejected");

        var root = new GameObject("RadarCalloutFixture");
        try
        {
            var mirageRoot = new GameObject("Mirage API fixture");
            try
            {
                var mirage = mirageRoot.AddComponent<MapDefinition>(); mirage.mapId = "mirage";
                MapCallouts.RegisterMap(mirage);
                Check(MapCallouts.Resolve("mirage", new Vector3(25, .1f, -10)) == "A",
                    "MapId + world-position public API resolves the bound real-map coordinate");
            }
            finally { UnityEngine.Object.DestroyImmediate(mirageRoot); RemoveDestroyedRegistration("mirage"); }
            root.transform.position = new Vector3(100, 20, -100);
            root.transform.rotation = Quaternion.Euler(0, 37, 0);
            var map = root.AddComponent<MapDefinition>(); map.mapId = "reactor";
            Check(MapCallouts.Resolve(map, root.transform.TransformPoint(new Vector3(0, 5.1f, 2))) == "A · superior",
                "World overload honors map translation and rotation without changing registry");
        }
        finally { UnityEngine.Object.DestroyImmediate(root); RemoveDestroyedRegistration("reactor"); }

        string[] maps = { "mirage", "vertigo", "cache", "training", "reactor", "astrolabio", "doca9", "prisma", "horizonte" };
        foreach (string id in maps)
        {
            Check(MapCallouts.Regions(id).Count > 0, "Authored regions exist / " + id);
            foreach (var region in MapCallouts.Regions(id))
                Check(MapCallouts.ResolveLocal(id, region.LabelPosition) != MapCallouts.Fallback(id), "Label anchor belongs to an authored region / " + id);
        }
        Check(MapCallouts.FloorForLocal("reactor", Vector3.zero) == -1 &&
            MapCallouts.FloorForLocal("reactor", new Vector3(0, 5, 0)) == 0 &&
            MapCallouts.FloorForLocal("reactor", new Vector3(0, 8.5f, 0)) == 1, "Shared floor contract for radar and death review");

        var view = new Rect(-100, -70, 200, 140);
        var projection = new RadarCalloutProjection(new Rect(-40, -40, 80, 80), view, 1, Vector2.zero);
        Vector2 origin = projection.Project(Vector3.zero);
        Check(Mathf.Approximately((projection.Project(Vector3.right) - origin).magnitude,
            (projection.Project(Vector3.forward) - origin).magnitude), "Radar preserves world aspect, not stretched X/Z");
        var zoom = new RadarCalloutProjection(new Rect(-40, -40, 80, 80), view, 2, Vector2.zero);
        Check(Mathf.Approximately(zoom.Scale, projection.Scale * 2), "Geometry and labels share zoom scale");
        Check(!zoom.Visible(zoom.Project(new Vector3(39, 0, 39))), "Offscreen points disappear instead of being pinned to a false edge");
        var edge = new RadarCalloutProjection(new Rect(-40, -40, 80, 80), view, 2, new Vector2(1000, 1000));
        Check(edge.Center.x <= 40 && edge.Center.y <= 40, "Zoom focus bounded to map");
        var occupied = new List<Rect>();
        Check(RadarCalloutLayout.TryPlace(view, Vector2.zero, new Vector2(80, 16), occupied, out _) &&
            !RadarCalloutLayout.TryPlace(view, new Vector2(4, 0), new Vector2(80, 16), occupied, out _), "Overlapping labels are declined");
        Check(!RadarCalloutLayout.TryPlace(view, new Vector2(99, 0), new Vector2(30, 16), occupied, out _), "Clipped labels are not shown");
        Debug.Log($"[RadarCalloutTests] {_passed} PASSED, 0 FAILED.");
    }
    private static void Check(bool valid, string name)
    {
        if (!valid) throw new Exception("[RadarCalloutTests] FAIL: " + name);
        _passed++;
    }

    // MapCallouts has no public unregister; drop a fixture registration once its
    // MapDefinition has been destroyed so the static registry does not retain it.
    private static void RemoveDestroyedRegistration(string mapId)
    {
        FieldInfo mapsField = typeof(MapCallouts).GetField("Maps", BindingFlags.NonPublic | BindingFlags.Static);
        if (mapsField?.GetValue(null) is Dictionary<string, MapDefinition> maps &&
            maps.TryGetValue(mapId, out MapDefinition registered) && registered == null)
            maps.Remove(mapId);
    }
}
