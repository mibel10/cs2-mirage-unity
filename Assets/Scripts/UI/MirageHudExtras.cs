using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using CS2Prototype.AI;
using CS2Prototype.Combat;
using CS2Prototype.Core;
using CS2Prototype.Multiplayer;
using CS2Prototype.Player;
using UnityEngine;
using UnityEngine.UI;

namespace CS2Prototype.UI
{
    public sealed class MirageHudExtras : MonoBehaviour
    {
        private readonly Text[] _friends = new Text[12];
        private readonly string[] _friendRawNames = new string[12];
        private readonly StringBuilder _utilityText = new StringBuilder(90);
        private static readonly UtilityType[] UtilityOrder =
            { UtilityType.Smoke, UtilityType.Flash, UtilityType.HE, UtilityType.Incendiary, UtilityType.Molotov, UtilityType.Decoy };
        private static readonly string[] UtilityLabels =
            { "4  FUMAÇA", "5  FLASH", "6  HE", "INCENDIÁRIA", "7  MOLOTOV", "ISCA" };

        private PlayerMovement _pawn;
        private GameManager _game;
        private HealthSystem _health;
        private GrenadeThrowController _thrower;
        private UtilityInventory _inventory;
        private Camera _view;
        private Canvas _canvas;
        private RectTransform _layer;
        private Text _recap, _utilities;
        private CanvasGroup _recapPanel;
        private float _utilityAccentUntil;
        private int _lastUtilityCount = -1;
        private static readonly Color UtilityBase=new Color(.76f,.81f,.9f,1f);
        private float _taken, _given, _recapUntil, _nextProbe;
        private RectTransform _damageDirWedge;
        private Image _damageDirImage;
        private float _damageDirUntil;
        private int _takenHits, _givenHits;
        private Text pauseLabel;
        private float _confirmedGiven;
        private int _confirmedHits;
        private string _recapSummary;

        public void Bind(HUDController hud)
        {
            if (_layer != null) return;
            _canvas = GetComponentInParent<Canvas>();
            _game = FindFirstObjectByType<GameManager>();
            _layer = new GameObject("MirageHudExtrasLayer", typeof(RectTransform)).GetComponent<RectTransform>();
            _layer.SetParent(transform, false);
            _layer.anchorMin = Vector2.zero;
            _layer.anchorMax = Vector2.one;
            _layer.offsetMin = _layer.offsetMax = Vector2.zero;
            Font font = hud.healthText != null ? hud.healthText.font : null;
            pauseLabel = AddLabel(_layer, "Pausa tática", font, 18, new Vector2(.5f,1),
                new Vector2(0,-128), new Vector2(360,48), TextAnchor.MiddleCenter);
            pauseLabel.raycastTarget = true;
            pauseLabel.color = new Color32(255,208,123,255);
            pauseLabel.gameObject.AddComponent<Button>().onClick.AddListener(() => _game?.RequestTactical());
            var collector = MatchReviewCollector.Install(_game);
            var menu = FindFirstObjectByType<MainMenuController>(FindObjectsInactive.Include);
            MatchReviewPanel.Install(menu, font)?.BindCollector(collector);
            _utilities = AddLabel(_layer, "UtilitySlots", font, 15, new Vector2(1, 0), new Vector2(-300, 110), new Vector2(560, 63), TextAnchor.MiddleRight);
            _utilities.color=UtilityBase;
            _recapPanel=new GameObject("Painel de eliminação",typeof(RectTransform),typeof(Image),typeof(CanvasGroup)).GetComponent<CanvasGroup>();
            var rect=(RectTransform)_recapPanel.transform;
            rect.SetParent(_layer,false);
            rect.anchorMin=rect.anchorMax=new Vector2(0f,0f);
            rect.pivot=new Vector2(0f,0f);
            rect.anchoredPosition=new Vector2(30f,148f);
            rect.sizeDelta=new Vector2(510f,126f);
            rect.GetComponent<Image>().color=new Color(.033f,.048f,.064f,.93f);
            rect.GetComponent<Image>().raycastTarget=false;
            _recapPanel.interactable=false;
            _recapPanel.blocksRaycasts=false;
            _recap = AddLabel(rect,"DeathRecap",font,18,new Vector2(.5f,.5f),Vector2.zero,new Vector2(476f,106f),TextAnchor.MiddleLeft);
            _recapPanel.gameObject.SetActive(false);
            // Directional damage wedge: a short bar orbiting the crosshair on
            // the side the shot came from (front = top). Created in code like
            // the recap panel above; shown/faded from OnDamage/LateUpdate.
            var wedgeGo = new GameObject("DamageDirection", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            _damageDirWedge = wedgeGo.GetComponent<RectTransform>();
            _damageDirWedge.SetParent(_layer, false);
            _damageDirWedge.SetAsLastSibling();
            _damageDirWedge.anchorMin = _damageDirWedge.anchorMax = new Vector2(.5f, .5f);
            _damageDirWedge.sizeDelta = new Vector2(72f, 16f);
            _damageDirWedge.anchoredPosition = new Vector2(0f, 110f);
            _damageDirImage = wedgeGo.GetComponent<Image>();
            _damageDirImage.color = new Color(1f, .32f, .24f, .95f);
            _damageDirImage.raycastTarget = false;
            wedgeGo.SetActive(false);
            for (int i = 0; i < _friends.Length; i++)
            {
                _friends[i] = AddLabel(_layer, "Teammate", font, 16, new Vector2(.5f, .5f), Vector2.zero, new Vector2(190, 30), TextAnchor.MiddleCenter);
                _friends[i].gameObject.SetActive(false);
            }
            SetPawn(FindFirstObjectByType<PlayerMovement>());
            HealthSystem.DamageApplied += OnDamage;
            MirageOnlineDamageRecap.Confirmed += OnConfirmedNetworkDamage;
        }

        private void OnDestroy()
        {
            HealthSystem.DamageApplied -= OnDamage;
            MirageOnlineDamageRecap.Confirmed -= OnConfirmedNetworkDamage;
            SetPawn(null);
        }

        private void SetPawn(PlayerMovement pawn)
        {
            if (_health != null)
            {
                _health.OnDied -= OnDied;
                _health.OnHealthReset -= ClearRecap;
            }
            _pawn = pawn;
            _health = pawn != null ? pawn.GetComponent<HealthSystem>() : null;
            _thrower = null;
            _view = pawn != null && pawn.cameraTransform != null ? pawn.cameraTransform.GetComponent<Camera>() : null;
            SetInventory(null);
            if (_health == null) return;
            _health.OnDied += OnDied;
            _health.OnHealthReset += ClearRecap;
            ClearRecap();
        }

        private void SetInventory(UtilityInventory inventory)
        {
            if (ReferenceEquals(inventory, _inventory)) return;
            if (_inventory != null) _inventory.OnInventoryChanged -= RefreshUtilities;
            _inventory = inventory;
            _lastUtilityCount=-1;
            _utilityAccentUntil=0f;
            if (_utilities != null) _utilities.color=UtilityBase;
            if (_inventory != null) _inventory.OnInventoryChanged += RefreshUtilities;
            RefreshUtilities();
        }

        private void RefreshUtilities()
        {
            if (_utilities == null) return;
            _utilities.gameObject.SetActive(_inventory != null);
            if (_inventory == null) return;
            if (_lastUtilityCount >= 0 && _inventory.Count > _lastUtilityCount && isActiveAndEnabled)
                _utilityAccentUntil=Time.unscaledTime+.55f;
            _lastUtilityCount=_inventory.Count;
            _utilityText.Clear();
            for (int i = 0; i < UtilityOrder.Length; i++)
            {
                int count = _inventory.GetCount(UtilityOrder[i]);
                if (count <= 0) continue;
                if (_utilityText.Length > 0) _utilityText.Append("   ·   ");
                _utilityText.Append(UtilityLabels[i]).Append(" ×").Append(count);
            }
            _utilities.text = _utilityText.Length > 0 ? _utilityText.ToString() : "UTILITÁRIOS · VAZIO";
        }

        private void OnDamage(HealthSystem target, string attacker, float health, float armor)
        {
            if (_health == null || _health.IsDead || !isActiveAndEnabled || (health <= 0f && armor <= 0f)) return;
            if (target == _health) { _taken += health; _takenHits++; ShowDamageDirection(attacker); }
            else if (string.Equals(attacker, "Você", StringComparison.Ordinal) ||
                (_pawn != null && string.Equals(attacker, _pawn.gameObject.name, StringComparison.Ordinal)))
            {
                _given += health;
                _givenHits++;
            }
        }

        // DamageApplied carries the attacker name only, so resolve that name to
        // a live transform (bot GameObject name, or remote avatar playerName).
        // Unresolvable sources (C4, grenades, fall) simply keep the plain
        // damage vignette from GameManager without a directional wedge.
        private bool TryGetAttackerPosition(string attacker, out Vector3 pos)
        {
            pos = default;
            if (string.IsNullOrWhiteSpace(attacker)) return false;
            for (int i = 0; i < BotAI.ActiveBots.Count; i++)
            {
                BotAI bot = BotAI.ActiveBots[i];
                if (bot != null && string.Equals(bot.gameObject.name, attacker, StringComparison.Ordinal))
                {
                    pos = bot.transform.position;
                    return true;
                }
            }
            var net = OnlineMultiplayerManager.Instance;
            if (net != null && net.IsOnlineActive)
            {
                foreach (var pair in net.RemotePlayers)
                {
                    var avatar = pair.Value;
                    if (avatar != null && string.Equals(avatar.playerName, attacker, StringComparison.Ordinal))
                    {
                        pos = avatar.transform.position;
                        return true;
                    }
                }
            }
            return false;
        }

        private void ShowDamageDirection(string attacker)
        {
            if (_damageDirWedge == null || _damageDirImage == null) return;
            Camera cam = _view != null ? _view : Camera.main;
            if (cam == null) return;
            if (!TryGetAttackerPosition(attacker, out Vector3 attackerPos))
            {
                HideDamageDirection();
                return;
            }
            Vector3 origin = _pawn != null ? _pawn.transform.position : cam.transform.position;
            Vector3 toAttacker = attackerPos - origin;
            toAttacker.y = 0f;
            if (toAttacker.sqrMagnitude < 0.01f) return;
            Vector3 forward = cam.transform.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.001f) return;
            forward.Normalize();
            // Signed angle around Y: ahead = 0 (wedge on top), right = +90,
            // behind = 180. Screen offset uses sin/cos so +90 lands on the right.
            float signed = Vector3.SignedAngle(forward, toAttacker.normalized, Vector3.up);
            float rad = signed * Mathf.Deg2Rad;
            const float radius = 110f;
            _damageDirWedge.anchoredPosition = new Vector2(Mathf.Sin(rad) * radius, Mathf.Cos(rad) * radius);
            _damageDirWedge.localRotation = Quaternion.Euler(0f, 0f, -signed);
            _damageDirImage.color = new Color(1f, .32f, .24f, .95f);
            _damageDirUntil = Time.unscaledTime + 0.9f;
            _damageDirWedge.gameObject.SetActive(true);
        }

        private void HideDamageDirection()
        {
            if (_damageDirWedge != null && _damageDirWedge.gameObject.activeSelf)
                _damageDirWedge.gameObject.SetActive(false);
        }

        private void OnConfirmedNetworkDamage(float appliedHealth, int roundNumber)
        {
            if (!isActiveAndEnabled || _health == null || _game == null ||
                !_game.IsOnlineMatch || _game.RoundNumber != roundNumber) return;
            _confirmedGiven += appliedHealth;
            _confirmedHits++;
            // The reliable receipt can arrive after the local death but before the recap expires.
            if (_recapPanel != null && _recapPanel.gameObject.activeSelf && _recapSummary != null) RefreshDeathRecap();
        }

        private void OnDied(HealthSystem target, string attacker, string weapon, bool headshot)
        {
            if (_recap == null) return;
            _recapUntil = Time.unscaledTime + 8f;
            _recapSummary = $"ELIMINADO POR {Plain(attacker, 24)}  ·  {Plain(weapon, 22)}\n" +
                            $"DANO RECEBIDO  {_taken:F0} PV  /  {_takenHits} aplicações\n";
            RefreshDeathRecap();
            _recap.gameObject.SetActive(true);
            _recapPanel.alpha=1f;
            _recapPanel.gameObject.SetActive(true);
        }

        private void RefreshDeathRecap()
        {
            var net = OnlineMultiplayerManager.Instance;
            bool online = (_game != null && _game.IsOnlineMatch) || (net != null && net.IsOnlineActive);
            string outgoing = online
                ? (_confirmedHits > 0
                    ? $"DANO CAUSADO CONFIRMADO  {_confirmedGiven:F1} PV  /  {_confirmedHits} recibos"
                    : "DANO CAUSADO · NÃO CONFIRMADO PELA REDE")
                : $"DANO CAUSADO  {_given:F0} PV  /  {_givenHits} aplicações";
            _recap.text = _recapSummary + outgoing;
        }

        private void ClearRecap()
        {
            _given = _taken = _confirmedGiven = 0f;
            _givenHits = _takenHits = _confirmedHits = 0;
            _recapSummary = null;
            HideDamageDirection();
            if (_recapPanel != null) { _recapPanel.alpha = 0f; _recapPanel.gameObject.SetActive(false); }
            if (_recap != null) _recap.gameObject.SetActive(true);
        }

        private void OnDisable()
        {
            ClearRecap();
            _utilityAccentUntil=0f;
            if (_utilities != null) _utilities.color=UtilityBase;
        }

        private void LateUpdate()
        {
            if (_layer == null) return;
            bool showPause = _game != null && _game.CanRequestTactical;
            pauseLabel.gameObject.SetActive(showPause);
            if (showPause)
            {
                if (Input.GetKeyDown(KeyCode.F4) || (Input.GetKey(KeyCode.JoystickButton6) && Input.GetKeyDown(KeyCode.JoystickButton3))) _game.RequestTactical();
                pauseLabel.text = _game.TacticalRemaining > 0 ?
                    $"PAUSA · {_game.TacticalTeam} · {Mathf.CeilToInt(_game.TacticalRemaining)} s" : "[F4]  PEDIR PAUSA TÁTICA";
            }
            if (Time.unscaledTime >= _nextProbe)
            {
                _nextProbe = Time.unscaledTime + 0.25f;
                if (_pawn == null) SetPawn(FindFirstObjectByType<PlayerMovement>());
                if (_thrower == null && _pawn != null) _thrower = _pawn.GetComponent<GrenadeThrowController>();
                SetInventory(_thrower != null ? _thrower.inventory : null);
            }

            if (_recapPanel != null && _recapPanel.gameObject.activeSelf && Time.unscaledTime >= _recapUntil)
            { _recapPanel.alpha = 0f; _recapPanel.gameObject.SetActive(false); }
            if (_damageDirWedge != null && _damageDirWedge.gameObject.activeSelf)
            {
                float remain = _damageDirUntil - Time.unscaledTime;
                if (remain <= 0f) HideDamageDirection();
                else
                {
                    Color c = _damageDirImage.color;
                    c.a = .95f * Mathf.Clamp01(remain / 0.9f);
                    _damageDirImage.color = c;
                }
            }
            UpdateFriends();
        }

        private void UpdateFriends()
        {
            var net = OnlineMultiplayerManager.Instance;
            float opacity = GameSettingsManager.TeamMarkerOpacity;
            int shown = 0;
            if (opacity > 0f && _view != null && _view.isActiveAndEnabled && net != null && net.IsOnlineActive)
            {
                Vector3 from = _view.transform.position;
                float max = GameSettingsManager.TeamMarkerRange;
                Camera uiCamera = _canvas != null && _canvas.renderMode != RenderMode.ScreenSpaceOverlay ? _canvas.worldCamera : null;
                foreach (var pair in net.RemotePlayers)
                {
                    var peer = pair.Value;
                    if (shown == _friends.Length) break;
                    if (peer == null || !peer.isAlive || peer.team != net.LocalTeam) continue;
                    Vector3 point = peer.transform.position + Vector3.up * 1.88f;
                    float dist2 = (point - from).sqrMagnitude;
                    if (dist2 > max * max) continue;
                    var view = _view.WorldToViewportPoint(point);
                    if (view.z <= 0f || view.x < .04f || view.x > .96f || view.y < .08f || view.y > .93f) continue;
                    // Do not advertise allies through solid geometry.
                    if (Physics.Linecast(from, point, out var block, ~0, QueryTriggerInteraction.Ignore) &&
                        !block.transform.IsChildOf(peer.transform) &&
                        (_pawn == null || !block.transform.IsChildOf(_pawn.transform))) continue;
                    if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_layer, _view.WorldToScreenPoint(point), uiCamera, out var ui)) continue;
                    int slot = shown++;
                    Text label = _friends[slot];
                    label.rectTransform.anchoredPosition = ui;
                    if (label.text.Length == 0 || !string.Equals(_friendRawNames[slot], peer.playerName, StringComparison.Ordinal))
                    {
                        _friendRawNames[slot] = peer.playerName;
                        label.text = Plain(peer.playerName, 20);
                    }
                    label.color = new Color(.38f, .82f, 1f, opacity * Mathf.Clamp01(1f - Mathf.Sqrt(dist2) / (max * 1.4f)));
                    if (!label.gameObject.activeSelf) label.gameObject.SetActive(true);
                }
            }
            for (int i = shown; i < _friends.Length; i++)
                if (_friends[i].gameObject.activeSelf) _friends[i].gameObject.SetActive(false);
        }

        internal static string Plain(string value, int max)
        {
            if (string.IsNullOrWhiteSpace(value)) return "—";
            var clean = new StringBuilder(Math.Min(value.Length, max));
            foreach (char c in value)
            {
                if (clean.Length >= max) break;
                if (c != '<' && c != '>' && !char.IsControl(c)) clean.Append(c);
            }
            return clean.Length == 0 ? "—" : clean.ToString();
        }

        internal static Text AddLabel(Transform parent, string name, Font font, int size, Vector2 anchor, Vector2 pos, Vector2 dimensions, TextAnchor align)
        {
            var text = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text)).GetComponent<Text>();
            text.transform.SetParent(parent, false);
            text.rectTransform.anchorMin = text.rectTransform.anchorMax = anchor;
            text.rectTransform.anchoredPosition = pos;
            text.rectTransform.sizeDelta = dimensions;
            text.font = font != null ? font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = size;
            text.alignment = align;
            text.color = new Color(.94f, .95f, .98f);
            text.raycastTarget = false;
            text.supportRichText = false;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            var outline = text.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0, 0, 0, .95f);
            outline.effectDistance = new Vector2(1, -1);
            return text;
        }

        internal static void ApplyOutline(RectTransform rect)
        {
            if (rect == null || rect.GetComponent<Image>() == null) return;
            if (!rect.TryGetComponent(out Outline outline)) outline = rect.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0, 0, 0, .88f);
            outline.effectDistance = new Vector2(1, -1);
            outline.enabled = GameSettingsManager.CrosshairOutline;
        }
    }
}
