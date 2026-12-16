using System;
using System.Collections.Generic;
using System.IO;
using CS2Prototype.Combat;
using CS2Prototype.Player;
using UnityEngine;

namespace CS2Prototype.Core
{
    public sealed class UtilityTrainingController : MonoBehaviour
    {
        private readonly PracticePair recent = new PracticePair();
        private UtilityTrainingRecord comparisonContext;
        internal string Comparison => recent.Label;
        internal void ResetComparison() { comparisonContext = null; recent.Reset(); }

        private GameManager game;
        private PlayerMovement pawn;
        private GrenadeThrowController thrower;
        private UtilityTrainingStore store;
        private UtilityTrainingLibrary library;
        private UtilityTrainingRecord capture;
        private readonly List<Vector3> points = new List<Vector3>(UtilityTrainingLibrary.MaxPoints);
        private readonly List<Vector3> world = new List<Vector3>(UtilityTrainingLibrary.MaxPoints);
        private PracticeWorldLine trace, targetRing;
        private double launchedAt;
        private bool completed, enabledForPractice, showSaved, hasTarget, supportedPose;
        private Vector3 target;
        private int selected = -1;
        public string Status { get; private set; } = "Lance um utilitário para observar seu trajeto real.";
        public UtilityType SelectedType { get; private set; } = UtilityType.Smoke;
        public int Intensity { get; private set; } = 2;
        public int SavedCount => library?.records.Count ?? 0;
        public string SavedLabel => selected >= 0 && selected < SavedCount ?
            library.records[selected].name + " / " + library.records[selected].mapId : "Nenhum selecionado";
        public bool HasCompletedThrow => game != null && game.IsOfflinePractice && completed;

        public void Bind(GameManager owner, PlayerMovement player, GrenadeThrowController source)
        {
            if (thrower != null) thrower.PracticeLaunched -= OnLaunch;
            game = owner; pawn = player; thrower = source;
            trace ??= new PracticeWorldLine(owner);
            targetRing ??= new PracticeWorldLine(owner);
            if (thrower != null) thrower.PracticeLaunched += OnLaunch;
        }

        public void Activate(bool value)
        {
            enabledForPractice = value && game != null && game.IsOfflinePractice;
            if (!enabledForPractice) { ClearObservation(); return; }
            if (store == null)
            {
                store = new UtilityTrainingStore(Path.Combine(Application.persistentDataPath, "Practice"));
                library = store.Load();
                selected = SavedCount - 1;
                Status = store.Status;
            }
        }

        private bool CanAct => enabledForPractice && game != null && game.CanUsePracticeTools;

        public void CycleType()
        {
            if (!CanAct) return;
            var kinds = new[] { UtilityType.Smoke, UtilityType.Flash, UtilityType.HE, UtilityType.Molotov };
            SelectedType = kinds[(Array.IndexOf(kinds, SelectedType) + 1) % kinds.Length];
        }

        public void CycleIntensity() { if (CanAct) Intensity = (Intensity + 1) % 3; }

        public bool ThrowSelected()
        {
            if (!CanAct || thrower == null || pawn == null) return false;
            var aim = thrower.throwOrigin != null ? thrower.throwOrigin : pawn.transform;
            bool result = thrower.TryPracticeThrow(SelectedType, Intensity, aim.position, aim.forward);
            if (!result) Status = "Arremesso bloqueado: feche os menus, recupere a vida e aguarde o intervalo.";
            return result;
        }

        public bool MarkTarget()
        {
            if (!CanAct || pawn == null || pawn.cameraTransform == null || game.ActiveMap == null) return false;
            var eye = pawn.cameraTransform;
            if (!Physics.Raycast(eye.position, eye.forward, out var hit, 80f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            { Status = "Aponte para uma superfície a até 80 m."; return false; }
            target = game.ActiveMap.transform.InverseTransformPoint(hit.point);
            hasTarget = true;
            Status = "Alvo marcado. Objetivo: detonar a até 2,5 m do ponto; distância geométrica, não cobertura de efeito.";
            return true;
        }

        private void OnLaunch(GrenadeBehavior projectile, UtilityType kind, int intensity, float force, Vector3 origin, Vector3 direction)
        {
            if (!CanAct || game.ActiveMap == null || !game.TryCapturePracticePose(out var pose)) return;
            var map = game.ActiveMap.transform;
            capture = new UtilityTrainingRecord
            {
                id = Guid.NewGuid().ToString("N"), name = "Lançamento " + (SavedCount + 1), mapId = game.ActiveMap.mapId,
                pose = pose, utility = (int)kind, intensity = intensity, force = force,
                origin = map.InverseTransformPoint(origin),
                direction = map.InverseTransformDirection(direction).normalized,
                hasTarget = hasTarget, target = target
            };
            points.Clear(); completed = showSaved = false;
            supportedPose = game.IsPracticePoseSupported(pose);
            launchedAt = Time.timeAsDouble;
            var thisCapture = capture;
            Status = "Observando o projétil real (sem previsão).";
            projectile.ObservePractice(game, (point, burst) => Observe(thisCapture, point, burst));
        }

        private void Observe(UtilityTrainingRecord record, Vector3 point, bool burst)
        {
            if (!enabledForPractice || game == null || !game.IsOfflinePractice || capture != record ||
                game.ActiveMap == null || game.ActiveMap.mapId != record.mapId) return;
            Vector3 local = game.ActiveMap.transform.InverseTransformPoint(point);
            if (points.Count == 0 || (points[points.Count - 1] - local).sqrMagnitude > .0001f || burst)
            {
                if (points.Count < UtilityTrainingLibrary.MaxPoints) points.Add(local);
                else points[points.Count - 1] = local;
            }
            if (!burst) return;
            record.points = points.ToArray(); record.burst = local;
            record.flightSeconds = (float)(Time.timeAsDouble - launchedAt);
            completed = supportedPose && UtilityTrainingLibrary.Valid(record);
            if (completed)
            {
                if (comparisonContext == null || comparisonContext.mapId != record.mapId ||
                    comparisonContext.utility != record.utility || comparisonContext.intensity != record.intensity ||
                    comparisonContext.hasTarget != record.hasTarget ||
                    (comparisonContext.origin - record.origin).sqrMagnitude > .0625f ||
                    record.hasTarget && (comparisonContext.target - record.target).sqrMagnitude > .0001f)
                    recent.Reset();
                comparisonContext = record;
                recent.Record(record.hasTarget
                    ? $"{record.flightSeconds:F2}s de voo · {Vector3.Distance(record.burst, record.target):F2} m do alvo"
                    : $"{record.flightSeconds:F2}s de voo · sem alvo");
            }

            string goal = record.hasTarget ? $" · alvo a {Vector3.Distance(local, record.target):F2} m" +
                (Vector3.Distance(local, record.target) <= 2.5f ? " (objetivo atingido)" : " (tente ajustar)") : " · marque um alvo para avaliar distância";
            Status = $"Detonação observada em {record.flightSeconds:F2}s · {points.Count} pontos" + goal +
                (completed ? ". Pode salvar ou repetir." : ". Para salvar, lance com os pés apoiados no chão.");
        }

        public bool SaveLast(string name)
        {
            if (!CanAct || !completed || capture == null || store == null || library == null) return false;
            if (SavedCount >= UtilityTrainingLibrary.MaxRecords) { Status = "Limite de 24 lançamentos: remova um salvo antes."; return false; }
            var next = library.Copy();
            var item = JsonUtility.FromJson<UtilityTrainingRecord>(JsonUtility.ToJson(capture));
            item.id = Guid.NewGuid().ToString("N");
            item.name = string.IsNullOrWhiteSpace(name) ? capture.name : name.Trim();
            if (!UtilityTrainingLibrary.Valid(item)) { Status = "Nome inválido (1–48 caracteres, sem controles/tags)."; return false; }
            next.records.Add(item);
            if (!store.Save(next, out var message)) { Status = message; return false; }
            library = next; selected = SavedCount - 1; Status = message;
            return true;
        }

        public void NextSaved()
        {
            if (!CanAct || SavedCount == 0) return;
            selected = (selected + 1) % SavedCount; showSaved = true;
            Status = "Trajeto GRAVADO selecionado (não é previsão): " + SavedLabel;
        }

        public bool DeleteSelected()
        {
            if (!CanAct || selected < 0 || selected >= SavedCount) return false;
            var next = library.Copy(); next.records.RemoveAt(selected);
            if (!store.Save(next, out var message)) { Status = message; return false; }
            library = next; selected = SavedCount - 1; showSaved = false; Status = message;
            return true;
        }

        public bool ReplaySelected()
        {
            if (!CanAct || selected < 0 || selected >= SavedCount || thrower == null) return false;
            var record = library.records[selected];
            if (!UtilityTrainingLibrary.Valid(record)) return false;
            if (game.ActiveMap == null || game.ActiveMap.mapId != record.mapId)
                if (!game.TryChangePracticeMap(record.mapId)) { Status = "Mapa salvo não está disponível."; return false; }
            if (!game.TryRestorePracticePose(record.pose)) { Status = "Pose sem chão ou bloqueada neste mapa; não foi teleportado."; return false; }
            hasTarget = record.hasTarget; target = record.target;
            SelectedType = (UtilityType)record.utility; Intensity = record.intensity;
            var map = game.ActiveMap.transform;
            bool result = thrower.TryPracticeThrow(SelectedType, Intensity, map.TransformPoint(record.origin),
                map.TransformDirection(record.direction), record.force);
            if (!result) Status = "Repetição bloqueada pelo intervalo/menu. Tente novamente após fechar.";
            return result;
        }

        public void ClearObservation()
        {
            capture = null; completed = showSaved = hasTarget = supportedPose = false; points.Clear();
            trace?.Hide(); targetRing?.Hide();
        }

        private void LateUpdate()
        {
            if (!enabledForPractice || game == null || !game.IsOfflinePractice || game.ActiveMap == null)
            { trace?.Hide(); targetRing?.Hide(); return; }
            var map = game.ActiveMap;
            UtilityTrainingRecord shown = showSaved && selected >= 0 && selected < SavedCount ? library.records[selected] : capture;
            IReadOnlyList<Vector3> local = showSaved ? shown?.points : points;
            world.Clear();
            if (shown != null && shown.mapId == map.mapId && local != null)
                for (int i = 0; i < local.Count; i++) world.Add(map.transform.TransformPoint(local[i]));
            trace.Draw(world, showSaved ? new Color(.9f, .7f, .25f) : new Color(.2f, .9f, 1f));
            bool targetVisible = showSaved ? shown != null && shown.mapId == map.mapId && shown.hasTarget : hasTarget;
            if (targetVisible) targetRing.Ring(map.transform.TransformPoint(showSaved ? shown.target : target), new Color(.4f, 1f, .4f));
            else targetRing.Hide();
        }

        private void OnDisable() { enabledForPractice = false; ClearObservation(); }
        private void OnDestroy()
        {
            if (thrower != null) thrower.PracticeLaunched -= OnLaunch;
            trace?.Dispose(); targetRing?.Dispose();
        }
    }
}
