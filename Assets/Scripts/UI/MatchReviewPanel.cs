using System.Text;
using CS2Prototype.Core;
using UnityEngine;
using UnityEngine.EventSystems;

namespace CS2Prototype.UI
{
    /// <summary>Bounded paged journal (no live review overlay). Uses the existing Canvas/EventSystem.</summary>
    public sealed class MatchReviewPanel : MonoBehaviour
    {
        private const int EventsPerPage = 8;
        private MainMenuController _menu;
        private GameManager _game;
        private MatchReviewCollector _collector;
        private MatchReviewStore _store;
        private GameObject _panel;
        private GameObject _previousFocus;
        private UnityEngine.UI.Button _closeButton;
        private UnityEngine.UI.Text _header, _summary, _events, _pageLabel, _deathLabel, _status;
        private MatchReviewDeathMap _map;
        private MatchReviewRecord _shown;
        private MatchReviewRecord _pendingSnapshot;
        private int _index, _eventPage, _deathIndex;
        private bool _pending;
        private CursorLockMode _oldLock;
        private bool _oldCursor;
        private readonly StringBuilder _builder = new StringBuilder(2048);

        internal static MatchReviewPanel Install(MainMenuController menu, Font font)
        {
            if (menu == null) return null;
            var canvas = menu.GetComponentInParent<Canvas>();
            if (canvas == null) return null;
            var current = canvas.GetComponentInChildren<MatchReviewPanel>(true);
            if (current != null)
            {
                current._menu = menu;
                if (current._game == null) current._game = FindFirstObjectByType<GameManager>();
                if (current._store == null) current._store = new MatchReviewStore(MatchReviewStore.DefaultPath);
                current.BindCollector(FindFirstObjectByType<MatchReviewCollector>());
                return current;
            }
            var go = new GameObject("MatchReviewPresenter", typeof(RectTransform), typeof(MatchReviewPanel));
            go.transform.SetParent(canvas.transform, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
            var panel = go.GetComponent<MatchReviewPanel>();
            panel._menu = menu;
            panel._game = FindFirstObjectByType<GameManager>();
            panel._store = new MatchReviewStore(MatchReviewStore.DefaultPath);
            panel.Build(font);
            panel.BindCollector(FindFirstObjectByType<MatchReviewCollector>());
            return panel;
        }

        internal void BindCollector(MatchReviewCollector collector)
        {
            if (_collector == collector) return;
            if (_collector != null) _collector.ReviewReady -= OnReviewReady;
            _collector = collector;
            if (_collector != null) _collector.ReviewReady += OnReviewReady;
        }

        private void OnReviewReady(MatchReviewRecord record)
        {
            _pendingSnapshot = record.Copy();
            _pending = true;
        }

        public bool CanShow => _game == null || MatchReviewCollector.CanPresent(_game.CurrentRoundPhase);

        public void ShowLatest()
        {
            if (!CanShow || _panel == null) return;
            _store.Load();
            if (_pendingSnapshot != null) { _store.Add(_pendingSnapshot, false); _pendingSnapshot = null; }
            _index = _eventPage = _deathIndex = 0; _pending = false;
            if (!_panel.activeSelf)
            {
                _oldLock = Cursor.lockState; _oldCursor = Cursor.visible;
                _previousFocus = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            }
            transform.SetAsLastSibling(); _panel.SetActive(true);
            Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
            if (_closeButton != null) _closeButton.Select();
            ShowRecord();
        }

        private void Update()
        {
            if (_panel == null) return;
            if (_panel.activeSelf && !CanShow) { Close(); return; }
            if (_pending && CanShow) ShowLatest();
            if (_panel.activeSelf)
            {
                Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
                if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.JoystickButton1)) Close();
            }
        }

        private void Close()
        {
            if (_panel == null || !_panel.activeSelf) return;
            _panel.SetActive(false);
            if (EventSystem.current != null && _previousFocus != null && _previousFocus.activeInHierarchy)
                EventSystem.current.SetSelectedGameObject(_previousFocus);
            _previousFocus = null;
            if (_menu == null || !_menu.IsInMenuOrPaused) { Cursor.lockState = _oldLock; Cursor.visible = _oldCursor; }
        }

        private void Build(Font font)
        {
            _panel = new GameObject("PostMatchReview", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            var root = (RectTransform)_panel.transform;
            root.SetParent(transform, false);
            root.anchorMin = new Vector2(.07f, .10f); root.anchorMax = new Vector2(.93f, .88f);
            root.offsetMin = root.offsetMax = Vector2.zero;
            root.GetComponent<UnityEngine.UI.Image>().color = new Color(.025f, .043f, .064f, .995f);
            UnityEngine.UI.Text Label(string name, int size, Vector2 min, Vector2 max)
            {
                var label = MirageHudExtras.AddLabel(root, name, font, size, Vector2.zero, Vector2.zero,
                    new Vector2(100, 30), TextAnchor.UpperLeft);
                label.rectTransform.anchorMin = min; label.rectTransform.anchorMax = max;
                label.rectTransform.offsetMin = new Vector2(12, 0); label.rectTransform.offsetMax = new Vector2(-12, 0);
                label.verticalOverflow = VerticalWrapMode.Truncate;
                return label;
            }
            _header = Label("Title", 26, new Vector2(.02f, .9f), new Vector2(.86f, .98f));
            _summary = Label("Observed metrics", 17, new Vector2(.02f, .58f), new Vector2(.60f, .88f));
            _events = Label("Events", 16, new Vector2(.02f, .17f), new Vector2(.60f, .56f));
            _pageLabel = Label("Event page", 14, new Vector2(.22f, .095f), new Vector2(.48f, .145f));
            _deathLabel = Label("Death description", 15, new Vector2(.61f, .15f), new Vector2(.98f, .235f));
            _status = Label("Journal status", 13, new Vector2(.02f, .015f), new Vector2(.98f, .065f));
            Label("Spatial title", 19, new Vector2(.61f, .80f), new Vector2(.98f, .88f)).text = "SUAS MORTES · MAPA ESQUEMÁTICO";
            var mapRoot = new GameObject("Own death schematic", typeof(RectTransform), typeof(CanvasRenderer), typeof(MatchReviewDeathMap));
            var mapRect = (RectTransform)mapRoot.transform; mapRect.SetParent(root, false);
            mapRect.anchorMin = new Vector2(.62f, .32f); mapRect.anchorMax = new Vector2(.97f, .79f);
            mapRect.offsetMin = mapRect.offsetMax = Vector2.zero;
            _map = mapRoot.GetComponent<MatchReviewDeathMap>(); _map.raycastTarget = false;
            UnityEngine.UI.Text Button(string name, string text, float x, float y, float width, UnityEngine.Events.UnityAction action)
            {
                var label = MirageHudSettings.Button(root, name, font, Vector2.zero, new Vector2(width, 36), action, new Vector2(x, y));
                label.text = text;
                return label;
            }
            _closeButton = Button("Close", "FECHAR", .94f, .94f, 120, Close).GetComponentInParent<UnityEngine.UI.Button>();
            Button("Older", "‹ SESSÃO", .08f, .1f, 134, () => { if (_store.Count > 0) _index = Mathf.Min(_store.Count - 1, _index + 1); ResetPages(); });
            Button("Newer", "SESSÃO ›", .18f, .1f, 134, () => { _index = Mathf.Max(0, _index - 1); ResetPages(); });
            Button("Previous events", "‹ EVENTOS", .40f, .1f, 132, () => { _eventPage = Mathf.Max(0, _eventPage - 1); RefreshEvents(); });
            Button("Next events", "EVENTOS ›", .51f, .1f, 132, () =>
            { if (_shown != null) _eventPage = Mathf.Min((_shown.events.Count - 1) / EventsPerPage, _eventPage + 1); RefreshEvents(); });
            Button("Lower floor", "INFERIOR", .67f, .1f, 120, () => { _map.SetFloor(-1); RefreshDeath(); });
            Button("Main floor", "PRINCIPAL", .78f, .1f, 120, () => { _map.SetFloor(0); RefreshDeath(); });
            Button("Upper floor", "ALTO", .89f, .1f, 120, () => { _map.SetFloor(1); RefreshDeath(); });
            Button("Previous death", "‹ MORTE", .70f, .265f, 120, () => { _deathIndex = Mathf.Max(0, _deathIndex - 1); SelectDeath(); });
            Button("Next death", "MORTE ›", .87f, .265f, 120, () =>
            { if (_shown != null && _shown.ownDeaths.Count > 0) _deathIndex = Mathf.Min(_shown.ownDeaths.Count - 1, _deathIndex + 1); SelectDeath(); });
            _panel.SetActive(false);
        }

        private void ResetPages() { _eventPage = _deathIndex = 0; ShowRecord(); }
        private void ShowRecord()
        {
            _shown = _store.Get(_index);
            if (_shown == null)
            {
                _header.text = "REVISÃO PÓS-PARTIDA";
                _summary.text = "Nenhuma sessão encerrada registrada.\nTreinos não entram neste histórico.";
                _events.text = _pageLabel.text = _deathLabel.text = "";
                _map.Bind(null); _status.text = _store.LastError ?? "Histórico local limitado a 12 sessões.";
                return;
            }
            var r = _shown;
            _header.text = $"{MapCallouts.MapName(r.mapId)} · {EndLabel(r.end)} · {_index + 1}/{_store.Count}";
            string source = r.origin == MatchReviewOrigin.LocalObserved ? "LOCAL OBSERVADO" : "ONLINE · CONFIRMADO PELO HOST DA SESSÃO";
            string score = r.scoreKnown ? $"CT {r.ctScore} : {r.tScore} T" : "placar final indisponível";
            string kills = r.killsKnown ? r.kills.ToString() : "indisponíveis";
            string deaths = r.deathsKnown ? r.deaths.ToString() : "indisponíveis";
            string dealt = r.damageDealtKnown ? $"{r.damageDealt:0.##} PV" + (r.damageDealtComplete ? "" : " (parcial)") : "indisponível";
            string taken = r.damageReceivedKnown ? $"{r.damageReceived:0.##} PV" : "indisponível";
            _summary.text = source + " · " + (r.IsPartial ? "COBERTURA PARCIAL" : "DESDE O INÍCIO") + "\n" + score +
                $"\nKills: {kills}   ·   Mortes: {deaths}\nDano causado: {dealt}   ·   Recebido: {taken}" +
                $"\nRodadas observadas: {r.firstRound}–{r.lastRound}   ·   {r.durationSeconds:0}s observados" +
                (r.utilityKnown ? $"\nFlashes · {r.flashHits} inimigos atingidos   |   HE e fogo · {r.grenadeDamage:0.#} PV" : "\nUtilitários indisponíveis");
            _map.Bind(r); SelectDeath(); RefreshEvents();
            string persistenceError = _collector != null ? _collector.LastPersistenceError ?? _store.LastError : _store.LastError;
            _status.text = (persistenceError != null ? "Falha de persistência: " + MatchReviewText.Plain(persistenceError, 120) :
                "Histórico local, não rating autenticado. Áreas sem geometria detalhada; + = sua morte registrada.") +
                (r.startedLate ? " · Coleta iniciada com a sessão em andamento." : "") +
                (r.eventsTruncated || r.deathsTruncated ? " · Lista limitada; detalhes incompletos." : "");
        }

        private void RefreshEvents()
        {
            if (_shown == null) return;
            _builder.Clear();
            int start = _eventPage * EventsPerPage;
            for (int i = start; i < Mathf.Min(start + EventsPerPage, _shown.events.Count); i++)
            {
                var e = _shown.events[i];
                _builder.Append("R").Append(e.round).Append(_shown.roundClock ? "  +" : "  ").Append(e.seconds.ToString("0.0")).Append("s  ")
                    .Append(EventLabel(e.kind));
                if (e.health > 0) _builder.Append(" ").Append(e.health.ToString("0.##")).Append(" PV");
                _builder.Append(" · ").Append(MatchReviewText.Plain(e.detail, 55)).Append('\n');
            }
            _events.text = _builder.ToString();
            _pageLabel.text = $"{_eventPage + 1}/{Mathf.Max(1, Mathf.CeilToInt(_shown.events.Count / (float)EventsPerPage))}";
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
            if (_shown == null) return;
            string floor = _map.SelectedFloor < 0 ? "inferior" : _map.SelectedFloor > 0 ? "alto" : "principal";
            _deathLabel.text = $"Andar {floor} · {_map.VisibleDeathCount} pontos\n";
            if (_shown.ownDeaths.Count == 0) { _deathLabel.text += "Sem posições de morte disponíveis."; return; }
            var death = _shown.ownDeaths[Mathf.Clamp(_deathIndex, 0, _shown.ownDeaths.Count - 1)];
            _deathLabel.text += $"{_deathIndex + 1}/{_shown.ownDeaths.Count} · R{death.round} · {death.seconds:0.0}s\n" +
                MatchReviewText.Plain(death.callout, 45);
        }

        private static string EndLabel(MatchReviewEnd end) => end switch
        {
            MatchReviewEnd.Completed => "ENCERRADA", MatchReviewEnd.LeftSession => "SAÍDA / PARCIAL",
            MatchReviewEnd.Disconnected => "DESCONECTADA / PARCIAL", MatchReviewEnd.Replaced => "SUBSTITUÍDA / PARCIAL",
            MatchReviewEnd.ApplicationQuit => "APLICATIVO FECHADO / PARCIAL", _ => "INTERROMPIDA / PARCIAL"
        };
        private static string EventLabel(MatchReviewEventKind kind) => kind switch
        {
            MatchReviewEventKind.DamageDealt => "Dano causado", MatchReviewEventKind.DamageReceived => "Dano recebido",
            MatchReviewEventKind.HostDamageReceipt => "Recibo host", MatchReviewEventKind.Kill => "Kill",
            MatchReviewEventKind.Plant => "Plantio", MatchReviewEventKind.Defuse => "Desarme",
            MatchReviewEventKind.Death => "Morte", MatchReviewEventKind.RoundObserved => "Rodada", _ => "Encerramento"
        };
        private void OnDestroy() { if (_collector != null) _collector.ReviewReady -= OnReviewReady; }
    }
}
