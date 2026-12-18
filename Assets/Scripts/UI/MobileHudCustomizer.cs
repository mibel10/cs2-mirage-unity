using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using CS2Prototype.Player;
using CS2Prototype.Weapons;

namespace CS2Prototype.UI
{
    [Serializable]
    public class HudControlSavedState
    {
        public string name;
        public float posX;
        public float posY;
        public float scale = 1f;
        public float alpha = 0.85f;
    }

    [Serializable]
    public class MobileHudLayoutData
    {
        public bool dynamicJoystick = true;
        public List<HudControlSavedState> controls = new List<HudControlSavedState>();
    }

    /// <summary>
    /// Full In-Game Mobile HUD Customizer:
    /// Drag any button or joystick, resize (0.6x..1.8x), adjust opacity (25%..100%),
    /// toggle Dynamic/Fixed joystick, reset defaults, and persist layout to PlayerPrefs.
    /// </summary>
    public class MobileHudCustomizer : MonoBehaviour
    {
        public static MobileHudCustomizer Instance { get; private set; }
        public static bool IsEditMode { get; private set; }

        private const string PrefKey = "CS2_MobileHudLayout_v1";

        public GameObject editorToolbarRoot;
        public Text selectedLabelText;
        public Button sizeMinusBtn;
        public Button sizePlusBtn;
        public Button alphaMinusBtn;
        public Button alphaPlusBtn;
        public Button joystickModeBtn;
        public Button resetBtn;
        public Button saveCloseBtn;

        public VirtualJoystick joystick;
        public RectTransform[] editableControls;

        private RectTransform _selected;
        private Canvas _rootCanvas;
        private readonly Dictionary<string, Vector2> _defaultPositions = new Dictionary<string, Vector2>();
        private readonly Vector3[] _clampCorners = new Vector3[4];

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            _rootCanvas = GetComponentInParent<Canvas>();
        }

        private void Start()
        {
            CacheDefaults();

            if (sizeMinusBtn != null) sizeMinusBtn.onClick.AddListener(() => AdjustSelectedScale(-0.12f));
            if (sizePlusBtn != null) sizePlusBtn.onClick.AddListener(() => AdjustSelectedScale(0.12f));
            if (alphaMinusBtn != null) alphaMinusBtn.onClick.AddListener(() => AdjustSelectedAlpha(-0.12f));
            if (alphaPlusBtn != null) alphaPlusBtn.onClick.AddListener(() => AdjustSelectedAlpha(0.12f));
            if (joystickModeBtn != null) joystickModeBtn.onClick.AddListener(ToggleJoystickMode);
            if (resetBtn != null) resetBtn.onClick.AddListener(ResetToDefaults);
            if (saveCloseBtn != null) saveCloseBtn.onClick.AddListener(() => SetEditMode(false, true));

            if (editorToolbarRoot != null) editorToolbarRoot.SetActive(false);
            LoadLayout();
            RefreshToolbarLabels();
        }

        private void OnDisable()
        {
            if (IsEditMode) SetEditMode(false, true);
            else IsEditMode = false;
            if (editorToolbarRoot != null) editorToolbarRoot.SetActive(false);
        }

        private void OnDestroy()
        {
            if (Instance != this) return;
            if (IsEditMode) SetEditMode(false, true);
            IsEditMode = false;
            Instance = null;
        }

        private void CacheDefaults()
        {
            if (editableControls == null) return;
            for (int i = 0; i < editableControls.Length; i++)
            {
                RectTransform rt = editableControls[i];
                if (rt != null && !_defaultPositions.ContainsKey(rt.name))
                {
                    _defaultPositions[rt.name] = rt.anchoredPosition;
                }
            }
        }

        public void ToggleEditMode()
        {
            SetEditMode(!IsEditMode, true);
        }

        public void SetEditMode(bool enabled, bool saveOnClose)
        {
            IsEditMode = enabled;
            if (editorToolbarRoot != null) editorToolbarRoot.SetActive(enabled);

            PlayerMovement pm = FindFirstObjectByType<PlayerMovement>();
            WeaponController wc = FindFirstObjectByType<WeaponController>();
            pm?.SetInputEnabled(!enabled);
            wc?.SetCanShoot(!enabled);

            if (enabled)
            {
                joystick?.ResetJoystick();
                if (editableControls != null)
                {
                    for (int i = 0; i < editableControls.Length; i++)
                    {
                        if (editableControls[i] != null)
                            editableControls[i].GetComponent<TouchActionButton>()?.ResetButton();
                    }
                }
                if (_selected == null && editableControls != null && editableControls.Length > 0)
                    _selected = editableControls[0];
                if (joystick != null && joystick.visualGroup != null) joystick.visualGroup.alpha = 0.95f;
                RefreshToolbarLabels();
            }
            else if (saveOnClose)
            {
                SaveLayout();
            }
        }

        public void SelectControl(RectTransform rt)
        {
            if (rt == null) return;
            _selected = rt;
            RefreshToolbarLabels();
        }

        public void DragSelected(Vector2 screenDelta)
        {
            if (!IsEditMode || _selected == null) return;
            if (!IsFiniteValue(screenDelta.x) || !IsFiniteValue(screenDelta.y)) return;
            float scaleFactor = (_rootCanvas != null && _rootCanvas.scaleFactor > 0.01f) ? _rootCanvas.scaleFactor : 1f;
            _selected.anchoredPosition += screenDelta / scaleFactor;
            ClampToParent(_selected);
        }

        private static bool IsFiniteValue(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

        private float GetUserAlpha(RectTransform rt, CanvasGroup cg)
        {
            if (joystick != null && joystick.background == rt)
            {
                float m = joystick.opacityMultiplier;
                return IsFiniteValue(m) ? Mathf.Clamp(m, 0.25f, 1.0f) : 1f;
            }
            return cg != null ? cg.alpha : 0.85f;
        }

        private void ClampToParent(RectTransform rt)
        {
            if (rt == null) return;
            if (!IsFiniteValue(rt.anchoredPosition.x) || !IsFiniteValue(rt.anchoredPosition.y))
            {
                rt.anchoredPosition = _defaultPositions.TryGetValue(rt.name, out Vector2 def) ? def : Vector2.zero;
                return;
            }
            RectTransform parent = rt.parent as RectTransform;
            if (parent == null) return;
            Rect pr = parent.rect;
            if (pr.width <= 0f || pr.height <= 0f) return;
            rt.GetWorldCorners(_clampCorners);
            float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
            for (int i = 0; i < _clampCorners.Length; i++)
            {
                Vector3 p = parent.InverseTransformPoint(_clampCorners[i]);
                if (!IsFiniteValue(p.x) || !IsFiniteValue(p.y)) return;
                minX = Mathf.Min(minX, p.x); maxX = Mathf.Max(maxX, p.x);
                minY = Mathf.Min(minY, p.y); maxY = Mathf.Max(maxY, p.y);
            }
            Vector2 shift = Vector2.zero;
            if (minX < pr.xMin) shift.x = pr.xMin - minX;
            else if (maxX > pr.xMax) shift.x = pr.xMax - maxX;
            if (minY < pr.yMin) shift.y = pr.yMin - minY;
            else if (maxY > pr.yMax) shift.y = pr.yMax - maxY;
            if (shift != Vector2.zero) rt.anchoredPosition += shift;
        }

        private void AdjustSelectedScale(float delta)
        {
            if (_selected == null) return;
            float s = Mathf.Clamp(_selected.localScale.x + delta, 0.60f, 1.80f);
            _selected.localScale = new Vector3(s, s, 1f);
            TouchActionButton tab = _selected.GetComponent<TouchActionButton>();
            tab?.RefreshBaseScale();
            RefreshToolbarLabels();
        }

        private void AdjustSelectedAlpha(float delta)
        {
            if (_selected == null) return;
            CanvasGroup cg = _selected.GetComponent<CanvasGroup>();
            if (cg == null) cg = _selected.gameObject.AddComponent<CanvasGroup>();
            if (joystick != null && joystick.background == _selected)
            {
                // Single source of truth: multiplier. cg.alpha is derived by
                // VirtualJoystick.Update outside edit mode; writing it here is
                // only edit-mode feedback and must never be saved as the value.
                joystick.opacityMultiplier = Mathf.Clamp(joystick.opacityMultiplier + delta, 0.25f, 1.0f);
                cg.alpha = joystick.opacityMultiplier;
            }
            else
            {
                cg.alpha = Mathf.Clamp(cg.alpha + delta, 0.25f, 1.0f);
            }
            RefreshToolbarLabels();
        }

        private void ToggleJoystickMode()
        {
            if (joystick == null) return;
            joystick.dynamicMode = !joystick.dynamicMode;
            RefreshToolbarLabels();
        }

        private void ResetToDefaults()
        {
            if (editableControls != null)
            {
                for (int i = 0; i < editableControls.Length; i++)
                {
                    RectTransform rt = editableControls[i];
                    if (rt == null) continue;
                    if (_defaultPositions.TryGetValue(rt.name, out Vector2 defPos))
                        rt.anchoredPosition = defPos;
                    rt.localScale = Vector3.one;
                    CanvasGroup cg = rt.GetComponent<CanvasGroup>();
                    if (cg != null && !(joystick != null && joystick.background == rt)) cg.alpha = 0.85f;
                    rt.GetComponent<TouchActionButton>()?.RefreshBaseScale();
                }
            }
            if (joystick != null)
            {
                joystick.dynamicMode = true;
                joystick.opacityMultiplier = 1f;
                if (joystick.background != null) joystick.SetHomePosition(joystick.background.anchoredPosition);
            }
            PlayerPrefs.DeleteKey(PrefKey);
            PlayerPrefs.Save();
            RefreshToolbarLabels();
        }

        public void SaveLayout()
        {
            MobileHudLayoutData data = new MobileHudLayoutData
            {
                dynamicJoystick = joystick == null || joystick.dynamicMode
            };

            if (editableControls != null)
            {
                for (int i = 0; i < editableControls.Length; i++)
                {
                    RectTransform rt = editableControls[i];
                    if (rt == null) continue;
                    CanvasGroup cg = rt.GetComponent<CanvasGroup>();
                    data.controls.Add(new HudControlSavedState
                    {
                        name = rt.name,
                        posX = rt.anchoredPosition.x,
                        posY = rt.anchoredPosition.y,
                        scale = rt.localScale.x,
                        alpha = GetUserAlpha(rt, cg)
                    });
                }
            }

            if (joystick != null && joystick.background != null)
            {
                joystick.SetHomePosition(joystick.background.anchoredPosition);
            }

            PlayerPrefs.SetString(PrefKey, JsonUtility.ToJson(data));
            PlayerPrefs.Save();
        }

        public void LoadLayout()
        {
            if (!PlayerPrefs.HasKey(PrefKey)) return;
            try
            {
                MobileHudLayoutData data = JsonUtility.FromJson<MobileHudLayoutData>(PlayerPrefs.GetString(PrefKey));
                if (data == null) return;
                if (joystick != null) joystick.dynamicMode = data.dynamicJoystick;

                if (editableControls == null || data.controls == null) return;
                for (int i = 0; i < data.controls.Count; i++)
                {
                    HudControlSavedState st = data.controls[i];
                    for (int j = 0; j < editableControls.Length; j++)
                    {
                        RectTransform rt = editableControls[j];
                        if (rt != null && rt.name == st.name)
                        {
                            if (IsFiniteValue(st.posX) && IsFiniteValue(st.posY))
                            {
                                rt.anchoredPosition = new Vector2(st.posX, st.posY);
                                ClampToParent(rt);
                            }
                            float s = IsFiniteValue(st.scale) ? Mathf.Clamp(st.scale, 0.60f, 1.80f) : 1f;
                            rt.localScale = new Vector3(s, s, 1f);
                            float savedAlpha = IsFiniteValue(st.alpha) ? Mathf.Clamp(st.alpha, 0.25f, 1.0f) : 0.85f;
                            CanvasGroup cg = rt.GetComponent<CanvasGroup>();
                            if (joystick != null && joystick.background == rt)
                            {
                                joystick.opacityMultiplier = savedAlpha;
                                if (cg != null && joystick.visualGroup == cg)
                                    cg.alpha = joystick.idleAlpha * savedAlpha;
                            }
                            else
                            {
                                if (cg == null) cg = rt.gameObject.AddComponent<CanvasGroup>();
                                cg.alpha = savedAlpha;
                            }
                            rt.GetComponent<TouchActionButton>()?.RefreshBaseScale();
                            if (joystick != null && joystick.background == rt)
                                joystick.SetHomePosition(rt.anchoredPosition);
                            break;
                        }
                    }
                }
            }
            catch { }
        }

        private void RefreshToolbarLabels()
        {
            if (selectedLabelText != null)
            {
                string n = _selected != null ? _selected.name.Replace("Touch_", "") : "Nenhum";
                float s = _selected != null ? _selected.localScale.x : 1f;
                CanvasGroup cg = _selected != null ? _selected.GetComponent<CanvasGroup>() : null;
                float a = _selected != null ? GetUserAlpha(_selected, cg) : 0.85f;
                selectedLabelText.text = $"EDITAR HUD: {n}  |  TAM: {Mathf.RoundToInt(s * 100f)}%  |  OPAC: {Mathf.RoundToInt(a * 100f)}%";
            }
            if (joystickModeBtn != null && joystick != null)
            {
                Text t = joystickModeBtn.GetComponentInChildren<Text>();
                if (t != null) t.text = joystick.dynamicMode ? "JOYSTICK: DINÂMICO" : "JOYSTICK: FIXO";
            }
        }
    }
}
