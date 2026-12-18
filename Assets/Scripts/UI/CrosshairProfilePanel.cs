using System;
using CS2Prototype.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CS2Prototype.UI
{
    /// <summary>
    /// Crosshair share/import panel with live preview.
    /// Extends the existing crosshair editor (does not replace it).
    /// </summary>
    public sealed class CrosshairProfilePanel : MonoBehaviour
    {
        private GameObject _panel;
        private GameObject _previousFocus;
        private Button _closeButton;
        private InputField _code;
        private Text _status;
        private Text _previewHint;
        private Text _previewMeta;
        private Action _refresh;
        private RectTransform _previewTop;
        private RectTransform _previewBottom;
        private RectTransform _previewLeft;
        private RectTransform _previewRight;
        private RectTransform _previewDot;
        private Image _previewFrame;
        private float _simSpread;
        private float _nextSimShot;

        internal static void Install(MainMenuController menu, Font font, Action refresh)
        {
            if (menu == null || menu.settingsTabPanel == null)
                return;
            if (menu.settingsTabPanel.GetComponent<CrosshairProfilePanel>() != null)
                return;

            CrosshairProfilePanel owner = menu.settingsTabPanel.AddComponent<CrosshairProfilePanel>();
            owner._refresh = refresh;

            Transform previewParent = menu.previewChTop != null ? menu.previewChTop.parent : menu.settingsTabPanel.transform;
            Text launchLabel = MirageHudSettings.Button(
                previewParent,
                "ShareCrosshair",
                font,
                new Vector2(-94f, -18f),
                new Vector2(190f, 30f),
                owner.Open,
                new Vector2(1f, 1f));
            launchLabel.text = "IMPORTAR / EXPORTAR";

            owner.Build(font);
        }

        private void Build(Font font)
        {
            _panel = new GameObject("CrosshairProfileShare", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
            RectTransform root = (RectTransform)_panel.transform;
            root.SetParent(transform, false);
            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.one;
            root.offsetMin = Vector2.zero;
            root.offsetMax = Vector2.zero;
            _panel.GetComponent<Image>().color = new Color(0.03f, 0.05f, 0.07f, 0.985f);

            // Header
            RectTransform header = MirageMenuPalette.Box(root, "Header", new Color(0f, 0f, 0f, 0f));
            header.anchorMin = new Vector2(0.06f, 0.80f);
            header.anchorMax = new Vector2(0.94f, 0.95f);
            header.offsetMin = Vector2.zero;
            header.offsetMax = Vector2.zero;

            Text eyebrow = MirageHudExtras.AddLabel(header, "Eyebrow", font, 13, new Vector2(0f, 1f), new Vector2(0f, -2f), new Vector2(420f, 20f), TextAnchor.UpperLeft);
            eyebrow.text = "PERFIL DE MIRA";
            eyebrow.color = MirageMenuPalette.Gold;

            Text title = MirageHudExtras.AddLabel(header, "Title", font, 30, new Vector2(0f, 1f), new Vector2(0f, -24f), new Vector2(760f, 42f), TextAnchor.UpperLeft);
            title.text = "COMPARTILHAR / IMPORTAR";
            title.color = MirageMenuPalette.Paper;
            title.fontStyle = FontStyle.Bold;

            Text desc = MirageHudExtras.AddLabel(header, "Description", font, 15, new Vector2(0f, 1f), new Vector2(0f, -68f), new Vector2(860f, 44f), TextAnchor.UpperLeft);
            desc.text = "Código próprio MIRAGE-CH/1. Importação inválida não altera sua mira atual. O preview simula movimento e disparo em tempo real.";
            desc.color = MirageMenuPalette.Quiet;

            // Left card: code
            RectTransform codeCard = CreateCard(root, "CodeCard", new Vector2(0.06f, 0.18f), new Vector2(0.62f, 0.76f));
            Text codeTitle = MirageHudExtras.AddLabel(codeCard, "CodeTitle", font, 18, new Vector2(0f, 1f), new Vector2(18f, -16f), new Vector2(360f, 28f), TextAnchor.UpperLeft);
            codeTitle.text = "CÓDIGO DO PERFIL";
            codeTitle.color = MirageMenuPalette.Paper;
            codeTitle.fontStyle = FontStyle.Bold;

            Text codeHint = MirageHudExtras.AddLabel(codeCard, "CodeHint", font, 13, new Vector2(0f, 1f), new Vector2(18f, -44f), new Vector2(520f, 24f), TextAnchor.UpperLeft);
            codeHint.text = "Cole um código para importar ou exporte a mira atual para compartilhar.";
            codeHint.color = MirageMenuPalette.Quiet;

            GameObject inputRoot = new GameObject("ProfileCode", typeof(RectTransform), typeof(Image), typeof(InputField));
            RectTransform inputRect = (RectTransform)inputRoot.transform;
            inputRect.SetParent(codeCard, false);
            inputRect.anchorMin = new Vector2(0.04f, 0.24f);
            inputRect.anchorMax = new Vector2(0.96f, 0.78f);
            inputRect.offsetMin = Vector2.zero;
            inputRect.offsetMax = Vector2.zero;
            Image inputBg = inputRoot.GetComponent<Image>();
            inputBg.color = new Color(0.10f, 0.14f, 0.19f, 1f);
            MirageMenuPalette.AddOutline(inputRoot, MirageMenuPalette.Line, new Vector2(1f, -1f));

            Text inputText = MirageHudExtras.AddLabel(inputRect, "Text", font, 17, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(700f, 90f), TextAnchor.UpperLeft);
            inputText.rectTransform.anchorMin = Vector2.zero;
            inputText.rectTransform.anchorMax = Vector2.one;
            inputText.rectTransform.offsetMin = new Vector2(14f, 12f);
            inputText.rectTransform.offsetMax = new Vector2(-14f, -12f);
            inputText.verticalOverflow = VerticalWrapMode.Overflow;
            inputText.color = MirageMenuPalette.Paper;

            Text placeholder = MirageHudExtras.AddLabel(inputRect, "Placeholder", font, 15, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(700f, 90f), TextAnchor.UpperLeft);
            placeholder.rectTransform.anchorMin = Vector2.zero;
            placeholder.rectTransform.anchorMax = Vector2.one;
            placeholder.rectTransform.offsetMin = new Vector2(14f, 12f);
            placeholder.rectTransform.offsetMax = new Vector2(-14f, -12f);
            placeholder.text = "MIRAGE-CH/1;...";
            placeholder.color = new Color(0.55f, 0.62f, 0.70f, 0.75f);

            _code = inputRoot.GetComponent<InputField>();
            _code.textComponent = inputText;
            _code.placeholder = placeholder;
            _code.targetGraphic = inputBg;
            _code.characterLimit = CrosshairProfile.MaxCodeLength;
            _code.lineType = InputField.LineType.MultiLineNewline;
            _code.contentType = InputField.ContentType.Standard;

            _status = MirageHudExtras.AddLabel(codeCard, "Status", font, 14, new Vector2(0f, 0f), new Vector2(18f, 58f), new Vector2(640f, 44f), TextAnchor.UpperLeft);
            _status.text = "Pronto para exportar ou importar.";
            _status.color = MirageMenuPalette.Quiet;

            // Action row
            CreateActionButton(codeCard, font, "Export", "EXPORTAR / COPIAR", new Vector2(0.04f, 0.05f), new Vector2(0.34f, 0.19f), () =>
            {
                _code.text = GameSettingsManager.ExportCrosshair();
                GUIUtility.systemCopyBuffer = _code.text;
                SetStatus("Mira atual exportada e copiada para a área de transferência.", MirageMenuPalette.Teal);
            });

            CreateActionButton(codeCard, font, "Paste", "COLAR", new Vector2(0.36f, 0.05f), new Vector2(0.54f, 0.19f), () =>
            {
                string clipboard = GUIUtility.systemCopyBuffer;
                if (string.IsNullOrEmpty(clipboard))
                {
                    SetStatus("A área de transferência está vazia.", MirageMenuPalette.Danger);
                    return;
                }
                if (clipboard.Length > CrosshairProfile.MaxCodeLength)
                {
                    SetStatus($"Código excede o limite de {CrosshairProfile.MaxCodeLength} caracteres.", MirageMenuPalette.Danger);
                    return;
                }
                _code.text = clipboard;
                SetStatus("Código colado. Revise e clique em Importar.", MirageMenuPalette.Quiet);
            });

            CreateActionButton(codeCard, font, "Import", "IMPORTAR", new Vector2(0.56f, 0.05f), new Vector2(0.74f, 0.19f), () =>
            {
                if (!GameSettingsManager.TryImportCrosshair(_code.text, out string error))
                {
                    SetStatus(string.IsNullOrEmpty(error) ? "Não foi possível importar este código." : error, MirageMenuPalette.Danger);
                    return;
                }
                _refresh?.Invoke();
                SetStatus("Mira importada com sucesso. HUD e preview atualizados.", MirageMenuPalette.Teal);
            });

            Button close = CreateActionButton(codeCard, font, "Close", "VOLTAR", new Vector2(0.76f, 0.05f), new Vector2(0.96f, 0.19f), Close);
            _closeButton = close;

            // Right card: live preview
            RectTransform previewCard = CreateCard(root, "PreviewCard", new Vector2(0.65f, 0.18f), new Vector2(0.94f, 0.76f));
            Text previewTitle = MirageHudExtras.AddLabel(previewCard, "PreviewTitle", font, 18, new Vector2(0f, 1f), new Vector2(18f, -16f), new Vector2(260f, 28f), TextAnchor.UpperLeft);
            previewTitle.text = "PREVIEW AO VIVO";
            previewTitle.color = MirageMenuPalette.Paper;
            previewTitle.fontStyle = FontStyle.Bold;

            _previewHint = MirageHudExtras.AddLabel(previewCard, "Hint", font, 13, new Vector2(0f, 1f), new Vector2(18f, -44f), new Vector2(260f, 24f), TextAnchor.UpperLeft);
            _previewHint.text = "Simulação: parado";
            _previewHint.color = MirageMenuPalette.Gold;

            RectTransform previewStage = MirageMenuPalette.Box(previewCard, "Stage", new Color(0.06f, 0.08f, 0.10f, 1f));
            previewStage.anchorMin = new Vector2(0.08f, 0.18f);
            previewStage.anchorMax = new Vector2(0.92f, 0.78f);
            previewStage.offsetMin = Vector2.zero;
            previewStage.offsetMax = Vector2.zero;
            _previewFrame = previewStage.GetComponent<Image>();
            MirageMenuPalette.AddOutline(previewStage.gameObject, new Color(0.25f, 0.35f, 0.45f, 0.9f), new Vector2(1f, -1f));

            // center guide
            Image guideH = MirageMenuPalette.ImageAt(previewStage, "GuideH", new Color(1f, 1f, 1f, 0.05f), 0f, 0f, 0f, 0f);
            RectTransform gh = guideH.rectTransform;
            gh.anchorMin = new Vector2(0.1f, 0.5f);
            gh.anchorMax = new Vector2(0.9f, 0.5f);
            gh.offsetMin = new Vector2(0f, -1f);
            gh.offsetMax = new Vector2(0f, 1f);
            Image guideV = MirageMenuPalette.ImageAt(previewStage, "GuideV", new Color(1f, 1f, 1f, 0.05f), 0f, 0f, 0f, 0f);
            RectTransform gv = guideV.rectTransform;
            gv.anchorMin = new Vector2(0.5f, 0.1f);
            gv.anchorMax = new Vector2(0.5f, 0.9f);
            gv.offsetMin = new Vector2(-1f, 0f);
            gv.offsetMax = new Vector2(1f, 0f);

            _previewTop = MakePreviewBar(previewStage, "Top");
            _previewBottom = MakePreviewBar(previewStage, "Bottom");
            _previewLeft = MakePreviewBar(previewStage, "Left");
            _previewRight = MakePreviewBar(previewStage, "Right");
            _previewDot = MakePreviewBar(previewStage, "Dot");

            _previewMeta = MirageHudExtras.AddLabel(previewCard, "Meta", font, 12, new Vector2(0.5f, 0f), new Vector2(0f, 34f), new Vector2(280f, 44f), TextAnchor.MiddleCenter);
            _previewMeta.text = "Tamanho / gap / espessura refletem a mira atual.";
            _previewMeta.color = MirageMenuPalette.Quiet;

            _panel.SetActive(false);
        }

        private static RectTransform CreateCard(RectTransform parent, string name, Vector2 anchorMin, Vector2 anchorMax)
        {
            RectTransform card = MirageMenuPalette.Box(parent, name, MirageMenuPalette.Card);
            card.anchorMin = anchorMin;
            card.anchorMax = anchorMax;
            card.offsetMin = Vector2.zero;
            card.offsetMax = Vector2.zero;
            MirageMenuPalette.AddOutline(card.gameObject, MirageMenuPalette.Line, new Vector2(1f, -1f));
            return card;
        }

        private static Button CreateActionButton(RectTransform parent, Font font, string name, string caption, Vector2 min, Vector2 max, Action onClick)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            RectTransform rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = min;
            rt.anchorMax = max;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            Image img = go.GetComponent<Image>();
            img.color = MirageMenuPalette.CardAlt;
            Button btn = go.GetComponent<Button>();
            btn.targetGraphic = img;
            btn.onClick.AddListener(() => onClick?.Invoke());

            Text label = MirageHudExtras.AddLabel(rt, "Label", font, 14, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(200f, 30f), TextAnchor.MiddleCenter);
            label.rectTransform.anchorMin = Vector2.zero;
            label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.offsetMin = Vector2.zero;
            label.rectTransform.offsetMax = Vector2.zero;
            label.text = caption;
            label.color = MirageMenuPalette.Paper;
            label.fontStyle = FontStyle.Bold;

            MirageMenuPalette.Style(btn, caption, MirageMenuPalette.CardAlt, MirageMenuPalette.Paper);
            return btn;
        }

        private static RectTransform MakePreviewBar(RectTransform parent, string name)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(8f, 8f);
            Image img = go.GetComponent<Image>();
            img.color = GameSettingsManager.CurrentCrosshairColor;
            img.raycastTarget = false;
            return rt;
        }

        private void Update()
        {
            if (_panel == null || !_panel.activeSelf)
                return;

            CrosshairProfile profile = GameSettingsManager.CurrentCrosshairProfile;
            Color color = GameSettingsManager.CurrentCrosshairColor;
            float size = Mathf.Max(2f, profile.Size);
            float thickness = Mathf.Max(1f, profile.Thickness);
            float gap = Mathf.Max(0f, profile.Gap);

            float t = Time.unscaledTime;
            float move = (Mathf.Sin(t * 1.3f) * 0.5f + 0.5f);
            bool firing = Mathf.Repeat(t, 1.2f) < 0.25f;
            if (firing && Time.unscaledTime >= _nextSimShot)
            {
                _nextSimShot = Time.unscaledTime + 0.1f;
                _simSpread = Mathf.Min(_simSpread + 2.2f, 14f);
            }
            _simSpread = Mathf.Lerp(_simSpread, 0f, Time.unscaledDeltaTime * 6f);

            float dynamicGap = gap + (profile.Dynamic ? move * 10f : 0f) + _simSpread;
            if (_previewHint != null)
            {
                _previewHint.text = firing ? "Simulação: DISPARO" : (move > 0.6f ? "Simulação: ANDANDO" : "Simulação: PARADO");
                _previewHint.color = firing ? MirageMenuPalette.Danger : (move > 0.6f ? MirageMenuPalette.Gold : MirageMenuPalette.Teal);
            }
            if (_previewMeta != null)
                _previewMeta.text = $"Tamanho {size:0}   Gap {gap:0}   Espessura {thickness:0}   {(profile.Dot ? "Ponto ON" : "Ponto OFF")}";

            ApplyBar(_previewTop, new Vector2(thickness, size), new Vector2(0f, dynamicGap + size * 0.5f), color);
            ApplyBar(_previewBottom, new Vector2(thickness, size), new Vector2(0f, -(dynamicGap + size * 0.5f)), color);
            ApplyBar(_previewLeft, new Vector2(size, thickness), new Vector2(-(dynamicGap + size * 0.5f), 0f), color);
            ApplyBar(_previewRight, new Vector2(size, thickness), new Vector2(dynamicGap + size * 0.5f, 0f), color);

            if (_previewDot != null)
            {
                _previewDot.gameObject.SetActive(profile.Dot);
                _previewDot.sizeDelta = new Vector2(thickness + 1f, thickness + 1f);
                _previewDot.anchoredPosition = Vector2.zero;
                Image dot = _previewDot.GetComponent<Image>();
                if (dot != null) dot.color = color;
            }

            if (_previewFrame != null)
                _previewFrame.color = new Color(0.06f, 0.08f, 0.10f, 1f);
        }

        private static void ApplyBar(RectTransform rect, Vector2 size, Vector2 position, Color color)
        {
            if (rect == null)
                return;
            rect.sizeDelta = size;
            rect.anchoredPosition = position;
            Image image = rect.GetComponent<Image>();
            if (image != null)
                image.color = color;
        }

        private void SetStatus(string message, Color color)
        {
            if (_status == null)
                return;
            _status.text = message;
            _status.color = color;
        }

        private void Open()
        {
            if (_panel == null)
                return;

            _previousFocus = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            _code.text = GameSettingsManager.ExportCrosshair();
            SetStatus("Mira atual exportada. Você pode copiar, colar ou importar um novo código.", MirageMenuPalette.Quiet);
            _panel.transform.SetAsLastSibling();
            _panel.SetActive(true);
            if (_closeButton != null)
                _closeButton.Select();
        }

        private void Close()
        {
            if (_panel == null)
                return;

            _panel.SetActive(false);
            if (EventSystem.current != null && _previousFocus != null && _previousFocus.activeInHierarchy)
                EventSystem.current.SetSelectedGameObject(_previousFocus);
            _previousFocus = null;
        }

        private void OnDisable()
        {
            if (_panel != null)
                _panel.SetActive(false);
        }
    }
}
