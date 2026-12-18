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
            ClearChildren(agentTransform);
            if (agentPrefab == null) return;
            var instance = Instantiate(agentPrefab, agentTransform);
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.identity;
            instance.transform.localScale = Vector3.one;
            SetLayerRecursively(instance, agentTransform.gameObject.layer);
        }

        private static void ClearChildren(Transform root)
        {
            for (int i = root.childCount - 1; i >= 0; i--)
            {
                var child = root.GetChild(i);
                if (child == null) continue;
                child.gameObject.SetActive(false);
                Destroy(child.gameObject);
            }
        }

        private static void SetLayerRecursively(GameObject target, int layer)
        {
            if (target == null) return;
            target.layer = layer;
            foreach (Transform child in target.transform)
            {
                if (child != null) SetLayerRecursively(child.gameObject, layer);
            }
        }
    }
}
