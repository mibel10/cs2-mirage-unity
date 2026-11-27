using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CS2Prototype.UI
{
    /// <summary>
    /// Enables full Xbox One Controller navigation across Main Menu, Pause Menu, Buy Menu, Settings, Skins, and Keybinds.
    /// Automatically selects a valid UI Button/Slider whenever a menu is active and supports A (Submit), B (Back), and LB/RB (Tabs).
    /// </summary>
    public class XboxMenuNavigator : MonoBehaviour
    {
        private MainMenuController _mainMenu;
        private BuyMenuController _buyMenu;
        private float _navCooldown;

        private void Awake()
        {
            _mainMenu = FindFirstObjectByType<MainMenuController>();
            _buyMenu = FindFirstObjectByType<BuyMenuController>();
        }

        private void Update()
        {
            bool menuOpen = (_mainMenu != null && _mainMenu.IsInMenuOrPaused) || (_buyMenu != null && _buyMenu.IsOpen);
            if (!menuOpen) return;

            EventSystem es = EventSystem.current;
            if (es == null) return;

            // Ensure a currently active & interactable Selectable is selected for controller navigation
            GameObject current = es.currentSelectedGameObject;
            if (current == null || !current.activeInHierarchy ||
                (current.GetComponent<Selectable>() != null && !current.GetComponent<Selectable>().IsInteractable()))
            {
                SelectFirstActiveSelectable(es);
            }

            // Xbox [A] button explicitly invokes Button click if EventSystem Submit didn't fire
            if (Input.GetKeyDown(KeyCode.JoystickButton0) && es.currentSelectedGameObject != null)
            {
                Button btn = es.currentSelectedGameObject.GetComponent<Button>();
                if (btn != null && btn.IsInteractable())
                {
                    btn.onClick.Invoke();
                }
            }

            // Xbox [B] button closes Buy Menu or resumes Pause Menu
            if (Input.GetKeyDown(KeyCode.JoystickButton1))
            {
                if (_buyMenu != null && _buyMenu.IsOpen)
                {
                    _buyMenu.SetOpen(false);
                }
                else if (_mainMenu != null && _mainMenu.pauseMenuRoot != null && _mainMenu.pauseMenuRoot.activeSelf)
                {
                    _mainMenu.SetPaused(false);
                }
                else if (_mainMenu != null && _mainMenu.settingsCloseFromPauseBtn != null && _mainMenu.settingsCloseFromPauseBtn.gameObject.activeInHierarchy)
                {
                    _mainMenu.settingsCloseFromPauseBtn.onClick.Invoke();
                }
                else if (_mainMenu != null && _mainMenu.keybindsCloseFromPauseBtn != null && _mainMenu.keybindsCloseFromPauseBtn.gameObject.activeInHierarchy)
                {
                    _mainMenu.keybindsCloseFromPauseBtn.onClick.Invoke();
                }
            }

            // Xbox [LB] / [RB] cycles Main Menu tabs when in Main Menu
            if (_mainMenu != null && _mainMenu.mainMenuRoot != null && _mainMenu.mainMenuRoot.activeInHierarchy)
            {
                if (Input.GetKeyDown(KeyCode.JoystickButton4)) CycleMainMenuTab(-1);
                if (Input.GetKeyDown(KeyCode.JoystickButton5)) CycleMainMenuTab(1);
            }

            // Allow Left Stick to adjust Slider values smoothly
            if (es.currentSelectedGameObject != null)
            {
                Slider slider = es.currentSelectedGameObject.GetComponent<Slider>();
                if (slider != null)
                {
                    float h = Input.GetAxisRaw("Horizontal");
                    if (Mathf.Abs(h) > 0.25f)
                    {
                        float step = (slider.maxValue - slider.minValue) * 0.65f * Time.unscaledDeltaTime;
                        slider.value = Mathf.Clamp(slider.value + h * step, slider.minValue, slider.maxValue);
                    }
                }
            }

            // Fallback vertical stick stepping for lists
            if (_navCooldown > 0f) _navCooldown -= Time.unscaledDeltaTime;
            float v = Input.GetAxisRaw("Vertical");
            if (_navCooldown <= 0f && Mathf.Abs(v) > 0.55f && es.currentSelectedGameObject != null)
            {
                Selectable sel = es.currentSelectedGameObject.GetComponent<Selectable>();
                if (sel != null)
                {
                    Selectable next = v > 0f ? sel.FindSelectableOnUp() : sel.FindSelectableOnDown();
                    if (next != null && next.gameObject.activeInHierarchy && next.IsInteractable())
                    {
                        es.SetSelectedGameObject(next.gameObject);
                        _navCooldown = 0.20f;
                    }
                }
            }
        }

        private void CycleMainMenuTab(int dir)
        {
            Button[] tabs = { _mainMenu.tabPlayBtn, _mainMenu.tabOnlineBtn, _mainMenu.tabSkinsBtn, _mainMenu.tabSettingsBtn, _mainMenu.tabControlsBtn };
            GameObject[] panels = { _mainMenu.playTabPanel, _mainMenu.onlineTabPanel, _mainMenu.skinsTabPanel, _mainMenu.settingsTabPanel, _mainMenu.controlsTabPanel };

            int current = 0;
            for (int i = 0; i < panels.Length; i++)
            {
                if (panels[i] != null && panels[i].activeSelf) { current = i; break; }
            }

            int next = (current + dir + tabs.Length) % tabs.Length;
            if (tabs[next] != null)
            {
                tabs[next].onClick.Invoke();
                SelectFirstActiveSelectable(EventSystem.current);
            }
        }

        private void SelectFirstActiveSelectable(EventSystem es)
        {
            // Prefer Start Match button if on Play tab, or Resume if paused, or first active button in open panel
            if (_buyMenu != null && _buyMenu.IsOpen && _buyMenu.buyDeagleBtn != null)
            {
                es.SetSelectedGameObject(_buyMenu.closeBtn != null ? _buyMenu.closeBtn.gameObject : _buyMenu.buyDeagleBtn.gameObject);
                return;
            }
            if (_mainMenu != null && _mainMenu.pauseMenuRoot != null && _mainMenu.pauseMenuRoot.activeSelf && _mainMenu.resumeBtn != null)
            {
                es.SetSelectedGameObject(_mainMenu.resumeBtn.gameObject);
                return;
            }
            if (_mainMenu != null && _mainMenu.teamSelectRoot != null && _mainMenu.teamSelectRoot.activeInHierarchy && _mainMenu.chooseCtBtn != null)
            {
                es.SetSelectedGameObject(_mainMenu.chooseCtBtn.gameObject);
                return;
            }
            if (_mainMenu != null && _mainMenu.playTabPanel != null && _mainMenu.playTabPanel.activeInHierarchy && _mainMenu.startMatchBtn != null)
            {
                es.SetSelectedGameObject(_mainMenu.startMatchBtn.gameObject);
                return;
            }

            Selectable[] all = FindObjectsByType<Selectable>(FindObjectsSortMode.None);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && all[i].gameObject.activeInHierarchy && all[i].IsInteractable())
                {
                    es.SetSelectedGameObject(all[i].gameObject);
                    return;
                }
            }
        }
    }
}
