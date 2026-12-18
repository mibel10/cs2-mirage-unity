using UnityEngine;
using UnityEngine.UI;
using CS2Prototype.Core;
using CS2Prototype.Weapons;

namespace CS2Prototype.UI
{
    public sealed class SprayTrainerOverlay : MonoBehaviour
    {
        private RectTransform _root;
        private RectTransform _plot;
        private Image[] _dots;
        private Image[] _connectors;
        private Text _title;
        private Text _subtitle;
        private Text _footer;
        private GameManager _game;
        private WeaponController _weapon;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            HUDController hud = FindFirstObjectByType<HUDController>();
            if (hud == null)
                return;
            if (hud.GetComponent<SprayTrainerOverlay>() != null)
                return;
            hud.gameObject.AddComponent<SprayTrainerOverlay>();
        }

        private void Awake()
        {
            _game = FindFirstObjectByType<GameManager>();
            _weapon = FindFirstObjectByType<WeaponController>();
            Build();
        }

        private void Build()
        {
            Canvas canvas = GetComponentInParent<Canvas>();
            if (canvas == null)
                return;

            _root = new GameObject("SprayTrainerOverlay", typeof(RectTransform), typeof(Image), typeof(Outline)).GetComponent<RectTransform>();
            _root.SetParent(canvas.transform, false);
            _root.anchorMin = new Vector2(1f, 0.5f);
            _root.anchorMax = new Vector2(1f, 0.5f);
            _root.pivot = new Vector2(1f, 0.5f);
            _root.anchoredPosition = new Vector2(-28f, -10f);
            _root.sizeDelta = new Vector2(280f, 320f);

            Image bg = _root.GetComponent<Image>();
            bg.color = new Color(0.05f, 0.08f, 0.12f, 0.88f);
            bg.raycastTarget = false;

            Outline outline = _root.GetComponent<Outline>();
            outline.effectColor = new Color(0.30f, 0.55f, 0.75f, 0.55f);
            outline.effectDistance = new Vector2(1f, -1f);

            _title = CreateText(_root, "Title", 18, FontStyle.Bold, TextAnchor.UpperLeft, new Color(0.95f, 0.97f, 1f, 1f));
            SetRect(_title.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -12f), new Vector2(-24f, 28f));

            _subtitle = CreateText(_root, "Subtitle", 13, FontStyle.Normal, TextAnchor.UpperLeft, new Color(0.72f, 0.82f, 0.90f, 1f));
            SetRect(_subtitle.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -38f), new Vector2(-24f, 20f));

            GameObject plotBg = new GameObject("Plot", typeof(RectTransform), typeof(Image), typeof(Outline));
            plotBg.transform.SetParent(_root, false);
            _plot = (RectTransform)plotBg.transform;
            _plot.anchorMin = new Vector2(0.5f, 0.5f);
            _plot.anchorMax = new Vector2(0.5f, 0.5f);
            _plot.pivot = new Vector2(0.5f, 0.5f);
            _plot.anchoredPosition = new Vector2(0f, -8f);
            _plot.sizeDelta = new Vector2(228f, 228f);
            Image plotImage = plotBg.GetComponent<Image>();
            plotImage.color = new Color(0.03f, 0.06f, 0.09f, 0.95f);
            plotImage.raycastTarget = false;
            Outline plotOutline = plotBg.GetComponent<Outline>();
            plotOutline.effectColor = new Color(0.22f, 0.38f, 0.52f, 0.8f);
            plotOutline.effectDistance = new Vector2(1f, -1f);

            CreateLine(_plot, "AxisH", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(208f, 1f), new Color(0.45f, 0.62f, 0.75f, 0.18f));
            CreateLine(_plot, "AxisV", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1f, 208f), new Color(0.45f, 0.62f, 0.75f, 0.18f));
            CreateLine(_plot, "CenterH", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(18f, 2f), new Color(0.85f, 0.92f, 1f, 0.35f));
            CreateLine(_plot, "CenterV", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(2f, 18f), new Color(0.85f, 0.92f, 1f, 0.35f));

            _footer = CreateText(_root, "Footer", 12, FontStyle.Normal, TextAnchor.LowerLeft, new Color(0.72f, 0.82f, 0.90f, 0.95f));
            SetRect(_footer.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 12f), new Vector2(-24f, 24f));

            _connectors = new Image[30];
            _dots = new Image[30];
            for (int i = 0; i < _dots.Length; i++)
            {
                _connectors[i] = CreateDotImage(_plot, "Link" + i, new Vector2(8f, 2f), new Color(1f, 1f, 1f, 0.15f));
                _dots[i] = CreateDotImage(_plot, "Dot" + i, new Vector2(7f, 7f), new Color(1f, 0.8f, 0.25f, 0.9f));
            }

            _root.gameObject.SetActive(false);
        }

        private void Update()
        {
            if (_game == null)
                _game = FindFirstObjectByType<GameManager>();
            if (_weapon == null)
                _weapon = FindFirstObjectByType<WeaponController>();

            bool show = _game != null && (_game.IsTrainingMode || _game.IsOfflinePractice) && _weapon != null;
            if (!show)
            {
                if (_root != null)
                    _root.gameObject.SetActive(false);
                return;
            }

            WeaponDefinition def = GetActiveDef(_weapon);
            if (def == null || def.sprayPattern == null || def.sprayPattern.Length == 0)
            {
                if (_root != null)
                    _root.gameObject.SetActive(false);
                return;
            }

            _root.gameObject.SetActive(true);
            _title.text = "PADRÃO DE SPRAY";
            _subtitle.text = def.displayName + "  •  referência visual";
            _footer.text = "Ponto verde = início   •   Ponto quente = fim da sequência";

            int count = Mathf.Min(_dots.Length, def.sprayPattern.Length);
            const float scale = 6.8f;
            Vector2 previous = Vector2.zero;

            for (int i = 0; i < _dots.Length; i++)
            {
                bool on = i < count;
                _dots[i].enabled = on;
                _connectors[i].enabled = on && i > 0;
                if (!on)
                    continue;

                Vector2 point = def.sprayPattern[i];
                Vector2 anchored = new Vector2(point.x * scale, -point.y * scale);
                _dots[i].rectTransform.anchoredPosition = anchored;

                float t = count <= 1 ? 0f : i / (float)(count - 1);
                Color color = Color.Lerp(new Color(0.35f, 1f, 0.58f, 0.95f), new Color(1f, 0.45f, 0.28f, 0.95f), t);
                _dots[i].color = color;
                _dots[i].rectTransform.sizeDelta = i == 0 ? new Vector2(10f, 10f) : new Vector2(7f, 7f);

                if (i > 0)
                {
                    Vector2 delta = anchored - previous;
                    float length = delta.magnitude;
                    RectTransform link = _connectors[i].rectTransform;
                    link.anchoredPosition = previous + delta * 0.5f;
                    link.sizeDelta = new Vector2(Mathf.Max(2f, length), 2f);
                    float angle = Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg;
                    link.localRotation = Quaternion.Euler(0f, 0f, angle);
                    _connectors[i].color = new Color(color.r, color.g, color.b, 0.22f);
                }

                previous = anchored;
            }
        }

        private static WeaponDefinition GetActiveDef(WeaponController wc)
        {
            if (wc == null)
                return null;

            System.Type t = wc.GetType();
            System.Reflection.PropertyInfo prop = t.GetProperty("ActiveWeaponDef", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
            if (prop != null)
                return prop.GetValue(wc) as WeaponDefinition;

            System.Reflection.FieldInfo field = t.GetField("_slots", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (field == null)
                return null;

            System.Array slots = field.GetValue(wc) as System.Array;
            if (slots == null)
                return null;

            System.Reflection.FieldInfo activeField = t.GetField("_activeSlot", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            int idx = activeField != null ? (int)activeField.GetValue(wc) : 0;
            if (idx < 0 || idx >= slots.Length)
                return null;

            object inst = slots.GetValue(idx);
            if (inst == null)
                return null;

            System.Reflection.FieldInfo defField = inst.GetType().GetField("def");
            return defField != null ? defField.GetValue(inst) as WeaponDefinition : null;
        }

        private static Text CreateText(RectTransform parent, string name, int fontSize, FontStyle style, TextAnchor anchor, Color color)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            Text text = go.GetComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = fontSize;
            text.fontStyle = style;
            text.alignment = anchor;
            text.color = color;
            text.raycastTarget = false;
            text.supportRichText = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            return text;
        }

        private static void SetRect(RectTransform rt, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 anchoredPosition, Vector2 sizeDelta)
        {
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = pivot;
            rt.anchoredPosition = anchoredPosition;
            rt.sizeDelta = sizeDelta;
        }

        private static Image CreateDotImage(RectTransform parent, string name, Vector2 size, Color color)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            RectTransform rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = size;
            Image image = go.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            image.enabled = false;
            return image;
        }

        private static void CreateLine(RectTransform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 anchoredPosition, Vector2 sizeDelta, Color color)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            RectTransform rt = (RectTransform)go.transform;
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = anchoredPosition;
            rt.sizeDelta = sizeDelta;
            Image image = go.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
        }
    }
}
