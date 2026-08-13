using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

namespace HanRiverRPG.Editor
{
    /// <summary>Structural smoke test for the generated playable slice.</summary>
    public static class DemoProjectValidator
    {
        private const string ScenePath = "Assets/Game/Scenes/KoreanTownDemo.unity";
        private const string CharacterPath = "Assets/Game/Data/Characters/NeighborhoodHero.asset";
        private const string MapPath = "Assets/Game/Data/Maps/KoreanSpringTown.asset";

        [MenuItem("Tools/Han River RPG/Validate Demo")]
        public static void ValidateFromCommandLine()
        {
            Require(AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null, "Demo scene is missing.");
            Scene activeScene = SceneManager.GetActiveScene();
            if (activeScene.path.Replace('\\', '/') != ScenePath)
            {
                if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                {
                    throw new OperationCanceledException("Demo validation was cancelled before changing scenes.");
                }

                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            }

            MapDefinition map = AssetDatabase.LoadAssetAtPath<MapDefinition>(MapPath);
            CharacterDefinition character = AssetDatabase.LoadAssetAtPath<CharacterDefinition>(CharacterPath);
            Require(map != null, "MapDefinition is missing.");
            Require(character != null, "CharacterDefinition is missing.");
            Require(character.CharacterId == "character.bom", "Character ID was not preserved.");
            Require(character.DisplayName == "봄이", "Character display name was not preserved.");
            Require(character.StartingLevel == 1, "Character starting level was not preserved.");
            Require(character.Portrait == null, "Character portrait image must be unassigned.");
            Require(map.PreviewImage != null, "Map background sprite is missing.");
            Require(map.TryGetDefaultSpawnPoint(out MapSpawnPoint _), "Map has no default spawn.");
            Require(character.StartingSkills.Count == 8, "Character must start with eight skills.");

            for (int i = 0; i < character.StartingSkills.Count; i++)
            {
                Require(character.StartingSkills[i] != null, $"Starting skill {i + 1} is missing.");
            }

            PlayerController2D playerController =
                UnityEngine.Object.FindFirstObjectByType<PlayerController2D>(FindObjectsInactive.Include);
            Require(playerController != null, "Player object is missing.");
            GameObject player = playerController.gameObject;
            Require(player.name == "Player - Bomi", "Player identity name was not preserved.");
            Require(player.GetComponent<Rigidbody2D>() != null, "Player Rigidbody2D is missing.");
            Require(player.GetComponent<Collider2D>() != null, "Player Collider2D is missing.");
            SpriteRenderer playerRenderer = player.GetComponent<SpriteRenderer>();
            Require(playerRenderer != null, "Player SpriteRenderer is missing.");
            Require(playerRenderer.sprite == null, "Player character image must be unassigned.");
            Require(player.GetComponent<PlayerCombat>() != null, "PlayerCombat is missing.");
            Require(player.GetComponent<Damageable>() != null, "Player Damageable is missing.");

            GameObject blockMap = GameObject.Find(MapContentPersistence.BlockMapRootName);
            Require(blockMap != null, "Editable path Grid root is missing.");
            Require(blockMap.GetComponent<Grid>() != null, "Editable path Grid component is missing.");
            Tilemap tilemap = blockMap.GetComponentInChildren<Tilemap>(true);
            Require(tilemap != null, "Editable path Tilemap is missing.");
            int placedTileCount = CountPlacedTiles(tilemap);
            Require(placedTileCount == 0,
                $"The default demo path must start empty, but found {placedTileCount} placed blocks.");
            Require(tilemap.GetComponent<TilemapRenderer>() != null, "TilemapRenderer is missing.");
            Require(tilemap.GetComponent<TilemapCollider2D>() != null, "TilemapCollider2D is missing.");

            DummyEnemy[] defaultEnemies = UnityEngine.Object.FindObjectsByType<DummyEnemy>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);
            Require(defaultEnemies.Length == 0,
                $"The default demo must not contain monster instances, but found {defaultEnemies.Length}.");

            GameObject background = GameObject.Find("Pixel Korean Spring Town");
            Require(background != null, "Background object is missing.");
            Require(background.GetComponent<Collider2D>() == null, "The far background must never have collision.");
            SpriteRenderer backgroundRenderer = background.GetComponent<SpriteRenderer>();
            TilemapRenderer pathRenderer = tilemap.GetComponent<TilemapRenderer>();
            Require(backgroundRenderer != null && pathRenderer != null, "Background or Tilemap renderer is missing.");
            Require(backgroundRenderer.sprite == map.PreviewImage,
                "Scene background and MapDefinition preview image must stay synchronized.");
            Require(backgroundRenderer.sortingOrder < pathRenderer.sortingOrder,
                "The far background must render behind the path blocks.");

            Transform userObjectsRoot = background.transform.parent != null
                ? background.transform.parent.Find(MapContentPersistence.UserObjectsRootName)
                : null;
            Require(userObjectsRoot != null, "The map placement HUD user object root is missing.");

            Require(UnityEngine.Object.FindFirstObjectByType<InputBindingService>(FindObjectsInactive.Include) != null,
                "InputBindingService is missing.");
            Require(UnityEngine.Object.FindFirstObjectByType<RuntimeGameHud>(FindObjectsInactive.Include) != null,
                "RuntimeGameHud is missing.");
            Require(UnityEngine.Object.FindFirstObjectByType<Camera>(FindObjectsInactive.Include) != null,
                "Main Camera is missing.");

            Require(InputBindingService.GetDefaultBinding(GameActionId.Jump) == KeyCode.LeftAlt,
                "Jump must default to Left Alt.");
            Require(InputBindingService.GetDefaultBinding(GameActionId.BasicAttack) == KeyCode.LeftControl,
                "Basic attack must default to Left Control.");
            Require(InputBindingService.GetDefaultBinding(GameActionId.Skill1) == KeyCode.LeftShift,
                "Skill 1 must default to Left Shift.");

            string activeBackgroundPath = AssetDatabase.GetAssetPath(map.PreviewImage);
            Require(!string.IsNullOrEmpty(activeBackgroundPath), "The active background is not a project asset.");
            ValidatePointFilteredTexture(activeBackgroundPath);
            RequireCharacterImageMissing("Assets/Game/Art/Characters/Hero_Idle.png");
            RequireCharacterImageMissing("Assets/Game/Art/Source/Hero_Chroma.png");

            bool sceneRegistered = Array.Exists(
                EditorBuildSettings.scenes,
                scene => scene.path == ScenePath && scene.enabled);
            Require(sceneRegistered, "Demo scene is not enabled in Build Settings.");

            Debug.Log(
                $"Han River RPG validation passed: empty editable path, {defaultEnemies.Length} monsters, " +
                $"{character.StartingSkills.Count} skills, preserved character information, " +
                "unassigned character art, separate non-colliding background, point-filtered art.");
        }

        private static int CountPlacedTiles(Tilemap tilemap)
        {
            int count = 0;
            foreach (Vector3Int position in tilemap.cellBounds.allPositionsWithin)
            {
                if (tilemap.HasTile(position))
                {
                    count++;
                }
            }

            return count;
        }

        private static void ValidatePointFilteredTexture(string path)
        {
            TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
            Require(importer != null, "Texture importer is missing for " + path);
            Require(importer.textureType == TextureImporterType.Sprite, path + " is not imported as a Sprite.");
            Require(importer.filterMode == FilterMode.Point, path + " must use Point filtering.");
            Require(!importer.mipmapEnabled, path + " must not use mipmaps.");
        }

        private static void RequireCharacterImageMissing(string path)
        {
            Require(AssetDatabase.LoadAssetAtPath<Texture2D>(path) == null,
                "Character image must be removed: " + path);
        }

        private static void Require(bool condition, string message)
        {
            if (!condition)
            {
                throw new InvalidOperationException(message);
            }
        }
    }
}
