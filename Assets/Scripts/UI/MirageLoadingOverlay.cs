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
            if (_pending != null && _pending != menu) return false; // Outra invocacao pendente: nao descartar em silencio.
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
                bool training = string.Equals(map, "ARENA DE TREINO", StringComparison.OrdinalIgnoreCase);
                string id = training ? "training" : stillValid != null
                    ? CS2Prototype.Multiplayer.OnlineMultiplayerManager.Instance?.CurrentMapId
                    : menu.GetSelectedMapId();
                id = (id ?? "mirage").ToLowerInvariant();
                var game = UnityEngine.Object.FindFirstObjectByType<CS2Prototype.Core.GameManager>();
                CS2Prototype.Core.MapDefinition selected = null;
                if (game?.maps != null)
                    foreach (var def in game.maps)
                        if (def != null && def.mapId == id) { map = def.displayName; selected = def; break; }

                poster = MirageMapPoster.Make(id);
                var art = new GameObject("Ilustracao", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
                art.transform.SetParent(canvasGo.transform, false);
                art.rectTransform.anchorMin = Vector2.zero;
                art.rectTransform.anchorMax = Vector2.one;
                art.rectTransform.offsetMin = art.rectTransform.offsetMax = Vector2.zero;
                art.texture = poster;
                art.raycastTarget = false;
                var fit = art.gameObject.AddComponent<AspectRatioFitter>();
                fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
                fit.aspectRatio = 16f / 9f;

                var plate = new GameObject("Painel de leitura", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                plate.transform.SetParent(canvasGo.transform, false);
                plate.rectTransform.anchorMin = new Vector2(.035f, .18f);
                plate.rectTransform.anchorMax = new Vector2(.58f, .80f);
                plate.rectTransform.offsetMin = plate.rectTransform.offsetMax = Vector2.zero;
                plate.color = new Color(.04f, .055f, .085f, .94f);
                plate.raycastTarget = false;
                Font font = menu.playMapNameText != null ? menu.playMapNameText.font : null;

                var title = MirageHudExtras.AddLabel(plate.transform, "Map", font, 54,
                    new Vector2(.5f, .78f), Vector2.zero, new Vector2(860, 100), TextAnchor.MiddleCenter);
                title.resizeTextForBestFit = true;
                title.resizeTextMinSize = 22;
                title.resizeTextMaxSize = 54;
                title.text = MirageHudExtras.Plain(map, 48);
                title.color = new Color(.98f, .74f, .34f);

                var objective = MirageHudExtras.AddLabel(plate.transform, "Objective", font, 20,
                    new Vector2(.5f, .63f), Vector2.zero, new Vector2(820, 34), TextAnchor.MiddleCenter);
                objective.color = new Color(.82f, .90f, 1f, .92f);
                objective.text = ObjectiveLine(id);

                var tip = MirageHudExtras.AddLabel(plate.transform, "Dica", font, 24,
                    new Vector2(.5f, .46f), Vector2.zero, new Vector2(820, 96), TextAnchor.MiddleCenter);
                tip.text = MirageMapPoster.Tip(id);
                tip.horizontalOverflow = HorizontalWrapMode.Wrap;
                tip.verticalOverflow = VerticalWrapMode.Overflow;

                var callout = MirageHudExtras.AddLabel(plate.transform, "Callout", font, 18,
                    new Vector2(.5f, .30f), Vector2.zero, new Vector2(820, 56), TextAnchor.MiddleCenter);
                callout.color = new Color(.72f, .84f, .92f, .92f);
                callout.horizontalOverflow = HorizontalWrapMode.Wrap;
                callout.verticalOverflow = VerticalWrapMode.Overflow;
                callout.text = CalloutLine(id);

                var phase = MirageHudExtras.AddLabel(plate.transform, "Phase", font, 20,
                    new Vector2(.5f, .16f), Vector2.zero, new Vector2(650, 42), TextAnchor.MiddleCenter);
                phase.text = "PREPARANDO O MAPA";

                var foot = MirageHudExtras.AddLabel(canvasGo.transform, "Credito da arte", font, 16,
                    new Vector2(.5f, 0f), new Vector2(0, 40), new Vector2(620, 28), TextAnchor.MiddleCenter);
                foot.text = "MIRAGE UNITY  /  ILUSTRACAO DO MAPA";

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

        private static string ObjectiveLine(string id)
        {
            switch ((id ?? "").ToLowerInvariant())
            {
                case "training": return "MODO TREINO  |  MOVIMENTO, SPRAY E UTILITARIOS";
                case "mirage": return "OBJETIVO  |  PLANTE/DEFUSE A C4 NOS SITES A OU B";
                case "vertigo": return "OBJETIVO  |  CONTROLE VERTICAL E ROTACOES RAPIDAS";
                case "cache": return "OBJETIVO  |  DISPUTA DE MID E EXECUCOES COORDENADAS";
                case "reactor": return "OBJETIVO  |  CONTROLE DE AREAS E TEMPO DE BOMBA";
                default: return "OBJETIVO  |  ENTRE NA PARTIDA E DOMINE O MAPA";
            }
        }

        private static string CalloutLine(string id)
        {
            switch ((id ?? "").ToLowerInvariant())
            {
                case "training": return "CALLOUTS: ALVO, PISTA, ESCADA, PLATAFORMA";
                case "mirage": return "CALLOUTS: PALACE, JUNGLE, CONNECTOR, A SITE, B APPS";
                case "vertigo": return "CALLOUTS: RAMP, A SITE, MID, STAIRS, B SITE";
                case "cache": return "CALLOUTS: A MAIN, FORKLIFT, MID, HIGHWAY, B HEAVEN";
                case "reactor": return "CALLOUTS: LOBBY, HEAVEN, RAMP, A, B, VENT";
                default: return "CALLOUTS: USE O RADAR E O PING PARA COMUNICAR";
            }
        }
    }
}
