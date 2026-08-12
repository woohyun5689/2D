using UnityEngine;

namespace HanRiverRPG
{
    /// <summary>
    /// Applies the editable map asset when a scene starts. Changing the map preview,
    /// sky colour, or default spawn therefore does not require gameplay-code edits.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MapRuntimeContext : MonoBehaviour
    {
        [SerializeField] private MapDefinition definition;
        [SerializeField] private SpriteRenderer backgroundRenderer;
        [SerializeField] private Camera sceneCamera;
        [SerializeField] private Transform player;

        public MapDefinition Definition => definition;

        private void Awake()
        {
            ApplyDefinition();
        }

        public void Configure(
            MapDefinition mapDefinition,
            SpriteRenderer mapBackground,
            Camera targetCamera,
            Transform playerTransform)
        {
            definition = mapDefinition;
            backgroundRenderer = mapBackground;
            sceneCamera = targetCamera;
            player = playerTransform;
        }

        public void ApplyDefinition()
        {
            if (definition == null)
            {
                return;
            }

            if (backgroundRenderer != null && definition.PreviewImage != null)
            {
                backgroundRenderer.sprite = definition.PreviewImage;
            }

            if (sceneCamera != null)
            {
                sceneCamera.backgroundColor = definition.SkyColor;
            }

            if (player != null && definition.TryGetDefaultSpawnPoint(out MapSpawnPoint spawn))
            {
                Vector3 position = player.position;
                position.x = spawn.Position.x;
                position.y = spawn.Position.y;
                player.position = position;

                PlayerController2D controller = player.GetComponent<PlayerController2D>();
                if (controller != null)
                {
                    controller.SetFacingDirection(spawn.FaceRight ? 1 : -1);
                }
            }
        }
    }
}
