using UnityEngine;

namespace CS2Prototype.Core
{
    public static class InputLatency
    {
        public static float BufferInput(float deltaTime, float bufferWindow)
        {
            return Mathf.Max(0f, bufferWindow - deltaTime);
        }

        public static bool IsWithinBuffer(float elapsed, float window) => elapsed <= window;
    }

    public class ReflexPipeline
    {
        public float inputBufferMs = 8f;
        public float antiLagMs = 16f;

        public bool ProcessClick(float clickTime, float serverTime)
        {
            return Mathf.Abs(serverTime - clickTime) * 1000f <= antiLagMs + inputBufferMs;
        }
    }
}