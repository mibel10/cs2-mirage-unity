using CS2Prototype.Core;
using UnityEngine;

namespace CS2Prototype.UI
{
    /// <summary>Post-session-only schematic. Draws authored areas and the owner's recorded deaths,
    /// never remote players, enemy positions, interpolated tracks or a live heatmap.</summary>
    public sealed class MatchReviewDeathMap : UnityEngine.UI.MaskableGraphic
    {
        private MatchReviewRecord _record;
        public int SelectedFloor { get; private set; }
        public bool Bind(MatchReviewRecord record)
        {
            _record = MatchReviewStore.Valid(record) ? record.Copy() : null;
            SelectedFloor = 0;
            SetVerticesDirty();
            return _record != null;
        }
        public void SetFloor(int floor) { SelectedFloor = Mathf.Clamp(floor, -1, 1); SetVerticesDirty(); }
        public int VisibleDeathCount
        {
            get
            {
                int count = 0;
                if (_record != null) foreach (var point in _record.ownDeaths)
                    if (MapCallouts.FloorForLocal(_record.mapId, point.localPosition) == SelectedFloor) count++;
                return count;
            }
        }

        protected override void OnPopulateMesh(UnityEngine.UI.VertexHelper vh)
        {
            vh.Clear();
            if (_record == null || !_record.terminal) return;
            Rect world = MapCallouts.LocalRadarBounds(_record.mapId);
            var view = rectTransform.rect;
            view = new Rect(view.x + 8, view.y + 8, Mathf.Max(1, view.width - 16), Mathf.Max(1, view.height - 16));
            var projection = new RadarCalloutProjection(world, view, 1, world.center);
            foreach (var region in MapCallouts.Regions(_record.mapId))
            {
                if (MapCallouts.FloorForLocal(_record.mapId, region.LabelPosition) != SelectedFloor) continue;
                Vector2 min = projection.Project(region.LocalBounds.min), max = projection.Project(region.LocalBounds.max);
                Rect area = projection.Clip(Rect.MinMaxRect(min.x, min.y, max.x, max.y));
                Outline(vh, area, new Color32(92, 143, 168, 150));
            }
            foreach (var point in _record.ownDeaths)
            {
                if (MapCallouts.FloorForLocal(_record.mapId, point.localPosition) != SelectedFloor) continue;
                Vector2 p = projection.Project(point.localPosition);
                if (!projection.Visible(p, 4)) continue;
                Color32 color = new Color32(255, 133, 101, 255);
                Quad(vh, new Rect(p.x - 5, p.y - 1.5f, 10, 3), color);
                Quad(vh, new Rect(p.x - 1.5f, p.y - 5, 3, 10), color);
            }
        }

        private static void Outline(UnityEngine.UI.VertexHelper vh, Rect r, Color32 color)
        {
            if (r.width <= 1 || r.height <= 1) return;
            Quad(vh, new Rect(r.xMin, r.yMin, r.width, 1), color);
            Quad(vh, new Rect(r.xMin, r.yMax - 1, r.width, 1), color);
            Quad(vh, new Rect(r.xMin, r.yMin, 1, r.height), color);
            Quad(vh, new Rect(r.xMax - 1, r.yMin, 1, r.height), color);
        }
        private static void Quad(UnityEngine.UI.VertexHelper vh, Rect r, Color32 color)
        {
            int start = vh.currentVertCount;
            vh.AddVert(new Vector3(r.xMin, r.yMin), color, Vector2.zero);
            vh.AddVert(new Vector3(r.xMax, r.yMin), color, Vector2.zero);
            vh.AddVert(new Vector3(r.xMax, r.yMax), color, Vector2.zero);
            vh.AddVert(new Vector3(r.xMin, r.yMax), color, Vector2.zero);
            vh.AddTriangle(start, start + 1, start + 2); vh.AddTriangle(start + 2, start + 3, start);
        }
    }
}
