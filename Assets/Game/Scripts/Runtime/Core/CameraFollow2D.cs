using UnityEngine;

namespace HanRiverRPG
{
    /// <summary>
    /// Smooth, framerate-independent camera follow suitable for a 2D side scroller.
    /// Optional world bounds keep the camera inside the authored map.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CameraFollow2D : MonoBehaviour
    {
        [SerializeField] private Transform target;
        [SerializeField] private Vector3 offset = new Vector3(0f, 1.25f, -10f);
        [SerializeField, Min(0.001f)] private float smoothTime = 0.15f;
        [SerializeField] private bool useBounds;
        [SerializeField] private Vector2 minimumPosition;
        [SerializeField] private Vector2 maximumPosition;
        [SerializeField] private bool snapOnEnable = true;

        private Vector3 followVelocity;

        public Transform Target => target;

        private void OnEnable()
        {
            followVelocity = Vector3.zero;
            if (snapOnEnable && target != null)
            {
                transform.position = GetDesiredPosition();
            }
        }

        private void LateUpdate()
        {
            if (target == null)
            {
                return;
            }

            Vector3 desired = GetDesiredPosition();
            transform.position = Vector3.SmoothDamp(
                transform.position,
                desired,
                ref followVelocity,
                smoothTime,
                Mathf.Infinity,
                Time.unscaledDeltaTime);
        }

        public void Configure(Transform followTarget, Vector3 followOffset, float smoothingSeconds)
        {
            target = followTarget;
            offset = followOffset;
            smoothTime = Mathf.Max(0.001f, smoothingSeconds);
            if (target != null && snapOnEnable)
            {
                SnapToTarget();
            }
        }

        public void ConfigureBounds(Vector2 minimum, Vector2 maximum)
        {
            minimumPosition = Vector2.Min(minimum, maximum);
            maximumPosition = Vector2.Max(minimum, maximum);
            useBounds = true;
        }

        public void ClearBounds()
        {
            useBounds = false;
        }

        public void SnapToTarget()
        {
            if (target == null)
            {
                return;
            }

            followVelocity = Vector3.zero;
            transform.position = GetDesiredPosition();
        }

        private Vector3 GetDesiredPosition()
        {
            Vector3 desired = target.position + offset;
            if (useBounds)
            {
                desired.x = Mathf.Clamp(desired.x, minimumPosition.x, maximumPosition.x);
                desired.y = Mathf.Clamp(desired.y, minimumPosition.y, maximumPosition.y);
            }

            return desired;
        }
    }
}
