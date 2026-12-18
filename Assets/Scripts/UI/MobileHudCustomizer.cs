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
    /// Mobile HUD customizer: drag, resize, opacity, joystick mode, reset, and persistent layout.
    /// Edit mode gives clear visual selection feedback and snapping for cleaner layouts.
    /// </summary>
    public class MobileHudCustomizer : MonoBehaviour
    {
        public static MobileHudCustomizer Instance { get; private set; }
        public static bool IsEditMode { get; private set; }

        private const string PrefKey = "CS2_MobileHudLayout_v1";
        private const float MinScale = 0.60f;
        private const float MaxScale = 1.80f;
        private const float MinAlpha = 0.25f;
        private const float MaxAlpha = 1.00f;
        private const float SnapStep = 8f;
        private const float SnapThreshold = 10f;
        private const float EdgeMargin = 10f;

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
        private readonly Dictionary<string, float> _defaultAlpha = new Dictionary<string, float>();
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

            if (sizeMinusBtn != null) sizeMinusBtn.onClick.AddListener(() => AdjustSelectedScale(-0.10f));
            if (sizePlusBtn != null) sizePlusBtn.onClick.AddListener(() => AdjustSelectedScale(0.10f));
            if (alphaMinusBtn != null) alphaMinusBtn.onClick.AddListener(() => AdjustSelectedAlpha(-0.10f));
            if (alphaPlusBtn != null) alphaPlusBtn.onClick.AddListener(() => AdjustSelectedAlpha(0.10f));
            if (joystickModeBtn != null) joystickModeBtn.onClick.AddListener(ToggleJoystickMode);
            if (resetBtn != null) resetBtn.onClick.AddListener(ResetToDefaults);
            if (saveCloseBtn != null) saveCloseBtn.onClick.AddListener(() => SetEditMode(false, true));

            if (editorToolbarRoot != null) editorToolbarRoot.SetActive(false);
            LoadLayout();
            RefreshToolbarLabels();
        }



        private void OnDisable()
        {
            if (Instance != this) return;
            if (IsEditMode) SetEditMode(false, false);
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
                if (rt == null) continue;
                if (!_defaultPositions.ContainsKey(rt.name))
                    _defaultPositions[rt.name] = rt.anchoredPosition;
                if (!_defaultAlpha.ContainsKey(rt.name))
                {
                    CanvasGroup cg = rt.GetComponent<CanvasGroup>();
                    _defaultAlpha[rt.name] = cg != null ? cg.alpha : 0.85f;
                }
            }
        }

        public void ToggleEditMode()
        {
            SetEditMode(!IsEditMode, true);
        }

        private bool _prevInputEnabled = true;
        private bool _prevCanShoot = true;
        private bool _hasPrevInputState;

        public void SetEditMode(bool enabled, bool saveOnClose)
        {
            bool wasEnabled = IsEditMode;
            IsEditMode = enabled;

            if (editorToolbarRoot != null) editorToolbarRoot.SetActive(enabled);

            PlayerMovement pm = FindFirstObjectByType<PlayerMovement>();
            WeaponController wc = FindFirstObjectByType<WeaponController>();
            if (enabled)
            {
                _prevInputEnabled = pm != null && pm.IsInputEnabled;
                _prevCanShoot = wc != null && wc.CanShoot;
                _hasPrevInputState = true;
                if (pm != null) pm.SetInputEnabled(false);
                if (wc != null) wc.SetCanShoot(false);
            }
            else if (wasEnabled && _hasPrevInputState)
            {
                if (pm != null) pm.SetInputEnabled(_prevInputEnabled);
                if (wc != null) wc.SetCanShoot(_prevCanShoot);
                _hasPrevInputState = false;
            }

            if (enabled)
            {
                if (joystick != null) joystick.ResetJoystick();
                ResetActiveButtons();

                if (_selected == null && editableControls != null && editableControls.Length > 0)
                    _selected = FirstValidControl();

                ApplyEditModeVisuals(true);
                HighlightSelection();
                RefreshToolbarLabels();
            }
            else
            {
                ApplyEditModeVisuals(false);
                if (saveOnClose && wasEnabled)
                    SaveLayout();
            }
        }

        public void SelectControl(RectTransform rt)
        {
            if (rt == null || !IsEditable(rt)) return;
            _selected = rt;
            _selected.SetAsLastSibling();
            HighlightSelection();
            RefreshToolbarLabels();
        }

        public void DragSelected(Vector2 screenDelta)
        {
            if (!IsEditMode || _selected == null) return;
            if (!IsFiniteValue(screenDelta.x) || !IsFiniteValue(screenDelta.y)) return;

            float scaleFactor = (_rootCanvas != null && _rootCanvas.scaleFactor > 0.01f) ? _rootCanvas.scaleFactor : 1f;
            Vector2 next = _selected.anchoredPosition + (screenDelta / scaleFactor);
            next = SnapPosition(next);
            _selected.anchoredPosition = next;
            ClampToParent(_selected);
        }

        private static bool IsFiniteValue(float v)
        {
            return !float.IsNaN(v) && !float.IsInfinity(v);
        }

        private RectTransform FirstValidControl()
        {
            if (editableControls == null) return null;
            for (int i = 0; i < editableControls.Length; i++)
            {
                if (editableControls[i] != null) return editableControls[i];
            }
            return null;
        }

        private bool IsEditable(RectTransform rt)
        {
            if (rt == null || editableControls == null) return false;
            for (int i = 0; i < editableControls.Length; i++)
            {
                if (editableControls[i] == rt) return true;
            }
            return false;
        }

        private void ResetActiveButtons()
        {
            if (editableControls == null) return;
            for (int i = 0; i < editableControls.Length; i++)
            {
                RectTransform rt = editableControls[i];
                if (rt == null) continue;
                TouchActionButton button = rt.GetComponent<TouchActionButton>();
                if (button != null) button.ResetButton();
            }
        }

        private void ApplyEditModeVisuals(bool enabled)
        {
            if (editableControls == null) return;
            for (int i = 0; i < editableControls.Length; i++)
            {
                RectTransform rt = editableControls[i];
                if (rt == null) continue;

                CanvasGroup cg = rt.GetComponent<CanvasGroup>();
                if (cg == null) cg = rt.gameObject.AddComponent<CanvasGroup>();

                if (!enabled)
                {
                    // Restore runtime alpha. Joystick visual group is managed by VirtualJoystick.
                    if (joystick != null && joystick.background == rt)
                        cg.alpha = joystick.idleAlpha * Mathf.Clamp(joystick.opacityMultiplier, MinAlpha, MaxAlpha);
                    else
                        cg.alpha = Mathf.Clamp(GetUserAlpha(rt, cg), MinAlpha, MaxAlpha);
                }

                SetSelectionOutline(rt, false);
            }
        }

        private void HighlightSelection()
        {
            if (editableControls == null) return;
            for (int i = 0; i < editableControls.Length; i++)
            {
                RectTransform rt = editableControls[i];
                if (rt == null) continue;
                bool selected = (rt == _selected);
                SetSelectionOutline(rt, selected && IsEditMode);
            }
        }

        private void SetSelectionOutline(RectTransform rt, bool enabled)
        {
            if (rt == null) return;
            Outline outline = rt.GetComponent<Outline>();
            if (enabled)
            {
                if (outline == null) outline = rt.gameObject.AddComponent<Outline>();
                outline.effectColor = new Color(0.35f, 0.82f, 1f, 0.95f);
                outline.effectDistance = new Vector2(2f, -2f);
                outline.useGraphicAlpha = false;
                outline.enabled = true;
            }
            else if (outline != null)
            {
                outline.enabled = false;
            }
        }

        private Vector2 SnapPosition(Vector2 pos)
        {
            pos.x = Mathf.Round(pos.x / SnapStep) * SnapStep;
            pos.y = Mathf.Round(pos.y / SnapStep) * SnapStep;

            // Soft snap to center axes for cleaner alignment.
            if (Mathf.Abs(pos.x) <= SnapThreshold) pos.x = 0f;
            if (Mathf.Abs(pos.y) <= SnapThreshold) pos.y = 0f;
            return pos;
        }

        private float GetUserAlpha(RectTransform rt, CanvasGroup cg)
        {
            if (joystick != null && joystick.background == rt)
            {
                float m = joystick.opacityMultiplier;
                return IsFiniteValue(m) ? Mathf.Clamp(m, MinAlpha, MaxAlpha) : 1f;
            }

            if (cg != null) return Mathf.Clamp(cg.alpha, MinAlpha, MaxAlpha);
            if (_defaultAlpha.TryGetValue(rt.name, out float a)) return Mathf.Clamp(a, MinAlpha, MaxAlpha);
            return 0.85f;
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

            float minX = float.MaxValue;
            float minY = float.MaxValue;
            float maxX = float.MinValue;
            float maxY = float.MinValue;

            for (int i = 0; i < _clampCorners.Length; i++)
            {
                Vector3 p = parent.InverseTransformPoint(_clampCorners[i]);
                if (!IsFiniteValue(p.x) || !IsFiniteValue(p.y)) return;
                if (p.x < minX) minX = p.x;
                if (p.x > maxX) maxX = p.x;
                if (p.y < minY) minY = p.y;
                if (p.y > maxY) maxY = p.y;
            }

            Vector2 shift = Vector2.zero;
            float safeMinX = pr.xMin + EdgeMargin;
            float safeMaxX = pr.xMax - EdgeMargin;
            float safeMinY = pr.yMin + EdgeMargin;
            float safeMaxY = pr.yMax - EdgeMargin;

            if (safeMinX > safeMaxX) { safeMinX = pr.xMin; safeMaxX = pr.xMax; }
            if (safeMinY > safeMaxY) { safeMinY = pr.yMin; safeMaxY = pr.yMax; }

            if (minX < safeMinX) shift.x = safeMinX - minX;
            else if (maxX > safeMaxX) shift.x = safeMaxX - maxX;

            if (minY < safeMinY) shift.y = safeMinY - minY;
            else if (maxY > safeMaxY) shift.y = safeMaxY - maxY;

            if (shift.sqrMagnitude > 0.0001f)
                rt.anchoredPosition += shift;
        }

        private void AdjustSelectedScale(float delta)
        {
            if (_selected == null) return;
            float s = Mathf.Clamp(_selected.localScale.x + delta, MinScale, MaxScale);
            _selected.localScale = new Vector3(s, s, 1f);

            TouchActionButton tab = _selected.GetComponent<TouchActionButton>();
            if (tab != null) tab.RefreshBaseScale();

            ClampToParent(_selected);
            RefreshToolbarLabels();
        }

        private void AdjustSelectedAlpha(float delta)
        {
            if (_selected == null) return;
            CanvasGroup cg = _selected.GetComponent<CanvasGroup>();
            if (cg == null) cg = _selected.gameObject.AddComponent<CanvasGroup>();

            if (joystick != null && joystick.background == _selected)
            {
                joystick.opacityMultiplier = Mathf.Clamp(joystick.opacityMultiplier + delta, MinAlpha, MaxAlpha);
                cg.alpha = joystick.opacityMultiplier;
            }
            else
            {
                cg.alpha = Mathf.Clamp(cg.alpha + delta, MinAlpha, MaxAlpha);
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
                    if (cg == null) cg = rt.gameObject.AddComponent<CanvasGroup>();

                    if (joystick != null && joystick.background == rt)
                    {
                        joystick.opacityMultiplier = 1f;
                    }
                    else
                    {
                        float defAlpha = _defaultAlpha.TryGetValue(rt.name, out float a) ? a : 0.85f;
                        cg.alpha = Mathf.Clamp(defAlpha, MinAlpha, MaxAlpha);
                    }

                    TouchActionButton tab = rt.GetComponent<TouchActionButton>();
                    if (tab != null) tab.RefreshBaseScale();

                    SetSelectionOutline(rt, false);
                }
            }

            if (joystick != null)
            {
                joystick.dynamicMode = true;
                joystick.opacityMultiplier = 1f;
                if (joystick.background != null)
                {
                    joystick.SetHomePosition(joystick.background.anchoredPosition);
                    CanvasGroup jcg = joystick.background.GetComponent<CanvasGroup>();
                    if (jcg != null && joystick.visualGroup == jcg)
                        jcg.alpha = joystick.idleAlpha * joystick.opacityMultiplier;
                }
            }

            PlayerPrefs.DeleteKey(PrefKey);
            PlayerPrefs.Save();
            HighlightSelection();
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
                joystick.SetHomePosition(joystick.background.anchoredPosition);

            PlayerPrefs.SetString(PrefKey, JsonUtility.ToJson(data));
            PlayerPrefs.Save();
        }

        public void LoadLayout()
        {
            if (!PlayerPrefs.HasKey(PrefKey)) return;

            try
            {
                string json = PlayerPrefs.GetString(PrefKey, string.Empty);
                if (string.IsNullOrEmpty(json)) return;

                MobileHudLayoutData data = JsonUtility.FromJson<MobileHudLayoutData>(json);
                if (data == null) return;

                if (joystick != null)
                    joystick.dynamicMode = data.dynamicJoystick;

                if (editableControls == null || data.controls == null) return;

                for (int i = 0; i < data.controls.Count; i++)
                {
                    HudControlSavedState st = data.controls[i];
                    if (st == null || string.IsNullOrEmpty(st.name)) continue;

                    for (int j = 0; j < editableControls.Length; j++)
                    {
                        RectTransform rt = editableControls[j];
                        if (rt == null || rt.name != st.name) continue;

                        if (IsFiniteValue(st.posX) && IsFiniteValue(st.posY))
                        {
                            rt.anchoredPosition = new Vector2(st.posX, st.posY);
                            ClampToParent(rt);
                        }

                        float s = IsFiniteValue(st.scale) ? Mathf.Clamp(st.scale, MinScale, MaxScale) : 1f;
                        rt.localScale = new Vector3(s, s, 1f);

                        float savedAlpha = IsFiniteValue(st.alpha) ? Mathf.Clamp(st.alpha, MinAlpha, MaxAlpha) : 0.85f;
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

                        TouchActionButton tab = rt.GetComponent<TouchActionButton>();
                        if (tab != null) tab.RefreshBaseScale();

                        if (joystick != null && joystick.background == rt)
                            joystick.SetHomePosition(rt.anchoredPosition);

                        break;
                    }
                }
            }
            catch
            {
                // Keep defaults when saved layout is invalid.
            }
        }

        private void RefreshToolbarLabels()
        {
            if (selectedLabelText != null)
            {
                string name = _selected != null ? _selected.name.Replace("Touch_", string.Empty) : "Nenhum";
                float scale = _selected != null ? _selected.localScale.x : 1f;
                CanvasGroup cg = _selected != null ? _selected.GetComponent<CanvasGroup>() : null;
                float alpha = _selected != null ? GetUserAlpha(_selected, cg) : 0.85f;
                selectedLabelText.text = "EDITAR HUD  •  " + name + "  •  TAM " + Mathf.RoundToInt(scale * 100f) + "%  •  OPAC " + Mathf.RoundToInt(alpha * 100f) + "%";
            }

            if (joystickModeBtn != null && joystick != null)
            {
                Text t = joystickModeBtn.GetComponentInChildren<Text>();
                if (t != null)
                    t.text = joystick.dynamicMode ? "JOYSTICK: DINAMICO" : "JOYSTICK: FIXO";
            }
        }
    }
}


