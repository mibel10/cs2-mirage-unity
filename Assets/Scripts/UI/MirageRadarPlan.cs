using System.Collections.Generic;
using CS2Prototype.Core;
using UnityEngine;

namespace CS2Prototype.UI
{
    /// <summary>A low-cost north-up outline, drawn from arena collision geometry and the local height slice.</summary>
    public sealed class MirageRadarPlan : UnityEngine.UI.MaskableGraphic
    {
        private readonly List<(Collider Collider, Bounds Bounds)> _blocks = new(256);
        private Rect _world;
        private float _deckY;
        private float _deckHeight = 2.35f;
        private int _deck = int.MinValue;
        private MapDefinition _map;
        private float _zoom = 1f;
        private Vector2 _focus;
        internal RadarCalloutProjection Projection => new RadarCalloutProjection(_world, rectTransform.rect, _zoom, _focus);

        internal void Bind(MapDefinition map)
        {
            _blocks.Clear();
            _deck = int.MinValue;
            _map = map;
            _world = default;
            if (map != null)
            {
                MapCallouts.RegisterMap(map);
                _world = map.RadarWorldBounds;
                _focus = _world.center;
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
            int next = FloorFor(feet);
            if (next != _deck) { _deck = next; SetVerticesDirty(); }
            return next;
        }

        private int Slice(float height) => height > _deckHeight * .6f ? 1 : height < -_deckHeight * .6f ? -1 : 0;
        internal int FloorFor(Vector3 feet)
        {
            if (_map != null && _map.mapId == "reactor")
            {
                float y = _map.transform.InverseTransformPoint(feet).y;
                return y < 2.5f ? -1 : y >= 7.5f ? 1 : 0;
            }
            return Slice(feet.y - _deckY);
        }

        internal void SetView(float zoom, Vector3 focus)
        {
            zoom = CrosshairProfile.IsFinite(zoom) ? Mathf.Clamp(zoom, 1f, 2f) : 1f;
            Vector2 next = zoom <= 1f ? _world.center
                : (CrosshairProfile.IsFinite(focus.x) && CrosshairProfile.IsFinite(focus.z) ? new Vector2(focus.x, focus.z) : _focus);
            if (Mathf.Approximately(zoom, _zoom) && (next - _focus).sqrMagnitude < .001f) return;
            _zoom = zoom; _focus = next; SetVerticesDirty();
        }

        internal Vector2 ProjectTo(RectTransform parent, Vector3 world)
        {
            Vector3 point = parent.InverseTransformPoint(rectTransform.TransformPoint(Projection.Project(world)));
            return new Vector2(point.x, point.y);
        }
        internal bool Contains(Vector3 world, float margin = 0) => Projection.Visible(Projection.Project(world), margin);
        internal Rect ViewIn(RectTransform parent)
        {
            Rect rect = rectTransform.rect;
            Vector2 min = parent.InverseTransformPoint(rectTransform.TransformPoint(rect.min));
            Vector2 max = parent.InverseTransformPoint(rectTransform.TransformPoint(rect.max));
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        protected override void OnPopulateMesh(UnityEngine.UI.VertexHelper vh)
        {
            vh.Clear();
            if (_world.width <= 0f || _world.height <= 0f) return;
            float deckY = _deckY + (_deck == int.MinValue ? 0 : _deck) * _deckHeight;
            if (_map != null && _map.mapId == "reactor")
                deckY = _map.transform.TransformPoint(new Vector3(0, _deck < 0 ? 0 : _deck > 0 ? 8.5f : 5, 0)).y;
            var projection = Projection;

            // Subtle frame for readability.
            DrawRect(vh, projection.View, new Color32(120, 170, 196, 24));

            foreach (var part in _blocks)
            {
                if (part.Collider == null) continue;
                Bounds b = part.Bounds;
                bool atLevel = b.min.y < deckY + 1.7f && b.max.y > deckY + .32f;
                bool reactorBase = _map != null && _map.mapId == "reactor" && _deck < 0 &&
                    Mathf.Abs(b.max.y - deckY) < .25f && b.size.y <= 1.1f;
                bool platform = Mathf.Abs(b.max.y - deckY) < .95f && (b.size.y < .8f || reactorBase);
                if (!atLevel && !platform) continue;
                Vector2 min = projection.Project(b.min), max = projection.Project(b.max);
                Rect clipped = projection.Clip(Rect.MinMaxRect(min.x, min.y, max.x, max.y));
                if (clipped.width < .01f || clipped.height < .01f) continue;

                Color32 fill = platform ? new Color32(64, 98, 118, 78) : new Color32(132, 168, 188, 118);
                Color32 edge = platform ? new Color32(120, 180, 204, 90) : new Color32(196, 224, 236, 95);
                DrawRect(vh, clipped, fill);
                // Top edge highlight for a cleaner tactical read.
                float edgeH = Mathf.Clamp(clipped.height * 0.18f, 0.8f, 2.2f);
                DrawRect(vh, new Rect(clipped.xMin, clipped.yMax - edgeH, clipped.width, edgeH), edge);
            }
        }

        private static void DrawRect(UnityEngine.UI.VertexHelper vh, Rect r, Color32 c)
        {
            int start = vh.currentVertCount;
            vh.AddVert(new Vector3(r.xMin, r.yMin), c, Vector2.zero);
            vh.AddVert(new Vector3(r.xMax, r.yMin), c, Vector2.zero);
            vh.AddVert(new Vector3(r.xMax, r.yMax), c, Vector2.zero);
            vh.AddVert(new Vector3(r.xMin, r.yMax), c, Vector2.zero);
            vh.AddTriangle(start, start + 1, start + 2);
            vh.AddTriangle(start + 2, start + 3, start);
        }
    }
}
