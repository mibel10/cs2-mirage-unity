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
                scaler.matchWidthOrHeight = 0.5f;
                var backdrop = canvasGo.GetComponent<Image>();
                backdrop.color = new Color32(8, 12, 18, 255);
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
                var art = new GameObject("PosterArt", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
                art.transform.SetParent(canvasGo.transform, false);
                art.rectTransform.anchorMin = Vector2.zero;
                art.rectTransform.anchorMax = Vector2.one;
                art.rectTransform.offsetMin = art.rectTransform.offsetMax = Vector2.zero;
                art.texture = poster;
                art.raycastTarget = false;
                var fit = art.gameObject.AddComponent<AspectRatioFitter>();
                fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
                fit.aspectRatio = 16f / 9f;

                var veil = new GameObject("Veil", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                veil.transform.SetParent(canvasGo.transform, false);
                veil.rectTransform.anchorMin = Vector2.zero;
                veil.rectTransform.anchorMax = Vector2.one;
                veil.rectTransform.offsetMin = veil.rectTransform.offsetMax = Vector2.zero;
                veil.color = new Color(0.02f, 0.04f, 0.07f, 0.30f);
                veil.raycastTarget = false;

                var panel = new GameObject("InfoPanel", typeof(RectTransform), typeof(Image), typeof(Outline), typeof(Shadow)).GetComponent<Image>();
                panel.transform.SetParent(canvasGo.transform, false);
                var panelRect = panel.rectTransform;
                panelRect.anchorMin = new Vector2(0.05f, 0.14f);
                panelRect.anchorMax = new Vector2(0.56f, 0.84f);
                panelRect.offsetMin = panelRect.offsetMax = Vector2.zero;
                panel.color = new Color32(12, 18, 26, 236);
                panel.raycastTarget = false;
                var panelOutline = panel.GetComponent<Outline>();
                panelOutline.effectColor = new Color32(98, 126, 156, 120);
                panelOutline.effectDistance = new Vector2(1, -1);
                panelOutline.useGraphicAlpha = false;
                var panelShadow = panel.GetComponent<Shadow>();
                panelShadow.effectColor = new Color(0, 0, 0, 0.35f);
                panelShadow.effectDistance = new Vector2(0, -10);
                panelShadow.useGraphicAlpha = false;

                var accent = new GameObject("Accent", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                accent.transform.SetParent(panel.transform, false);
                accent.rectTransform.anchorMin = new Vector2(0, 1);
                accent.rectTransform.anchorMax = new Vector2(1, 1);
                accent.rectTransform.pivot = new Vector2(0.5f, 1);
                accent.rectTransform.sizeDelta = new Vector2(0, 4);
                accent.rectTransform.anchoredPosition = Vector2.zero;
                accent.color = MirageMenuPalette.Gold;
                accent.raycastTarget = false;

                Font font = menu.playMapNameText != null ? menu.playMapNameText.font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

                var eyebrow = MirageHudExtras.AddLabel(panel.transform, "Eyebrow", font, 18,
                    new Vector2(.5f, 1f), new Vector2(0, -34), new Vector2(820, 28), TextAnchor.MiddleCenter);
                eyebrow.text = training ? "MODO DE TREINO" : "PREPARANDO OPERAÇÃO";
                eyebrow.color = MirageMenuPalette.Gold;
                eyebrow.fontStyle = FontStyle.Bold;

                var title = MirageHudExtras.AddLabel(panel.transform, "Map", font, 62,
                    new Vector2(.5f, 1f), new Vector2(0, -96), new Vector2(860, 110), TextAnchor.MiddleCenter);
                title.resizeTextForBestFit = true;
                title.resizeTextMinSize = 28;
                title.resizeTextMaxSize = 62;
                title.text = MirageHudExtras.Plain(map, 48).ToUpperInvariant();
                title.color = MirageMenuPalette.Paper;
                title.fontStyle = FontStyle.Bold;

                var objective = MirageHudExtras.AddLabel(panel.transform, "Objective", font, 22,
                    new Vector2(.5f, .62f), new Vector2(0, 0), new Vector2(820, 40), TextAnchor.MiddleCenter);
                objective.color = new Color32(210, 224, 236, 240);
                objective.text = ObjectiveLine(id);

                var tipBox = new GameObject("TipBox", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                tipBox.transform.SetParent(panel.transform, false);
                tipBox.rectTransform.anchorMin = new Vector2(.5f, .46f);
                tipBox.rectTransform.anchorMax = new Vector2(.5f, .46f);
                tipBox.rectTransform.sizeDelta = new Vector2(860, 96);
                tipBox.rectTransform.anchoredPosition = Vector2.zero;
                tipBox.color = new Color32(24, 34, 46, 220);
                tipBox.raycastTarget = false;

                var tip = MirageHudExtras.AddLabel(tipBox.transform, "Tip", font, 24,
                    new Vector2(.5f, .5f), Vector2.zero, new Vector2(800, 84), TextAnchor.MiddleCenter);
                tip.text = MirageMapPoster.Tip(id);
                tip.horizontalOverflow = HorizontalWrapMode.Wrap;
                tip.verticalOverflow = VerticalWrapMode.Overflow;
                tip.color = MirageMenuPalette.Paper;

                var callout = MirageHudExtras.AddLabel(panel.transform, "Callout", font, 18,
                    new Vector2(.5f, .28f), new Vector2(0, 0), new Vector2(820, 60), TextAnchor.MiddleCenter);
                callout.color = new Color32(166, 188, 206, 235);
                callout.horizontalOverflow = HorizontalWrapMode.Wrap;
                callout.verticalOverflow = VerticalWrapMode.Overflow;
                callout.text = CalloutLine(id);

                var phaseStrip = new GameObject("PhaseStrip", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                phaseStrip.transform.SetParent(panel.transform, false);
                phaseStrip.rectTransform.anchorMin = new Vector2(.5f, 0f);
                phaseStrip.rectTransform.anchorMax = new Vector2(.5f, 0f);
                phaseStrip.rectTransform.pivot = new Vector2(.5f, 0f);
                phaseStrip.rectTransform.sizeDelta = new Vector2(420, 54);
                phaseStrip.rectTransform.anchoredPosition = new Vector2(0, 34);
                phaseStrip.color = new Color32(255, 176, 72, 28);
                phaseStrip.raycastTarget = false;

                var phase = MirageHudExtras.AddLabel(phaseStrip.transform, "Phase", font, 20,
                    new Vector2(.5f, .5f), Vector2.zero, new Vector2(400, 42), TextAnchor.MiddleCenter);
                phase.text = "PREPARANDO O MAPA";
                phase.color = MirageMenuPalette.Gold;
                phase.fontStyle = FontStyle.Bold;

                var foot = MirageHudExtras.AddLabel(canvasGo.transform, "Footer", font, 16,
                    new Vector2(.5f, 0f), new Vector2(0, 40), new Vector2(760, 28), TextAnchor.MiddleCenter);
                foot.text = "MIRAGE UNITY  /  BRIEFING TÁTICO DA ARENA";
                foot.color = new Color32(220, 228, 236, 210);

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
                case "training": return "MODO TREINO  |  MOVIMENTO, SPRAY E UTILITÁRIOS";
                case "mirage": return "OBJETIVO  |  PLANTE / DEFUSE A C4 NOS SITES A OU B";
                case "vertigo": return "OBJETIVO  |  CONTROLE VERTICAL E ROTAÇÕES RÁPIDAS";
                case "cache": return "OBJETIVO  |  DISPUTA DE MID E EXECUÇÕES COORDENADAS";
                case "reactor": return "OBJETIVO  |  CONTROLE DE ÁREAS E TEMPO DE BOMBA";
                default: return "OBJETIVO  |  ENTRE NA PARTIDA E DOMINE O MAPA";
            }
        }

        private static string CalloutLine(string id)
        {
            switch ((id ?? "").ToLowerInvariant())
            {
                case "training": return "CALLOUTS: ALVO  •  PISTA  •  ESCADA  •  PLATAFORMA";
                case "mirage": return "CALLOUTS: PALACE  •  JUNGLE  •  CONNECTOR  •  A SITE  •  B APPS";
                case "vertigo": return "CALLOUTS: RAMP  •  A SITE  •  MID  •  STAIRS  •  B SITE";
                case "cache": return "CALLOUTS: A MAIN  •  FORKLIFT  •  MID  •  HIGHWAY  •  B HEAVEN";
                case "reactor": return "CALLOUTS: LOBBY  •  HEAVEN  •  RAMP  •  A  •  B  •  VENT";
                default: return "CALLOUTS: USE O RADAR E O PING PARA COMUNICAR";
            }
        }
    }
}
