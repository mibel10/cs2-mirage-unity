using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace CS2Prototype.UI
{
    internal static class MirageLoadingOverlay
    {
        private static MainMenuController _pending;
        private static MainMenuController _reentering;

        public static bool Begin(MainMenuController menu, string map, Action start, Func<bool> stillValid = null)
        {
            if (menu == _reentering || !menu.isActiveAndEnabled) return false;
            if (_pending != null) return true; // A rapid second click cannot start another match.
            _pending = menu;
            menu.StartCoroutine(Run(menu, map, start, stillValid));
            return true;
        }

        private static IEnumerator Run(MainMenuController menu, string map, Action start, Func<bool> stillValid)
        {
            var canvasGo = new GameObject("MirageLoadingOverlay", typeof(RectTransform),
                typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(Image));
            canvasGo.transform.SetParent(menu.transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.overrideSorting = true;
            canvas.sortingOrder = short.MaxValue;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            var backdrop = canvasGo.GetComponent<Image>();
            backdrop.color = new Color(.025f, .031f, .044f, 1f);
            backdrop.raycastTarget = true;
            Font font = menu.playMapNameText != null ? menu.playMapNameText.font : null;
            var title = MirageHudExtras.AddLabel(canvasGo.transform, "Map", font, 50,
                new Vector2(.5f, .5f), new Vector2(0, 28), new Vector2(1200, 72), TextAnchor.MiddleCenter);
            title.text = MirageHudExtras.Plain(map, 48);
            title.color = new Color(.98f, .74f, .34f);
            var phase = MirageHudExtras.AddLabel(canvasGo.transform, "Phase", font, 20,
                new Vector2(.5f, .5f), new Vector2(0, -46), new Vector2(900, 40), TextAnchor.MiddleCenter);
            phase.text = "PREPARANDO O MAPA";
            try
            {
                // Render the overlay before synchronous setup. There is no fabricated percentage.
                yield return null;
                yield return null;
                if (stillValid != null && !stillValid()) yield break;
                _reentering = menu;
                start();
                phase.text = "PARTIDA PRONTA";
                yield return null;
            }
            finally
            {
                _reentering = null;
                _pending = null;
                if (canvasGo != null) UnityEngine.Object.Destroy(canvasGo);
            }
        }
    }
}
