using UnityEngine;

namespace CS2Prototype.UI
{
    public class MainMenu3DScene : MonoBehaviour
    {
        public Transform agentTransform;
        public Transform weaponTransform;
        public Light keyLight;

        public void SetAgent(GameObject agentPrefab)
        {
            if (agentTransform == null) return;
            foreach (Transform c in agentTransform) { c.gameObject.SetActive(false); Destroy(c.gameObject); }
            if (agentPrefab != null) Instantiate(agentPrefab, agentTransform);
        }
    }
}