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

            void RefreshExtras()
            {
                menu.chSizeSlider?.SetValueWithoutNotify(GameSettingsManager.CrosshairSize);
                menu.chThickSlider?.SetValueWithoutNotify(GameSettingsManager.CrosshairThickness);
                menu.chGapSlider?.SetValueWithoutNotify(GameSettingsManager.CrosshairGap);
                refresh();
                if (presetLabel != null)
                    presetLabel.text = preset < 0 ? "APLICAR PREDEFINIÇÃO" : "PREDEFINIÇÃO: " + names[preset];
                if (outlineLabel != null)
                    outlineLabel.text = GameSettingsManager.CrosshairOutline ? "CONTORNO: SIM" : "CONTORNO: NÃO";
                if (alphaLabel != null)
                    alphaLabel.text = $"EQUIPE: {GameSettingsManager.TeamMarkerOpacity:P0}";
                if (rangeLabel != null)
                    rangeLabel.text = $"ALCANCE: {GameSettingsManager.TeamMarkerRange:F0} m";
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
            RefreshNet();
            RefreshExtras();
        }

        internal static Text Button(Transform parent, string name, Font font, Vector2 pos, Vector2 dimensions,
            UnityEngine.Events.UnityAction action, Vector2? anchor = null)
        {
            var root = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            root.transform.SetParent(parent, false);
            var rt = (RectTransform)root.transform;
            rt.anchorMin = rt.anchorMax = anchor ?? new Vector2(0, 1);
            rt.anchoredPosition = pos;
            rt.sizeDelta = dimensions;
            var image = root.GetComponent<Image>();
            image.color = new Color(.18f, .21f, .28f, .98f);
            var b = root.GetComponent<Button>();
            b.targetGraphic = image;
            b.onClick.AddListener(action);
            return MirageHudExtras.AddLabel(root.transform, "Label", font, 15,
                new Vector2(.5f, .5f), Vector2.zero, dimensions - new Vector2(10, 2), TextAnchor.MiddleCenter);
        }
    }
}
