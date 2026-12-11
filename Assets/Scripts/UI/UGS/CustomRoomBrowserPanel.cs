using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using CS2Prototype.Multiplayer;
using CS2Prototype.Core;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace CS2Prototype.UI.UGS
{
    // Runtime overlay so existing generated scenes do not need serialized rewiring.
    internal sealed class CustomRoomBrowserPanel : MonoBehaviour
    {
        private Font _font;
        private Func<string> _name, _team, _mapId, _mapName;
        private Action<Button> _chooseMap;
        private Text _status, _visibilityText, _selected, _map, _createLabel;
        private InputField _title;
        private Button _create, _confirm, _refresh, _pageNext, _pagePrev, _back, _mapButton, _visibilityButton;
        private Button _presetButton;
        private GameObject _previousFocus;
        private readonly List<Selectable> _navigation = new List<Selectable>(15);
        private string _lastMapName;
        private readonly Button[] _rows = new Button[6];
        private readonly Text[] _labels = new Text[6];
        private readonly List<string> _pageTokens = new List<string>();
        private MirageRoomDirectory.Page _data;
        private MirageRoomDirectory.Room _room;
        private bool _visiblePublicly = true;
        private RoomPreset _preset = RoomPreset.Competitive;
        private int _visibleGeneration, _pageIndex;
        private int _queryAttempt;
        private double _queryCooldown;
        private bool _queryRunning, _ownsAttempt;
        private const int QueryTimeoutMilliseconds = 10000;

        internal static CustomRoomBrowserPanel Mount(Transform parent, Font font, Func<string> name,
            Func<string> team, Func<string> mapId, Func<string> mapName, Action<Button> chooseMap)
        {
            var surface = new GameObject("Mirage Rooms", typeof(RectTransform), typeof(Image));
            var panel = surface.AddComponent<CustomRoomBrowserPanel>();
            panel._font = font != null ? font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            panel._name = name;
            panel._team = team;
            panel._mapId = mapId;
            panel._mapName = mapName;
            panel._chooseMap = chooseMap;
            Rect((RectTransform)surface.transform, parent, 0, 0, 1, 1);
            surface.GetComponent<Image>().color = new Color32(11, 20, 31, 255);
            panel.Build();
            surface.SetActive(false);
            return panel;
        }

        internal void Show()
        {
            if (MirageMatchPoolSelection.Current != MirageMatchPool.Open) return;
            if (!gameObject.activeSelf)
            {
                transform.SetAsLastSibling();
                _previousFocus = EventSystem.current?.currentSelectedGameObject;
                gameObject.SetActive(true);
                _pageTokens.Clear();
                _pageTokens.Add(null);
                _pageIndex = 0;
                _data = null;
                _room = null;
                _queryCooldown = 0;
                _queryRunning = false;
                _queryAttempt++;
                RefreshRows();
                LoadPage(0);
                _back.Select();
            }
        }

        internal void Hide()
        {
            if (this == null || !gameObject.activeSelf) return;
            gameObject.SetActive(false);
            if (EventSystem.current != null && _previousFocus != null && _previousFocus.activeInHierarchy)
                EventSystem.current.SetSelectedGameObject(_previousFocus);
            _previousFocus = null;
        }

        private void OnDisable()
        {
            ++_visibleGeneration;
            if (_ownsAttempt && OnlineMultiplayerManager.Instance?.IsConnecting == true)
                OnlineMultiplayerManager.Instance.Disconnect();
            _ownsAttempt = false;
        }

        private void Build()
        {
            Label("SALAS PERSONALIZADAS  /  ABERTO", 22, 0.03f, 0.88f, 0.65f, 0.99f);
            _back = Btn("VOLTAR / ENTRAR POR CÓDIGO", 0.72f, 0.90f, 0.97f, 0.98f, Hide);
            Label("CATÁLOGO DA INTERNET · UNITY RELAY", 15, 0.03f, 0.79f, 0.57f, 0.87f);
            Label("CRIAR PARTIDA", 18, 0.64f, 0.79f, 0.97f, 0.87f);

            for (int i = 0; i < _rows.Length; i++)
            {
                int row = i;
                float top = 0.77f - i * 0.089f;
                _rows[i] = Btn("", 0.03f, top - 0.077f, 0.57f, top, () => Select(row));
                _labels[i] = _rows[i].GetComponentInChildren<Text>();
                _labels[i].alignment = TextAnchor.MiddleLeft;
            }

            _refresh = Btn("ATUALIZAR", 0.03f, 0.14f, 0.23f, 0.22f, () =>
            {
                if (_queryRunning || Time.realtimeSinceStartupAsDouble < _queryCooldown) return;
                _pageTokens.Clear();
                _pageTokens.Add(null);
                LoadPage(0);
            });
            _pagePrev = Btn("ANTERIOR", 0.24f, 0.14f, 0.39f, 0.22f, () => LoadPage(_pageIndex - 1));
            _pageNext = Btn("PRÓXIMA", 0.40f, 0.14f, 0.57f, 0.22f, () => LoadPage(_pageIndex + 1));

            var input = new GameObject("Nome da sala", typeof(RectTransform), typeof(Image), typeof(InputField));
            Rect((RectTransform)input.transform, transform, 0.64f, 0.68f, 0.97f, 0.77f);
            input.GetComponent<Image>().color = new Color32(34, 46, 64, 255);
            _title = input.GetComponent<InputField>();
            _title.textComponent = Label("", 16, 0.03f, 0, 0.97f, 1, input.transform);
            _title.placeholder = Label("Nome da sala (opcional)", 14, 0.03f, 0, 0.97f, 1, input.transform);
            _title.characterLimit = 32;
            _title.targetGraphic = input.GetComponent<Image>();
            _title.lineType = InputField.LineType.SingleLine;

            _mapButton = Btn("", 0.64f, 0.57f, 0.97f, 0.66f, () => _chooseMap(_mapButton));
            _map = _mapButton.GetComponentInChildren<Text>();
            _visibilityButton = Btn("VISIBILIDADE: PÚBLICA", 0.64f, 0.46f, 0.97f, 0.55f, () =>
            {
                _visiblePublicly = !_visiblePublicly;
                _visibilityText.text = _visiblePublicly ? "VISIBILIDADE: PÚBLICA" : "VISIBILIDADE: SÓ POR CONVITE";
            });
            _visibilityText = _visibilityButton.GetComponentInChildren<Text>();
            _presetButton = Btn("PRESET: COMPETITIVE", 0.64f, 0.24f, 0.97f, 0.33f, CyclePreset);
            _create = Btn("CRIAR SALA · ATÉ 10", 0.64f, 0.35f, 0.97f, 0.44f, Create);
            _createLabel = _create.GetComponentInChildren<Text>();
            _selected = Label("Selecione uma sala para ver os detalhes.", 16, 0.64f, 0.13f, 0.97f, 0.32f);
            _confirm = Btn("ENTRAR", 0.64f, 0.035f, 0.97f, 0.12f, Join);
            _status = Label("Procurando salas…", 14, 0.03f, 0.025f, 0.57f, 0.13f);
        }

        private void Update()
        {
            if (MirageMatchPoolSelection.Current != MirageMatchPool.Open) { Hide(); return; }
            var net = OnlineMultiplayerManager.Instance;
            bool busy = net?.IsConnecting == true;
            if (_ownsAttempt)
            {
                _status.text = net?.StatusMessage ?? "Rede indisponível.";
                if (!busy) _ownsAttempt = false;
            }
            _create.interactable = net != null && !net.IsOnlineActive;
            _createLabel.text = busy ? "CANCELAR" : "CRIAR SALA · ATÉ 10";
            _confirm.interactable = net != null && !net.IsOnlineActive && !busy && _room?.Locked == false;
            bool queryReady = !_queryRunning && Time.realtimeSinceStartupAsDouble >= _queryCooldown;
            _refresh.interactable = queryReady;
            _pagePrev.interactable = queryReady && _pageIndex > 0;
            _pageNext.interactable = queryReady && _pageTokens.Count > _pageIndex + 1;
            string mapName = _mapName();
            if (_lastMapName != mapName)
            {
                _lastMapName = mapName;
                _map.text = "MAPA: " + mapName;
            }
            LimitNavigation();
        }

        private void LimitNavigation()
        {
            _navigation.Clear();
            _navigation.Add(_back);
            foreach (var row in _rows) Add(row);
            Add(_refresh); Add(_pagePrev); Add(_pageNext);
            Add(_title); Add(_mapButton); Add(_visibilityButton); Add(_presetButton); Add(_create); Add(_confirm);
            for (int i = 0; i < _navigation.Count; i++)
            {
                var view = _navigation[i];
                var up = _navigation[(i + _navigation.Count - 1) % _navigation.Count];
                var down = _navigation[(i + 1) % _navigation.Count];
                var nav = view.navigation;
                if (nav.mode == Navigation.Mode.Explicit && nav.selectOnUp == up && nav.selectOnDown == down) continue;
                nav.mode = Navigation.Mode.Explicit;
                nav.selectOnUp = nav.selectOnLeft = up;
                nav.selectOnDown = nav.selectOnRight = down;
                view.navigation = nav;
            }
            void Add(Selectable item)
            {
                if (item.isActiveAndEnabled && item.IsInteractable()) _navigation.Add(item);
            }
        }

        private void Create()
        {
            var net = OnlineMultiplayerManager.Instance;
            if (net == null) return;
            if (net.IsConnecting)
            {
                net.Disconnect();
                _status.text = "Conexão cancelada.";
                _ownsAttempt = false;
                return;
            }
            _ownsAttempt = net.CreateCustomRoom(_title.text, _visiblePublicly, _name(), _team(), _mapId(), RoomRules.ForPreset(_preset, _mapId()));
        }

        private void Join()
        {
            var net = OnlineMultiplayerManager.Instance;
            if (net != null && _room?.Locked == false && !net.IsConnecting)
            {
                _ownsAttempt = true;
                net.JoinCustomRoom(_room, _name(), _team());
            }
        }

        private void Select(int row)
        {
            if (_data == null || row >= _data.Rooms.Count) return;
            _room = _data.Rooms[row];
            _selected.text = Escape(_room.Name) + "\n" + Escape(_room.Map) + "\n" + (_room.Rules?.Summary ?? "Regras indisponíveis") + "\n" +
                _room.Players + "/" + _room.MaxPlayers + (_room.Locked ? " · sem vaga / fechada" : " · aberta");
        }

        private void CyclePreset()
        {
            _preset = (RoomPreset)(((int)_preset + 1) % 4);
            if (_presetButton != null) _presetButton.GetComponentInChildren<Text>().text = "PRESET: " + _preset.ToString().ToUpperInvariant();
        }

        private void RefreshRows()
        {
            _room = null;
            _selected.text = "Selecione uma sala para ver os detalhes.";
            for (int i = 0; i < _rows.Length; i++)
            {
                bool visible = _data != null && i < _data.Rooms.Count;
                _rows[i].gameObject.SetActive(visible);
                if (visible)
                {
                    var item = _data.Rooms[i];
                    _labels[i].text = Escape(item.Name) + "   /   " + Escape(item.Map) + "   /   " +
                        item.Players + "/" + item.MaxPlayers;
                }
            }
        }

        private async void LoadPage(int index)
        {
            if (_queryRunning || index < 0 || index >= _pageTokens.Count ||
                Time.realtimeSinceStartupAsDouble < _queryCooldown) return;
            _queryRunning = true;
            int generation = _visibleGeneration;
            int attempt = ++_queryAttempt;
            _queryCooldown = Time.realtimeSinceStartupAsDouble + 2d;
            _status.text = "Consultando salas públicas…";
            Task<MirageRoomDirectory.Page> queryTask = null;
            try
            {
                queryTask = MirageRoomDirectory.Query(_pageTokens[index]);
                Task completed = await Task.WhenAny(queryTask, Task.Delay(QueryTimeoutMilliseconds));
                if (completed != queryTask)
                {
                    if (queryTask != null)
                        _ = queryTask.ContinueWith(t => { Exception ignored = t.Exception; },
                            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously);
                    throw new TimeoutException("Room catalog query timed out.");
                }

                MirageRoomDirectory.Page next = await queryTask;
                if (this == null || generation != _visibleGeneration || attempt != _queryAttempt || !isActiveAndEnabled) return;
                _pageIndex = index;
                _data = next;
                if (_pageTokens.Count > index + 1) _pageTokens.RemoveRange(index + 1, _pageTokens.Count - index - 1);
                if (!string.IsNullOrEmpty(next.Next) && !_pageTokens.Contains(next.Next)) _pageTokens.Add(next.Next);
                RefreshRows();
                _status.text = next.Rooms.Count == 0 ? "Nenhuma sala pública compatível nesta página."
                    : "Página " + (index + 1) + " · salas públicas da mesma versão";
            }
            catch (Exception)
            {
                if (this != null && generation == _visibleGeneration && attempt == _queryAttempt && isActiveAndEnabled)
                    _status.text = "Catálogo indisponível. Verifique internet e Unity Lobby. Convites por código continuam separados.";
            }
            finally
            {
                if (this != null && attempt == _queryAttempt)
                {
                    _queryRunning = false;
                    // If the user reopened during the superseded request, reload with the new view.
                    // Bypass the cooldown set at the start of the superseded request.
                    if (generation != _visibleGeneration && isActiveAndEnabled && _data == null)
                    {
                        _queryCooldown = 0;
                        LoadPage(0);
                    }
                }
            }
        }

        private static string Escape(string value) => value ?? ""; // UGUI labels here render plain text.

        private Button Btn(string text, float x0, float y0, float x1, float y1, Action click)
        {
            var node = new GameObject("Room action", typeof(RectTransform), typeof(Image), typeof(Button));
            Rect((RectTransform)node.transform, transform, x0, y0, x1, y1);
            var image = node.GetComponent<Image>();
            image.color = new Color32(32, 52, 67, 255);
            var button = node.GetComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(() => click());
            Label(text, 15, 0.025f, 0, 0.975f, 1, node.transform).alignment = TextAnchor.MiddleCenter;
            return button;
        }

        private Text Label(string text, int size, float x0, float y0, float x1, float y1, Transform parent = null)
        {
            var node = new GameObject("Room label", typeof(RectTransform), typeof(Text));
            Rect((RectTransform)node.transform, parent ?? transform, x0, y0, x1, y1);
            var label = node.GetComponent<Text>();
            label.font = _font;
            label.fontSize = size;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 10;
            label.resizeTextMaxSize = size;
            label.alignment = TextAnchor.MiddleLeft;
            label.color = new Color32(226, 237, 243, 255);
            label.text = text;
            label.raycastTarget = false;
            label.supportRichText = false;
            return label;
        }

        private static void Rect(RectTransform rt, Transform parent, float x0, float y0, float x1, float y1)
        {
            rt.SetParent(parent, false);
            rt.anchorMin = new Vector2(x0, y0);
            rt.anchorMax = new Vector2(x1, y1);
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }
    }
}
