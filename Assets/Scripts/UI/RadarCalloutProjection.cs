using System;
using System.Collections.Generic;
using CS2Prototype.Core;
using UnityEngine;

namespace CS2Prototype.UI
{
    /// <summary>One aspect-preserving projection for geometry, symbols, callouts and post-match own deaths.</summary>
    public readonly struct RadarCalloutProjection
    {
        public readonly Rect View;
        public readonly Vector2 Center;
        public readonly float Scale;

        public RadarCalloutProjection(Rect world, Rect view, float zoom, Vector2 focus)
        {
            View = view;
            zoom = CrosshairProfile.IsFinite(zoom) ? Mathf.Clamp(zoom, 1f, 2f) : 1f;
            Scale = world.width > 0f && world.height > 0f
                ? Mathf.Min(view.width / world.width, view.height / world.height) * zoom
                : 0f;
            float halfX = Scale > 0f ? Mathf.Min(world.width * .5f, view.width * .5f / Scale) : world.width * .5f;
            float halfY = Scale > 0f ? Mathf.Min(world.height * .5f, view.height * .5f / Scale) : world.height * .5f;
            Vector2 safeFocus = CrosshairProfile.IsFinite(focus.x) && CrosshairProfile.IsFinite(focus.y) ? focus : world.center;
            Center = new Vector2(
                Mathf.Clamp(safeFocus.x, world.xMin + halfX, world.xMax - halfX),
                Mathf.Clamp(safeFocus.y, world.yMin + halfY, world.yMax - halfY));
        }

        public Vector2 Project(Vector3 world) => View.center + (new Vector2(world.x, world.z) - Center) * Scale;

        public bool Visible(Vector2 point, float padding = 0f)
        {
            return point.x >= View.xMin + padding && point.x <= View.xMax - padding &&
                   point.y >= View.yMin + padding && point.y <= View.yMax - padding;
        }

        public Rect Clip(Rect rect)
        {
            return Rect.MinMaxRect(
                Mathf.Max(View.xMin, rect.xMin), Mathf.Max(View.yMin, rect.yMin),
                Mathf.Min(View.xMax, rect.xMax), Mathf.Min(View.yMax, rect.yMax));
        }
    }

    public static class RadarCalloutLayout
    {
        public static bool TryPlace(Rect viewport, Vector2 center, Vector2 size, IList<Rect> occupied, out Rect placed)
        {
            placed = new Rect(center - size * .5f, size);
            if (placed.xMin < viewport.xMin || placed.xMax > viewport.xMax || placed.yMin < viewport.yMin || placed.yMax > viewport.yMax)
                return false;
            for (int i = 0; i < occupied.Count; i++)
            {
                if (occupied[i].Overlaps(placed)) return false;
            }
            occupied.Add(new Rect(placed.x - 3f, placed.y - 2f, placed.width + 6f, placed.height + 4f));
            return true;
        }
    }
}
