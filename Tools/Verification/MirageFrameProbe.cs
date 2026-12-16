// Optional QA component: copy to Assets/Debug in a disposable test checkout.
using System;
using System.Collections.Generic;
using System.IO;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class MirageFrameProbe : MonoBehaviour
{
    public string scenario = "Mirage / vista fixa";
    public int warmupFrames = 90, captureFrames = 240;
    private readonly FrameTiming[] latest = new FrameTiming[1];
    private List<double> frame, cpu, gpu, draws;
    private ProfilerRecorder drawRecorder;
    private int remainingWarmup, count;
    private ulong lastTimestamp;
    private Vector3 startPosition;
    private Quaternion startRotation;
    private bool cameraMoved;
    private Camera trackedCamera;

    [Serializable] private sealed class Result
    {
        public string scenario, scene, graphics, device;
        public int quality, width, height, frames, cpuSamples, gpuSamples, drawSamples;
        public double frameP50, frameP95, frameP99, cpuP95, gpuP95, drawP50;
        public bool editor, hasCamera, cameraMoved;
        public Vector3 cameraPosition;
        public Quaternion cameraRotation;
    }

    private void OnEnable()
    {
        captureFrames = Mathf.Clamp(captureFrames, 30, 3600);
        remainingWarmup = Mathf.Clamp(warmupFrames, 0, 1800);
        count = 0; lastTimestamp = 0; cameraMoved = false;
        frame = new List<double>(captureFrames); cpu = new List<double>(captureFrames);
        gpu = new List<double>(captureFrames); draws = new List<double>(captureFrames);
        try { drawRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count", 1); }
        catch (ArgumentException) { drawRecorder = default; }
    }

    private void LateUpdate()
    {
        FrameTimingManager.CaptureFrameTimings();
        if (remainingWarmup > 0) { remainingWarmup--; return; }
        if (count == 0)
        {
            trackedCamera = Camera.main;
            startPosition = trackedCamera != null ? trackedCamera.transform.position : Vector3.zero;
            startRotation = trackedCamera != null ? trackedCamera.transform.rotation : Quaternion.identity;
        }
        else if (trackedCamera != null && ((trackedCamera.transform.position - startPosition).sqrMagnitude > .0001f ||
            Quaternion.Angle(trackedCamera.transform.rotation, startRotation) > .1f)) cameraMoved = true;
        Add(frame, Time.unscaledDeltaTime * 1000d);
        if (FrameTimingManager.GetLatestTimings(1, latest) == 1 && latest[0].frameStartTimestamp > lastTimestamp)
        {
            lastTimestamp = latest[0].frameStartTimestamp;
            Add(cpu, latest[0].cpuFrameTime); Add(gpu, latest[0].gpuFrameTime);
        }
        if (drawRecorder.Valid && drawRecorder.Count > 0 && drawRecorder.LastValue >= 0) draws.Add(drawRecorder.LastValue);
        if (++count != captureFrames) return;
        frame.Sort(); cpu.Sort(); gpu.Sort(); draws.Sort();
        var result = new Result { scenario = scenario, scene = SceneManager.GetActiveScene().name,
            graphics = SystemInfo.graphicsDeviceType.ToString(), device = SystemInfo.graphicsDeviceName,
            quality = CS2Prototype.Core.GameSettingsManager.QualityLevel, width = Screen.width, height = Screen.height,
            frames = frame.Count, cpuSamples = cpu.Count, gpuSamples = gpu.Count, drawSamples = draws.Count,
            frameP50 = P(frame,.5), frameP95 = P(frame,.95), frameP99 = P(frame,.99),
            cpuP95 = P(cpu,.95), gpuP95 = P(gpu,.95), drawP50 = P(draws,.5), editor = Application.isEditor,
            hasCamera = trackedCamera != null, cameraMoved = cameraMoved, cameraPosition = startPosition, cameraRotation = startRotation };
        var path = Path.Combine(Application.persistentDataPath, "mirage-benchmark-" + Guid.NewGuid().ToString("N") + ".json");
        try { File.WriteAllText(path, JsonUtility.ToJson(result, true)); Debug.Log("Mirage benchmark: " + path); }
        catch (IOException error) { Debug.LogError("Mirage benchmark: " + error.Message); }
        catch (UnauthorizedAccessException error) { Debug.LogError("Mirage benchmark: " + error.Message); }
        finally { enabled = false; }
    }

    private static void Add(List<double> list, double value)
    { if (!double.IsNaN(value) && !double.IsInfinity(value) && value > 0) list.Add(value); }
    private static double P(List<double> sorted, double q) => sorted.Count == 0 ? -1 : sorted[(int)Math.Ceiling(sorted.Count * q) - 1];
    private void OnDisable()
    {
        if (drawRecorder.Valid) drawRecorder.Dispose();
        drawRecorder = default;
    }
}
