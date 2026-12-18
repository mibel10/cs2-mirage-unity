using System.Collections.Generic;
using CS2Prototype.Core;
using UnityEngine;
using UnityEngine.UI;

namespace CS2Prototype.UI
{
    internal sealed class RadarCalloutLabels
    {
        private readonly Text[] _labels = new Text[24];
        private readonly List<Rect> _occupied = new List<Rect>(32);
        private readonly RectTransform _parent;

        internal RadarCalloutLabels(RectTransform parent, Font font)
        {
            _parent = parent;
            for (int i = 0; i < _labels.Length; i++)
            {
                _labels[i] = MirageHudExtras.AddLabel(parent, "Callout " + i, font, 10, new Vector2(.5f, .5f),
                    Vector2.zero, new Vector2(90, 16), TextAnchor.MiddleCenter);
                _labels[i].color = new Color32(220, 234, 242, 236);
                _labels[i].fontStyle = FontStyle.Bold;
                _labels[i].verticalOverflow = VerticalWrapMode.Truncate;
                _labels[i].horizontalOverflow = HorizontalWrapMode.Overflow;
                _labels[i].gameObject.SetActive(false);
                _labels[i].transform.SetSiblingIndex(1);

                var shadow = _labels[i].gameObject.GetComponent<Shadow>();
                if (shadow == null) shadow = _labels[i].gameObject.AddComponent<Shadow>();
                shadow.effectColor = new Color(0f, 0f, 0f, 0.75f);
                shadow.effectDistance = new Vector2(1f, -1f);
                shadow.useGraphicAlpha = false;
            }
        }

        internal void Refresh(MapDefinition map, MirageRadarPlan plan, int deck, Vector3 player)
        {
            int used = 0;
            _occupied.Clear();
            if (map != null && plan != null && GameSettingsManager.RadarCalloutsEnabled)
            {
                Rect view = plan.ViewIn(_parent);
                void Reserve(Vector3 p)
                {
                    if (!plan.Contains(p)) return;
                    Vector2 center = plan.ProjectTo(_parent, p);
                    _occupied.Add(new Rect(center - new Vector2(13, 12), new Vector2(26, 24)));
                }
                Reserve(player);
                if (map.bombSiteA != null) Reserve(map.bombSiteA.position);
                if (map.bombSiteB != null) Reserve(map.bombSiteB.position);
                foreach (var region in MapCallouts.Regions(map.mapId))
                {
                    if (used >= _labels.Length) break;
                    // A/B already have objective glyphs. No duplicated labels on top of them.
                    if (region.Name == "A" || region.Name == "B") continue;
                    if (region.Name.StartsWith("A ") && region.Name.Length > 2 && (region.Name[2] == '–' || region.Name[2] == '—' || region.Name[2] == '-')) continue;
                    if (region.Name.StartsWith("B ") && region.Name.Length > 2 && (region.Name[2] == '–' || region.Name[2] == '—' || region.Name[2] == '-')) continue;
                    Vector3 point = map.transform.TransformPoint(region.LabelPosition);
                    if (plan.FloorFor(point) != deck) continue;
                    var text = _labels[used];
                    text.text = region.Name;
                    Vector2 size = new Vector2(Mathf.Min(148, text.preferredWidth + 6), 16);
                    Vector2 center = plan.ProjectTo(_parent, point);
                    if (!RadarCalloutLayout.TryPlace(view, center, size, _occupied, out _)) continue;
                    text.rectTransform.sizeDelta = size;
                    text.rectTransform.anchoredPosition = center;
                    text.gameObject.SetActive(true);
                    used++;
                }
            }
            for (int i = used; i < _labels.Length; i++) _labels[i].gameObject.SetActive(false);
        }
    }
}

