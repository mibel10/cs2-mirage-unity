using UnityEngine;

namespace CS2Prototype.UI
{
    public class HudWidget
    {
        public string name;
        public Vector2 anchor = new Vector2(0.5f, 0.5f);
        public Vector2 position = Vector2.zero;
        public float scale = 1f;
        public float opacity = 1f;
        public Color color = Color.white;
    }

    public class ModularHudSystem
    {
        public System.Collections.Generic.List<HudWidget> widgets = new System.Collections.Generic.List<HudWidget>();

        public void AddWidget(HudWidget w)
        {
            if (w != null && widgets != null) widgets.Add(w);
        }

        public void SetScale(string name, float scale)
        {
            if (widgets == null) return;
            foreach (var w in widgets) if (w != null && w.name == name) w.scale = Mathf.Clamp(scale, 0.6f, 1.8f);
        }

        public void SetOpacity(string name, float opacity)
        {
            if (widgets == null) return;
            foreach (var w in widgets) if (w != null && w.name == name) w.opacity = Mathf.Clamp(opacity, 0.25f, 1f);
        }

        public void SetAnchor(string name, Vector2 anchor)
        {
            if (widgets == null) return;
            foreach (var w in widgets) if (w != null && w.name == name) w.anchor = anchor;
        }
    }
}
