using UnityEngine;
using CS2Prototype.Core;

namespace CS2Prototype.UI
{
    /// <summary>
    /// Drives the Mobile Touch UI visibility, saved custom layout loading, and per-frame one-shot reset.
    /// </summary>
    public class MobileTouchControls : MonoBehaviour
    {
        public GameObject touchRoot;

        private void Start()
        {
            GameSettingsManager.OnSettingsChanged += RefreshVisibility;
            RefreshVisibility();
        }

        private void OnDestroy()
        {
            GameSettingsManager.OnSettingsChanged -= RefreshVisibility;
        }

        private void LateUpdate()
        {
            CrossPlatformInput.ConsumeTouchOneShots();
        }

        public void RefreshVisibility()
        {
            if (touchRoot != null)
            {
                touchRoot.SetActive(CrossPlatformInput.IsTouchUIActive);
            }
        }
    }
}
