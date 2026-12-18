using UnityEngine;
using UnityEngine.UI;

namespace CS2Prototype.UI
{
    internal static class MirageMenuPalette
    {
        // Neon-tactical palette (clean CS2-inspired, high contrast, premium)
        internal static readonly Color Ink = new Color32(8, 12, 18, 255);
        internal static readonly Color Panel = new Color32(16, 22, 30, 244);
        internal static readonly Color Card = new Color32(24, 32, 42, 255);
        internal static readonly Color CardAlt = new Color32(30, 40, 52, 255);
        internal static readonly Color Line = new Color32(78, 96, 118, 190);
        internal static readonly Color Gold = new Color32(255, 176, 72, 255);    // accent
        internal static readonly Color GoldSoft = new Color32(255, 196, 120, 255);
        internal static readonly Color Paper = new Color32(246, 248, 250, 255);
        internal static readonly Color Quiet = new Color32(154, 170, 188, 255);
        internal static readonly Color Teal = new Color32(92, 225, 186, 255);
        internal static readonly Color Blue = new Color32(98, 176, 255, 255);
        internal static readonly Color Danger = new Color32(232, 92, 92, 255);
        internal static readonly Color Success = new Color32(116, 214, 140, 255);

        internal static RectTransform Box(Transform parent, string name, Color color)
        {
            var node = new GameObject(name, typeof(RectTransform), typeof(Image));
            node.transform.SetParent(parent, false);
            var graphic = node.GetComponent<Image>();
            graphic.color = color;
            graphic.raycastTarget = false;
            return (RectTransform)node.transform;
        }

        internal static Image ImageAt(Transform parent, string name, Color color, float x, float y, float width, float height)
        {
            var rect = Box(parent, name, color);
            Position(rect, x, y, width, height);
            return rect.GetComponent<Image>();
        }

        internal static Text TextAt(Transform parent, string name, Font font, string value, int size, Color color,
            float x, float y, float width, float height, TextAnchor align = TextAnchor.MiddleLeft)
        {
            var node = new GameObject(name, typeof(RectTransform), typeof(Text));
            node.transform.SetParent(parent, false);
            var label = node.GetComponent<Text>();
            label.font = font;
            label.text = value;
            label.fontSize = size;
            label.color = color;
            label.alignment = align;
            label.supportRichText = true;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Truncate;
            label.raycastTarget = false;
            Position(label.rectTransform, x, y, width, height);
            return label;
        }

        internal static void Position(RectTransform rect, float x, float y, float width, float height)
        {
            if (rect == null) return;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
            rect.sizeDelta = new Vector2(width, height);
            rect.anchoredPosition = new Vector2(x, -y);
        }

        internal static void Stretch(RectTransform rect, float left = 0, float top = 0, float right = 0, float bottom = 0)
        {
            if (rect == null) return;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(-right, -top);
        }

        internal static void ColorSurface(Transform target, Color fill)
        {
            if (target != null && target.TryGetComponent<Image>(out var g)) g.color = fill;
        }

        internal static void Style(Button b, string caption, Color fill, Color labelColor)
        {
            if (b == null) return;
            ColorSurface(b.transform, fill);
            var colors = b.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.08f, 1.08f, 1.08f, 1f);
            colors.selectedColor = new Color(1.14f, 1.10f, 0.96f, 1f);
            colors.pressedColor = new Color(0.86f, 0.90f, 0.95f, 1f);
            colors.disabledColor = new Color(0.55f, 0.58f, 0.62f, 0.65f);
            colors.fadeDuration = 0.08f;
            colors.colorMultiplier = 1f;
            b.colors = colors;
            var nav = b.navigation; nav.mode = Navigation.Mode.Automatic; b.navigation = nav;
            var text = b.GetComponentInChildren<Text>(true);
            if (text == null) return;
            if (caption != null) text.text = caption;
            text.color = labelColor;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 11;
            text.resizeTextMaxSize = Mathf.Max(16, text.fontSize);
            text.raycastTarget = false;
        }

        internal static Outline AddOutline(GameObject go, Color color, Vector2 distance)
        {
            if (go == null) return null;
            var outline = go.GetComponent<Outline>();
            if (outline == null) outline = go.AddComponent<Outline>();
            outline.effectColor = color;
            outline.effectDistance = distance;
            outline.useGraphicAlpha = false;
            return outline;
        }

        internal static Shadow AddShadow(GameObject go, Color color, Vector2 distance)
        {
            if (go == null) return null;
            var shadow = go.GetComponent<Shadow>();
            if (shadow == null) shadow = go.AddComponent<Shadow>();
            shadow.effectColor = color;
            shadow.effectDistance = distance;
            shadow.useGraphicAlpha = false;
            return shadow;
        }
    }
}
