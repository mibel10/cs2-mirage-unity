using CS2Prototype.AI;
using CS2Prototype.Multiplayer;
using UnityEngine;

namespace CS2Prototype.Core
{
    public partial class GameManager
    {
        private GameObject _looseRadarC4;
        private Vector3 _looseRadarPosition;

        internal bool TryGetRadarDroppedC4(out Vector3 position)
        {
            position = _looseRadarPosition;
            return _looseRadarC4 != null && _roundActive && _plantedBomb == null &&
                (!IsOnlineMatch || (!_onlineIsWarmup && !_onlineRoundEnded));
        }

        private void SpawnLooseRadarC4(Vector3 position)
        {
            if (CurrentGameMode == GameMode.Deathmatch) return;
            ClearLooseRadarC4();
            _looseRadarPosition = position;
            GameObject package = GameObject.CreatePrimitive(PrimitiveType.Cube);
            package.name = "C4 no chão";
            package.transform.SetParent(transform, false);
            package.transform.position = position + Vector3.up * .18f;
            package.transform.localScale = new Vector3(.45f, .22f, .34f);
            if (package.TryGetComponent<Collider>(out var collider)) collider.enabled = false;
            if (package.TryGetComponent<Renderer>(out var renderer))
            {
                var props = new MaterialPropertyBlock();
                Color amber = new Color32(250, 181, 65, 255);
                props.SetColor("_Color", amber);
                props.SetColor("_BaseColor", amber);
                renderer.SetPropertyBlock(props);
            }
            _looseRadarC4 = package;
        }

        private void RecoverLooseRadarC4()
        {
            if (IsOnlineMatch || !TryGetRadarDroppedC4(out var position) || _playerTeam != "CT") return;
            foreach (var candidate in _activeBots)
            {
                if (candidate == null || !candidate.TryGetComponent<BotAI>(out var bot) ||
                    !bot.IsAliveForRadar || (bot.transform.position - position).sqrMagnitude > 2.25f)
                    continue;
                if (Physics.Linecast(bot.transform.position + Vector3.up * .55f, position + Vector3.up * .25f,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                Transform target = bombSiteA;
                if (CurrentGameMode != GameMode.Wingman && bombSiteB != null &&
                    (target == null || (bombSiteB.position - position).sqrMagnitude < (target.position - position).sqrMagnitude))
                    target = bombSiteB;
                if (target == null) return;
                bot.isBombCarrier = true;
                bot.targetBombsite = target;
                bot.targetSiteName = target == bombSiteA ? "A" : "B";
                bot.OnBombPlantedByBot = HandleBombPlanted;
                ClearLooseRadarC4();
                return;
            }
        }

        private void ClearLooseRadarC4()
        {
            if (_looseRadarC4 != null)
            {
                _looseRadarC4.SetActive(false);
                Destroy(_looseRadarC4);
            }
            _looseRadarC4 = null;
        }
    }
}
