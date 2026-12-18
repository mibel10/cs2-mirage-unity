using System;
using CS2Prototype.Core;
using UnityEngine;
using UnityEngine.UI;

namespace CS2Prototype.UI
{
    // Intentionally binds the existing live preview and sliders instead of creating a second editor.
    internal static class MirageHudSettings
    {
        public static void Bind(MainMenuController menu, Action refresh)
        {
            if (menu.settingsTabPanel == null) return;
            Transform panel = menu.settingsTabPanel.transform;
            if (panel.Find("MirageCrosshairPreset") != null) return;
            Font font = menu.chGapValueText != null ? menu.chGapValueText.font : null;
            int preset = -1;
            string[] names = { "CLÁSSICA", "DINÂMICA", "COMPACTA" };
            Text presetLabel = null, outlineLabel = null, alphaLabel = null, rangeLabel = null;
            Text radarNames = null, radarZoom = null;

            void RefreshExtras()
            {
                menu.chSizeSlider?.SetValueWithoutNotify(GameSettingsManager.CrosshairSize);
                menu.chThickSlider?.SetValueWithoutNotify(GameSettingsManager.CrosshairThickness);
                menu.chGapSlider?.SetValueWithoutNotify(GameSettingsManager.CrosshairGap);
                refresh();
                ApplyPreviewGeometry(menu);
                if (presetLabel != null)
                    presetLabel.text = preset < 0 ? "APLICAR PREDEFINIÇÃO" : "PREDEFINIÇÃO: " + names[preset];
                if (outlineLabel != null)
                    outlineLabel.text = GameSettingsManager.CrosshairOutline ? "CONTORNO: SIM" : "CONTORNO: NÃO";
                if (alphaLabel != null)
                    alphaLabel.text = $"EQUIPE: {GameSettingsManager.TeamMarkerOpacity:P0}";
                if (rangeLabel != null)
                    rangeLabel.text = $"ALCANCE: {GameSettingsManager.TeamMarkerRange:F0} m";
                if (radarNames != null) radarNames.text = "NOMES RADAR: " + (GameSettingsManager.RadarCalloutsEnabled ? "SIM" : "NÃO");
                if (radarZoom != null) radarZoom.text = $"ZOOM RADAR: {GameSettingsManager.RadarZoom:0.0}x";
                MirageHudExtras.ApplyOutline(menu.previewChTop);
                MirageHudExtras.ApplyOutline(menu.previewChBottom);
                MirageHudExtras.ApplyOutline(menu.previewChLeft);
                MirageHudExtras.ApplyOutline(menu.previewChRight);
                MirageHudExtras.ApplyOutline(menu.previewChDot);
            }

            presetLabel = Button(panel, "MirageCrosshairPreset", font, new Vector2(955, -538), new Vector2(250, 42), () =>
            {
                preset = (preset + 1) % names.Length;
                GameSettingsManager.ApplyCrosshairPreset(preset);
                RefreshExtras();
            });
            outlineLabel = Button(panel, "MirageCrosshairOutline", font, new Vector2(685, -592), new Vector2(250, 42), () =>
            {
                GameSettingsManager.ToggleCrosshairOutline();
                RefreshExtras();
            });
            alphaLabel = Button(panel, "MirageTeamAlpha", font, new Vector2(146, -602), new Vector2(226, 42), () =>
            {
                GameSettingsManager.CycleTeamMarkerOpacity();
                RefreshExtras();
            });
            rangeLabel = Button(panel, "MirageTeamRange", font, new Vector2(386, -602), new Vector2(226, 42), () =>
            {
                GameSettingsManager.CycleTeamMarkerRange();
                RefreshExtras();
            });
            Text netLabel = null;
            void RefreshNet() => netLabel.text = PlayerPrefs.GetInt(HUDController.NetPanelPreference, 0) == 0
                ? "DIAGNÓSTICO DE REDE: NÃO" : "DIAGNÓSTICO DE REDE: SIM";
            netLabel = Button(panel, "MirageNetworkDiagnostics", font, new Vector2(955, -592), new Vector2(250, 42), () =>
            {
                int next = PlayerPrefs.GetInt(HUDController.NetPanelPreference, 0) == 0 ? 1 : 0;
                PlayerPrefs.SetInt(HUDController.NetPanelPreference, next);
                PlayerPrefs.Save();
                RefreshNet();
            });
            radarNames = Button(panel, "Radar names", font, new Vector2(105, -650), new Vector2(146, 36), () =>
            {
                GameSettingsManager.ToggleRadarCallouts(); RefreshExtras();
            });
            radarZoom = Button(panel, "Radar zoom", font, new Vector2(263, -650), new Vector2(146, 36), () =>
            {
                GameSettingsManager.CycleRadarZoom(); RefreshExtras();
            });
            Button(panel, "Match review history", font, new Vector2(421, -650), new Vector2(146, 36), () =>
                MatchReviewPanel.Install(menu, font)?.ShowLatest()).text = "REVISÕES";
            CrosshairProfilePanel.Install(menu, font, RefreshExtras);
            RefreshNet();
            RefreshExtras();
        }

        private static void ApplyPreviewGeometry(MainMenuController menu)
        {
            float bar = Mathf.Max(1, Mathf.Round(GameSettingsManager.CrosshairSize * 3));
            float thickness = Mathf.Max(2, Mathf.Round(GameSettingsManager.CrosshairThickness * 4));
            CrosshairProfile profile = GameSettingsManager.CurrentCrosshairProfile;
            float gap = profile.BarOffset(GameSettingsManager.CrosshairGap * 2);
            float dot = Mathf.Clamp(thickness + 1, 4, 8);
            var center = new Vector2(0.5f, 0.5f);
            if (menu.previewChTop != null) menu.previewChTop.sizeDelta = new Vector2(thickness, bar);
            if (menu.previewChBottom != null) menu.previewChBottom.sizeDelta = new Vector2(thickness, bar);
            if (menu.previewChLeft != null) menu.previewChLeft.sizeDelta = new Vector2(bar, thickness);
            if (menu.previewChRight != null) menu.previewChRight.sizeDelta = new Vector2(bar, thickness);
            if (menu.previewChDot != null) menu.previewChDot.sizeDelta = new Vector2(dot, dot);
            SetAnchored(menu.previewChTop, center, new Vector2(0, gap));
            SetAnchored(menu.previewChBottom, center, new Vector2(0, -gap));
            SetAnchored(menu.previewChLeft, center, new Vector2(-gap, 0));
            SetAnchored(menu.previewChRight, center, new Vector2(gap, 0));
            SetAnchored(menu.previewChDot, center, Vector2.zero);
        }

        private static void SetAnchored(RectTransform rect, Vector2 anchor, Vector2 position)
        {
            if (rect == null) return;
            rect.anchorMin = rect.anchorMax = anchor;
            rect.anchoredPosition = position;
        }

        public static Text Button(Transform parent, string name, Font font, Vector2 anchoredPosition, Vector2 size, Action onClick,
            Vector2? anchor = null)
        {
            var root = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            root.transform.SetParent(parent, false);
            var rect = (RectTransform)root.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = anchor ?? new Vector2(0, 1);
            rect.anchoredPosition = anchoredPosition;
            rect.sizeDelta = size;
            var button = root.GetComponent<Button>();
            var graphic = root.GetComponent<Image>();
            graphic.color = MirageMenuPalette.Card;
            button.targetGraphic = graphic;
            button.onClick.AddListener(() => onClick?.Invoke());
            MirageMenuPalette.Style(button, name, MirageMenuPalette.Card, MirageMenuPalette.Paper);

            var labelNode = new GameObject("Label", typeof(RectTransform), typeof(Text));
            labelNode.transform.SetParent(root.transform, false);
            var label = labelNode.GetComponent<Text>();
            label.font = font;
            label.alignment = TextAnchor.MiddleCenter;
            label.fontSize = 13;
            label.fontStyle = FontStyle.Bold;
            label.color = MirageMenuPalette.Paper;
            label.raycastTarget = false;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 10;
            label.resizeTextMaxSize = 16;
            var labelRect = (RectTransform)labelNode.transform;
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = new Vector2(10, 4);
            labelRect.offsetMax = new Vector2(-10, -4);
            return label;
        }

        public static void Install() { }
        public static void Init() { }
        public static void Apply() { }
    }
}
