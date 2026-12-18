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
        private float _nextSelectionResolveAt;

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

            // Ensure a currently active & interactable Selectable is selected for controller navigation.
            GameObject current = es.currentSelectedGameObject;
            Selectable currentSelectable = current != null ? current.GetComponent<Selectable>() : null;
            if (current == null || !current.activeInHierarchy || (currentSelectable != null && !currentSelectable.IsInteractable()))
            {
                if (Time.unscaledTime >= _nextSelectionResolveAt)
                {
                    _nextSelectionResolveAt = Time.unscaledTime + 0.20f;
                    SelectFirstActiveSelectable(es);
                }
            }

            // StandaloneInputModule routes Submit (including Xbox A) exactly once.

            // Xbox [B] button closes Buy Menu or resumes Pause Menu.
            if (Input.GetKeyDown(KeyCode.JoystickButton1))
            {
                if (_mainMenu != null && _mainMenu.IsMapCatalogOpen)
                {
                    _mainMenu.CloseMapCatalog();
                    return;
                }
                if (_buyMenu != null && _buyMenu.IsOpen)
                {
                    _buyMenu.SetOpen(false);
                    return;
                }
                if (_mainMenu != null && _mainMenu.pauseMenuRoot != null && _mainMenu.pauseMenuRoot.activeSelf)
                {
                    _mainMenu.SetPaused(false);
                    return;
                }
                if (_mainMenu != null && _mainMenu.settingsCloseFromPauseBtn != null && _mainMenu.settingsCloseFromPauseBtn.gameObject.activeInHierarchy)
                {
                    _mainMenu.settingsCloseFromPauseBtn.onClick.Invoke();
                    return;
                }
                if (_mainMenu != null && _mainMenu.keybindsCloseFromPauseBtn != null && _mainMenu.keybindsCloseFromPauseBtn.gameObject.activeInHierarchy)
                {
                    _mainMenu.keybindsCloseFromPauseBtn.onClick.Invoke();
                    return;
                }
            }

            // Xbox [LB] / [RB] cycles Main Menu tabs when in Main Menu.
            if (_mainMenu != null && _mainMenu.mainMenuRoot != null && _mainMenu.mainMenuRoot.activeInHierarchy)
            {
                if (Input.GetKeyDown(KeyCode.JoystickButton4)) CycleMainMenuTab(-1);
                if (Input.GetKeyDown(KeyCode.JoystickButton5)) CycleMainMenuTab(1);
            }

            // Move/submit/slider: StandaloneInputModule only (Horizontal/Vertical axes).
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
            if (es == null) return;

            if (_buyMenu != null && _buyMenu.IsOpen)
            {
                Button preferred = _buyMenu.closeBtn != null ? _buyMenu.closeBtn : _buyMenu.buyDeagleBtn;
                if (TrySelect(es, preferred)) return;
            }
            if (_mainMenu != null && _mainMenu.pauseMenuRoot != null && _mainMenu.pauseMenuRoot.activeSelf)
            {
                if (TrySelect(es, _mainMenu.resumeBtn)) return;
            }
            if (_mainMenu != null && _mainMenu.teamSelectRoot != null && _mainMenu.teamSelectRoot.activeInHierarchy)
            {
                if (TrySelect(es, _mainMenu.chooseCtBtn)) return;
            }
            if (_mainMenu != null && _mainMenu.playTabPanel != null && _mainMenu.playTabPanel.activeInHierarchy)
            {
                if (TrySelect(es, _mainMenu.startMatchBtn)) return;
            }

            // Scoped fallback: search active menu roots before global scan.
            Transform[] roots = GetActiveMenuRoots();
            for (int r = 0; r < roots.Length; r++)
            {
                if (roots[r] == null) continue;
                var scoped = roots[r].GetComponentsInChildren<Selectable>(false);
                for (int i = 0; i < scoped.Length; i++)
                {
                    if (TrySelect(es, scoped[i])) return;
                }
            }

            Selectable[] all = FindObjectsByType<Selectable>(FindObjectsSortMode.None);
            for (int i = 0; i < all.Length; i++)
            {
                if (TrySelect(es, all[i])) return;
            }
        }

        private static bool TrySelect(EventSystem es, Selectable selectable)
        {
            if (es == null || selectable == null) return false;
            if (!selectable.gameObject.activeInHierarchy || !selectable.IsInteractable()) return false;
            es.SetSelectedGameObject(selectable.gameObject);
            return true;
        }

        private Transform[] GetActiveMenuRoots()
        {
            var list = new System.Collections.Generic.List<Transform>(6);
            if (_buyMenu != null && _buyMenu.panelRoot != null && _buyMenu.IsOpen)
                list.Add(_buyMenu.panelRoot.transform);
            if (_mainMenu != null)
            {
                if (_mainMenu.pauseMenuRoot != null && _mainMenu.pauseMenuRoot.activeSelf) list.Add(_mainMenu.pauseMenuRoot.transform);
                if (_mainMenu.settingsPanelRoot != null && _mainMenu.settingsPanelRoot.activeInHierarchy) list.Add(_mainMenu.settingsPanelRoot.transform);
                if (_mainMenu.keybindsPanelRoot != null && _mainMenu.keybindsPanelRoot.activeInHierarchy) list.Add(_mainMenu.keybindsPanelRoot.transform);
                if (_mainMenu.mainMenuRoot != null && _mainMenu.mainMenuRoot.activeInHierarchy) list.Add(_mainMenu.mainMenuRoot.transform);
            }
            return list.ToArray();
        }
    }
}
