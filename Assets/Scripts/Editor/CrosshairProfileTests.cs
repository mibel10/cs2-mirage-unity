using System;
using CS2Prototype.Core;
using UnityEditor;
using UnityEngine;

/// <summary>Batch entry: -executeMethod CrosshairProfileTests.RunAll. No valid preference writes.</summary>
public static class CrosshairProfileTests
{
    private static int _passed;
    [MenuItem("CS2 Prototype/Tests/Crosshair Profiles")]
    public static void RunAll()
    {
        _passed = 0;
        for (int i = 0; i < 3; i++)
        {
            var source = CrosshairProfile.Preset(i);
            Check(CrosshairProfile.TryParse(source.Export(), out var parsed, out _) && parsed.Export() == source.Export(),
                "Preset export/import is lossless / " + i);
            Check(source.BarOffset() == source.Gap + source.Size * .5f, "Static preview matches baseline HUD / " + i);
            Check(source.BarOffset(float.NaN) == source.BarOffset(), "Non-finite preview movement is ignored / " + i);
        }
        var precise = new CrosshairProfile(5, 10.123456f, 1.1234567f, 3.00001f, true, true, false);
        Check(CrosshairProfile.TryParse(precise.Export(), out var roundTrip, out _) && roundTrip.Export() == precise.Export(),
            "Fractional slider values retain round-trip precision");
        Check(precise.BarOffset(12) == precise.Gap + precise.Size * .5f + 6, "Dynamic profile preserves observed spread only");
        string code = CrosshairProfile.Preset(0).Export();
        string[] invalid = {
            null, "", new string('x', CrosshairProfile.MaxCodeLength + 1), code.Replace("/1", "/2"),
            code + ";size=8", code.Replace("size=9", "size=NaN"), code.Replace("size=9", "size=Infinity"),
            code.Replace("size=9", "size=1e999"), code.Replace("size=9", "size=23"),
            code.Replace("thickness=2", "thickness=0"), code.Replace("gap=5", "gap=-1"),
            code.Replace("gap=5", "gap=5,5"), code.Replace("color=0", "color=6"),
            code.Replace("dot=0", "dot=true"), code.Replace("gap=5", "gap=5\nexec"),
            code.Replace("outline=1", "outline=1;exec=quit"), code.Replace("gap=5", "gáp=5"),
            code.Replace("color=0", "color=0;unknown=1"), "CSGO-AAAAA-BBBBB-CCCCC-DDDDD-EEEEE"
        };
        foreach (string input in invalid) Check(!CrosshairProfile.TryParse(input, out _, out _), "Reject malformed/unsupported finite code");

        // This branch must fail before PlayerPrefs.Save or any property mutation; no profile backup needed.
        string before = GameSettingsManager.ExportCrosshair();
        int notifications = 0;
        void Changed() => notifications++;
        GameSettingsManager.OnSettingsChanged += Changed;
        try
        {
            Check(!GameSettingsManager.TryImportCrosshair(code.Replace("size=9", "size=NaN"), out _), "Invalid import is rejected atomically");
            Check(!GameSettingsManager.TryApplyCrosshairProfile(new CrosshairProfile(0, float.PositiveInfinity, 2, 5, false, false, true)),
                "Direct profile API rejects non-finite values");
            Check(before == GameSettingsManager.ExportCrosshair() && notifications == 0, "Invalid profile preserves preferences and publishes no change");
        }
        finally { GameSettingsManager.OnSettingsChanged -= Changed; }
        Debug.Log($"[CrosshairProfileTests] {_passed} PASSED, 0 FAILED (no valid settings applied).");
    }
    private static void Check(bool valid, string name)
    {
        if (!valid) throw new Exception("[CrosshairProfileTests] FAIL: " + name);
        _passed++;
    }
}
