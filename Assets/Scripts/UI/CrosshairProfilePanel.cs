using System;
using CS2Prototype.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CS2Prototype.UI
{
    /// <summary>Sharing is an extension of (not a replacement for) the original live editor.</summary>
    public sealed class CrosshairProfilePanel : MonoBehaviour
    {
        private GameObject _panel;
        private GameObject _previousFocus;
        private Button _closeButton;
        private InputField _code;
        private Text _status;
        private Action _refresh;
        private RectTransform _previewTop, _previewBottom, _previewLeft, _previewRight, _previewDot;
        private Text _previewHint;
        private float _simSpread;
        private float _nextSimShot;

        internal static void Install(MainMenuController menu, Font font, Action refresh)
        {
            if (menu.settingsTabPanel == null || menu.settingsTabPanel.GetComponent<CrosshairProfilePanel>() != null) return;
            var owner = menu.settingsTabPanel.AddComponent<CrosshairProfilePanel>();
            owner._refresh = refresh;
            var preview = menu.previewChTop != null ? menu.previewChTop.parent : menu.settingsTabPanel.transform;
            MirageHudSettings.Button(preview, "Compartilhar mira", font, new Vector2(-94, -18), new Vector2(180, 28),
                owner.Open, new Vector2(1, 1)).text = "IMPORTAR / EXPORTAR";
            owner.Build(font);
        }

        private void Build(Font font)
        {
            _panel = new GameObject("CrosshairProfileShare", typeof(RectTransform), typeof(Image));
            var root = (RectTransform)_panel.transform;
            root.SetParent(transform, false);
            root.anchorMin = Vector2.zero; root.anchorMax = Vector2.one;
            root.offsetMin = root.offsetMax = Vector2.zero;
            root.GetComponent<Image>().color = new Color(.035f, .055f, .08f, .99f);
            MirageHudExtras.AddLabel(root, "Title", font, 27, new Vector2(.5f, .9f), Vector2.zero,
                new Vector2(950, 48), TextAnchor.MiddleCenter).text = "COMPARTILHAR MIRA / PREVIEW AO VIVO";
            MirageHudExtras.AddLabel(root, "Description", font, 17, new Vector2(.5f, .82f), Vector2.zero,
                new Vector2(950, 60), TextAnchor.MiddleCenter).text =
                "Formato proprio MIRAGE-CH/1. Importacao invalida nao altera a mira.\nPreview simula gap de movimento/disparo para ajuste rapido.";

            // Live preview (UI 12)
            var previewBox = new GameObject("LivePreview", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            previewBox.transform.SetParent(root, false);
            var pr = previewBox.rectTransform;
            pr.anchorMin = new Vector2(.68f, .40f); pr.anchorMax = new Vector2(.92f, .74f); pr.offsetMin = pr.offsetMax = Vector2.zero;
            previewBox.color = new Color(0.08f, 0.10f, 0.12f, 1f);
            _previewHint = MirageHudExtras.AddLabel(pr, "Hint", font, 14, new Vector2(.5f, 0f), new Vector2(0, 14), new Vector2(260, 24), TextAnchor.MiddleCenter);
            _previewHint.text = "simulacao: parado / andando / tiro";
            _previewTop = MakePreviewBar(pr, "Top");
            _previewBottom = MakePreviewBar(pr, "Bottom");
            _previewLeft = MakePreviewBar(pr, "Left");
            _previewRight = MakePreviewBar(pr, "Right");
            _previewDot = MakePreviewBar(pr, "Dot");

            var inputRoot = new GameObject("ProfileCode", typeof(RectTransform), typeof(Image), typeof(InputField));
            var rect = (RectTransform)inputRoot.transform;
            rect.SetParent(root, false); rect.anchorMin = new Vector2(.08f, .42f); rect.anchorMax = new Vector2(.64f, .6f);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            inputRoot.GetComponent<Image>().color = new Color(.12f, .17f, .23f);
            var text = MirageHudExtras.AddLabel(rect, "Text", font, 18, new Vector2(.5f, .5f), Vector2.zero,
                new Vector2(700, 90), TextAnchor.MiddleLeft);
            text.rectTransform.anchorMin = Vector2.zero; text.rectTransform.anchorMax = Vector2.one;
            text.rectTransform.offsetMin = new Vector2(14, 8); text.rectTransform.offsetMax = new Vector2(-14, -8);
            text.verticalOverflow = VerticalWrapMode.Truncate;
            _code = inputRoot.GetComponent<InputField>();
            _code.textComponent = text; _code.targetGraphic = inputRoot.GetComponent<Image>();
            _code.characterLimit = CrosshairProfile.MaxCodeLength;
            _code.lineType = InputField.LineType.MultiLineNewline;
            _code.contentType = InputField.ContentType.Standard;
            _status = MirageHudExtras.AddLabel(root, "Status", font, 17, new Vector2(.5f, .30f), Vector2.zero,
                new Vector2(980, 50), TextAnchor.MiddleCenter);
            MirageHudSettings.Button(root, "Copy", font, new Vector2(-310, 0), new Vector2(192, 42), () =>
            {
                _code.text = GameSettingsManager.ExportCrosshair();
                GUIUtility.systemCopyBuffer = _code.text;
                _status.text = "Mira atual exportada e copiada.";
            }, new Vector2(.5f, .20f)).text = "EXPORTAR / COPIAR";
            MirageHudSettings.Button(root, "Paste", font, new Vector2(-100, 0), new Vector2(192, 42), () =>
            {
                string clipboard = GUIUtility.systemCopyBuffer;
                if (clipboard != null && clipboard.Length <= CrosshairProfile.MaxCodeLength) _code.text = clipboard;
                else _status.text = "Codigo excede o limite de 256 caracteres.";
            }, new Vector2(.5f, .20f)).text = "COLAR";
            MirageHudSettings.Button(root, "Import", font, new Vector2(110, 0), new Vector2(192, 42), () =>
            {
                if (!GameSettingsManager.TryImportCrosshair(_code.text, out string error)) { _status.text = error; return; }
                _refresh?.Invoke();
                _status.text = "Mira importada. A previa e o HUD usam este mesmo perfil.";
            }, new Vector2(.5f, .20f)).text = "IMPORTAR";
            var closeLabel = MirageHudSettings.Button(root, "Close", font, new Vector2(320, 0), new Vector2(192, 42), Close,
                new Vector2(.5f, .20f));
            closeLabel.text = "VOLTAR AO EDITOR";
            _closeButton = closeLabel.GetComponentInParent<Button>();
            _panel.SetActive(false);
        }

        private static RectTransform MakePreviewBar(RectTransform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(8, 8);
            var img = go.GetComponent<Image>();
            img.color = GameSettingsManager.CurrentCrosshairColor;
            img.raycastTarget = false;
            return rt;
        }

        private void Update()
        {
            if (_panel == null || !_panel.activeSelf) return;
            CrosshairProfile p = GameSettingsManager.CurrentCrosshairProfile;
            Color c = GameSettingsManager.CurrentCrosshairColor;
            float size = p.Size;
            float thick = p.Thickness;
            float gap = p.Gap;

            // Simulate movement/fire spread for live preview.
            float t = Time.unscaledTime;
            float move = (Mathf.Sin(t * 1.3f) * 0.5f + 0.5f); // 0..1
            bool firing = Mathf.Repeat(t, 1.2f) < 0.25f;
            if (firing && Time.unscaledTime >= _nextSimShot)
            {
                _nextSimShot = Time.unscaledTime + 0.1f;
                _simSpread = Mathf.Min(_simSpread + 2.2f, 14f);
            }
            _simSpread = Mathf.Lerp(_simSpread, 0f, Time.unscaledDeltaTime * 6f);
            float dynamicGap = gap + move * (p.Dynamic ? 10f : 0f) + _simSpread;
            if (_previewHint != null)
                _previewHint.text = firing ? "simulacao: DISPARO" : move > 0.6f ? "simulacao: ANDANDO" : "simulacao: PARADO";

            ApplyBar(_previewTop, new Vector2(thick, size), new Vector2(0, dynamicGap + size * 0.5f), c);
            ApplyBar(_previewBottom, new Vector2(thick, size), new Vector2(0, -(dynamicGap + size * 0.5f)), c);
            ApplyBar(_previewLeft, new Vector2(size, thick), new Vector2(-(dynamicGap + size * 0.5f), 0), c);
            ApplyBar(_previewRight, new Vector2(size, thick), new Vector2(dynamicGap + size * 0.5f, 0), c);
            if (_previewDot != null)
            {
                _previewDot.gameObject.SetActive(p.Dot);
                _previewDot.sizeDelta = new Vector2(thick + 1f, thick + 1f);
                _previewDot.anchoredPosition = Vector2.zero;
                var img = _previewDot.GetComponent<Image>(); if (img != null) img.color = c;
            }
        }

        private static void ApplyBar(RectTransform rt, Vector2 size, Vector2 pos, Color c)
        {
            if (rt == null) return;
            rt.sizeDelta = size;
            rt.anchoredPosition = pos;
            var img = rt.GetComponent<Image>(); if (img != null) img.color = c;
        }

        private void Open()
        {
            _previousFocus = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            _code.text = GameSettingsManager.ExportCrosshair();
            _status.text = "Exporte a mira atual ou cole um perfil para importar.";
            _panel.transform.SetAsLastSibling();
            _panel.SetActive(true);
            if (_closeButton != null) _closeButton.Select();
        }

        private void Close()
        {
            if (_panel == null) return;
            _panel.SetActive(false);
            if (EventSystem.current != null && _previousFocus != null && _previousFocus.activeInHierarchy)
                EventSystem.current.SetSelectedGameObject(_previousFocus);
            _previousFocus = null;
        }

        private void OnDisable() { if (_panel != null) _panel.SetActive(false); }
    }
}
