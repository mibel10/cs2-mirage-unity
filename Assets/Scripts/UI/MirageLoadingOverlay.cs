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
            if (_pending != null && _pending != menu) return false; // Outra invocação pendente: não descartar em silêncio.
            if (_pending == menu) return true; // A rapid second click cannot start another match.
            _pending = menu;
            menu.StartCoroutine(Run(menu, map, start, stillValid));
            return true;
        }

        private static IEnumerator Run(MainMenuController menu, string map, Action start, Func<bool> stillValid)
        {
            GameObject canvasGo = null;
            Texture2D poster = null;
            try
            {
            canvasGo = new GameObject("MirageLoadingOverlay", typeof(RectTransform),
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
            bool training = string.Equals(map,"ARENA DE TREINO",StringComparison.OrdinalIgnoreCase);
            string id = training ? "training" : stillValid != null
                ? CS2Prototype.Multiplayer.OnlineMultiplayerManager.Instance?.CurrentMapId
                : menu.GetSelectedMapId();
            id = (id ?? "mirage").ToLowerInvariant();
            var game = UnityEngine.Object.FindFirstObjectByType<CS2Prototype.Core.GameManager>();
            CS2Prototype.Core.MapDefinition selected = null;
            if (game?.maps != null)
                foreach (var def in game.maps)
                    if (def != null && def.mapId == id) { map = def.displayName; selected = def; break; }

            poster=MirageMapPoster.Make(id);
            var art = new GameObject("Ilustração", typeof(RectTransform),typeof(RawImage)).GetComponent<RawImage>();
            art.transform.SetParent(canvasGo.transform,false);
            art.rectTransform.anchorMin=Vector2.zero;
            art.rectTransform.anchorMax=Vector2.one;
            art.rectTransform.offsetMin=art.rectTransform.offsetMax=Vector2.zero;
            art.texture=poster;
            art.raycastTarget=false;
            var fit=art.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectMode=AspectRatioFitter.AspectMode.EnvelopeParent;
            fit.aspectRatio=16f/9f;
            var plate=new GameObject("Painel de leitura",typeof(RectTransform),typeof(Image)).GetComponent<Image>();
            plate.transform.SetParent(canvasGo.transform,false);
            plate.rectTransform.anchorMin=new Vector2(.035f,.26f);
            plate.rectTransform.anchorMax=new Vector2(.55f,.73f);
            plate.rectTransform.offsetMin=plate.rectTransform.offsetMax=Vector2.zero;
            plate.color=new Color(.04f,.055f,.085f,.95f);
            plate.raycastTarget=false;
            Font font = menu.playMapNameText != null ? menu.playMapNameText.font : null;
            var title = MirageHudExtras.AddLabel(plate.transform, "Map", font, 54,
                new Vector2(.5f,.66f),Vector2.zero,new Vector2(760,100),TextAnchor.MiddleCenter);
            title.resizeTextForBestFit=true;
            title.resizeTextMinSize=22;
            title.resizeTextMaxSize=54;
            title.text = MirageHudExtras.Plain(map, 48);
            title.color = new Color(.98f, .74f, .34f);
            var phase = MirageHudExtras.AddLabel(plate.transform, "Phase", font, 20,
                new Vector2(.5f,.31f),Vector2.zero,new Vector2(650,42),TextAnchor.MiddleCenter);
            var tip=MirageHudExtras.AddLabel(plate.transform,"Dica",font,24,
                new Vector2(.5f,.48f),Vector2.zero,new Vector2(650,72),TextAnchor.MiddleCenter);
            tip.text=MirageMapPoster.Tip(id);
            tip.horizontalOverflow=HorizontalWrapMode.Wrap;
            var foot=MirageHudExtras.AddLabel(canvasGo.transform,"Crédito da arte",font,16,
                new Vector2(.5f,0f),new Vector2(0,40),new Vector2(620,28),TextAnchor.MiddleCenter);
            foot.text="MIRAGE UNITY  /  ILUSTRAÇÃO DO MAPA";
            phase.text = "PREPARANDO O MAPA";
                // Draw the screen before doing any work. The text reflects real stages, not a timer.
                yield return null;
                bool IsCurrent() => menu != null && menu.isActiveAndEnabled && (stillValid == null || stillValid());
                if (!IsCurrent()) yield break;
                // New arenas construct their collision geometry on first selection. Prepare
                // only this map, under the same overlay, so its real materials can be inspected.
                if (selected != null && !training)
                    CS2Prototype.Core.MirageArenaCatalog.EnsureBuilt(selected);
                yield return null;
                yield return MirageMatchPrewarm.Run(selected, id, IsCurrent, value => phase.text = value);
                if (!IsCurrent()) yield break;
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
                if (poster != null) UnityEngine.Object.Destroy(poster);
            }
        }
    }
}
