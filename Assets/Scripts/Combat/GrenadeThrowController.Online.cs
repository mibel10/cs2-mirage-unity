using System;
using System.Collections.Generic;
using UnityEngine;
using CS2Prototype.Audio;
using CS2Prototype.Core;
using CS2Prototype.Multiplayer;

namespace CS2Prototype.Combat
{
    public partial class GrenadeThrowController
    {
        private const float OnlineThrowInterval = .34f;
        private const float OnlineLaunchForce = 14f;
        private sealed class UtilityAllowance
        {
            public int LastRequest;
            public float NextThrowAt;
            public int Round = int.MinValue;
            // Set while the peer is observed dead; the next accepted throw
            // (after the respawn that reseeds the local inventory) refills.
            public bool SeenDead;
            // Host-side remaining counts per type, mirroring
            // UtilityInventory.MaxPerType (private there): Smoke 1, Flash 2,
            // HE 1, Molotov 1. Seeded/refilled by the host only, never
            // trusted from the requesting client.
            public int Smoke = 1, Flash = 2, HE = 1, Molotov = 1;

            public int Remaining(UtilityType kind) => kind switch
            {
                UtilityType.Smoke => Smoke,
                UtilityType.Flash => Flash,
                UtilityType.HE => HE,
                UtilityType.Molotov => Molotov,
                _ => 0
            };

            public void Spend(UtilityType kind)
            {
                switch (kind)
                {
                    case UtilityType.Smoke: Smoke--; break;
                    case UtilityType.Flash: Flash--; break;
                    case UtilityType.HE: HE--; break;
                    case UtilityType.Molotov: Molotov--; break;
                }
            }

            public void Refill()
            {
                Smoke = 1; Flash = 2; HE = 1; Molotov = 1;
            }
        }

        private static GrenadeThrowController onlineController;
        private readonly Dictionary<int, UtilityAllowance> allowances = new Dictionary<int, UtilityAllowance>();
        private readonly Dictionary<int, GrenadeBehavior> proxies = new Dictionary<int, GrenadeBehavior>();
        private readonly HashSet<int> observedLaunches = new HashSet<int>();
        private readonly HashSet<int> observedDetonations = new HashSet<int>();
        // FIFO order for the observed sets so the 256 cap evicts the oldest
        // entry (ring) instead of disabling online utilities for good.
        private readonly Queue<int> observedLaunchOrder = new Queue<int>();
        private readonly Queue<int> observedDetonationOrder = new Queue<int>();
        private int observedRound = int.MinValue;
        private const int ObservedCap = 256;
        private readonly RaycastHit[] occlusionHits = new RaycastHit[24];
        private int nextRequest, nextHostThrow, inventoryRound = int.MinValue;

        private void RegisterOnlineUtilityController() => onlineController = this;
        private void OnDestroy()
        {
            if (onlineController == this) onlineController = null;
        }

        internal static void ResetOnlineUtilities()
        {
            if (onlineController == null) return;
            var controller = onlineController;
            controller.inventoryRound = int.MinValue;
            controller.allowances.Clear();
            controller.proxies.Clear();
            controller.observedLaunches.Clear();
            controller.observedDetonations.Clear();
            controller.observedLaunchOrder.Clear();
            controller.observedDetonationOrder.Clear();
            controller.observedRound = int.MinValue;
        }

        private void RollObservedRound(int round)
        {
            if (round == observedRound) return;
            observedRound = round;
            observedLaunches.Clear();
            observedLaunchOrder.Clear();
            observedDetonations.Clear();
            observedDetonationOrder.Clear();
        }

        private static bool AddObserved(HashSet<int> set, Queue<int> order, int id)
        {
            if (set.Contains(id)) return false;
            if (set.Count >= ObservedCap && order.Count > 0) set.Remove(order.Dequeue());
            set.Add(id);
            order.Enqueue(id);
            return true;
        }

        // Host-side liveness watch: a death observed between throws (not
        // just an attempt while dead) marks the allowance so the refill
        // happens on the first accepted throw after the respawn.
        private void TrackAllowanceRespawns(OnlineMultiplayerManager net)
        {
            if (allowances.Count == 0 || net == null || !net.IsHost) return;
            foreach (var entry in allowances)
            {
                bool alive;
                if (entry.Key == net.LocalPeerId)
                    alive = health != null && !health.IsDead;
                else
                    alive = net.RemotePlayers.TryGetValue(entry.Key, out var actor) && actor != null &&
                        actor.isAlive && actor.health > 0f && float.IsFinite(actor.health);
                if (!alive) entry.Value.SeenDead = true;
            }
        }

        private void MarkAllowanceDead(int peer)
        {
            if (allowances.TryGetValue(peer, out var allowance)) allowance.SeenDead = true;
        }

        private static bool TryType(int raw, out UtilityType kind)
        {
            kind = (UtilityType)raw;
            return kind == UtilityType.Smoke || kind == UtilityType.Flash ||
                kind == UtilityType.HE || kind == UtilityType.Molotov;
        }

        private static bool IsFinite(Vector3 p)
        {
            return !(float.IsNaN(p.x) || float.IsInfinity(p.x) ||
                     float.IsNaN(p.y) || float.IsInfinity(p.y) ||
                     float.IsNaN(p.z) || float.IsInfinity(p.z));
        }

        private static bool IsWorldPosition(Vector3 position) =>
            IsFinite(position) && Mathf.Abs(position.x) <= 10000f &&
            Mathf.Abs(position.y) <= 10000f && Mathf.Abs(position.z) <= 10000f;

        private static bool HasTransport(OnlineMultiplayerManager net) =>
            net != null && net.IsOnlineActive && net.SupportsHostGameplaySync;

        private void MaintainOnlineUtilityInventory()
        {
            if (game == null || !game.IsOnlineMatch || !HasTransport(OnlineMultiplayerManager.Instance)) return;
            inventory ??= new UtilityInventory();
            TrackAllowanceRespawns(OnlineMultiplayerManager.Instance);
            if (inventoryRound == game.RoundNumber) return;
            inventoryRound = game.RoundNumber;
            // RespawnLocalOnlinePlayer already seeds smoke/flash/HE. Match the
            // fourth utility allocated by the authenticated host's allowance.
            if (inventory.GetCount(UtilityType.Molotov) == 0)
                inventory.Add(UtilityType.Molotov);
        }

        private bool TryOnlineThrow(UtilityType type, int strength, Vector3 aim)
        {
            inventory ??= new UtilityInventory();
            var net = OnlineMultiplayerManager.Instance;
            if (!HasTransport(net))
            {
                Notice("Utilitarios online disponiveis em salas Unity Relay compativeis.");
                return false;
            }
            if (inventory.GetCount(type) == 0)
            {
                Notice("Nenhum utilitario desse tipo.");
                return false;
            }
            if (nextRequest == int.MaxValue) return false;
            int request = nextRequest + 1;
            if (net.IsHost)
            {
                bool accepted = TryAcceptOnlineThrow(net.LocalPeerId, game.RoundNumber, request, type, strength, aim);
                if (!accepted)
                {
                    Notice("Arremesso nao disponivel neste momento.");
                    return false;
                }
                nextRequest = request;
                nextThrow = Time.time + OnlineThrowInterval;
                return true;
            }
            bool sent = net.RequestOnlineUtility(game.RoundNumber, request, (int)type, strength, aim);
            if (!sent)
            {
                Notice("Nao foi possivel enviar o arremesso.");
                return false;
            }
            nextRequest = request;
            nextThrow = Time.time + OnlineThrowInterval;
            return true;
        }

        private bool TryAcceptOnlineThrow(int peer, int round, int request, UtilityType kind, int strength, Vector3 aim)
        {
            var net = OnlineMultiplayerManager.Instance;
            if (!HasTransport(net) || !net.IsHost || game == null || !game.IsUtilityRoundLive(round) ||
                peer <= 0 || request <= 0 || strength < 0 || strength > 2 || !IsFinite(aim) ||
                aim.sqrMagnitude < .85f || aim.sqrMagnitude > 1.15f || nextHostThrow == int.MaxValue)
                return false;
            Vector3 position;
            GameObject source;
            if (peer == net.LocalPeerId)
            {
                if (health == null || health.IsDead) { MarkAllowanceDead(peer); return false; }
                if (inventory.GetCount(kind) <= 0) return false;
                source = gameObject;
                position = throwOrigin != null ? throwOrigin.position : transform.position + Vector3.up * 1.55f;
            }
            else
            {
                if (!net.RemotePlayers.TryGetValue(peer, out var actor) || actor == null || !actor.isAlive ||
                    actor.health <= 0f || float.IsNaN(actor.health) || float.IsInfinity(actor.health))
                {
                    MarkAllowanceDead(peer);
                    return false;
                }
                source = actor.gameObject;
                position = actor.transform.position + Vector3.up * 1.55f;
            }

            if (!IsWorldPosition(position)) return false;
            if (!allowances.TryGetValue(peer, out UtilityAllowance allowance))
            {
                // Defense in depth: only already-connected avatar IDs can reach here.
                if (allowances.Count >= 64) return false;
                allowance = new UtilityAllowance();
                allowances.Add(peer, allowance);
            }
            // Refill on a new round or after an observed death/respawn
            // (the respawn reseeds the local inventory in warmup/DM, so
            // the host allowance must follow it, not only ClearRound).
            // LastRequest/NextThrowAt survive the refill: request ids are
            // monotonic per client, which blocks replays across refills.
            if (allowance.Round != round || allowance.SeenDead)
            {
                allowance.Refill();
                allowance.Round = round;
                allowance.SeenDead = false;
            }
            if (request <= allowance.LastRequest || Time.time + .025f < allowance.NextThrowAt ||
                allowance.Remaining(kind) <= 0) return false;
            allowance.LastRequest = request;
            allowance.NextThrowAt = Time.time + OnlineThrowInterval;
            allowance.Spend(kind);

            int id = ++nextHostThrow;
            Vector3 velocity = LaunchVector(strength, aim, OnlineLaunchForce);
            if (peer == net.LocalPeerId) NoteAcceptedThrow(kind, strength);
            SpawnProjectile(kind, source, position, velocity,
                burst => HostDetonate(round, id, peer, kind, burst));
            net.BroadcastOnlineUtilityLaunch(round, id, peer, (int)kind, position, velocity);
            return true;
        }

        private void NoteAcceptedThrow(UtilityType kind, int strength = -1)
        {
            (inventory ??= new UtilityInventory()).Use(kind);
            string label = strength < 0 ? RadioCallouts.GetCallout(kind) :
                RadioCallouts.GetCallout(kind) + " • " + ThrowModeLabel((ThrowMode)strength);
            hud?.ShowWarningToast(label, new Color(1f, .85f, .2f));
        }

        private bool HostStillAuthoritative(int round, out OnlineMultiplayerManager net)
        {
            net = OnlineMultiplayerManager.Instance;
            return HasTransport(net) && net.IsHost && game != null && game.IsUtilityRoundLive(round);
        }

        private void HostDetonate(int round, int id, int ownerId, UtilityType kind, Vector3 position)
        {
            if (!IsWorldPosition(position) || !HostStillAuthoritative(round, out var net)) return;
            if (kind == UtilityType.Molotov && !FireArea.HasGround(position)) return;
            net.BroadcastOnlineUtilityEffect(round, id, (int)kind, position);
            if (kind == UtilityType.Flash && net.HasRoomRuntime)
            {
                foreach (var subject in net.RoomPlayers)
                {
                    if (!subject.Alive) continue;
                    Vector3 eye = subject.position + Vector3.up * (subject.crouched ? 1 : 1.55f);
                    Vector3 forward = Quaternion.Euler(0, subject.yaw, 0) * Vector3.forward;
                    if (Flashbang.CalculateBlindAmount(eye, position, forward) > 0 &&
                        !IsWorldOccluded(position, eye) && !GrenadeSmoke.BlocksSight(position, eye))
                        net.RecordFlash(round, id, ownerId, subject.peer);
                }
            }
            ShowEffect(kind, position, ownerId,
                kind == UtilityType.Molotov ? (fire, amount) => ApplyAuthorizedFire(round, id, ownerId, fire, amount) : null);
            if (kind == UtilityType.HE)
                ApplyAuthorizedImpact(round, id, ownerId, 0, position, null, 99f);
        }

        private void ShowEffect(UtilityType kind, Vector3 position, int ownerId, Action<FireArea, float> fire)
        {
            switch (kind)
            {
                case UtilityType.Smoke:
                    GrenadeSmoke.Spawn(position);
                    audio?.PlaySoundAtPoint(SoundType.UtilitySmoke, position, .65f);
                    break;
                case UtilityType.Flash:
                    GrenadeBehavior.ApplyFlash(position);
                    audio?.PlaySoundAtPoint(SoundType.UtilityFlash, position, .9f);
                    break;
                case UtilityType.HE:
                    GrenadeSmoke.DisplaceBlast(position);
                    audio?.PlaySoundAtPoint(SoundType.KillChime, position, .85f);
                    break;
                case UtilityType.Molotov:
                    FireArea.Spawn(position, PlayerName(ownerId), true, fire);
                    audio?.PlaySoundAtPoint(SoundType.UtilityIgnite, position, .55f);
                    break;
            }
        }

        private string PlayerName(int peer)
        {
            var net = OnlineMultiplayerManager.Instance;
            if (net != null)
            {
                if (peer == net.LocalPeerId) return net.LocalPlayerName;
                if (net.RemotePlayers.TryGetValue(peer, out var actor) && actor != null) return actor.playerName;
            }
            return "Utilitário";
        }

        private void ApplyAuthorizedFire(int round, int id, int owner, FireArea fire, float amount) =>
            ApplyAuthorizedImpact(round, id, owner, 1, fire.transform.position, fire, amount);

        private bool IsWorldOccluded(Vector3 start, Vector3 end)
        {
            Vector3 d = end - start;
            float length = d.magnitude;
            if (length <= .001f) return false;
            int count = Physics.RaycastNonAlloc(start, d / length, occlusionHits, length, ~0, QueryTriggerInteraction.Ignore);
            RaycastHit[] hits = occlusionHits;
            if (count == hits.Length)
            {
                hits = Physics.RaycastAll(start, d / length, length, ~0, QueryTriggerInteraction.Ignore);
                count = hits.Length;
            }
            for (int i = 0; i < count; ++i)
            {
                Collider candidate = hits[i].collider;
                if (candidate != null && candidate.GetComponentInParent<HealthSystem>() == null &&
                    candidate.GetComponentInParent<RemotePlayerAvatar>() == null) return true;
            }
            return false;
        }

        private float ResolveImpact(int mode, Vector3 origin, FireArea fire, Vector3 feet, float cap)
        {
            if (!IsWorldPosition(feet)) return 0f;
            Vector3 eye = feet + Vector3.up * .65f;
            if (mode == 1)
                return fire != null && fire.Contains(feet) &&
                    !IsWorldOccluded(origin + Vector3.up * .22f, feet + Vector3.up * .35f) ? cap : 0f;
            float distance = Vector3.Distance(origin, eye);
            if (distance >= 8f) return 0f;
            return cap * (1f - distance / 8f) * (IsWorldOccluded(origin, eye) ? .25f : 1f);
        }

        private void ApplyAuthorizedImpact(int round, int id, int ownerId, int mode, Vector3 position, FireArea fire, float cap)
        {
            if (!HostStillAuthoritative(round, out var net)) return;
            if (net.HasRoomRuntime)
            {
                foreach (var subject in net.RoomPlayers)
                {
                    if (!subject.Alive) continue;
                    float amount = ResolveImpact(mode, position, fire, subject.position, cap);
                    if (amount >= .1f) net.ApplyAuthorityDamage(ownerId, subject.peer, amount, false,
                        mode == 0 ? .7f : .1f, mode == 0 ? "HE" : "Incendiary");
                }
                return;
            }
            if (health != null && !health.IsDead)
            {
                float amount = ResolveImpact(mode, position, fire, transform.position, cap);
                if (amount >= .1f)
                {
                    float before = health.CurrentHealth;
                    ApplyLocalOnlineImpact(ownerId, mode, amount);
                    net.ReportHealthAppliedByHost(ownerId, before-health.CurrentHealth);
                }
            }
            foreach (var entry in net.RemotePlayers)
            {
                var subject = entry.Value;
                if (subject == null || !subject.isAlive || subject.health <= 0f) continue;
                float amount = ResolveImpact(mode, position, fire, subject.transform.position, cap);
                if (amount >= .1f)
                    net.SendOnlineUtilityImpact(round, id, entry.Key, ownerId, mode, amount);
            }
        }

        private void ApplyLocalOnlineImpact(int ownerId, int mode, float amount)
        {
            if (health == null || health.IsDead) return;
            health.TakeDamage(amount, PlayerName(ownerId), mode == 0 ? "HE" : "Incendiary", false, mode == 0 ? .7f : .1f);
        }

        // Incoming callbacks are dispatched on Unity's main thread only, after
        // the transport checks the authenticated connection of origin/destination.
        public static void ReceiveOnlineUtilityRequest(int senderPeerId, int round, int request, int type, int strength, Vector3 aim)
        {
            var controller = onlineController;
            if (controller != null && TryType(type, out var kind))
                controller.TryAcceptOnlineThrow(senderPeerId, round, request, kind, strength, aim);
        }

        private bool CanReceiveHostEvent(int round)
        {
            var net = OnlineMultiplayerManager.Instance;
            return HasTransport(net) && !net.IsHost && game != null && game.IsUtilityRoundCurrent(round);
        }

        public static void ReceiveOnlineUtilityLaunch(int round, int throwId, int ownerPeerId, int type, Vector3 origin, Vector3 velocity)
        {
            var c = onlineController;
            var net = OnlineMultiplayerManager.Instance;
            if (c == null || throwId <= 0 || ownerPeerId <= 0 || !c.CanReceiveHostEvent(round) ||
                !TryType(type, out var kind) || !IsWorldPosition(origin) || !IsFinite(velocity) ||
                velocity.sqrMagnitude > 324f) return;
            c.RollObservedRound(round);
            if (!AddObserved(c.observedLaunches, c.observedLaunchOrder, throwId)) return;
            if (ownerPeerId == net.LocalPeerId) c.NoteAcceptedThrow(kind);
            if (c.observedDetonations.Contains(throwId)) return;
            // Cosmetic replica only: it never creates a cloud, damage or a
            // fire area. The reliable host detonation determines those.
            var projectile = SpawnProjectile(kind, null, origin, velocity, _ => c.proxies.Remove(throwId));
            c.proxies.Add(throwId, projectile);
        }

        public static void ReceiveOnlineUtilityEffect(int round, int throwId, int type, Vector3 pos)
        {
            var c = onlineController;
            if (c == null || throwId <= 0 || !c.CanReceiveHostEvent(round) || !IsWorldPosition(pos) ||
                !TryType(type, out var kind)) return;
            c.RollObservedRound(round);
            if (!AddObserved(c.observedDetonations, c.observedDetonationOrder, throwId)) return;
            if (c.proxies.TryGetValue(throwId, out var projectile))
            {
                c.proxies.Remove(throwId);
                if (projectile != null) projectile.Cancel();
            }
            c.ShowEffect(kind, pos, 0, null);
        }

        public static void ReceiveOnlineUtilityImpact(int round, int throwId, int ownerPeerId, int mode, float amount)
        {
            var c = onlineController;
            if (OnlineMultiplayerManager.Instance?.HasRoomRuntime == true) return;
            if (c == null || throwId <= 0 || ownerPeerId <= 0 || !c.CanReceiveHostEvent(round) ||
                (mode != 0 && mode != 1) || float.IsNaN(amount) || float.IsInfinity(amount) ||
                amount < .1f || amount > (mode == 0 ? 99f : 10f)) return;
            c.ApplyLocalOnlineImpact(ownerPeerId, mode, amount);
        }
    }
}
