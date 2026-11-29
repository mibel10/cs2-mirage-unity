using System;
using UnityEditor;
using UnityEditor.Build.Reporting;

// Entradas para o GitHub Actions. Reaproveita os métodos que já existem no AutoSceneBuilder
// (só o Linux é novo) e imprime o marcador de sucesso que o GameCI procura.
public static class CIBuild
{
    public static void Android() { AutoSceneBuilder.BuildForAndroid(); Ok(); }
    public static void Windows() { AutoSceneBuilder.BuildForWindows(); Ok(); }
    public static void Xbox() { AutoSceneBuilder.BuildForXboxOneUWP(); Ok(); }

    public static void Linux()
    {
        EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Standalone, BuildTarget.StandaloneLinux64);
        BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { "Assets/Scenes/CS2Prototype.unity" },
            locationPathName = "Builds/Linux/CS2Tactical.x86_64",
            target = BuildTarget.StandaloneLinux64,
            options = BuildOptions.None
        });
        if (report.summary.result != BuildResult.Succeeded)
            throw new Exception("Linux build failed: " + report.summary.result);
        Ok();
    }

    static void Ok() => Console.WriteLine("Build succeeded!");
}
