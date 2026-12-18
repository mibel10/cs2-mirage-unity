using System;
using System.Collections.Generic;
using CS2Prototype.AI;
using CS2Prototype.Combat;
using CS2Prototype.Multiplayer;
using CS2Prototype.UI;
using CS2Prototype.Weapons;
using UnityEngine;

namespace CS2Prototype.Core
{
    public class PingController : MonoBehaviour
    {
        [SerializeField] private Camera playerCamera;
        [SerializeField] private float maxDistance = 120;
        [SerializeField] private KeyCode pingKey = KeyCode.Z;
        private MainMenuController menu;
        private BuyMenuController shop;
        private GameManager game;
        private HealthSystem health;
        private double nextPing;
        private int localRevision;
        private readonly List<ContextPing> local = new List<ContextPing>();
        public event Action<ContextPing> LocalPingPublished;
        public IReadOnlyList<ContextPing> LocalPings => local.AsReadOnly();

        private void Start()
        {
            game = FindFirstObjectByType<GameManager>(); menu = FindFirstObjectByType<MainMenuController>();
            shop = FindFirstObjectByType<BuyMenuController>(); health = GetComponent<HealthSystem>();
            playerCamera ??= GetComponentInChildren<Camera>(true);
            if (GetComponent<ContextPingView>() == null) gameObject.AddComponent<ContextPingView>();
        }
        private void Update()
        {
            double now = Time.realtimeSinceStartupAsDouble;
            local.RemoveAll(p => p.Remaining(now) <= 0 || game == null || p.Map != game.ActiveMap?.mapId || p.Round != game.RoundNumber);
            // JoystickButton9 (R3) fica só com o drop (CrossPlatformInput.GetDropDown):
            // ping e drop no mesmo botão derrubavam a arma ao pingar no controle.
            if (Input.GetMouseButtonDown(2) || Input.GetKeyDown(pingKey))
                TryPing(Input.GetKey(KeyCode.LeftAlt) ? PingIntent.Support : Input.GetKey(KeyCode.LeftShift) ? PingIntent.Route : PingIntent.Context);
        }
        public bool TryPing(PingIntent intent = PingIntent.Context)
        {
            if (!CrossPlatformInput.HasGameplayFocus || game == null || health == null || health.IsDead ||
                menu != null && menu.IsInMenuOrPaused || shop != null && shop.IsOpen ||
                !game.CanPlayerFire || playerCamera == null || !Enum.IsDefined(typeof(PingIntent), intent) ||
                Time.realtimeSinceStartupAsDouble < nextPing) return false;
            Vector3 aim = playerCamera.transform.forward;
            var net = OnlineMultiplayerManager.Instance;
            if (game.IsOnlineMatch)
            {
                bool sent = net != null && net.TryRequestContextPing(intent, aim);
                if (sent) nextPing = Time.realtimeSinceStartupAsDouble + .85;
                return sent;
            }
            RaycastHit[] hits = Physics.RaycastAll(playerCamera.transform.position, aim, Mathf.Clamp(maxDistance, 1, 120), ~0, QueryTriggerInteraction.Ignore);
            RaycastHit hit = default; float nearest = float.PositiveInfinity;
            foreach (var candidate in hits)
                if (candidate.collider != null && !candidate.collider.transform.IsChildOf(transform) && candidate.distance < nearest)
                { hit = candidate; nearest = candidate.distance; }
            if (float.IsPositiveInfinity(nearest) || GrenadeSmoke.BlocksSight(playerCamera.transform.position, hit.point)) return false;
            PingType type = intent == PingIntent.Route ? PingType.Route : intent == PingIntent.Support ? PingType.Support : PingType.Terrain;
            if (intent == PingIntent.Context)
            {
                var bot = hit.collider.GetComponentInParent<BotAI>();
                bool enemy = bot != null && bot.IsAliveForRadar && (bot.name.StartsWith("CT_", StringComparison.Ordinal) ? "CT" : "T") != game.LocalPlayerTeam;
                type = PingContextResolver.Resolve(enemy, hit.collider.GetComponentInParent<PlantedBomb>() != null,
                    hit.collider.GetComponentInParent<DroppedWeapon>() != null, true);
            }
            if (game.ActiveMap != null) MapCallouts.RegisterMap(game.ActiveMap);
            var wire = new ContextPingWire { session = "offline", map = game.ActiveMap?.mapId ?? "mirage", author = "Você",
                peer = 1, team = game.LocalPlayerTeam, revision = ++localRevision, round = game.RoundNumber,
                position = hit.point, type = type, callout = MapCallouts.Resolve(game.ActiveMap?.mapId, hit.point), ttl = 4 };
            nextPing = Time.realtimeSinceStartupAsDouble + .85;
            var ping = new ContextPing(wire, Time.realtimeSinceStartupAsDouble);
            local.Clear(); local.Add(ping); LocalPingPublished?.Invoke(ping); return true;
        }
    }
}
