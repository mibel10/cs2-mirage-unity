using System.Collections.Generic;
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

        public void SetFloor(int floor)
        {
            SelectedFloor = Mathf.Clamp(floor, -1, 1);
            SetVerticesDirty();
        }

        public int VisibleDeathCount
        {
            get
            {
                int count = 0;
                if (_record != null)
                {
                    for (int i = 0; i < _record.ownDeaths.Count; i++)
                    {
                        if (MapCallouts.FloorForLocal(_record.mapId, _record.ownDeaths[i].localPosition) == SelectedFloor)
                            count++;
                    }
                }
                return count;
            }
        }

        protected override void OnPopulateMesh(UnityEngine.UI.VertexHelper vh)
        {
            vh.Clear();
            if (_record == null || !_record.terminal)
                return;

            Rect world = MapCallouts.LocalRadarBounds(_record.mapId);
            Rect view = rectTransform.rect;
            float pad = 10f;
            view = new Rect(view.x + pad, view.y + pad, Mathf.Max(1f, view.width - pad * 2f), Mathf.Max(1f, view.height - pad * 2f));
            var projection = new RadarCalloutProjection(world, view, 1, world.center);

            // Background
            Quad(vh, view, new Color32(10, 18, 28, 235));
            Outline(vh, view, new Color32(72, 110, 138, 180), 2f);

            // Subtle grid
            DrawGrid(vh, view, 24f);

            // Regions
            IReadOnlyList<MapCalloutRegion> regions = MapCallouts.Regions(_record.mapId);
            for (int i = 0; i < regions.Count; i++)
            {
                MapCalloutRegion region = regions[i];
                if (MapCallouts.FloorForLocal(_record.mapId, region.LabelPosition) != SelectedFloor)
                    continue;
                Vector2 min = projection.Project(region.LocalBounds.min);
                Vector2 max = projection.Project(region.LocalBounds.max);
                Rect area = projection.Clip(Rect.MinMaxRect(min.x, min.y, max.x, max.y));
                if (area.width <= 1f || area.height <= 1f)
                    continue;
                Quad(vh, area, new Color32(33, 66, 92, 70));
                Outline(vh, area, new Color32(120, 188, 220, 170), 1.5f);
            }

            // Death markers
            for (int i = 0; i < _record.ownDeaths.Count; i++)
            {
                MatchReviewDeath point = _record.ownDeaths[i];
                if (MapCallouts.FloorForLocal(_record.mapId, point.localPosition) != SelectedFloor)
                    continue;
                Vector2 p = projection.Project(point.localPosition);
                if (!projection.Visible(p, 6f))
                    continue;
                DrawDeathMarker(vh, p);
            }
        }

        private static void DrawGrid(UnityEngine.UI.VertexHelper vh, Rect view, float step)
        {
            Color32 line = new Color32(55, 85, 108, 35);
            for (float x = view.xMin; x <= view.xMax; x += step)
                Quad(vh, new Rect(x, view.yMin, 1f, view.height), line);
            for (float y = view.yMin; y <= view.yMax; y += step)
                Quad(vh, new Rect(view.xMin, y, view.width, 1f), line);
        }

        private static void DrawDeathMarker(UnityEngine.UI.VertexHelper vh, Vector2 p)
        {
            Color32 glow = new Color32(255, 120, 90, 70);
            Color32 core = new Color32(255, 146, 112, 255);
            Color32 white = new Color32(255, 238, 232, 220);

            // Outer diamond-ish glow
            Quad(vh, new Rect(p.x - 8f, p.y - 2.5f, 16f, 5f), glow);
            Quad(vh, new Rect(p.x - 2.5f, p.y - 8f, 5f, 16f), glow);

            // Cross
            Quad(vh, new Rect(p.x - 6f, p.y - 1.5f, 12f, 3f), core);
            Quad(vh, new Rect(p.x - 1.5f, p.y - 6f, 3f, 12f), core);

            // Center dot
            Quad(vh, new Rect(p.x - 2f, p.y - 2f, 4f, 4f), white);
        }

        private static void Outline(UnityEngine.UI.VertexHelper vh, Rect r, Color32 color, float thickness)
        {
            if (r.width <= 1f || r.height <= 1f)
                return;
            float t = Mathf.Max(1f, thickness);
            Quad(vh, new Rect(r.xMin, r.yMin, r.width, t), color);
            Quad(vh, new Rect(r.xMin, r.yMax - t, r.width, t), color);
            Quad(vh, new Rect(r.xMin, r.yMin, t, r.height), color);
            Quad(vh, new Rect(r.xMax - t, r.yMin, t, r.height), color);
        }

        private static void Quad(UnityEngine.UI.VertexHelper vh, Rect r, Color32 color)
        {
            int start = vh.currentVertCount;
            vh.AddVert(new Vector3(r.xMin, r.yMin), color, Vector2.zero);
            vh.AddVert(new Vector3(r.xMax, r.yMin), color, Vector2.zero);
            vh.AddVert(new Vector3(r.xMax, r.yMax), color, Vector2.zero);
            vh.AddVert(new Vector3(r.xMin, r.yMax), color, Vector2.zero);
            vh.AddTriangle(start, start + 1, start + 2);
            vh.AddTriangle(start + 2, start + 3, start);
        }
    }
}


