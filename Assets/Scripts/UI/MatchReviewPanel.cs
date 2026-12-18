using System.Text;
using CS2Prototype.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CS2Prototype.UI
{
    /// <summary>Bounded paged journal (no live review overlay). Uses the existing Canvas/EventSystem.</summary>
    public sealed class MatchReviewPanel : MonoBehaviour
    {
        private const int EventsPerPage = 8;

        private static readonly Color BackdropColor = new Color(0.02f, 0.03f, 0.05f, 0.72f);
        private static readonly Color PanelColor = new Color(0.05f, 0.08f, 0.12f, 0.985f);
        private static readonly Color CardColor = new Color(0.09f, 0.13f, 0.18f, 0.96f);
        private static readonly Color CardAltColor = new Color(0.07f, 0.11f, 0.16f, 0.96f);
        private static readonly Color AccentColor = new Color(0.34f, 0.74f, 1f, 1f);
        private static readonly Color AccentSoftColor = new Color(0.20f, 0.36f, 0.52f, 1f);
        private static readonly Color TextColor = new Color(0.92f, 0.95f, 0.98f, 1f);
        private static readonly Color MutedColor = new Color(0.68f, 0.76f, 0.84f, 1f);
        private static readonly Color GoodColor = new Color(0.55f, 0.90f, 0.68f, 1f);
        private static readonly Color WarnColor = new Color(1f, 0.80f, 0.42f, 1f);

        private MainMenuController _menu;
        private GameManager _game;
        private MatchReviewCollector _collector;
        private MatchReviewStore _store;
        private GameObject _panel;
        private GameObject _previousFocus;
        private Button _closeButton;
        private Text _header;
        private Text _subHeader;
        private Text _summary;
        private Text _events;
        private Text _pageLabel;
        private Text _deathLabel;
        private Text _status;
        private MatchReviewDeathMap _map;
        private MatchReviewRecord _shown;
        private MatchReviewRecord _pendingSnapshot;
        private int _index;
        private int _eventPage;
        private int _deathIndex;
        private bool _pending;
        private CursorLockMode _oldLock;
        private bool _oldCursor;
        private readonly StringBuilder _builder = new StringBuilder(2048);

        internal static MatchReviewPanel Install(MainMenuController menu, Font font)
        {
            if (menu == null)
                return null;
            Canvas canvas = menu.GetComponentInParent<Canvas>();
            if (canvas == null)
                return null;

            MatchReviewPanel current = canvas.GetComponentInChildren<MatchReviewPanel>(true);
            if (current != null)
            {
                current._menu = menu;
                if (current._game == null)
                    current._game = FindFirstObjectByType<GameManager>();
                if (current._store == null)
                    current._store = new MatchReviewStore(MatchReviewStore.DefaultPath);
                current.BindCollector(FindFirstObjectByType<MatchReviewCollector>());
                return current;
            }

            var go = new GameObject("MatchReviewPresenter", typeof(RectTransform), typeof(MatchReviewPanel));
            go.transform.SetParent(canvas.transform, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            MatchReviewPanel panel = go.GetComponent<MatchReviewPanel>();
            panel._menu = menu;
            panel._game = FindFirstObjectByType<GameManager>();
            panel._store = new MatchReviewStore(MatchReviewStore.DefaultPath);
            panel.Build(font);
            panel.BindCollector(FindFirstObjectByType<MatchReviewCollector>());
            return panel;
        }

        internal void BindCollector(MatchReviewCollector collector)
        {
            if (_collector == collector)
                return;
            if (_collector != null)
                _collector.ReviewReady -= OnReviewReady;
            _collector = collector;
            if (_collector != null)
                _collector.ReviewReady += OnReviewReady;
        }

        private void OnReviewReady(MatchReviewRecord record)
        {
            _pendingSnapshot = record.Copy();
            _pending = true;
        }

        public bool CanShow => _game == null || MatchReviewCollector.CanPresent(_game.CurrentRoundPhase);

        public void ShowLatest()
        {
            if (!CanShow || _panel == null)
                return;

            _store.Load();
            if (_pendingSnapshot != null)
            {
                _store.Add(_pendingSnapshot, false);
                _pendingSnapshot = null;
            }

            _index = 0;
            _eventPage = 0;
            _deathIndex = 0;
            _pending = false;

            if (!_panel.activeSelf)
            {
                _oldLock = Cursor.lockState;
                _oldCursor = Cursor.visible;
                _previousFocus = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            }

            transform.SetAsLastSibling();
            _panel.SetActive(true);
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            if (_closeButton != null)
                _closeButton.Select();
            ShowRecord();
        }

        private void Update()
        {
            if (_panel == null)
                return;
            if (_panel.activeSelf && !CanShow)
            {
                Close();
                return;
            }
            if (_pending && CanShow)
                ShowLatest();
            if (_panel.activeSelf)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.JoystickButton1))
                    Close();
            }
        }

        private void Close()
        {
            if (_panel == null || !_panel.activeSelf)
                return;
            _panel.SetActive(false);
            if (EventSystem.current != null && _previousFocus != null && _previousFocus.activeInHierarchy)
                EventSystem.current.SetSelectedGameObject(_previousFocus);
            _previousFocus = null;
            if (_menu == null || !_menu.IsInMenuOrPaused)
            {
                Cursor.lockState = _oldLock;
                Cursor.visible = _oldCursor;
            }
        }

        private void Build(Font font)
        {
            _panel = MakePanel(transform, "PostMatchReview", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, BackdropColor);

            RectTransform card = MakePanel(_panel.transform, "Card", new Vector2(0.06f, 0.08f), new Vector2(0.94f, 0.92f), Vector2.zero, Vector2.zero, PanelColor).GetComponent<RectTransform>();
            AddOutline(card.gameObject, new Color(0.20f, 0.33f, 0.45f, 0.9f), 2f);

            // Header
            RectTransform header = MakePanel(card, "Header", new Vector2(0f, 0.88f), new Vector2(1f, 1f), Vector2.zero, Vector2.zero, new Color(0.07f, 0.12f, 0.18f, 1f)).GetComponent<RectTransform>();
            _header = MakeText(header, "Title", font, 30, FontStyle.Bold, TextAnchor.MiddleLeft, TextColor);
            Stretch(_header.rectTransform, new Vector2(0.03f, 0.15f), new Vector2(0.72f, 0.85f));
            _subHeader = MakeText(header, "Subtitle", font, 15, FontStyle.Normal, TextAnchor.MiddleLeft, MutedColor);
            Stretch(_subHeader.rectTransform, new Vector2(0.03f, 0.0f), new Vector2(0.72f, 0.35f));
            _subHeader.text = "Histórico local de sessões encerradas. Sem dados ao vivo e sem posição de inimigos.";

            _closeButton = MakeButton(header, "Close", font, "FECHAR", new Vector2(0.86f, 0.22f), new Vector2(0.97f, 0.78f), Close, new Color(0.20f, 0.28f, 0.36f, 1f));

            // Left column: summary + events
            RectTransform summaryCard = MakePanel(card, "SummaryCard", new Vector2(0.025f, 0.56f), new Vector2(0.61f, 0.84f), Vector2.zero, Vector2.zero, CardColor).GetComponent<RectTransform>();
            MakeSectionTitle(summaryCard, font, "RESUMO DA SESSÃO");
            _summary = MakeText(summaryCard, "Summary", font, 18, FontStyle.Normal, TextAnchor.UpperLeft, TextColor);
            Stretch(_summary.rectTransform, new Vector2(0.03f, 0.06f), new Vector2(0.97f, 0.78f));
            _summary.horizontalOverflow = HorizontalWrapMode.Wrap;
            _summary.verticalOverflow = VerticalWrapMode.Truncate;

            RectTransform eventsCard = MakePanel(card, "EventsCard", new Vector2(0.025f, 0.14f), new Vector2(0.61f, 0.53f), Vector2.zero, Vector2.zero, CardAltColor).GetComponent<RectTransform>();
            MakeSectionTitle(eventsCard, font, "EVENTOS REGISTRADOS");
            _events = MakeText(eventsCard, "Events", font, 17, FontStyle.Normal, TextAnchor.UpperLeft, TextColor);
            Stretch(_events.rectTransform, new Vector2(0.03f, 0.18f), new Vector2(0.97f, 0.80f));
            _events.horizontalOverflow = HorizontalWrapMode.Wrap;
            _events.verticalOverflow = VerticalWrapMode.Truncate;

            _pageLabel = MakeText(eventsCard, "EventPage", font, 14, FontStyle.Bold, TextAnchor.MiddleCenter, MutedColor);
            Stretch(_pageLabel.rectTransform, new Vector2(0.36f, 0.04f), new Vector2(0.64f, 0.16f));
            MakeButton(eventsCard, "PrevEvents", font, "◀ EVENTOS", new Vector2(0.03f, 0.04f), new Vector2(0.24f, 0.16f), () =>
            {
                _eventPage = Mathf.Max(0, _eventPage - 1);
                RefreshEvents();
            }, AccentSoftColor);
            MakeButton(eventsCard, "NextEvents", font, "EVENTOS ▶", new Vector2(0.76f, 0.04f), new Vector2(0.97f, 0.16f), () =>
            {
                if (_shown != null)
                    _eventPage = Mathf.Min((_shown.events.Count - 1) / EventsPerPage, _eventPage + 1);
                RefreshEvents();
            }, AccentSoftColor);

            // Right column: map + death details
            RectTransform mapCard = MakePanel(card, "MapCard", new Vector2(0.63f, 0.30f), new Vector2(0.975f, 0.84f), Vector2.zero, Vector2.zero, CardColor).GetComponent<RectTransform>();
            MakeSectionTitle(mapCard, font, "SUAS MORTES NO MAPA (ESQUEMÁTICO)");
            GameObject mapRoot = new GameObject("OwnDeathSchematic", typeof(RectTransform), typeof(CanvasRenderer), typeof(MatchReviewDeathMap));
            RectTransform mapRect = (RectTransform)mapRoot.transform;
            mapRect.SetParent(mapCard, false);
            Stretch(mapRect, new Vector2(0.04f, 0.20f), new Vector2(0.96f, 0.82f));
            _map = mapRoot.GetComponent<MatchReviewDeathMap>();
            _map.raycastTarget = false;

            MakeButton(mapCard, "FloorDown", font, "ANDAR INFERIOR", new Vector2(0.04f, 0.05f), new Vector2(0.34f, 0.16f), () => { _map.SetFloor(-1); RefreshDeath(); }, new Color(0.16f, 0.24f, 0.33f, 1f));
            MakeButton(mapCard, "FloorMain", font, "PRINCIPAL", new Vector2(0.36f, 0.05f), new Vector2(0.64f, 0.16f), () => { _map.SetFloor(0); RefreshDeath(); }, new Color(0.16f, 0.24f, 0.33f, 1f));
            MakeButton(mapCard, "FloorUp", font, "ANDAR ALTO", new Vector2(0.66f, 0.05f), new Vector2(0.96f, 0.16f), () => { _map.SetFloor(1); RefreshDeath(); }, new Color(0.16f, 0.24f, 0.33f, 1f));

            RectTransform deathCard = MakePanel(card, "DeathCard", new Vector2(0.63f, 0.14f), new Vector2(0.975f, 0.28f), Vector2.zero, Vector2.zero, CardAltColor).GetComponent<RectTransform>();
            MakeSectionTitle(deathCard, font, "DETALHE DA MORTE");
            _deathLabel = MakeText(deathCard, "DeathLabel", font, 16, FontStyle.Normal, TextAnchor.UpperLeft, TextColor);
            Stretch(_deathLabel.rectTransform, new Vector2(0.03f, 0.10f), new Vector2(0.69f, 0.72f));
            _deathLabel.horizontalOverflow = HorizontalWrapMode.Wrap;
            _deathLabel.verticalOverflow = VerticalWrapMode.Truncate;
            MakeButton(deathCard, "PrevDeath", font, "◀ MORTE", new Vector2(0.71f, 0.52f), new Vector2(0.97f, 0.82f), () => { _deathIndex = Mathf.Max(0, _deathIndex - 1); SelectDeath(); }, AccentSoftColor);
            MakeButton(deathCard, "NextDeath", font, "MORTE ▶", new Vector2(0.71f, 0.14f), new Vector2(0.97f, 0.44f), () =>
            {
                if (_shown != null && _shown.ownDeaths.Count > 0)
                    _deathIndex = Mathf.Min(_shown.ownDeaths.Count - 1, _deathIndex + 1);
                SelectDeath();
            }, AccentSoftColor);

            // Bottom navigation / status
            RectTransform bottom = MakePanel(card, "Bottom", new Vector2(0f, 0f), new Vector2(1f, 0.11f), Vector2.zero, Vector2.zero, new Color(0.06f, 0.10f, 0.14f, 1f)).GetComponent<RectTransform>();
            MakeButton(bottom, "Older", font, "◀ SESSÃO ANTERIOR", new Vector2(0.025f, 0.20f), new Vector2(0.20f, 0.80f), () =>
            {
                if (_store.Count > 0)
                    _index = Mathf.Min(_store.Count - 1, _index + 1);
                ResetPages();
            }, new Color(0.16f, 0.24f, 0.33f, 1f));
            MakeButton(bottom, "Newer", font, "SESSÃO MAIS NOVA ▶", new Vector2(0.215f, 0.20f), new Vector2(0.40f, 0.80f), () =>
            {
                _index = Mathf.Max(0, _index - 1);
                ResetPages();
            }, new Color(0.16f, 0.24f, 0.33f, 1f));

            _status = MakeText(bottom, "Status", font, 14, FontStyle.Normal, TextAnchor.MiddleLeft, MutedColor);
            Stretch(_status.rectTransform, new Vector2(0.42f, 0.10f), new Vector2(0.98f, 0.90f));
            _status.horizontalOverflow = HorizontalWrapMode.Wrap;
            _status.verticalOverflow = VerticalWrapMode.Truncate;

            _panel.SetActive(false);
        }

        private void ResetPages()
        {
            _eventPage = 0;
            _deathIndex = 0;
            ShowRecord();
        }

        private void ShowRecord()
        {
            _shown = _store.Get(_index);
            if (_shown == null)
            {
                _header.text = "REVISÃO PÓS-PARTIDA";
                _summary.text = "Nenhuma sessão encerrada registrada ainda.\n\nQuando uma partida ou sessão observada terminar, o resumo aparecerá aqui.\nTreinos não entram neste histórico.";
                _events.text = "Sem eventos para mostrar.";
                _pageLabel.text = "0/0";
                _deathLabel.text = "Sem posições de morte disponíveis.";
                _map.Bind(null);
                _status.text = _store.LastError ?? "Histórico local limitado a 12 sessões.";
                return;
            }

            MatchReviewRecord r = _shown;
            _header.text = $"{MapCallouts.MapName(r.mapId)}  •  {EndLabel(r.end)}";
            _subHeader.text = $"Sessão {_index + 1} de {_store.Count}  •  {FormatOrigin(r.origin)}";

            string score = r.scoreKnown ? $"CT {r.ctScore} x {r.tScore} T" : "Placar final indisponível";
            string kills = r.killsKnown ? r.kills.ToString() : "indisponível";
            string deaths = r.deathsKnown ? r.deaths.ToString() : "indisponível";
            string dealt = r.damageDealtKnown ? $"{r.damageDealt:0.##} PV" + (r.damageDealtComplete ? "" : " (parcial)") : "indisponível";
            string taken = r.damageReceivedKnown ? $"{r.damageReceived:0.##} PV" : "indisponível";
            string utility = r.utilityKnown
                ? $"Utilitários: {r.flashHits} inimigo(s) atingido(s) por flash  •  HE/fogo: {r.grenadeDamage:0.#} PV"
                : "Utilitários: indisponíveis";

            _builder.Clear();
            _builder.Append("Fonte: ").Append(FormatOrigin(r.origin)).Append('\n');
            _builder.Append("Cobertura: ").Append(r.IsPartial ? "Parcial" : "Desde o início").Append('\n');
            _builder.Append("Placar: ").Append(score).Append('\n');
            _builder.Append("Kills: ").Append(kills).Append("    Mortes: ").Append(deaths).Append('\n');
            _builder.Append("Dano causado: ").Append(dealt).Append("    Dano recebido: ").Append(taken).Append('\n');
            _builder.Append("Rodadas observadas: ").Append(r.firstRound).Append("–").Append(r.lastRound)
                .Append("    Tempo observado: ").Append(r.durationSeconds.ToString("0")).Append(" s").Append('\n');
            _builder.Append(utility);
            _summary.text = _builder.ToString();

            _map.Bind(r);
            SelectDeath();
            RefreshEvents();

            string persistenceError = _collector != null ? _collector.LastPersistenceError ?? _store.LastError : _store.LastError;
            _builder.Clear();
            _builder.Append(persistenceError != null
                ? "Falha de persistência: " + MatchReviewText.Plain(persistenceError, 120)
                : "Histórico local, não é rating autenticado. O mapa é esquemático e mostra apenas suas mortes registradas.");
            if (r.startedLate)
                _builder.Append("  •  Coleta iniciada com a sessão em andamento.");
            if (r.eventsTruncated || r.deathsTruncated)
                _builder.Append("  •  Lista limitada; alguns detalhes foram truncados.");
            _status.text = _builder.ToString();
        }

        private void RefreshEvents()
        {
            if (_shown == null)
            {
                _events.text = "Sem eventos para mostrar.";
                _pageLabel.text = "0/0";
                return;
            }

            _builder.Clear();
            int start = _eventPage * EventsPerPage;
            int end = Mathf.Min(start + EventsPerPage, _shown.events.Count);
            for (int i = start; i < end; i++)
            {
                MatchReviewEvent e = _shown.events[i];
                _builder.Append("R").Append(e.round).Append(_shown.roundClock ? "  +" : "  ")
                    .Append(e.seconds.ToString("0.0")).Append("s   ")
                    .Append(EventLabel(e.kind));
                if (e.health > 0f)
                    _builder.Append("  (").Append(e.health.ToString("0.##")).Append(" PV)");
                string detail = MatchReviewText.Plain(e.detail, 64);
                if (!string.IsNullOrEmpty(detail))
                    _builder.Append("  —  ").Append(detail);
                _builder.Append('\n');
            }

            if (_builder.Length == 0)
                _builder.Append("Nenhum evento registrado nesta sessão.");

            _events.text = _builder.ToString();
            int pageCount = Mathf.Max(1, Mathf.CeilToInt(_shown.events.Count / (float)EventsPerPage));
            _pageLabel.text = $"{Mathf.Clamp(_eventPage + 1, 1, pageCount)}/{pageCount}";
        }

        private void SelectDeath()
        {
            if (_shown != null && _shown.ownDeaths.Count > 0)
            {
                _deathIndex = Mathf.Clamp(_deathIndex, 0, _shown.ownDeaths.Count - 1);
                _map.SetFloor(MapCallouts.FloorForLocal(_shown.mapId, _shown.ownDeaths[_deathIndex].localPosition));
            }
            RefreshDeath();
        }

        private void RefreshDeath()
        {
            if (_shown == null)
            {
                _deathLabel.text = "Sem dados.";
                return;
            }

            string floor = _map.SelectedFloor < 0 ? "inferior" : (_map.SelectedFloor > 0 ? "alto" : "principal");
            _builder.Clear();
            _builder.Append("Andar: ").Append(floor).Append("  •  Pontos visíveis: ").Append(_map.VisibleDeathCount).Append('\n');

            if (_shown.ownDeaths.Count == 0)
            {
                _builder.Append("Sem posições de morte disponíveis para esta sessão.");
                _deathLabel.text = _builder.ToString();
                return;
            }

            MatchReviewDeath death = _shown.ownDeaths[Mathf.Clamp(_deathIndex, 0, _shown.ownDeaths.Count - 1)];
            _builder.Append("Morte ").Append(_deathIndex + 1).Append('/').Append(_shown.ownDeaths.Count)
                .Append("  •  Rodada ").Append(death.round)
                .Append("  •  ").Append(death.seconds.ToString("0.0")).Append("s").Append('\n');
            _builder.Append(MatchReviewText.Plain(death.callout, 64));
            _deathLabel.text = _builder.ToString();
        }

        private static string EndLabel(MatchReviewEnd end)
        {
            switch (end)
            {
                case MatchReviewEnd.Completed: return "ENCERRADA";
                case MatchReviewEnd.LeftSession: return "SAÍDA / PARCIAL";
                case MatchReviewEnd.Disconnected: return "DESCONECTADA / PARCIAL";
                case MatchReviewEnd.Replaced: return "SUBSTITUÍDA / PARCIAL";
                case MatchReviewEnd.ApplicationQuit: return "APLICATIVO FECHADO / PARCIAL";
                default: return "INTERROMPIDA / PARCIAL";
            }
        }

        private static string FormatOrigin(MatchReviewOrigin origin)
        {
            return origin == MatchReviewOrigin.LocalObserved
                ? "Local observado"
                : "Online confirmado pelo host";
        }

        private static string EventLabel(MatchReviewEventKind kind)
        {
            switch (kind)
            {
                case MatchReviewEventKind.DamageDealt: return "Dano causado";
                case MatchReviewEventKind.DamageReceived: return "Dano recebido";
                case MatchReviewEventKind.HostDamageReceipt: return "Recibo do host";
                case MatchReviewEventKind.Kill: return "Eliminação";
                case MatchReviewEventKind.Plant: return "Plantio";
                case MatchReviewEventKind.Defuse: return "Desarme";
                case MatchReviewEventKind.Death: return "Morte";
                case MatchReviewEventKind.RoundObserved: return "Rodada";
                default: return "Encerramento";
            }
        }

        private static void MakeSectionTitle(RectTransform parent, Font font, string title)
        {
            Text label = MakeText(parent, "SectionTitle", font, 14, FontStyle.Bold, TextAnchor.MiddleLeft, AccentColor);
            Stretch(label.rectTransform, new Vector2(0.03f, 0.82f), new Vector2(0.97f, 0.98f));
            label.text = title;
        }

        private static GameObject MakePanel(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;
            go.GetComponent<Image>().color = color;
            return go;
        }

        private static Text MakeText(RectTransform parent, string name, Font font, int size, FontStyle style, TextAnchor anchor, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            Text text = go.GetComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.fontStyle = style;
            text.alignment = anchor;
            text.color = color;
            text.supportRichText = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            return text;
        }

        private static Button MakeButton(RectTransform parent, string name, Font font, string label, Vector2 anchorMin, Vector2 anchorMax, UnityEngine.Events.UnityAction action, Color color)
        {
            GameObject go = MakePanel(parent, name, anchorMin, anchorMax, Vector2.zero, Vector2.zero, color);
            Button button = go.AddComponent<Button>();
            button.targetGraphic = go.GetComponent<Image>();
            button.onClick.AddListener(action);
            AddOutline(go, new Color(1f, 1f, 1f, 0.08f), 1f);

            Text text = MakeText(go.GetComponent<RectTransform>(), "Label", font, 15, FontStyle.Bold, TextAnchor.MiddleCenter, TextColor);
            Stretch(text.rectTransform, Vector2.zero, Vector2.one);
            text.text = label;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            return button;
        }

        private static void AddOutline(GameObject go, Color color, float distance)
        {
            Outline outline = go.AddComponent<Outline>();
            outline.effectColor = color;
            outline.effectDistance = new Vector2(distance, -distance);
        }

        private static void Stretch(RectTransform rt, Vector2 anchorMin, Vector2 anchorMax)
        {
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        private void OnDestroy()
        {
            if (_collector != null)
                _collector.ReviewReady -= OnReviewReady;
        }
    }
}

