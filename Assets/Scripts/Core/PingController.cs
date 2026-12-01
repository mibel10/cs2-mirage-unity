using UnityEngine;
using CS2Prototype.AI;
using CS2Prototype.UI;

namespace CS2Prototype.Core
{
    public class PingController : MonoBehaviour
    {
        [SerializeField] private Camera playerCamera;
        [SerializeField] private float maxDistance = 500f;
        [SerializeField] private KeyCode pingKey = KeyCode.Z;

        private HUDController _hud;
        private PingMarker _lastPing;

        private void Awake()
        {
            if (playerCamera == null)
                playerCamera = Camera.main;
        }

        private void Start()
        {
            if (_hud == null)
                _hud = FindFirstObjectByType<HUDController>();
        }

        private void Update()
        {
            if (!Input.GetMouseButtonDown(2) && !Input.GetKeyDown(pingKey))
                return;

            TryPing();
        }

        private void TryPing()
        {
            if (playerCamera == null)
            {
                playerCamera = Camera.main;
                if (playerCamera == null)
                    return;
            }

            Ray ray = new Ray(playerCamera.transform.position, playerCamera.transform.forward);
            if (!Physics.Raycast(ray, out RaycastHit hit, maxDistance, ~0, QueryTriggerInteraction.Ignore))
                return;

            bool hitEnemy = hit.collider.GetComponentInParent<BotAI>() != null;
            bool hitBomb = hit.collider.GetComponentInParent<PlantedBomb>() != null;
            bool hitWeapon = false;
            bool hitTerrain = !hitEnemy && !hitBomb && !hitWeapon;

            PingType type = PingContextResolver.Resolve(hitEnemy, hitBomb, hitWeapon, hitTerrain);

            _lastPing = new PingMarker
            {
                position = hit.point,
                type = type,
                createdAt = Time.time
            };

            string message = $"PING: {type} at {hit.point}";
            Debug.Log(message, this);

            if (_hud == null)
                _hud = FindFirstObjectByType<HUDController>();

            _hud?.ShowWarningToast(message, ColorForPing(type));
        }

        private static Color ColorForPing(PingType type)
        {
            switch (type)
            {
                case PingType.Enemy:
                    return new Color(1f, 0.35f, 0.25f);
                case PingType.Bomb:
                    return new Color(1f, 0.78f, 0.24f);
                case PingType.Weapon:
                    return new Color(0.35f, 0.85f, 1f);
                case PingType.Terrain:
                    return new Color(0.75f, 0.9f, 0.75f);
                default:
                    return Color.white;
            }
        }
    }
}
