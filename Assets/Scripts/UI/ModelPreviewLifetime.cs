using UnityEngine;

namespace CS2Prototype.UI
{
    public sealed class ModelPreviewLifetime : MonoBehaviour
    {
        private Camera _previewCamera;
        private RenderTexture _target;

        internal void Bind(Camera camera, RenderTexture texture)
        {
            _previewCamera = camera;
            _target = texture;
        }

        private void OnDisable()
        {
            Destroy(gameObject);
        }

        private void OnDestroy()
        {
            if (_previewCamera != null)
                _previewCamera.targetTexture = null;

            if (_target != null)
            {
                _target.Release();
                Destroy(_target);
            }

            _previewCamera = null;
            _target = null;
        }
    }
}
