using UnityEngine;
using UnityEngine.UI;
using CS2Prototype.Core;
using CS2Prototype.Weapons;

namespace CS2Prototype.UI
{
    public sealed class SprayTrainerOverlay : MonoBehaviour
    {
        private RectTransform _root;
        private RectTransform _dotsRoot;
        private Image[] _dots;
        private Text _label;
        private GameManager _game;
        private WeaponController _weapon;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            var hud = FindFirstObjectByType<HUDController>();
            if (hud == null) return;
            if (hud.GetComponent<SprayTrainerOverlay>() != null) return;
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
            var canvas = GetComponentInParent<Canvas>();
            if (canvas == null) return;
            _root = new GameObject("SprayTrainerOverlay", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
            _root.SetParent(canvas.transform, false);
            _root.anchorMin = new Vector2(1f, 0.5f);
            _root.anchorMax = new Vector2(1f, 0.5f);
            _root.pivot = new Vector2(1f, 0.5f);
            _root.anchoredPosition = new Vector2(-30f, -20f);
            _root.sizeDelta = new Vector2(240f, 240f);
            var bg = _root.GetComponent<Image>();
            bg.color = new Color(0.03f, 0.05f, 0.08f, 0.55f);
            bg.raycastTarget = false;

            _dotsRoot = new GameObject("Dots", typeof(RectTransform)).GetComponent<RectTransform>();
            _dotsRoot.SetParent(_root, false);
            _dotsRoot.anchorMin = new Vector2(0.5f, 0.5f);
            _dotsRoot.anchorMax = new Vector2(0.5f, 0.5f);
            _dotsRoot.anchoredPosition = Vector2.zero;
            _dotsRoot.sizeDelta = new Vector2(200f, 200f);

            _label = new GameObject("Label", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            _label.transform.SetParent(_root, false);
            var lrt = _label.GetComponent<RectTransform>();
            lrt.anchorMin = new Vector2(0f, 1f); lrt.anchorMax = new Vector2(1f, 1f);
            lrt.pivot = new Vector2(0.5f, 1f); lrt.anchoredPosition = new Vector2(0f, -6f); lrt.sizeDelta = new Vector2(0f, 24f);
            _label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _label.fontSize = 14;
            _label.alignment = TextAnchor.UpperCenter;
            _label.color = new Color(0.9f, 0.9f, 0.9f, 0.95f);
            _label.raycastTarget = false;
            _label.text = "SPRAY TRAINER";

            _dots = new Image[30];
            for (int i = 0; i < _dots.Length; i++)
            {
                var dot = new GameObject("Dot" + i, typeof(RectTransform), typeof(Image));
                dot.transform.SetParent(_dotsRoot, false);
                var rt = dot.GetComponent<RectTransform>();
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(6f, 6f);
                var img = dot.GetComponent<Image>();
                img.color = new Color(1f, 0.8f, 0.25f, 0.9f);
                img.raycastTarget = false;
                _dots[i] = img;
            }
            _root.gameObject.SetActive(false);
        }

        private void Update()
        {
            if (_game == null) _game = FindFirstObjectByType<GameManager>();
            if (_weapon == null) _weapon = FindFirstObjectByType<WeaponController>();
            bool show = _game != null && (_game.IsTrainingMode || _game.IsOfflinePractice) && _weapon != null;
            if (!show)
            {
                if (_root != null) _root.gameObject.SetActive(false);
                return;
            }

            var def = GetActiveDef(_weapon);
            if (def == null || def.sprayPattern == null || def.sprayPattern.Length == 0)
            {
                if (_root != null) _root.gameObject.SetActive(false);
                return;
            }

            _root.gameObject.SetActive(true);
            _label.text = "SPRAY TRAINER\n" + def.displayName;
            int count = Mathf.Min(_dots.Length, def.sprayPattern.Length);
            float scale = 6.5f;
            for (int i = 0; i < _dots.Length; i++)
            {
                bool on = i < count;
                _dots[i].enabled = on;
                if (!on) continue;
                Vector2 p = def.sprayPattern[i];
                _dots[i].rectTransform.anchoredPosition = new Vector2(p.x * scale, -p.y * scale);
                float t = count <= 1 ? 0f : i / (float)(count - 1);
                _dots[i].color = Color.Lerp(new Color(0.35f, 1f, 0.55f, 0.95f), new Color(1f, 0.45f, 0.25f, 0.95f), t);
                _dots[i].rectTransform.sizeDelta = Vector2.one * (i == 0 ? 8f : 6f);
            }
        }

        private static WeaponDefinition GetActiveDef(WeaponController wc)
        {
            if (wc == null) return null;
            // ActiveWeapon is private; use reflection-free fallback by checking common names through display
            var t = wc.GetType();
            var prop = t.GetProperty("ActiveWeaponDef", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
            if (prop != null) return prop.GetValue(wc) as WeaponDefinition;
            var field = t.GetField("_slots", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (field == null) return null;
            var slots = field.GetValue(wc) as System.Array;
            if (slots == null) return null;
            var activeField = t.GetField("_activeSlot", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            int idx = activeField != null ? (int)activeField.GetValue(wc) : 0;
            if (idx < 0 || idx >= slots.Length) return null;
            var inst = slots.GetValue(idx);
            if (inst == null) return null;
            var defField = inst.GetType().GetField("def");
            return defField != null ? defField.GetValue(inst) as WeaponDefinition : null;
        }
    }
}
