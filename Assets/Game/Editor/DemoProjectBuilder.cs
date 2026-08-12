using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

namespace HanRiverRPG.Editor
{
    /// <summary>
    /// Creates a complete, editable vertical slice from the data assets. Existing data
    /// assets are never overwritten, so designers can safely rebuild the scene later.
    /// </summary>
    public static class DemoProjectBuilder
    {
        private const string DemoScenePath = "Assets/Game/Scenes/KoreanTownDemo.unity";
        private const string MapAssetPath = "Assets/Game/Data/Maps/KoreanSpringTown.asset";
        private const string CharacterAssetPath = "Assets/Game/Data/Characters/NeighborhoodHero.asset";
        private const string BackgroundPath = "Assets/Game/Art/Environment/KoreanSpringTown.png";
        private const string PlatformSpritePath = "Assets/Game/Art/Generated/PixelPlatform.asset";
        private const string EnemySpritePath = "Assets/Game/Art/Generated/TrainingSlime.asset";
        private const string PathTileAssetPath = "Assets/Game/Data/Tiles/KoreanPathBlock.asset";

        private static readonly string[] SkillAssetPaths =
        {
            "Assets/Game/Data/Skills/01_AlleyWind.asset",
            "Assets/Game/Data/Skills/02_MapleWhirl.asset",
            "Assets/Game/Data/Skills/03_MagpieFlash.asset",
            "Assets/Game/Data/Skills/04_MoonRhythm.asset",
            "Assets/Game/Data/Skills/05_SpringRain.asset",
            "Assets/Game/Data/Skills/06_GoblinFlame.asset",
            "Assets/Game/Data/Skills/07_HanRiverWave.asset",
            "Assets/Game/Data/Skills/08_SeoulStar.asset"
        };

        private static readonly SkillSeed[] SkillSeeds =
        {
            new SkillSeed("skill.alley_wind", "골목 바람", "앞의 적을 빠르게 밀어내는 바람 공격입니다.", 22f, 1.2f, 8f, 2.4f, 0.8f, 2.5f, 1),
            new SkillSeed("skill.maple_whirl", "단풍 소용돌이", "단풍잎처럼 회전하며 가까운 적을 공격합니다.", 30f, 2.8f, 14f, 2.8f, 1.35f, 3.5f, 1, SkillTargetType.Area),
            new SkillSeed("skill.magpie_flash", "까치 섬광", "까치의 날갯짓처럼 멀리 뻗는 빠른 일격입니다.", 34f, 2.2f, 12f, 4.2f, 0.7f, 1.5f, 1),
            new SkillSeed("skill.moon_rhythm", "달빛 장단", "달빛의 장단으로 넓은 범위를 울립니다.", 46f, 4.5f, 22f, 3.5f, 1.8f, 4f, 1, SkillTargetType.Area),
            new SkillSeed("skill.spring_rain", "봄비 연타", "봄비처럼 가벼운 타격을 세 번 연속 내립니다.", 13f, 3.5f, 18f, 3.2f, 1.1f, 2f, 3, SkillTargetType.Area),
            new SkillSeed("skill.goblin_flame", "도깨비 불꽃", "장난스러운 푸른 불꽃을 전방으로 터뜨립니다.", 58f, 5.5f, 27f, 4.5f, 1.3f, 5f, 1),
            new SkillSeed("skill.hanriver_wave", "한강 물결", "큰 물결이 전방의 적들을 휩쓸어 갑니다.", 72f, 7f, 34f, 5.2f, 1.6f, 6f, 1, SkillTargetType.Area),
            new SkillSeed("skill.seoul_star", "서울의 별", "밤하늘의 별빛을 모아 강력하게 폭발시킵니다.", 105f, 10f, 48f, 5.8f, 2.1f, 8f, 1, SkillTargetType.Area)
        };

        [MenuItem("Tools/Han River RPG/Build or Refresh Demo %#b")]
        public static void BuildDemo()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                throw new OperationCanceledException("Demo rebuild was cancelled before replacing the active scene.");
            }

            MapContentPersistence.CaptureBeforeRebuild();
            EnsureFolders();
            AssetDatabase.Refresh();
            ImportPixelArt();

            Sprite defaultBackgroundSprite = AssetDatabase.LoadAssetAtPath<Sprite>(BackgroundPath);

            MapDefinition map = GetOrCreateAsset<MapDefinition>(MapAssetPath, out bool mapCreated);
            if (mapCreated)
            {
                if (defaultBackgroundSprite == null)
                {
                    throw new InvalidOperationException(
                        "The background sprite was not imported. Check Assets/Game/Art and run Reimport Pixel Art.");
                }

                SeedMap(map, defaultBackgroundSprite);
            }

            Sprite backgroundSprite = map.PreviewImage != null
                ? map.PreviewImage
                : defaultBackgroundSprite;
            if (backgroundSprite == null)
            {
                throw new InvalidOperationException(
                    "The map preview image and fallback background sprite are both missing.");
            }

            SkillDefinition[] skills = CreateSkillAssets();
            CharacterDefinition character = GetOrCreateAsset<CharacterDefinition>(CharacterAssetPath, out bool characterCreated);
            if (characterCreated)
            {
                SeedCharacter(character, map, skills);
            }
            ClearCharacterImage(character);

            Sprite enemySprite = CreateEnemySprite();
            Sprite platformSprite = CreatePlatformSprite();
            // Create the Tile after procedural sprite saves; AssetDatabase saves can
            // invalidate earlier UnityEngine.Object handles during a batch build.
            Tile pathTile = CreatePathTile(platformSprite);
            CreateDemoScene(
                map,
                character,
                skills,
                backgroundSprite,
                pathTile,
                enemySprite);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            RegisterDemoSceneInBuildSettings();

            Selection.activeObject = AssetDatabase.LoadAssetAtPath<SceneAsset>(DemoScenePath);
            Debug.Log("Han River RPG: playable pixel-art demo rebuilt at " + DemoScenePath);
        }

        /// <summary>Entry point used by automated verification.</summary>
        public static void BuildFromCommandLine()
        {
            BuildDemo();
        }

        [MenuItem("Tools/Han River RPG/Open Demo Scene")]
        private static void OpenDemoScene()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(DemoScenePath) == null)
            {
                BuildDemo();
                return;
            }

            EditorSceneManager.OpenScene(DemoScenePath, OpenSceneMode.Single);
        }

        [MenuItem("Tools/Han River RPG/Open Tile Palette")]
        private static void OpenTilePalette()
        {
            EditorApplication.ExecuteMenuItem("Window/2D/Tile Palette");
        }

        private static void EnsureFolders()
        {
            EnsureFolder("Assets/Game/Scenes");
            EnsureFolder("Assets/Game/Data/Maps");
            EnsureFolder("Assets/Game/Data/Characters");
            EnsureFolder("Assets/Game/Data/Skills");
            EnsureFolder("Assets/Game/Data/Tiles");
            EnsureFolder("Assets/Game/Art/Generated");
        }

        private static void EnsureFolder(string path)
        {
            string[] parts = path.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                {
                    AssetDatabase.CreateFolder(current, parts[i]);
                }

                current = next;
            }
        }

        private static void ImportPixelArt()
        {
            AssetDatabase.ImportAsset(BackgroundPath, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
        }

        private static T GetOrCreateAsset<T>(string path, out bool created) where T : ScriptableObject
        {
            T asset = AssetDatabase.LoadAssetAtPath<T>(path);
            created = asset == null;
            if (!created)
            {
                return asset;
            }

            asset = ScriptableObject.CreateInstance<T>();
            asset.name = System.IO.Path.GetFileNameWithoutExtension(path);
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        private static void SeedMap(MapDefinition map, Sprite backgroundSprite)
        {
            SerializedObject serialized = new SerializedObject(map);
            Set(serialized, "mapId", "map.seoul.spring_alley");
            Set(serialized, "displayName", "봄빛 골목");
            Set(serialized, "description", "한옥과 오래된 골목, 멀리 보이는 아파트가 함께 어우러진 봄날의 서울 마을입니다.");
            Set(serialized, "province", "서울특별시");
            Set(serialized, "district", "종로구 봄빛동");
            Set(serialized, "landmark", "한옥 골목과 돌담길");
            SetStringArray(serialized.FindProperty("themeTags"), "한국", "한옥", "골목", "봄", "도트");
            Set(serialized, "sceneName", "KoreanTownDemo");
            Set(serialized, "playableArea", new Rect(-8.1f, -3.1f, 16.2f, 7.3f));
            Set(serialized, "recommendedLevel", 1);
            Set(serialized, "previewImage", backgroundSprite);
            SetObjectArray(serialized.FindProperty("parallaxLayers"), backgroundSprite);
            Set(serialized, "skyColor", new Color(0.28f, 0.73f, 0.96f, 1f));
            Set(serialized, "defaultSpawnId", "default");

            SerializedProperty spawns = serialized.FindProperty("spawnPoints");
            spawns.arraySize = 1;
            SerializedProperty spawn = spawns.GetArrayElementAtIndex(0);
            spawn.FindPropertyRelative("spawnId").stringValue = "default";
            spawn.FindPropertyRelative("position").vector2Value = new Vector2(-5.8f, -0.98f);
            spawn.FindPropertyRelative("faceRight").boolValue = true;

            serialized.FindProperty("exits").arraySize = 0;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(map);
        }

        private static SkillDefinition[] CreateSkillAssets()
        {
            SkillDefinition[] skills = new SkillDefinition[SkillAssetPaths.Length];
            for (int i = 0; i < skills.Length; i++)
            {
                skills[i] = GetOrCreateAsset<SkillDefinition>(SkillAssetPaths[i], out bool created);
                if (created)
                {
                    SeedSkill(skills[i], SkillSeeds[i]);
                }
            }

            return skills;
        }

        private static void SeedSkill(SkillDefinition skill, SkillSeed seed)
        {
            SerializedObject serialized = new SerializedObject(skill);
            Set(serialized, "skillId", seed.Id);
            Set(serialized, "displayName", seed.DisplayName);
            Set(serialized, "description", seed.Description);
            serialized.FindProperty("category").enumValueIndex = (int)SkillCategory.Active;
            serialized.FindProperty("targetType").enumValueIndex = (int)seed.TargetType;
            Set(serialized, "maxLevel", 10);
            Set(serialized, "baseDamage", seed.Damage);
            Set(serialized, "damagePerLevel", Mathf.Max(1f, seed.Damage * 0.12f));
            Set(serialized, "hitCount", seed.HitCount);
            Set(serialized, "cooldownSeconds", seed.Cooldown);
            Set(serialized, "resourceCost", seed.ResourceCost);
            Set(serialized, "castTimeSeconds", 0f);
            Set(serialized, "range", seed.Range);
            Set(serialized, "areaRadius", seed.Radius);
            Set(serialized, "knockbackForce", seed.Knockback);
            Set(serialized, "animationTrigger", "Skill");
            Set(serialized, "effectOffset", new Vector2(0.25f, -0.45f));
            serialized.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(skill);
        }

        private static void SeedCharacter(
            CharacterDefinition character,
            MapDefinition map,
            SkillDefinition[] skills)
        {
            SerializedObject serialized = new SerializedObject(character);
            Set(serialized, "characterId", "character.bom");
            Set(serialized, "displayName", "봄이");
            Set(serialized, "description", "서울의 오래된 골목을 탐험하며 동네의 수수께끼를 해결하는 새내기 모험가입니다.");
            Set(serialized, "homeRegion", "서울특별시 종로구");
            Set(serialized, "roleName", "골목 모험가");
            Set(serialized, "portrait", (UnityEngine.Object)null);
            Set(serialized, "accentColor", new Color(0.96f, 0.42f, 0.23f, 1f));
            Set(serialized, "visualScale", Vector2.one);
            Set(serialized, "maxHealth", 180);
            Set(serialized, "maxResource", 120);
            Set(serialized, "attackPower", 14f);
            Set(serialized, "defense", 5f);
            Set(serialized, "moveSpeed", 6.3f);
            Set(serialized, "jumpForce", 11.5f);
            Set(serialized, "gravityScale", 3f);
            Set(serialized, "startingLevel", 1);
            Set(serialized, "startingMap", map);
            Set(serialized, "startingSpawnId", "default");
            SetObjectArray(serialized.FindProperty("startingSkills"), skills);
            serialized.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(character);
        }

        private static void ClearCharacterImage(CharacterDefinition character)
        {
            SerializedObject serialized = new SerializedObject(character);
            Set(serialized, "portrait", (UnityEngine.Object)null);
            serialized.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(character);
        }

        private static void CreateDemoScene(
            MapDefinition map,
            CharacterDefinition character,
            SkillDefinition[] skills,
            Sprite backgroundSprite,
            Tile pathTile,
            Sprite enemySprite)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            GameObject cameraObject = new GameObject("Main Camera");
            cameraObject.tag = "MainCamera";
            Camera sceneCamera = cameraObject.AddComponent<Camera>();
            sceneCamera.orthographic = true;
            sceneCamera.orthographicSize = 4.67f;
            sceneCamera.clearFlags = CameraClearFlags.SolidColor;
            sceneCamera.backgroundColor = map.SkyColor;
            sceneCamera.allowHDR = false;
            cameraObject.AddComponent<AudioListener>();
            cameraObject.transform.position = new Vector3(0f, 0f, -10f);

            GameObject environmentRoot = new GameObject(MapContentPersistence.EnvironmentRootName);
            GameObject backgroundObject = new GameObject(MapContentPersistence.BackgroundObjectName);
            backgroundObject.transform.SetParent(environmentRoot.transform);
            SpriteRenderer backgroundRenderer = backgroundObject.AddComponent<SpriteRenderer>();
            backgroundRenderer.sprite = backgroundSprite;
            backgroundRenderer.sortingOrder = -100;
            ScaleBackground(backgroundObject.transform, backgroundSprite, sceneCamera.orthographicSize);

            CreateBlockMap(environmentRoot.transform, pathTile);
            MapContentPersistence.RestoreGeneratedEditablesUnder(environmentRoot.transform, DemoScenePath);
            Transform restoredBackground = environmentRoot.transform.Find(MapContentPersistence.BackgroundObjectName);
            if (restoredBackground == null ||
                !restoredBackground.TryGetComponent(out backgroundRenderer))
            {
                throw new InvalidOperationException("The editable map background could not be restored.");
            }

            backgroundRenderer.sprite = backgroundSprite;
            backgroundRenderer.sortingOrder = -100;
            CreateWorldBoundary(environmentRoot.transform, "Left Boundary", -8.35f);
            CreateWorldBoundary(environmentRoot.transform, "Right Boundary", 8.35f);

            GameObject player = CreatePlayer(character, skills);
            CreateEnemy(environmentRoot.transform, enemySprite, player.transform, "Training Slime A", new Vector2(-0.9f, -2.55f), new Color32(87, 205, 154, 255), 60f, 0.65f);
            CreateEnemy(environmentRoot.transform, enemySprite, player.transform, "Training Slime B", new Vector2(2.45f, -2.55f), new Color32(108, 183, 232, 255), 85f, 0.85f);
            CreateEnemy(environmentRoot.transform, enemySprite, player.transform, "Training Slime C", new Vector2(6.0f, -2.55f), new Color32(226, 142, 191, 255), 120f, 1.0f);
            MapContentPersistence.RestoreUnder(environmentRoot.transform, DemoScenePath);

            CameraFollow2D follow = cameraObject.AddComponent<CameraFollow2D>();
            follow.Configure(player.transform, new Vector3(0f, 0.75f, -10f), 0.16f);
            Rect bounds = map.PlayableArea;
            float cameraHalfWidth = sceneCamera.orthographicSize * (16f / 9f);
            float minimumX = bounds.xMin + cameraHalfWidth;
            float maximumX = bounds.xMax - cameraHalfWidth;
            if (minimumX > maximumX)
            {
                minimumX = maximumX = bounds.center.x;
            }

            follow.ConfigureBounds(
                new Vector2(minimumX, -0.1f),
                new Vector2(maximumX, 0.55f));
            follow.SnapToTarget();

            GameObject systems = new GameObject("Game Systems");
            systems.AddComponent<InputBindingService>();
            RuntimeGameHud hud = systems.AddComponent<RuntimeGameHud>();
            PlayerCombat combat = player.GetComponent<PlayerCombat>();
            hud.RegisterDataSource(combat);

            MapRuntimeContext context = systems.AddComponent<MapRuntimeContext>();
            context.Configure(map, backgroundRenderer, sceneCamera, player.transform);

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene, DemoScenePath))
            {
                throw new InvalidOperationException("Could not save demo scene: " + DemoScenePath);
            }
        }

        private static GameObject CreatePlayer(
            CharacterDefinition character,
            SkillDefinition[] skills)
        {
            GameObject player = new GameObject("Player - Bomi");
            player.transform.position = new Vector3(-5.8f, -0.98f, 0f);

            SpriteRenderer renderer = player.AddComponent<SpriteRenderer>();
            // Character art is intentionally unassigned so a custom sprite can be added later.
            renderer.sprite = null;
            renderer.sortingOrder = 20;

            Rigidbody2D body = player.AddComponent<Rigidbody2D>();
            body.gravityScale = character.GravityScale;
            body.freezeRotation = true;
            body.interpolation = RigidbodyInterpolation2D.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;

            CapsuleCollider2D collider = player.AddComponent<CapsuleCollider2D>();
            collider.direction = CapsuleDirection2D.Vertical;
            collider.size = new Vector2(0.76f, 2.8f);
            collider.offset = new Vector2(0f, -0.175f);

            Damageable damageable = player.AddComponent<Damageable>();
            damageable.Configure(character);

            PlayerController2D movement = player.AddComponent<PlayerController2D>();
            movement.Configure(character, body, collider, renderer, null, ~0);

            GameObject attackOriginObject = new GameObject("Attack Origin");
            attackOriginObject.transform.SetParent(player.transform, false);
            attackOriginObject.transform.localPosition = new Vector3(0f, -0.48f, 0f);

            PlayerCombat combat = player.AddComponent<PlayerCombat>();
            combat.Configure(character, damageable, movement, attackOriginObject.transform, ~0, skills);
            combat.ConfigureBasicAttack(character.AttackPower, 1.65f, 0.33f, new Color(1f, 0.74f, 0.24f, 0.42f));

            return player;
        }

        private static void CreateBlockMap(Transform parent, TileBase pathTile)
        {
            if (pathTile == null)
            {
                throw new InvalidOperationException("The path Tile asset could not be loaded.");
            }

            GameObject gridObject = new GameObject(MapContentPersistence.BlockMapRootName);
            gridObject.transform.SetParent(parent);
            gridObject.transform.position = new Vector3(0f, -0.55f, 0f);
            Grid grid = gridObject.AddComponent<Grid>();
            grid.cellSize = Vector3.one;

            GameObject tilemapObject = new GameObject("Solid Path Blocks");
            tilemapObject.transform.SetParent(gridObject.transform, false);
            Tilemap tilemap = tilemapObject.AddComponent<Tilemap>();
            TilemapRenderer renderer = tilemapObject.AddComponent<TilemapRenderer>();
            renderer.sortingOrder = 10;
            tilemapObject.AddComponent<TilemapCollider2D>();

            // Main road: three block rows. Every visible collision surface is a tile.
            for (int x = -9; x <= 8; x++)
            {
                tilemap.SetTile(new Vector3Int(x, -3, 0), pathTile);
                tilemap.SetTile(new Vector3Int(x, -4, 0), pathTile);
                tilemap.SetTile(new Vector3Int(x, -5, 0), pathTile);
            }

            // Raised paths demonstrate that the map is assembled from editable blocks.
            for (int x = -5; x <= -3; x++)
            {
                tilemap.SetTile(new Vector3Int(x, -2, 0), pathTile);
            }

            for (int x = 2; x <= 5; x++)
            {
                tilemap.SetTile(new Vector3Int(x, -2, 0), pathTile);
            }

            for (int x = 3; x <= 5; x++)
            {
                tilemap.SetTile(new Vector3Int(x, -1, 0), pathTile);
            }

            for (int x = -1; x <= 1; x++)
            {
                tilemap.SetTile(new Vector3Int(x, 0, 0), pathTile);
            }

            tilemap.RefreshAllTiles();
            tilemap.CompressBounds();
            EditorUtility.SetDirty(tilemap);
            Debug.Log($"Han River RPG: placed {tilemap.GetUsedTilesCount()} path tile type(s) in bounds {tilemap.cellBounds}.");
        }

        private static void CreateWorldBoundary(Transform parent, string name, float x)
        {
            GameObject boundary = new GameObject(name);
            boundary.transform.SetParent(parent);
            boundary.transform.position = new Vector3(x, 0f, 0f);
            BoxCollider2D collider = boundary.AddComponent<BoxCollider2D>();
            collider.size = new Vector2(0.25f, 12f);
        }

        private static void CreateEnemy(
            Transform parent,
            Sprite sprite,
            Transform player,
            string name,
            Vector2 position,
            Color tint,
            float health,
            float speed)
        {
            GameObject enemy = new GameObject(name);
            enemy.transform.SetParent(parent);
            enemy.transform.position = position;

            SpriteRenderer renderer = enemy.AddComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            renderer.color = tint;
            renderer.sortingOrder = 18;

            Rigidbody2D body = enemy.AddComponent<Rigidbody2D>();
            body.gravityScale = 3f;
            body.freezeRotation = true;
            body.interpolation = RigidbodyInterpolation2D.Interpolate;

            CapsuleCollider2D collider = enemy.AddComponent<CapsuleCollider2D>();
            collider.direction = CapsuleDirection2D.Vertical;
            collider.size = new Vector2(1.05f, 0.9f);
            collider.offset = new Vector2(0f, 0.45f);

            Damageable damageable = enemy.AddComponent<Damageable>();
            damageable.Configure(health, false);

            DummyEnemy behaviour = enemy.AddComponent<DummyEnemy>();
            behaviour.Configure(damageable, body, renderer, player, speed, 5.4f, 8f);
        }

        private static void ScaleBackground(Transform target, Sprite sprite, float orthographicSize)
        {
            Vector2 size = sprite.bounds.size;
            float targetHeight = orthographicSize * 2f;
            float targetWidth = targetHeight * (16f / 9f);
            float scale = Mathf.Max(
                targetWidth / Mathf.Max(0.01f, size.x),
                targetHeight / Mathf.Max(0.01f, size.y));
            target.localScale = Vector3.one * scale;
            target.position = new Vector3(0f, 0f, 2f);
        }

        private static Sprite CreatePlatformSprite()
        {
            return CreatePixelSprite(
                PlatformSpritePath,
                "Pixel Platform",
                16,
                16,
                16f,
                new Vector2(0.5f, 0.5f),
                (x, y) =>
                {
                    if (y >= 13) return (x + y) % 4 == 0 ? new Color32(255, 225, 130, 255) : new Color32(235, 173, 74, 255);
                    if (y == 12) return new Color32(126, 78, 49, 255);
                    if ((x + y * 3) % 7 == 0) return new Color32(83, 55, 48, 255);
                    return y % 2 == 0 ? new Color32(151, 94, 58, 255) : new Color32(177, 112, 64, 255);
                });
        }

        private static Tile CreatePathTile(Sprite sprite)
        {
            Tile tile = AssetDatabase.LoadAssetAtPath<Tile>(PathTileAssetPath);
            if (tile == null)
            {
                tile = ScriptableObject.CreateInstance<Tile>();
                tile.name = "Korean Path Block";
                AssetDatabase.CreateAsset(tile, PathTileAssetPath);
            }

            tile.sprite = sprite;
            tile.color = Color.white;
            tile.colliderType = Tile.ColliderType.Grid;
            EditorUtility.SetDirty(tile);
            return tile;
        }

        private static Sprite CreateEnemySprite()
        {
            const int width = 32;
            const int height = 24;
            return CreatePixelSprite(
                EnemySpritePath,
                "Training Slime",
                width,
                height,
                16f,
                new Vector2(0.5f, 0f),
                (x, y) =>
                {
                    float nx = (x - 15.5f) / 13.5f;
                    float ny = (y - 9f) / 8.5f;
                    bool inside = y >= 1 && nx * nx + ny * ny <= 1f;
                    if (!inside) return new Color32(0, 0, 0, 0);

                    float innerX = (x - 15.5f) / 12.2f;
                    float innerY = (y - 9f) / 7.2f;
                    bool border = y <= 2 || innerX * innerX + innerY * innerY > 1f;
                    if (border) return new Color32(35, 60, 73, 255);
                    if ((x == 11 || x == 20) && y >= 10 && y <= 13) return new Color32(22, 37, 50, 255);
                    if (y == 7 && x >= 13 && x <= 18) return new Color32(39, 82, 84, 255);
                    if (x >= 8 && x <= 13 && y >= 14 && y <= 17) return new Color32(202, 255, 219, 255);
                    return y >= 12 ? new Color32(123, 231, 181, 255) : new Color32(76, 189, 151, 255);
                });
        }

        private static Sprite CreatePixelSprite(
            string path,
            string spriteName,
            int width,
            int height,
            float pixelsPerUnit,
            Vector2 pivot,
            Func<int, int, Color32> pixelFactory)
        {
            Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (texture == null)
            {
                texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
                {
                    name = spriteName + " Texture",
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp
                };
                AssetDatabase.CreateAsset(texture, path);
            }

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    texture.SetPixel(x, y, pixelFactory(x, y));
                }
            }

            texture.filterMode = FilterMode.Point;
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.Apply(false, false);
            EditorUtility.SetDirty(texture);

            Sprite sprite = null;
            UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath(path);
            for (int i = 0; i < assets.Length; i++)
            {
                if (assets[i] is Sprite found)
                {
                    sprite = found;
                    break;
                }
            }

            if (sprite == null)
            {
                sprite = Sprite.Create(texture, new Rect(0f, 0f, width, height), pivot, pixelsPerUnit, 0, SpriteMeshType.FullRect);
                sprite.name = spriteName;
                AssetDatabase.AddObjectToAsset(sprite, texture);
            }

            EditorUtility.SetDirty(sprite);
            AssetDatabase.SaveAssets();
            return sprite;
        }

        private static void RegisterDemoSceneInBuildSettings()
        {
            List<EditorBuildSettingsScene> scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            int existingIndex = scenes.FindIndex(scene => scene.path == DemoScenePath);
            if (existingIndex < 0)
            {
                scenes.Insert(0, new EditorBuildSettingsScene(DemoScenePath, true));
            }
            else
            {
                scenes[existingIndex] = new EditorBuildSettingsScene(DemoScenePath, true);
            }

            EditorBuildSettings.scenes = scenes.ToArray();
        }

        private static void Set(SerializedObject target, string propertyName, string value)
        {
            target.FindProperty(propertyName).stringValue = value;
        }

        private static void Set(SerializedObject target, string propertyName, int value)
        {
            target.FindProperty(propertyName).intValue = value;
        }

        private static void Set(SerializedObject target, string propertyName, float value)
        {
            target.FindProperty(propertyName).floatValue = value;
        }

        private static void Set(SerializedObject target, string propertyName, Vector2 value)
        {
            target.FindProperty(propertyName).vector2Value = value;
        }

        private static void Set(SerializedObject target, string propertyName, Rect value)
        {
            target.FindProperty(propertyName).rectValue = value;
        }

        private static void Set(SerializedObject target, string propertyName, Color value)
        {
            target.FindProperty(propertyName).colorValue = value;
        }

        private static void Set(SerializedObject target, string propertyName, UnityEngine.Object value)
        {
            target.FindProperty(propertyName).objectReferenceValue = value;
        }

        private static void SetStringArray(SerializedProperty property, params string[] values)
        {
            property.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++)
            {
                property.GetArrayElementAtIndex(i).stringValue = values[i];
            }
        }

        private static void SetObjectArray<T>(SerializedProperty property, params T[] values) where T : UnityEngine.Object
        {
            property.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++)
            {
                property.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            }
        }

        private readonly struct SkillSeed
        {
            public readonly string Id;
            public readonly string DisplayName;
            public readonly string Description;
            public readonly float Damage;
            public readonly float Cooldown;
            public readonly float ResourceCost;
            public readonly float Range;
            public readonly float Radius;
            public readonly float Knockback;
            public readonly int HitCount;
            public readonly SkillTargetType TargetType;

            public SkillSeed(
                string id,
                string displayName,
                string description,
                float damage,
                float cooldown,
                float resourceCost,
                float range,
                float radius,
                float knockback,
                int hitCount,
                SkillTargetType targetType = SkillTargetType.Forward)
            {
                Id = id;
                DisplayName = displayName;
                Description = description;
                Damage = damage;
                Cooldown = cooldown;
                ResourceCost = resourceCost;
                Range = range;
                Radius = radius;
                Knockback = knockback;
                HitCount = hitCount;
                TargetType = targetType;
            }
        }
    }
}
