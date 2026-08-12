using UnityEngine;

namespace HanRiverRPG
{
    /// <summary>
    /// Moves a background layer by a fraction of the gameplay camera movement. The layer keeps
    /// its authored Z position and captures a fresh origin whenever it is enabled.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(100)]
    public sealed class ParallaxLayer2D : MonoBehaviour
    {
        // A scene Camera reference cannot be serialized safely into the editable background
        // Prefab backup. Resolve it whenever the component is enabled instead.
        [System.NonSerialized] private Transform targetCamera;
        [SerializeField, Range(0f, 1f)] private float horizontalFactor = 0.1f;
        [SerializeField, Range(0f, 1f)] private float verticalFactor = 0.04f;

        private Vector3 layerOrigin;
        private Vector3 cameraOrigin;
        private bool hasOrigin;

        public Transform TargetCamera => targetCamera;
        public float HorizontalFactor => horizontalFactor;
        public float VerticalFactor => verticalFactor;

        private void OnEnable()
        {
            ResolveTargetCamera();
            CaptureOrigin();
        }

        private void LateUpdate()
        {
            ApplyCameraMovement();
        }

        /// <summary>
        /// Applies one camera-relative movement step. Public so editor validation can exercise
        /// the same runtime path without forcing Unity to dispatch a disabled MonoBehaviour.
        /// </summary>
        public void ApplyCameraMovement()
        {
            if (targetCamera == null)
            {
                ResolveTargetCamera();
            }

            if (targetCamera == null)
            {
                return;
            }

            if (!hasOrigin)
            {
                CaptureOrigin();
            }

            Vector3 cameraDelta = targetCamera.position - cameraOrigin;
            transform.position = new Vector3(
                layerOrigin.x + cameraDelta.x * horizontalFactor,
                layerOrigin.y + cameraDelta.y * verticalFactor,
                layerOrigin.z);
        }

        public void Configure(Transform cameraTransform, float horizontalMovement, float verticalMovement)
        {
            targetCamera = cameraTransform;
            horizontalFactor = Mathf.Clamp01(horizontalMovement);
            verticalFactor = Mathf.Clamp01(verticalMovement);
            CaptureOrigin();
        }

        public void CaptureOrigin()
        {
            if (targetCamera == null)
            {
                hasOrigin = false;
                return;
            }

            layerOrigin = transform.position;
            cameraOrigin = targetCamera.position;
            hasOrigin = true;
        }

        private void ResolveTargetCamera()
        {
            Camera camera = Camera.main;
            if (camera == null)
            {
                camera = Object.FindFirstObjectByType<Camera>(FindObjectsInactive.Exclude);
            }

            targetCamera = camera != null ? camera.transform : null;
        }

        private void OnValidate()
        {
            horizontalFactor = Mathf.Clamp01(horizontalFactor);
            verticalFactor = Mathf.Clamp01(verticalFactor);
        }
    }
}
