using CS2Prototype.Core;
using CS2Prototype.Multiplayer;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static CS2Prototype.UI.MirageMenuPalette;

namespace CS2Prototype.UI
{
    [DisallowMultipleComponent]
    public sealed class MiragePauseDesign : MonoBehaviour
    {
        private MainMenuController controller;
        private GameManager game;
        private RectTransform surface, card, accentBar, divider;
        private Text eyebrow, title, mode, context, note;
        private Button[] actions;
        private CanvasGroup fade;
        private Rect previous;
        private int visibleMask = -1;
        private float refreshAt;

        internal void Setup(MainMenuController menu)
        {
            controller = menu;
            surface = transform as RectTransform;
            card = transform.Find("PauseBox") as RectTransform;
            if (surface == null || card == null) { enabled = false; return; }
            game = FindFirstObjectByType<GameManager>();
            var oldTitle = card.Find("PauseTitle")?.GetComponent<Text>();
            var font = oldTitle != null ? oldTitle.font : menu.playMapNameText?.font;
            if (oldTitle != null) oldTitle.gameObject.SetActive(false);

            ColorSurface(surface, new Color32(4, 8, 14, 178));
            ColorSurface(card, new Color32(14, 20, 28, 248));
            AddOutline(card.gameObject, new Color32(96, 126, 156, 110), new Vector2(1, -1));
            AddShadow(card.gameObject, new Color(0, 0, 0, 0.35f), new Vector2(0, -8));

            var top = card.Find("PauseTopAccent");
            if (top != null) { ColorSurface(top, Gold); accentBar = top as RectTransform; }
            else accentBar = Box(card, "PauseTopAccent", Gold);

            eyebrow = TextAt(card, "PauseEyebrow", font, "MIRAGE  /  CONTROLE DA SESSÃO", 14, Gold, 44, 34, 430, 24);
            eyebrow.fontStyle = FontStyle.Bold;
            title = TextAt(card, "PauseHeading", font, "PAUSA", 54, Paper, 42, 68, 430, 64);
            title.fontStyle = FontStyle.Bold;
            title.resizeTextForBestFit = true;
            title.resizeTextMinSize = 30;
            title.resizeTextMaxSize = 54;
            mode = TextAt(card, "PauseMode", font, "", 15, Teal, 44, 138, 430, 26);
            mode.fontStyle = FontStyle.Bold;
            context = TextAt(card, "PauseCurrentMap", font, "", 18, Quiet, 44, 172, 430, 30);
            divider = Box(card, "PauseDivider", new Color32(94, 120, 146, 160));
            note = TextAt(card, "PauseFooter", font, "", 13, Quiet, 44, 586, 430, 44);
            note.horizontalOverflow = HorizontalWrapMode.Wrap;
            note.verticalOverflow = VerticalWrapMode.Overflow;

            actions = new[] { menu.resumeBtn, menu.pauseSettingsBtn, menu.pauseKeybindsBtn,
                menu.pauseCopyCodeBtn, menu.backToMenuBtn, menu.pauseQuitBtn };
            string[] labels = { "CONTINUAR", "AJUSTES E MIRA", "CONTROLES", "COPIAR CONVITE", "VOLTAR AO MENU", "SAIR DO JOGO" };
            for (int i = 0; i < actions.Length; i++)
            {
                Color fill = i == 0 ? Gold : (i == 5 ? new Color32(74, 36, 44, 255) : (i == 3 ? new Color32(34, 62, 78, 255) : Card));
                Style(actions[i], labels[i], fill, i == 0 ? Ink : Paper);
            }

            fade = card.GetComponent<CanvasGroup>();
            if (fade == null) fade = card.gameObject.AddComponent<CanvasGroup>();
            ReadSession();
            Relayout();
        }

        private void OnEnable()
        {
            if (controller == null) return;
            if (fade != null) fade.alpha = .66f;
            refreshAt = 0;
            visibleMask = -1;
            if (EventSystem.current != null && controller.resumeBtn != null
                && controller.resumeBtn.gameObject.activeInHierarchy && controller.resumeBtn.IsInteractable())
                EventSystem.current.SetSelectedGameObject(controller.resumeBtn.gameObject);
        }

        private void LateUpdate()
        {
            if (card == null || actions == null) return;
            if (Time.unscaledTime >= refreshAt)
            {
                refreshAt = Time.unscaledTime + .35f;
                ReadSession();
            }
            int mask = 0;
            for (int i = 0; i < actions.Length; i++) if (actions[i] != null && actions[i].gameObject.activeSelf) mask |= 1 << i;
            if (mask != visibleMask || previous != surface.rect) Relayout();
            if (fade != null && fade.alpha < 1f)
                fade.alpha = Mathf.MoveTowards(fade.alpha, 1f, Time.unscaledDeltaTime * 2.8f);
        }

        private void Relayout()
        {
            previous = surface.rect;
            float w = previous.width, h = previous.height;
            if (w < 1 || h < 1) return;
            float scale = Mathf.Clamp(Mathf.Min((w - 40f) / 540f, (h - 40f) / 680f), .05f, 1f);
            card.anchorMin = card.anchorMax = new Vector2(w >= 1120 ? Mathf.Max(.20f, (270f * scale + 24) / w) : .5f, .5f);
            card.pivot = new Vector2(.5f, .5f);
            card.anchoredPosition = Vector2.zero;
            card.sizeDelta = new Vector2(540, 680);
            card.localScale = new Vector3(scale, scale, 1);
            if (accentBar != null) Position(accentBar, 0, 0, 540, 5);
            Position(divider, 44, 220, 452, 1);
            visibleMask = 0;
            int row = 0;
            for (int i = 0; i < actions.Length; i++)
            {
                var action = actions[i];
                if (action == null || !action.gameObject.activeSelf) continue;
                visibleMask |= 1 << i;
                Position(action.transform as RectTransform, 44, 244 + row++ * 58, 452, 48);
                var label = action.GetComponentInChildren<Text>(true);
                if (label != null) { label.alignment = TextAnchor.MiddleCenter; label.fontStyle = FontStyle.Bold; }
            }
            float noteY = 244 + row * 58 + 20;
            Position(note.rectTransform, 44, Mathf.Min(noteY, 610), 452, 52);
        }

        private void ReadSession()
        {
            if (title == null) return;
            bool online = game?.IsOnlineMatch == true || OnlineMultiplayerManager.Instance?.IsOnlineActive == true;
            title.text = online ? "MENU DA PARTIDA" : "PAUSA";
            mode.text = online ? "●  AO VIVO  /  A PARTIDA CONTINUA" : "●  SESSÃO LOCAL  /  JOGO PAUSADO";
            mode.color = online ? Gold : Teal;
            string map = game?.ActiveMap?.displayName ?? "MIRAGE";
            int round = game?.RoundNumber ?? 0;
            context.text = round > 0 ? $"{map.ToUpperInvariant()}   •   RODADA {round:00}" : map.ToUpperInvariant();
            note.text = online
                ? "A rodada continua enquanto este menu estiver aberto. Feche para voltar aos controles."
                : "A sessão local está pausada. Ajuste suas opções e continue quando estiver pronto.";
        }
    }
}
