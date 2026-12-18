using System.Collections.Generic;
using UnityEngine;

namespace CS2Prototype.UI
{
    /// <summary>
    /// Lightweight modular HUD model (layout/state container) rebuilt from scratch.
    /// Keeps API compatibility for existing callers.
    /// </summary>
    public class HudWidget
    {
        public string name;
        public Vector2 anchor = new Vector2(0.5f, 0.5f);
        public Vector2 position = Vector2.zero;
        public float scale = 1f;
        public float opacity = 1f;
        public Color color = Color.white;
        public bool visible = true;
    }

    public class ModularHudSystem
    {
        public readonly List<HudWidget> widgets = new List<HudWidget>(16);

        public void AddWidget(HudWidget w)
        {
            if (w == null || string.IsNullOrWhiteSpace(w.name)) return;
            int idx = IndexOf(w.name);
            if (idx >= 0) widgets[idx] = w;
            else widgets.Add(w);
        }

        public HudWidget Get(string name)
        {
            int idx = IndexOf(name);
            return idx >= 0 ? widgets[idx] : null;
        }

        public void SetScale(string name, float scale)
        {
            HudWidget w = Get(name);
            if (w != null) w.scale = Mathf.Clamp(scale, 0.5f, 2f);
        }

        public void SetOpacity(string name, float opacity)
        {
            HudWidget w = Get(name);
            if (w != null) w.opacity = Mathf.Clamp01(opacity);
        }

        public void SetAnchor(string name, Vector2 anchor)
        {
            HudWidget w = Get(name);
            if (w != null) w.anchor = new Vector2(Mathf.Clamp01(anchor.x), Mathf.Clamp01(anchor.y));
        }

        public void SetVisible(string name, bool visible)
        {
            HudWidget w = Get(name);
            if (w != null) w.visible = visible;
        }

        public void ResetDefaults()
        {
            widgets.Clear();
            widgets.Add(new HudWidget { name = "Health", anchor = new Vector2(0f, 0f), position = new Vector2(40f, 36f), scale = 1f, opacity = 1f });
            widgets.Add(new HudWidget { name = "Ammo", anchor = new Vector2(1f, 0f), position = new Vector2(-40f, 36f), scale = 1f, opacity = 1f });
            widgets.Add(new HudWidget { name = "Radar", anchor = new Vector2(0f, 1f), position = new Vector2(24f, -24f), scale = 1f, opacity = 0.95f });
            widgets.Add(new HudWidget { name = "KillFeed", anchor = new Vector2(1f, 1f), position = new Vector2(-24f, -24f), scale = 1f, opacity = 0.95f });
            widgets.Add(new HudWidget { name = "Score", anchor = new Vector2(0.5f, 1f), position = new Vector2(0f, -18f), scale = 1f, opacity = 1f });
        }

        private int IndexOf(string name)
        {
            if (string.IsNullOrEmpty(name)) return -1;
            for (int i = 0; i < widgets.Count; i++)
            {
                var w = widgets[i];
                if (w != null && w.name == name) return i;
            }
            return -1;
        }
    }
}
