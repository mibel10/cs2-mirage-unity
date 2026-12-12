using UnityEngine;

namespace CS2Prototype.UI
{
    public sealed class ModelPreviewLifetime : MonoBehaviour
    {
        private Camera preview;
        private RenderTexture target;
        internal void Bind(Camera camera, RenderTexture texture)
        {
            preview = camera;
            target = texture;
        }

        private void OnDisable() => Destroy(gameObject);
        private void OnDestroy()
        {
            if (preview != null) preview.targetTexture = null;
            if (target != null) { target.Release(); Destroy(target); }
        }
    }
}
