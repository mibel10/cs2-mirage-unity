using System;

namespace CS2Prototype.UI
{
    /// <summary>Converts a pixel safe area into units of an already scaled overlay canvas.</summary>
    public readonly struct PracticeViewport
    {
        public readonly float CenterX, CenterY, Right, Top, ModalScale;

        private PracticeViewport(float centerX, float centerY, float right, float top, float modalScale)
        {
            CenterX = centerX; CenterY = centerY; Right = right; Top = top; ModalScale = modalScale;
        }

        public static PracticeViewport Fit(int screenWidth, int screenHeight, float safeX, float safeY,
            float safeWidth, float safeHeight, float canvasScale)
        {
            float width = Math.Max(1, screenWidth), height = Math.Max(1, screenHeight);
            if (!Finite(canvasScale) || canvasScale <= 0) canvasScale = 1;
            float left = 0, bottom = 0, right = width, top = height;
            if (Finite(safeX) && Finite(safeY) && Finite(safeWidth) && Finite(safeHeight))
            {
                float loX = Math.Max(0, safeX), loY = Math.Max(0, safeY);
                float hiX = Math.Min(width, safeX + safeWidth), hiY = Math.Min(height, safeY + safeHeight);
                if (hiX > loX && hiY > loY)
                {
                    left = loX; bottom = loY; right = hiX; top = hiY;
                }
            }

            // CanvasScaler has already applied the reference resolution. Only shrink
            // here when the resulting panel will not fit inside the safe area.
            float availableW = (right - left) / canvasScale;
            float availableH = (top - bottom) / canvasScale;
            float margin = Math.Min(12, .06f * Math.Min(availableW, availableH));
            float scale = Math.Min(1, Math.Min((availableW - 2 * margin) / 1120, (availableH - 2 * margin) / 654));
            return new PracticeViewport(((left + right - width) / 2) / canvasScale,
                ((bottom + top - height) / 2) / canvasScale, (width - right) / canvasScale,
                (height - top) / canvasScale, scale);
        }

        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
