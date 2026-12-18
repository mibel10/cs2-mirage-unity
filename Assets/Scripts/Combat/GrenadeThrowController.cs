using System;
using System.Collections.Generic;
using CS2Prototype.Multiplayer;
using UnityEngine;
using CS2Prototype.Audio;
using CS2Prototype.Core;
using CS2Prototype.Player;
using CS2Prototype.UI;
using CS2Prototype.Weapons;

namespace CS2Prototype.Combat
{
    public partial class GrenadeThrowController : MonoBehaviour
    {
        public UtilityInventory inventory;
        public float throwForce = 14f;
        public Transform throwOrigin;
        private GameManager game;
        private BuyMenuController shop;
        private MainMenuController menu;
        private HealthSystem health;
        private PlayerMovement movement;
        private HUDController hud;
        private ProceduralAudio audio;
        private WeaponController weapon;
        private float nextNotice, nextThrow;
        public event Action<GrenadeBehavior, UtilityType, int, float, Vector3, Vector3> PracticeLaunched;

        private enum EquipSlotKind { None, Grenade, Bomb }
        private EquipSlotKind _equippedKind = EquipSlotKind.None;
        private UtilityType _equippedGrenade = UtilityType.Smoke;
        private float _equipAnim;
        private LineRenderer _trajectoryLine;
        private readonly Vector3[] _trajPoints = new Vector3[28];
        private Material _trajMat;

        public bool IsUtilityEquipped => _equippedKind != EquipSlotKind.None;
        public bool IsBombEquipped => _equippedKind == EquipSlotKind.Bomb;
        public UtilityType EquippedGrenade => _equippedGrenade;

        private void Awake()
        {
            RegisterOnlineUtilityController();
            inventory ??= new UtilityInventory();
            health = GetComponent<HealthSystem>();
            movement = GetComponent<PlayerMovement>();
            weapon = GetComponent<WeaponController>() ?? GetComponentInChildren<WeaponController>() ?? FindFirstObjectByType<WeaponController>();
            if (throwOrigin == null)
                throwOrigin = GetComponentInChildren<Camera>()?.transform;
        }

        private void Start()
        {
            game = FindFirstObjectByType<GameManager>();
            shop = FindFirstObjectByType<BuyMenuController>();
            menu = FindFirstObjectByType<MainMenuController>();
            hud = FindFirstObjectByType<HUDController>();
            audio = FindFirstObjectByType<ProceduralAudio>();
            if (weapon == null) weapon = FindFirstObjectByType<WeaponController>();
        }

        private void Update()
        {
            MaintainOnlineUtilityInventory();
            if (weapon == null) weapon = FindFirstObjectByType<WeaponController>();
            if (!Application.isFocused || Time.timeScale == 0f || (menu != null && menu.IsInMenuOrPaused) ||
                (shop != null && shop.IsOpen) || (health != null && health.IsDead))
                return;

            // Teclas 1/2/3/Q desequipam utilitário e deixam o WeaponController trocar arma.
            if (IsUtilityEquipped && (KeybindManager.GetKeyDown(GameAction.Slot1) || KeybindManager.GetKeyDown(GameAction.Slot2) ||
                KeybindManager.GetKeyDown(GameAction.Slot3) || CrossPlatformInput.GetQuickSwitchDown()))
            {
                UnequipUtility();
            }

            // 4 = ciclo de granadas (estilo CS2). 5 = C4. 6/7 atalhos diretos.
            if (Input.GetKeyDown(KeyCode.Alpha4)) CycleOrEquipGrenade();
            else if (Input.GetKeyDown(KeyCode.Alpha5)) EquipBomb();
            else if (Input.GetKeyDown(KeyCode.Alpha6)) EquipGrenade(UtilityType.HE);
            else if (Input.GetKeyDown(KeyCode.Alpha7)) EquipGrenade(UtilityType.Molotov);
            // Atalho extra: F para flash (conveniência), sem conflitar com G (drop).
            else if (Input.GetKeyDown(KeyCode.F)) EquipGrenade(UtilityType.Flash);

            if (!IsUtilityEquipped) return;

            // Animação simples de "puxar pino / preparar"
            _equipAnim = Mathf.MoveTowards(_equipAnim, 1f, Time.deltaTime * 5f);

            if (_equippedKind == EquipSlotKind.Bomb)
            {
                ShowTrajectoryPreview(false, false);
                // C4: plantar é segurando M1 ou E no bombsite (GameManager.BombInteraction).
                if (Input.GetMouseButtonDown(1))
                    Notice("C4 equipada. Segure M1 ou E no bombsite para plantar.");
                return;
            }

            // Preview de trajetória (M2 = curto, M1 = longo) enquanto equipada.
            bool shortPreview = Input.GetMouseButton(1);
            ShowTrajectoryPreview(true, shortPreview);

            // Granada equipada: M1 = longe, M2 = perto (estilo CS2)
            if (CrossPlatformInput.GetFireDown())
                TryThrowEquipped(false);
            else if (Input.GetMouseButtonDown(1))
                TryThrowEquipped(true);
        }

        private void CycleOrEquipGrenade()
        {
            // Ordem estilo CS2: Flash/HE/Smoke/Molotov (ciclo prático)
            UtilityType[] order = { UtilityType.Smoke, UtilityType.Flash, UtilityType.HE, UtilityType.Molotov, UtilityType.Incendiary };
            if (_equippedKind == EquipSlotKind.Grenade)
            {
                // Já equipada: cicla para a próxima disponível
                int idx = Array.IndexOf(order, _equippedGrenade);
                for (int step = 1; step <= order.Length; step++)
                {
                    var cand = order[(idx + step + order.Length) % order.Length];
                    if (HasGrenade(cand)) { EquipGrenade(cand); return; }
                }
                UnequipUtility();
                Notice("Sem granadas.");
                return;
            }

            // Não equipada: pega a primeira disponível (preferindo smoke)
            foreach (var t in order)
                if (HasGrenade(t)) { EquipGrenade(t); return; }
            Notice("Sem granadas no inventário.");
        }

        private bool HasGrenade(UtilityType type)
        {
            inventory ??= new UtilityInventory();
            return inventory.GetCount(type) > 0;
        }

        private void EquipGrenade(UtilityType type)
        {
            if (!HasGrenade(type))
            {
                Notice($"Sem {Label(type)}.");
                return;
            }
            if (_equippedKind == EquipSlotKind.Grenade && _equippedGrenade == type)
            {
                UnequipUtility();
                return;
            }
            _equippedKind = EquipSlotKind.Grenade;
            _equippedGrenade = type;
            _equipAnim = 0f;
            weapon?.SetUtilityEquipped(true);
            hud?.ShowWarningToast($"{Label(type)} equipada — M1 longe | M2 perto", new Color(1f, 0.9f, 0.45f));
            audio?.PlaySound(SoundType.WeaponEquip, 0.45f);
        }

        private void EquipBomb()
        {
            // C4 só faz sentido para T com bomba no contexto; em treino/offline deixamos equipar para visual/consistência.
            if (game != null && _playerTeamIsCT())
            {
                Notice("CT não carrega a C4.");
                return;
            }
            if (_equippedKind == EquipSlotKind.Bomb)
            {
                UnequipUtility();
                return;
            }
            _equippedKind = EquipSlotKind.Bomb;
            _equipAnim = 0f;
            weapon?.SetUtilityEquipped(true);
            hud?.ShowWarningToast("C4 equipada — segure M1 ou E no bombsite para plantar", new Color(1f, 0.75f, 0.25f));
            audio?.PlaySound(SoundType.WeaponEquip, 0.45f);
        }

        private bool _playerTeamIsCT()
        {
            try { return game != null && string.Equals(game.LocalPlayerTeam, "CT", StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }

        private void UnequipUtility()
        {
            if (_equippedKind == EquipSlotKind.None) return;
            _equippedKind = EquipSlotKind.None;
            _equipAnim = 0f;
            ShowTrajectoryPreview(false, false);
            weapon?.SetUtilityEquipped(false);
        }

        private static string Label(UtilityType type) => type switch
        {
            UtilityType.Smoke => "Smoke",
            UtilityType.Flash => "Flashbang",
            UtilityType.HE => "Granada HE",
            UtilityType.Molotov => "Molotov",
            UtilityType.Incendiary => "Incendiária",
            UtilityType.Decoy => "Decoy",
            _ => "Granada"
        };

        private void OnDisable()
        {
            if (_trajectoryLine != null) _trajectoryLine.enabled = false;
            // Evita deixar a arma escondida/travada se o componente for desativado no meio da rodada.
            if (_equippedKind != EquipSlotKind.None)
            {
                _equippedKind = EquipSlotKind.None;
                _equipAnim = 0f;
                weapon?.SetUtilityEquipped(false);
            }
        }

        private void EnsureTrajectoryLine()
        {
            if (_trajectoryLine != null) return;
            var go = new GameObject("GrenadeTrajectoryPreview");
            go.transform.SetParent(transform, false);
            _trajectoryLine = go.AddComponent<LineRenderer>();
            _trajectoryLine.useWorldSpace = true;
            _trajectoryLine.positionCount = _trajPoints.Length;
            _trajectoryLine.widthMultiplier = 0.025f;
            _trajectoryLine.numCornerVertices = 2;
            _trajectoryLine.numCapVertices = 2;
            _trajectoryLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _trajectoryLine.receiveShadows = false;
            _trajMat = new Material(Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Color") ?? Shader.Find("Hidden/Internal-Colored"));
            _trajectoryLine.material = _trajMat;
            _trajectoryLine.startColor = new Color(1f, 0.9f, 0.4f, 0.9f);
            _trajectoryLine.endColor = new Color(1f, 0.5f, 0.2f, 0.15f);
            _trajectoryLine.enabled = false;
        }

        private void ShowTrajectoryPreview(bool show, bool shortThrow)
        {
            if (!show)
            {
                if (_trajectoryLine != null) _trajectoryLine.enabled = false;
                return;
            }
            EnsureTrajectoryLine();
            if (_trajectoryLine == null) return;
            Transform aim = throwOrigin != null ? throwOrigin : transform;
            Vector3 origin = aim.position + aim.forward * 0.15f;
            int mode = shortThrow ? (int)ThrowMode.Short : (int)ThrowMode.Long;
            Vector3 velocity = LaunchVector(mode, aim.forward, throwForce, JumpThrowBonus(movement != null ? movement.Velocity : Vector3.zero, movement != null && movement.IsGrounded));
            float dt = 0.08f;
            Vector3 p = origin;
            Vector3 v = velocity;
            for (int i = 0; i < _trajPoints.Length; i++)
            {
                _trajPoints[i] = p;
                v += Physics.gravity * dt;
                Vector3 next = p + v * dt;
                if (Physics.Linecast(p, next, out var hit, ~0, QueryTriggerInteraction.Ignore))
                {
                    _trajPoints[i] = hit.point;
                    for (int j = i + 1; j < _trajPoints.Length; j++) _trajPoints[j] = hit.point;
                    break;
                }
                p = next;
            }
            _trajectoryLine.positionCount = _trajPoints.Length;
            _trajectoryLine.SetPositions(_trajPoints);
            _trajectoryLine.startColor = shortThrow ? new Color(0.6f, 1f, 0.8f, 0.9f) : new Color(1f, 0.9f, 0.4f, 0.9f);
            _trajectoryLine.endColor = shortThrow ? new Color(0.2f, 0.8f, 0.5f, 0.15f) : new Color(1f, 0.5f, 0.2f, 0.15f);
            _trajectoryLine.enabled = true;
        }

        private enum ThrowMode { Short, Medium, Long }
        internal static float Strength(bool shortThrow, bool mediumThrow) => StrengthFor(
            shortThrow ? ThrowMode.Short : mediumThrow ? ThrowMode.Medium : ThrowMode.Long);
        private static float StrengthFor(ThrowMode mode) => mode switch
        {
            ThrowMode.Short => .35f,
            ThrowMode.Medium => .64f,
            _ => 1f
        };
        private static string ThrowModeLabel(ThrowMode mode) => mode switch
        {
            ThrowMode.Short => "CURTO (M2)",
            ThrowMode.Medium => "MÉDIO",
            _ => "LONGO (M1)"
        };
        // Same arc contract in the authoritative launcher and offline practice.
        internal static Vector3 LaunchVector(int mode, Vector3 forward, float force) =>
            LaunchVector(mode, forward, force, Vector3.zero);

        internal static Vector3 LaunchVector(int mode, Vector3 forward, float force, Vector3 bonusVelocity)
        {
            var profile = (ThrowMode)Mathf.Clamp(mode, 0, 2);
            float arc = profile == ThrowMode.Short ? .6f : profile == ThrowMode.Medium ? 1.65f : 2.55f;
            Vector3 bonus = IsFinite(bonusVelocity) ? bonusVelocity : Vector3.zero;
            return forward.normalized * Mathf.Max(1f, force) * StrengthFor(profile) + Vector3.up * arc + bonus;
        }

        internal const float JumpThrowApexVerticalWindow = 2.5f;
        internal const float JumpThrowMaxBonusSpeed = 12f;

        internal static Vector3 JumpThrowBonus(Vector3 playerVelocity, bool grounded)
        {
            if (grounded || !IsFinite(playerVelocity) ||
                Mathf.Abs(playerVelocity.y) > JumpThrowApexVerticalWindow ||
                playerVelocity.sqrMagnitude < .25f)
                return Vector3.zero;
            return Vector3.ClampMagnitude(playerVelocity, JumpThrowMaxBonusSpeed);
        }

        private void Notice(string message)
        {
            if (Time.unscaledTime < nextNotice) return;
            nextNotice = Time.unscaledTime + 1f;
            hud?.ShowWarningToast(message, new Color(1f, 0.85f, 0.2f));
        }

        private void TryThrowEquipped(bool shortThrow)
        {
            if (_equippedKind != EquipSlotKind.Grenade) return;
            TryThrow(_equippedGrenade, shortThrow);
        }

        // Compat: ainda usado por treino/online paths internos.
        private void TryThrow(UtilityType type) => TryThrow(type, false);

        private void TryThrow(UtilityType type, bool shortThrow)
        {
            if (game == null || !game.CanPlayerFire || Time.time < nextThrow) return;

            bool mediumThrow = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            Transform aim = throwOrigin != null ? throwOrigin : transform;
            ThrowMode mode = shortThrow ? ThrowMode.Short : mediumThrow ? ThrowMode.Medium : ThrowMode.Long;
            if (game.IsOnlineMatch)
            {
                if (TryOnlineThrow(type, (int)mode, aim.forward))
                    UnequipUtility();
                return;
            }
            inventory ??= new UtilityInventory();
            if (!inventory.Use(type))
            {
                Notice($"Sem {Label(type)}.");
                UnequipUtility();
                return;
            }

            movement ??= GetComponentInParent<PlayerMovement>();
            Vector3 jumpBonus = movement != null
                ? JumpThrowBonus(movement.Velocity, movement.IsGrounded) : Vector3.zero;

            nextThrow = Time.time + .32f;
            hud?.ShowWarningToast(RadioCallouts.GetCallout(type) + " — " + ThrowModeLabel(mode) +
                (jumpBonus.sqrMagnitude > .01f ? " — JUMPTHROW" : ""), new Color(1f, 0.85f, 0.2f));
            audio?.PlaySound(SoundType.WeaponDropPickup, 0.8f);
            LaunchOffline(type, (int)mode, aim.position, aim.forward, throwForce, jumpBonus);
            UnequipUtility();
        }

        private void LaunchOffline(UtilityType type, int mode, Vector3 origin, Vector3 forward, float force,
            Vector3 bonusVelocity = default)
        {
            Vector3 velocity = LaunchVector(mode, forward, force, bonusVelocity);
            var projectile = SpawnProjectile(type, gameObject, origin, velocity);
            if (game != null && game.IsOfflinePractice)
                PracticeLaunched?.Invoke(projectile, type, mode, Mathf.Max(1f, force), origin, forward.normalized);
        }

        public bool TryPracticeThrow(UtilityType type, int mode, Vector3 origin, Vector3 forward, float force = 14f)
        {
            if (game == null) game = FindFirstObjectByType<GameManager>();
            if (game == null || !game.CanUsePracticeTools || game.PracticePanelOpen || !game.CanPlayerFire ||
                Time.time < nextThrow || !UtilityTrainingLibrary.Supported(type) || mode < 0 || mode > 2 ||
                !PracticeSessionRules.Bounded(origin) || !PracticeSessionRules.Finite(forward) ||
                forward.sqrMagnitude < .9f || forward.sqrMagnitude > 1.1f ||
                !PracticeSessionRules.Finite(force) || force < 1f || force > 64f ||
                (origin - transform.position).sqrMagnitude > 9f) return false;
            nextThrow = Time.time + .32f;
            // Explicit practice-panel throws stay deterministic: no jump bonus.
            LaunchOffline(type, mode, origin, forward, force);
            return true;
        }

        private static GrenadeBehavior SpawnProjectile(UtilityType type, GameObject owner, Vector3 position,
            Vector3 velocity, Action<Vector3> onBurst = null)
        {
            GameObject grenade = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            grenade.name = $"Grenade_{type}";
            grenade.transform.position = position;
            grenade.transform.localScale = Vector3.one * GrenadeBehavior.CollisionRadius * 2f;
            grenade.GetComponent<Collider>().enabled = false;
            var renderer = grenade.GetComponent<Renderer>();
            var props = new MaterialPropertyBlock();
            props.SetColor("_Color", type == UtilityType.Smoke ? Color.gray : type == UtilityType.Flash ? Color.white :
                type == UtilityType.HE ? new Color(.35f,.42f,.28f) : new Color(1f,.4f,.1f));
            renderer.SetPropertyBlock(props);
            var behavior = grenade.AddComponent<GrenadeBehavior>();
            behavior.Launch(type, owner, velocity, onBurst);
            return behavior;
        }
    }

    public class GrenadeBehavior : MonoBehaviour
    {
        public const float CollisionRadius = .11f;
        private const float Skin = .012f;
        public UtilityType type;
        public GameObject owner;
        public float fuseTime = 2.2f;
        private bool exploded, settled;
        private Action<Vector3> onlineBurst;
        private Vector3 velocity;
        private readonly RaycastHit[] hits = new RaycastHit[24];
        private static readonly HashSet<GrenadeBehavior> active = new HashSet<GrenadeBehavior>();
        private GameManager practiceGame;
        private Action<Vector3, bool> practiceSample;

        private void OnEnable() => active.Add(this);
        private void OnDisable() { active.Remove(this); practiceGame = null; practiceSample = null; }

        public void ObservePractice(GameManager context, Action<Vector3, bool> sample)
        {
            if (context == null || !context.IsOfflinePractice || onlineBurst != null) return;
            practiceGame = context;
            practiceSample = sample;
            SamplePractice(false);
        }

        private void SamplePractice(bool burst)
        {
            if (practiceGame == null || !practiceGame.IsOfflinePractice)
            {
                practiceSample = null;
                practiceGame = null;
                return;
            }
            practiceSample?.Invoke(transform.position, burst);
        }

        public static void ClearRound()
        {
            GrenadeThrowController.ResetOnlineUtilities();
            if (active.Count == 0) return;
            var snapshot = new List<GrenadeBehavior>(active);
            foreach (GrenadeBehavior item in snapshot)
                if (item != null) { item.exploded = true; Destroy(item.gameObject); }
            active.Clear();
        }

        internal void Cancel() { exploded = true; Destroy(gameObject); }

        public void Launch(UtilityType kind, GameObject source, Vector3 initialVelocity, Action<Vector3> onBurst = null)
        {
            type = kind;
            owner = source;
            velocity = initialVelocity;
            onlineBurst = onBurst;
        }

        internal static Vector3 Bounce(Vector3 incoming, Vector3 normal)
        {
            float normalSpeed = Vector3.Dot(incoming, normal);
            if (normalSpeed >= 0f) return incoming;
            Vector3 tangent = incoming - normalSpeed * normal;
            return tangent * .72f - normal * normalSpeed * .47f;
        }

        internal static bool ContactReached(float travel, float distance) =>
            distance >= 0f && distance <= travel;

        private bool Cast(Vector3 origin, Vector3 direction, float length, out RaycastHit nearest)
        {
            nearest = default;
            int count = Physics.SphereCastNonAlloc(origin, CollisionRadius, direction, hits, length, ~0, QueryTriggerInteraction.Ignore);
            var candidates = hits;
            if (count == hits.Length)
            {
                candidates = Physics.SphereCastAll(origin, CollisionRadius, direction, length, ~0, QueryTriggerInteraction.Ignore);
                count = candidates.Length;
            }
            bool found = false;
            for (int i = 0; i < count; ++i)
            {
                var h = candidates[i];
                if (h.collider == null || (owner != null && h.collider.transform.IsChildOf(owner.transform)) ||
                    h.collider.GetComponentInParent<HealthSystem>() != null ||
                    h.collider.GetComponentInParent<RemotePlayerAvatar>() != null) continue;
                if (!found || h.distance < nearest.distance)
                {
                    found = true;
                    nearest = h;
                }
            }
            return found;
        }

        private void FixedUpdate()
        {
            if (exploded) return;
            SamplePractice(false);
            float dt = Time.fixedDeltaTime;
            fuseTime -= dt;
            if (fuseTime <= 0f) { Explode(); return; }
            if (settled) return;
            velocity += Physics.gravity * dt;
            float remaining = dt;
            for (int i = 0; i < 3 && remaining > 0.0001f; ++i)
            {
                float speed = velocity.magnitude;
                if (speed < .01f) break;
                Vector3 dir = velocity / speed;
                float travel = speed * remaining;
                if (!Cast(transform.position, dir, travel + Skin, out var hit) || !ContactReached(travel, hit.distance))
                {
                    transform.position += dir * travel;
                    SamplePractice(false);
                    break;
                }

                transform.position += dir * Mathf.Max(0f, hit.distance - Skin) + hit.normal * Skin;
                SamplePractice(false);
                remaining *= 1f - Mathf.Clamp01(hit.distance / travel);
                if (IsFire && hit.normal.y >= .55f)
                {
                    Explode();
                    return;
                }
                float impact = -Vector3.Dot(velocity, hit.normal);
                velocity = Bounce(velocity, hit.normal);
                if (hit.normal.y > .55f && velocity.sqrMagnitude < 1.2f)
                {
                    settled = true;
                    return;
                }
                if (impact > 2.3f)
                    FindFirstObjectByType<ProceduralAudio>()?.PlaySoundAtPoint(SoundType.WeaponDropPickup, transform.position, Mathf.Clamp01(impact / 13f));
            }
        }

        private bool IsFire => type == UtilityType.Molotov || type == UtilityType.Incendiary;

        private void Explode()
        {
            if (exploded) return;
            exploded = true;
            Vector3 pos = transform.position;
            SamplePractice(true);
            if (onlineBurst != null)
            {
                onlineBurst(pos);
                Destroy(gameObject);
                return;
            }
            var audio = FindFirstObjectByType<ProceduralAudio>();
            string source = DamageSourceName(owner);
            switch (type)
            {
                case UtilityType.Smoke:
                    GrenadeSmoke.Spawn(pos);
                    audio?.PlaySoundAtPoint(SoundType.UtilitySmoke, pos, 0.65f);
                    break;
                case UtilityType.Flash:
                    ApplyFlash(pos);
                    if (owner != null && owner.GetComponent<PlayerMovement>() != null)
                    {
                        var review = FindFirstObjectByType<MatchReviewCollector>();
                        foreach (var bot in CS2Prototype.AI.BotAI.ActiveBots)
                        {
                            if (bot == null) continue;
                            var eye = bot.transform.position + Vector3.up * 1.55f;
                            if (Physics.Linecast(pos, eye, out var hit, ~0, QueryTriggerInteraction.Ignore) &&
                                hit.collider.GetComponentInParent<CS2Prototype.AI.BotAI>() != bot) continue;
                            if (!GrenadeSmoke.BlocksSight(pos, eye) &&
                                bot.ApplyPracticeFlash(Flashbang.CalculateBlindAmount(eye, pos, bot.transform.forward)))
                                review?.FlashBot(GetInstanceID(), bot);
                        }
                    }
                    audio?.PlaySoundAtPoint(SoundType.UtilityFlash, pos, .9f);
                    break;
                case UtilityType.HE:
                    GrenadeSmoke.DisplaceBlast(pos);
                    ApplyBlast(pos, source);
                    audio?.PlaySoundAtPoint(SoundType.KillChime, pos, .85f);
                    break;
                case UtilityType.Molotov:
                case UtilityType.Incendiary:
                    FireArea.Spawn(pos, source);
                    audio?.PlaySoundAtPoint(SoundType.UtilityIgnite, pos, .55f);
                    break;
            }
            Destroy(gameObject);
        }

        public static string DamageSourceName(GameObject source) => source == null ? "Utilitário" :
            source.GetComponent<PlayerMovement>() != null ? "Você" : source.name;

        internal static void ApplyFlash(Vector3 position)
        {
            Camera cam = Camera.main;
            if (cam == null) return;
            Vector3 eye = cam.transform.position;
            var target = cam.GetComponentInParent<HealthSystem>();
            if (Physics.Linecast(position, eye, out var occluder, ~0, QueryTriggerInteraction.Ignore) &&
                (target == null || occluder.collider.GetComponentInParent<HealthSystem>() != target)) return;
            if (GrenadeSmoke.BlocksSight(position, eye)) return;
            float blind = Flashbang.CalculateBlindAmount(eye, position, cam.transform.forward, 15f);
            if (blind > 0f) FindFirstObjectByType<HUDController>()?.TriggerDamageFlash();
        }

        private static void ApplyBlast(Vector3 origin, string source)
        {
            const float radius = 8f;
            var targets = new HashSet<HealthSystem>();
            foreach (Collider c in Physics.OverlapSphere(origin, radius, ~0, QueryTriggerInteraction.Ignore))
            {
                if (c == null) continue;
                HealthSystem health = c.GetComponentInParent<HealthSystem>();
                if (health == null || health.IsDead || !targets.Add(health)) continue;
                Vector3 aim = health.transform.position + Vector3.up * .65f;
                float scale = 1f - Mathf.Clamp01(Vector3.Distance(aim, origin) / radius);
                if (Physics.Linecast(origin, aim, out var hit, ~0, QueryTriggerInteraction.Ignore) &&
                    hit.collider.GetComponentInParent<HealthSystem>() != health) scale *= .25f;
                if (scale > 0f) health.TakeDamage(99f * scale, source, "HE", false, .7f);
            }
        }
    }

    public class FireArea : MonoBehaviour
    {
        private const float Radius = 4.5f;
        private const int Sectors = 64;
        private readonly float[] radialLimits = new float[Sectors];
        private readonly Collider[] overlap = new Collider[64];
        public float damagePerSecond = 40f;
        public float duration = 7f;
        private float expiry, nextTick;
        private string source;
        private float nextSmokeCheck;
        private bool extinguished;
        private LineRenderer rim;
        private bool visualOnly;
        private Action<FireArea, float> fixedDamage;
        private Material material;
        private static readonly HashSet<FireArea> active = new HashSet<FireArea>();
        private readonly HashSet<HealthSystem> touched = new HashSet<HealthSystem>();

        private static bool TryGround(Vector3 position, out RaycastHit floor) =>
            Physics.Raycast(position + Vector3.up * .22f, Vector3.down, out floor, 2.2f, ~0, QueryTriggerInteraction.Ignore) &&
            floor.normal.y >= .55f && floor.collider.GetComponentInParent<HealthSystem>() == null &&
            floor.collider.GetComponentInParent<RemotePlayerAvatar>() == null;

        internal static bool HasGround(Vector3 position) => TryGround(position, out _);

        public static void Spawn(Vector3 position, string owner, bool visualOnly = false,
            Action<FireArea, float> fixedDamage = null)
        {
            if (!TryGround(position, out var floor)) return;
            var node = new GameObject("Utility / Fire boundary");
            node.transform.position = floor.point + Vector3.up * .055f;
            var area = node.AddComponent<FireArea>();
            area.source = owner;
            area.visualOnly = visualOnly;
            area.fixedDamage = fixedDamage;
            area.expiry = Time.time + area.duration;
            area.AddBoundary();
            active.Add(area);
        }

        public static void ClearRound()
        {
            if (active.Count == 0) return;
            var snapshot = new List<FireArea>(active);
            foreach (FireArea area in snapshot)
                if (area != null) { area.enabled = false; Destroy(area.gameObject); }
            active.Clear();
        }

        private void AddBoundary()
        {
            Shader shader = Shader.Find("Sprites/Default");
            if (shader != null)
            {
                material = new Material(shader);
                rim = gameObject.AddComponent<LineRenderer>();
                rim.sharedMaterial = material;
                rim.loop = true;
                rim.useWorldSpace = true;
                rim.positionCount = Sectors;
                rim.startWidth = rim.endWidth = .085f;
                rim.startColor = rim.endColor = new Color(1f, .38f, .075f, .93f);
            }
            if (QualitySettings.GetQualityLevel() >= 1)
            {
                var lightGo = new GameObject("FireGlow");
                lightGo.transform.SetParent(transform, false);
                lightGo.transform.localPosition = Vector3.up * 0.6f;
                var l = lightGo.AddComponent<Light>();
                l.type = LightType.Point; l.range = 7f; l.intensity = 1.8f;
                l.color = new Color(1f, 0.55f, 0.18f); l.shadows = LightShadows.None;
            }
            Shader flameShader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color") ?? Shader.Find("Sprites/Default");
            for (int f = 0; f < 10; f++)
            {
                var flame = GameObject.CreatePrimitive(PrimitiveType.Quad);
                flame.name = "Flame";
                var col = flame.GetComponent<Collider>(); if (col != null) { col.enabled = false; Destroy(col); }
                flame.transform.SetParent(transform, false);
                float a0 = (f / 10f) * Mathf.PI * 2f;
                float r = 0.6f + (f % 3) * 0.9f;
                flame.transform.localPosition = new Vector3(Mathf.Cos(a0) * r, 0.35f + (f % 2) * 0.25f, Mathf.Sin(a0) * r);
                flame.transform.localRotation = Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f);
                flame.transform.localScale = new Vector3(0.8f, 1.2f + (f % 3) * 0.35f, 1f);
                var mr = flame.GetComponent<MeshRenderer>();
                if (flameShader != null)
                {
                    var mat = new Material(flameShader);
                    mat.color = new Color(1f, 0.45f + (f % 3) * 0.08f, 0.08f, 0.75f);
                    mr.sharedMaterial = mat;
                }
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }

            for (int i = 0; i < Sectors; ++i)
            {
                float a = i * Mathf.PI * 2f / Sectors;
                Vector3 direction = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                float distance = Radius;
                if (Physics.Raycast(transform.position + Vector3.up * .26f, direction, out var obstruction,
                    Radius, ~0, QueryTriggerInteraction.Ignore) &&
                    obstruction.collider.GetComponentInParent<HealthSystem>() == null)
                    distance = Mathf.Max(0f, obstruction.distance - .05f);
                radialLimits[i] = distance;
                var p = transform.position + direction * distance;
                if (Physics.Raycast(p + Vector3.up * .65f, Vector3.down, out var ground, 1.5f, ~0, QueryTriggerInteraction.Ignore) &&
                    ground.normal.y >= .55f && ground.collider.GetComponentInParent<HealthSystem>() == null)
                    p.y = ground.point.y + .055f;
                rim?.SetPosition(i, p);
            }
        }

        private void FixedUpdate()
        {
            float now = Time.time;
            if (now >= expiry) { enabled = false; Destroy(gameObject); return; }
            if (!extinguished && now >= nextSmokeCheck)
            {
                nextSmokeCheck = now + .12f;
                if (GrenadeSmoke.Extinguishes(this, now))
                {
                    extinguished = true;
                    expiry = Mathf.Min(expiry, now + .30f);
                    FindFirstObjectByType<ProceduralAudio>()?.PlaySoundAtPoint(
                        SoundType.UtilitySmoke, transform.position, .40f);
                }
            }
            if (rim != null)
            {
                float alpha = Mathf.Clamp01((expiry - now) * 2f);
                rim.startColor = rim.endColor = new Color(1f, .34f + .14f * Mathf.Sin(now * 8f), .063f, alpha);
            }
            if (extinguished || (visualOnly && fixedDamage == null) || now < nextTick) return;
            const float interval = .24f;
            nextTick = now + interval;
            if (fixedDamage != null)
            {
                fixedDamage(this, damagePerSecond * interval);
                return;
            }
            touched.Clear();
            Vector3 center = transform.position;
            Collider[] candidates = overlap;
            int count = Physics.OverlapSphereNonAlloc(center, Radius + 1f, candidates, ~0, QueryTriggerInteraction.Ignore);
            if (count == candidates.Length)
            {
                candidates = Physics.OverlapSphere(center, Radius + 1f, ~0, QueryTriggerInteraction.Ignore);
                count = candidates.Length;
            }
            for (int i = 0; i < count; i++)
            {
                Collider c = candidates[i];
                if (c == null) continue;
                HealthSystem health = c.GetComponentInParent<HealthSystem>();
                if (health == null || health.IsDead || !touched.Add(health)) continue;
                Vector3 point = health.transform.position;
                if (!Contains(point)) continue;
                if (Physics.Linecast(center + Vector3.up * .23f, point + Vector3.up * .35f, out var hit, ~0, QueryTriggerInteraction.Ignore) &&
                    hit.collider.GetComponentInParent<HealthSystem>() != health) continue;
                health.TakeDamage(damagePerSecond * interval, source ?? "Utilitário", "Incendiary", false, .1f);
            }
        }

        internal bool Contains(Vector3 position)
        {
            Vector3 delta = position - transform.position;
            float angle = Mathf.Repeat(Mathf.Atan2(delta.z, delta.x), Mathf.PI * 2f);
            float sector = angle * Sectors / (Mathf.PI * 2f);
            int left = Mathf.FloorToInt(sector);
            float limit = Mathf.Lerp(radialLimits[left % Sectors], radialLimits[(left + 1) % Sectors], sector - left);
            return Mathf.Abs(delta.y) <= 1.1f && delta.x * delta.x + delta.z * delta.z <= limit * limit;
        }

        private void OnDestroy()
        {
            active.Remove(this);
            if (material != null) Destroy(material);
        }
    }
}
