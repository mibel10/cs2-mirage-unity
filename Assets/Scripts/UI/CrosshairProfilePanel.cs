using System;
using CS2Prototype.Core;
using UnityEngine;
using UnityEngine.EventSystems;

namespace CS2Prototype.UI
{
    /// <summary>Sharing is an extension of (not a replacement for) the original live editor.</summary>
    public sealed class CrosshairProfilePanel : MonoBehaviour
    {
        private GameObject _panel;
        private GameObject _previousFocus;
        private UnityEngine.UI.Button _closeButton;
        private UnityEngine.UI.InputField _code;
        private UnityEngine.UI.Text _status;
        private Action _refresh;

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
            _panel = new GameObject("CrosshairProfileShare", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            var root = (RectTransform)_panel.transform;
            root.SetParent(transform, false);
            root.anchorMin = Vector2.zero; root.anchorMax = Vector2.one;
            root.offsetMin = root.offsetMax = Vector2.zero;
            root.GetComponent<UnityEngine.UI.Image>().color = new Color(.035f, .055f, .08f, .99f);
            MirageHudExtras.AddLabel(root, "Title", font, 27, new Vector2(.5f, .8f), Vector2.zero,
                new Vector2(950, 48), TextAnchor.MiddleCenter).text = "COMPARTILHAR MIRA · VERSÃO 1";
            MirageHudExtras.AddLabel(root, "Description", font, 17, new Vector2(.5f, .7f), Vector2.zero,
                new Vector2(950, 60), TextAnchor.MiddleCenter).text =
                "Formato próprio MIRAGE-CH/1 (não é um código do CS).\nImportação inválida não altera a mira. Seus outros ajustes são preservados.";

            var inputRoot = new GameObject("ProfileCode", typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.InputField));
            var rect = (RectTransform)inputRoot.transform;
            rect.SetParent(root, false); rect.anchorMin = new Vector2(.08f, .42f); rect.anchorMax = new Vector2(.92f, .6f);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            inputRoot.GetComponent<UnityEngine.UI.Image>().color = new Color(.12f, .17f, .23f);
            var text = MirageHudExtras.AddLabel(rect, "Text", font, 18, new Vector2(.5f, .5f), Vector2.zero,
                new Vector2(900, 90), TextAnchor.MiddleLeft);
            text.rectTransform.anchorMin = Vector2.zero; text.rectTransform.anchorMax = Vector2.one;
            text.rectTransform.offsetMin = new Vector2(14, 8); text.rectTransform.offsetMax = new Vector2(-14, -8);
            text.verticalOverflow = VerticalWrapMode.Truncate;
            _code = inputRoot.GetComponent<UnityEngine.UI.InputField>();
            _code.textComponent = text; _code.targetGraphic = inputRoot.GetComponent<UnityEngine.UI.Image>();
            _code.characterLimit = CrosshairProfile.MaxCodeLength;
            _code.lineType = UnityEngine.UI.InputField.LineType.MultiLineNewline;
            _code.contentType = UnityEngine.UI.InputField.ContentType.Standard;
            _status = MirageHudExtras.AddLabel(root, "Status", font, 17, new Vector2(.5f, .34f), Vector2.zero,
                new Vector2(980, 50), TextAnchor.MiddleCenter);
            MirageHudSettings.Button(root, "Copy", font, new Vector2(-310, 0), new Vector2(192, 42), () =>
            {
                _code.text = GameSettingsManager.ExportCrosshair();
                GUIUtility.systemCopyBuffer = _code.text;
                _status.text = "Mira atual exportada e copiada.";
            }, new Vector2(.5f, .23f)).text = "EXPORTAR / COPIAR";
            MirageHudSettings.Button(root, "Paste", font, new Vector2(-100, 0), new Vector2(192, 42), () =>
            {
                string clipboard = GUIUtility.systemCopyBuffer;
                if (clipboard != null && clipboard.Length <= CrosshairProfile.MaxCodeLength) _code.text = clipboard;
                else _status.text = "Código excede o limite de 256 caracteres.";
            }, new Vector2(.5f, .23f)).text = "COLAR";
            MirageHudSettings.Button(root, "Import", font, new Vector2(110, 0), new Vector2(192, 42), () =>
            {
                if (!GameSettingsManager.TryImportCrosshair(_code.text, out string error)) { _status.text = error; return; }
                _refresh?.Invoke();
                _status.text = "Mira importada. A prévia e o HUD usam este mesmo perfil.";
            }, new Vector2(.5f, .23f)).text = "IMPORTAR";
            var closeLabel = MirageHudSettings.Button(root, "Close", font, new Vector2(320, 0), new Vector2(192, 42), Close,
                new Vector2(.5f, .23f));
            closeLabel.text = "VOLTAR AO EDITOR";
            _closeButton = closeLabel.GetComponentInParent<UnityEngine.UI.Button>();
            _panel.SetActive(false);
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
