using System;
using CS2Prototype.Core;
using UnityEngine;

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
            UnityEngine.UI.Text presetLabel = null, outlineLabel = null, alphaLabel = null, rangeLabel = null;
            UnityEngine.UI.Text radarNames = null, radarZoom = null;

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
                if (radarNames != null) radarNames.text = "NOMES: " + (GameSettingsManager.RadarCalloutsEnabled ? "SIM" : "NÃO");
                if (radarZoom != null) radarZoom.text = $"RADAR: {GameSettingsManager.RadarZoom:0.0}×";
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
            UnityEngine.UI.Text netLabel = null;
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
            CrosshairProfile profile = GameSettingsManager.CurrentCrosshairProfile;
            float gap = profile.BarOffset();
            float size = profile.Size;
            float thickness = profile.Thickness;
            SetPreview(menu.previewChTop, new Vector2(thickness, size), new Vector2(0, gap));
            SetPreview(menu.previewChBottom, new Vector2(thickness, size), new Vector2(0, -gap));
            SetPreview(menu.previewChLeft, new Vector2(size, thickness), new Vector2(-gap, 0));
            SetPreview(menu.previewChRight, new Vector2(size, thickness), new Vector2(gap, 0));
            if (menu.previewChDot != null)
            {
                menu.previewChDot.gameObject.SetActive(profile.Dot);
                menu.previewChDot.sizeDelta = new Vector2(thickness + 1f, thickness + 1f);
            }
        }

        private static void SetPreview(RectTransform rect, Vector2 size, Vector2 position)
        {
            if (rect == null) return;
            rect.sizeDelta = size;
            rect.anchoredPosition = position;
        }

        internal static UnityEngine.UI.Text Button(Transform parent, string name, Font font, Vector2 pos, Vector2 dimensions,
            UnityEngine.Events.UnityAction action, Vector2? anchor = null)
        {
            var root = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Button));
            root.transform.SetParent(parent, false);
            var rt = (RectTransform)root.transform;
            rt.anchorMin = rt.anchorMax = anchor ?? new Vector2(0, 1);
            rt.anchoredPosition = pos;
            rt.sizeDelta = dimensions;
            var image = root.GetComponent<UnityEngine.UI.Image>();
            image.color = new Color(.18f, .21f, .28f, .98f);
            var b = root.GetComponent<UnityEngine.UI.Button>();
            b.targetGraphic = image;
            b.onClick.AddListener(action);
            return MirageHudExtras.AddLabel(root.transform, "Label", font, 15,
                new Vector2(.5f, .5f), Vector2.zero, dimensions - new Vector2(10, 2), TextAnchor.MiddleCenter);
        }
    }
}
