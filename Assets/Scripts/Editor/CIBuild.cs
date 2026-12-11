using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;

// Entradas para o GitHub Actions. Reaproveita os métodos que já existem no AutoSceneBuilder
// (só o Linux é novo) e imprime o marcador de sucesso que o GameCI procura.
public static class CIBuild
{
    public static void Android() { AutoSceneBuilder.BuildForAndroid(); Ok(); }
    public static void Windows() { AutoSceneBuilder.BuildForWindows(); Ok(); }
    public static void Xbox() { AutoSceneBuilder.BuildForXboxOneUWP(); Ok(); }

    public static void WindowsEac()
    {
        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.StandaloneWindows64)
            throw new InvalidOperationException("Use -buildTarget StandaloneWindows64.");
        string player = Environment.GetEnvironmentVariable("MIRAGE_EAC_BUILD_EXE");
        if (string.IsNullOrWhiteSpace(player) || !Path.IsPathRooted(player) || Path.GetFileName(player) != "CS2Tactical.exe")
            throw new InvalidOperationException("Use Tools/Eac/build_protected_windows.py.");
        const string scene = "Assets/Scenes/CS2Prototype.unity";
        if (!File.Exists(scene))
            throw new FileNotFoundException("Cena principal do Mirage não encontrada.", scene);
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { scene },
            locationPathName = player,
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.None,
            extraScriptingDefines = new[] { "MIRAGE_EOS_EAC" }
        });
        if (report.summary.result != BuildResult.Succeeded)
            throw new InvalidOperationException("Build Windows EAC: " + report.summary.result);
        Ok();
    }

    public static void Linux()
    {
        const string scene = "Assets/Scenes/CS2Prototype.unity";
        if (!File.Exists(Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "..", scene))))
            throw new FileNotFoundException("Cena principal do Mirage não encontrada.", scene);
        if (!EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Standalone, BuildTarget.StandaloneLinux64))
            throw new InvalidOperationException("SwitchActiveBuildTarget failed for StandaloneLinux64 (build module not installed?).");
        string player = Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "..", "Builds/Linux/CS2Tactical.x86_64"));
        BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { scene },
            locationPathName = player,
            target = BuildTarget.StandaloneLinux64,
            options = BuildOptions.None
        });
        if (report.summary.result != BuildResult.Succeeded)
            throw new Exception("Linux build failed: " + report.summary.result);
        Ok();
    }

    static void Ok() => Console.WriteLine("Build succeeded!");
}
