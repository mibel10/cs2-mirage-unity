using System.Collections.Generic;
using CS2Prototype.Core;
using UnityEngine;
using UnityEngine.UI;

namespace CS2Prototype.UI
{
    /// <summary>A low-cost north-up outline, drawn from arena collision geometry and the local height slice.</summary>
    public sealed class MirageRadarPlan : MaskableGraphic
    {
        private readonly List<(Collider Collider, Bounds Bounds)> _blocks = new(256);
        private Rect _world;
        private float _deckY;
        private float _deckHeight = 2.35f;
        private int _deck = int.MinValue;

        internal void Bind(MapDefinition map)
        {
            _blocks.Clear();
            _deck = int.MinValue;
            if (map != null)
            {
                _world = map.RadarWorldBounds;
                _deckHeight = Mathf.Max(1f, map.radarDeckHeight);
                _deckY = map.ctSpawnPoint != null ? map.ctSpawnPoint.position.y : map.transform.position.y;
                foreach (var part in map.GetComponentsInChildren<Collider>(false))
                {
                    if (_blocks.Count >= 900) break;
                    if (part == null || !part.enabled || part.isTrigger || part is CharacterController ||
                        part.attachedRigidbody != null) continue;
                    Bounds b = part.bounds;
                    if (b.size.x < .45f || b.size.z < .45f || b.size.y < .35f ||
                        b.max.x < _world.xMin || b.min.x > _world.xMax ||
                        b.max.z < _world.yMin || b.min.z > _world.yMax) continue;
                    _blocks.Add((part, b));
                }
            }
            SetVerticesDirty();
        }

        internal static int Deck(float relativeY) => relativeY > 1.55f ? 1 : relativeY < -1.55f ? -1 : 0;

        internal int SetDeck(Vector3 feet)
        {
            int next = Slice(feet.y - _deckY);
            if (next != _deck) { _deck = next; SetVerticesDirty(); }
            return next;
        }

        private int Slice(float height) => height > _deckHeight * .6f ? 1 : height < -_deckHeight * .6f ? -1 : 0;
        internal int FloorFor(Vector3 feet) => Slice(feet.y - _deckY);

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (_world.width <= 0f || _world.height <= 0f) return;
            Rect rect = GetPixelAdjustedRect();
            float deckY = _deckY + (_deck == int.MinValue ? 0 : _deck) * _deckHeight;
            foreach (var part in _blocks)
            {
                if (part.Collider == null) continue;
                Bounds b = part.Bounds;
                bool atLevel = b.min.y < deckY + 1.7f && b.max.y > deckY + .32f;
                bool platform = Mathf.Abs(b.max.y - deckY) < .95f && b.size.y < .8f;
                if (!atLevel && !platform) continue;
                float x1 = Mathf.Lerp(rect.xMin, rect.xMax, Mathf.InverseLerp(_world.xMin, _world.xMax, b.min.x));
                float x2 = Mathf.Lerp(rect.xMin, rect.xMax, Mathf.InverseLerp(_world.xMin, _world.xMax, b.max.x));
                float y1 = Mathf.Lerp(rect.yMin, rect.yMax, Mathf.InverseLerp(_world.yMin, _world.yMax, b.min.z));
                float y2 = Mathf.Lerp(rect.yMin, rect.yMax, Mathf.InverseLerp(_world.yMin, _world.yMax, b.max.z));
                if (x2 - x1 < .01f || y2 - y1 < .01f) continue;
                int start = vh.currentVertCount;
                Color32 c = platform ? new Color32(55, 81, 99, 70) : new Color32(123, 157, 175, 108);
                vh.AddVert(new Vector3(x1, y1), c, Vector2.zero);
                vh.AddVert(new Vector3(x2, y1), c, Vector2.zero);
                vh.AddVert(new Vector3(x2, y2), c, Vector2.zero);
                vh.AddVert(new Vector3(x1, y2), c, Vector2.zero);
                vh.AddTriangle(start, start + 1, start + 2);
                vh.AddTriangle(start + 2, start + 3, start);
            }
        }
    }
}
