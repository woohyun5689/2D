using UnityEngine;

namespace HanRiverRPG
{
    /// <summary>
    /// Identifies one editable background variant and keeps its layer renderers together.
    /// A single-layer variant stores its renderer in <see cref="Far"/> and leaves Mid/Near empty.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MapBackgroundVariant2D : MonoBehaviour
    {
        [SerializeField] private string key = string.Empty;
        [SerializeField] private string displayName = string.Empty;
        [SerializeField] private bool isSingleLayer;
        [SerializeField] private SpriteRenderer far;
        [SerializeField] private SpriteRenderer mid;
        [SerializeField] private SpriteRenderer near;

        public string Key => key;
        public string DisplayName => string.IsNullOrWhiteSpace(displayName) ? key : displayName;
        public bool IsSingleLayer => isSingleLayer;
        public SpriteRenderer Far => far;
        public SpriteRenderer Mid => mid;
        public SpriteRenderer Near => near;

        /// <summary>
        /// Configures the serialized identity and renderer references used by the map editor.
        /// For a single-layer variant, pass its only renderer as <paramref name="farRenderer"/>.
        /// </summary>
        public void Configure(
            string variantKey,
            string variantDisplayName,
            bool singleLayer,
            SpriteRenderer farRenderer,
            SpriteRenderer midRenderer,
            SpriteRenderer nearRenderer)
        {
            key = Normalize(variantKey);
            displayName = Normalize(variantDisplayName);
            isSingleLayer = singleLayer;
            far = farRenderer;
            mid = singleLayer ? null : midRenderer;
            near = singleLayer ? null : nearRenderer;
        }

        public void SetVisible(bool visible)
        {
            if (gameObject.activeSelf != visible)
            {
                gameObject.SetActive(visible);
            }
        }

        private void OnValidate()
        {
            key = Normalize(key);
            displayName = Normalize(displayName);

            if (isSingleLayer)
            {
                mid = null;
                near = null;
            }
        }

        private static string Normalize(string value)
        {
            return string.IsNullOrWhiteSpace(value) ? string.Empty : value.Trim();
        }
    }
}
