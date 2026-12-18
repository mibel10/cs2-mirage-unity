using System;

namespace CS2Prototype.UI
{
    /// <summary>Converts a pixel safe area into units of an already scaled overlay canvas.</summary>
    public readonly struct PracticeViewport
    {
        public readonly float CenterX;
        public readonly float CenterY;
        public readonly float Right;
        public readonly float Top;
        public readonly float ModalScale;

        private PracticeViewport(float centerX, float centerY, float right, float top, float modalScale)
        {
            CenterX = centerX;
            CenterY = centerY;
            Right = right;
            Top = top;
            ModalScale = modalScale;
        }

        public static PracticeViewport Fit(int screenWidth, int screenHeight, float safeX, float safeY,
            float safeWidth, float safeHeight, float canvasScale)
        {
            float width = Math.Max(1, screenWidth);
            float height = Math.Max(1, screenHeight);
            if (!IsFinite(canvasScale) || canvasScale <= 0f)
                canvasScale = 1f;

            float left = 0f;
            float bottom = 0f;
            float right = width;
            float top = height;

            if (IsFinite(safeX) && IsFinite(safeY) && IsFinite(safeWidth) && IsFinite(safeHeight))
            {
                float safeLeft = Math.Max(0f, safeX);
                float safeBottom = Math.Max(0f, safeY);
                float safeRight = Math.Min(width, safeX + safeWidth);
                float safeTop = Math.Min(height, safeY + safeHeight);
                if (safeRight > safeLeft && safeTop > safeBottom)
                {
                    left = safeLeft;
                    bottom = safeBottom;
                    right = safeRight;
                    top = safeTop;
                }
            }

            // CanvasScaler already applied the reference resolution. Only shrink when the panel
            // would not fit inside the safe area.
            float availableWidth = (right - left) / canvasScale;
            float availableHeight = (top - bottom) / canvasScale;
            float margin = Math.Min(12f, 0.06f * Math.Min(availableWidth, availableHeight));
            float scale = Math.Min(1f, Math.Min((availableWidth - 2f * margin) / 1120f, (availableHeight - 2f * margin) / 654f));
            if (!IsFinite(scale) || scale <= 0f)
                scale = 1f;

            float centerX = ((left + right - width) * 0.5f) / canvasScale;
            float centerY = ((bottom + top - height) * 0.5f) / canvasScale;
            float rightInset = (width - right) / canvasScale;
            float topInset = (height - top) / canvasScale;
            return new PracticeViewport(centerX, centerY, rightInset, topInset, scale);
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
