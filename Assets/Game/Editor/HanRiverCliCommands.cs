using System;
using System.Collections.Generic;
using System.IO;
using Unity.Pipeline.Commands;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

namespace HanRiverRPG.Editor
{
    /// <summary>Project-specific commands exposed through the official Unity CLI.</summary>
    public static class HanRiverCliCommands
    {
        private const string DemoScenePath = "Assets/Game/Scenes/KoreanTownDemo.unity";
        private const string SkillFolderPath = "Assets/Game/Data/Skills";
        private const string MapAssetPath = "Assets/Game/Data/Maps/KoreanSpringTown.asset";
        private const string LegacyBlockMapPrefabPath =
            "Assets/Game/Data/Maps/KoreanSpringTown_BlockMap.prefab";
        private const string DefaultEnemyRootName = "Enemy Root";

        [CliCommand("hanriver_status", "Return the Han River RPG project status")]
        public static string Status()
        {
            bool sceneExists = AssetDatabase.LoadAssetAtPath<SceneAsset>(DemoScenePath) != null;
            int skillCount = AssetDatabase.FindAssets(
                "t:SkillDefinition",
                new[] { SkillFolderPath }).Length;

            return $"Han River RPG ready | Unity {Application.unityVersion} | " +
                   $"scene={(sceneExists ? "ready" : "missing")} | skills={skillCount}";
        }

        [CliCommand("hanriver_validate_demo", "Validate the demo scene, data, controls, map blocks, and background")]
        public static string ValidateDemo()
        {
            DemoProjectValidator.ValidateFromCommandLine();
            return "Han River RPG demo validation passed.";
        }

        [CliCommand("hanriver_rebuild_demo", "Rebuild the editable demo scene and validate the result")]
        public static string RebuildDemo()
        {
            DemoProjectBuilder.BuildDemo();
            DemoProjectValidator.ValidateFromCommandLine();
            return "Han River RPG demo rebuilt and validated.";
        }

        [CliCommand("hanriver_capture_preview", "Capture the demo camera to Logs/DemoPreview.png")]
        public static string CapturePreview()
        {
            DemoPreviewCapture.CaptureFromCommandLine();
            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            return Path.Combine(projectRoot, "Logs", "DemoPreview.png");
        }

        [CliCommand("hanriver_open_map_editor", "Open the docked map placement editor tab")]
        public static string OpenMapEditor()
        {
            HanRiverMapEditorWindow.OpenWindow();
            return "Han River RPG docked map placement editor opened.";
        }

        [CliCommand(
            "hanriver_prepare_backgrounds",
            "Prepare every editable background variant and safely restore the demo block map")]
        public static string PrepareBackgrounds()
        {
            Scene scene = FindLoadedScene(DemoScenePath);
            bool openedAdditively = !scene.IsValid() || !scene.isLoaded;
            if (openedAdditively)
            {
                scene = EditorSceneManager.OpenScene(DemoScenePath, OpenSceneMode.Additive);
            }

            if (!scene.IsValid() || !scene.isLoaded)
            {
                throw new InvalidOperationException(
                    $"The editable demo scene could not be opened: {DemoScenePath}");
            }

            // The user's current scene stays loaded. Making the demo active ensures all editor
            // tools opened below edit the prepared map, without closing or replacing other scenes.
            SceneManager.SetActiveScene(scene);

            Transform environment = MapContentPersistence.FindEnvironmentRoot(scene);
            if (environment == null)
            {
                throw new InvalidOperationException(
                    $"'{MapContentPersistence.EnvironmentRootName}' is missing from {DemoScenePath}.");
            }

            Transform blockMap = environment.Find(MapContentPersistence.BlockMapRootName);
            bool blockMapWasValid = MapContentPersistence.IsBlockMapStructureValid(
                blockMap != null ? blockMap.gameObject : null,
                out string blockMapError);
            bool blockMapRestored = false;
            if (!blockMapWasValid)
            {
                blockMapRestored = MapContentPersistence.TryRestoreBlockMapUnder(
                    environment,
                    false,
                    out blockMap);
                if (!blockMapRestored ||
                    blockMap == null ||
                    !MapContentPersistence.IsBlockMapStructureValid(blockMap.gameObject, out blockMapError))
                {
                    throw new InvalidOperationException(
                        $"The editable block map could not be restored: {blockMapError}");
                }
            }

            Transform background = environment.Find(MapContentPersistence.BackgroundObjectName);
            SpriteRenderer stableRenderer = background != null
                ? background.GetComponent<SpriteRenderer>()
                : null;
            if (stableRenderer == null)
            {
                throw new InvalidOperationException(
                    $"'{MapContentPersistence.BackgroundObjectName}' has no SpriteRenderer.");
            }

            Camera sceneCamera = FindSceneComponent<Camera>(scene);
            List<MapBackgroundVariantEditorService.AssetSet> expectedSets =
                MapBackgroundVariantEditorService.ScanAssetSets();
            int expectedCount = 0;
            for (int i = 0; i < expectedSets.Count; i++)
            {
                if (expectedSets[i].IsComplete)
                {
                    expectedCount++;
                }
            }

            List<MapBackgroundVariant2D> variants =
                MapBackgroundVariantEditorService.EnsureAllVariants(
                    stableRenderer,
                    sceneCamera,
                    false);
            MapBackgroundVariant2D activeVariant =
                MapBackgroundVariantEditorService.FindActiveVariant(stableRenderer);
            if (variants.Count != expectedCount || activeVariant == null)
            {
                throw new InvalidOperationException(
                    $"Background preparation was incomplete: prepared={variants.Count}, " +
                    $"expected={expectedCount}, active={(activeVariant != null ? activeVariant.Key : "none")}.");
            }

            SynchronizeMapDefinition(stableRenderer, activeVariant);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene))
            {
                throw new InvalidOperationException($"The prepared scene could not be saved: {DemoScenePath}");
            }

            AssetDatabase.SaveAssets();
            HanRiverMapEditorWindow.OpenWindow();

            string blockMapResult = blockMapRestored
                ? "restored"
                : "already valid";
            string loadResult = openedAdditively
                ? "opened additively"
                : "already loaded";
            return $"Map backgrounds ready | scene={loadResult} | variants={variants.Count} | " +
                   $"active={activeVariant.DisplayName} | block map={blockMapResult}";
        }

        [CliCommand(
            "hanriver_clear_default_encounters",
            "Clear the demo's starter path tiles and default enemies while preserving editable roots")]
        public static string ClearDefaultEncounters()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                throw new InvalidOperationException(
                    "Default map content cannot be cleared while the Editor is entering or running Play Mode.");
            }

            Scene scene = FindLoadedScene(DemoScenePath);
            bool openedAdditively = !scene.IsValid() || !scene.isLoaded;
            if (openedAdditively)
            {
                scene = EditorSceneManager.OpenScene(DemoScenePath, OpenSceneMode.Additive);
            }

            if (!scene.IsValid() || !scene.isLoaded)
            {
                throw new InvalidOperationException(
                    $"The editable demo scene could not be opened: {DemoScenePath}");
            }

            // Keep every scene the designer already has open. The demo becomes active so the
            // scene-saving persistence callback writes this scene's GUID-owned layout only.
            SceneManager.SetActiveScene(scene);

            Transform environment = MapContentPersistence.FindEnvironmentRoot(scene);
            if (environment == null)
            {
                throw new InvalidOperationException(
                    $"'{MapContentPersistence.EnvironmentRootName}' is missing from {DemoScenePath}.");
            }

            Transform blockMap = environment.Find(MapContentPersistence.BlockMapRootName);
            if (blockMap == null ||
                !MapContentPersistence.IsBlockMapStructureValid(blockMap.gameObject, out _))
            {
                string restoreError = "the restored block-map root is missing";
                if (!MapContentPersistence.TryRestoreBlockMapUnder(environment, false, out blockMap) ||
                    blockMap == null ||
                    !MapContentPersistence.IsBlockMapStructureValid(
                        blockMap.gameObject,
                        out restoreError))
                {
                    throw new InvalidOperationException(
                        $"The editable block-map structure could not be restored: {restoreError}");
                }
            }

            int clearedSceneTiles = ClearAllTiles(blockMap.gameObject);
            int removedEnemies = RemoveDefaultEnemies(scene, environment);
            int clearedLegacyTiles = ClearLegacyBlockMapPrefab();

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene))
            {
                throw new InvalidOperationException(
                    $"The cleared demo scene could not be saved: {DemoScenePath}");
            }

            // Saving invokes MapContentPersistence and replaces the scene-GUID BlockMap backup
            // with this valid, intentionally empty Tilemap. Verify that no stale path can return.
            AssetDatabase.SaveAssets();
            string sceneBlockMapPrefabPath = MapContentPersistence.GetBlockMapPrefabPath(scene);
            GameObject sceneBlockMapPrefab =
                AssetDatabase.LoadAssetAtPath<GameObject>(sceneBlockMapPrefabPath);
            string backupError = "the scene-owned block-map prefab is missing";
            if (sceneBlockMapPrefab == null ||
                !MapContentPersistence.IsBlockMapStructureValid(
                    sceneBlockMapPrefab,
                    out backupError))
            {
                throw new InvalidOperationException(
                    $"The scene-owned empty block-map backup is invalid: {backupError}");
            }

            if (CountTiles(sceneBlockMapPrefab) != 0)
            {
                throw new InvalidOperationException(
                    $"The scene-owned block-map backup still contains tiles: {sceneBlockMapPrefabPath}");
            }

            HanRiverMapEditorWindow.OpenWindow();
            return $"Default map content cleared | scene={(openedAdditively ? "opened additively" : "already loaded")} | " +
                   $"scene tiles={clearedSceneTiles} | legacy tiles={clearedLegacyTiles} | " +
                   $"enemies={removedEnemies} | backgrounds and user objects preserved";
        }

        [CliCommand("hanriver_validate_map_editor", "Prepare and validate the map placement HUD scene data")]
        public static string ValidateMapEditor()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (scene.path.Replace('\\', '/') != DemoScenePath)
            {
                if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                {
                    throw new System.OperationCanceledException(
                        "Map HUD validation was cancelled before changing scenes.");
                }

                scene = EditorSceneManager.OpenScene(DemoScenePath, OpenSceneMode.Single);
            }
            MapDefinition map = AssetDatabase.LoadAssetAtPath<MapDefinition>(
                "Assets/Game/Data/Maps/KoreanSpringTown.asset");
            GameObject backgroundObject = GameObject.Find("Pixel Korean Spring Town");
            SpriteRenderer renderer = backgroundObject != null
                ? backgroundObject.GetComponent<SpriteRenderer>()
                : null;

            if (map == null || renderer == null || renderer.sprite != map.PreviewImage)
            {
                throw new System.InvalidOperationException(
                    "The map HUD background is not synchronized with MapDefinition.PreviewImage.");
            }

            Transform userObjectsRoot = MapContentPersistence.EnsureUserObjectsRoot(false);
            if (userObjectsRoot == null || !MapContentPersistence.SaveUserObjectsPrefab())
            {
                throw new System.InvalidOperationException("The user object layout could not be prepared.");
            }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            string placementResult = HanRiverMapEditorWindow.RunPlacementSmokeTest();
            EditorSceneManager.SaveScene(scene);
            return $"Map placement HUD ready | user objects={userObjectsRoot.childCount} | {placementResult}";
        }

        private static Scene FindLoadedScene(string scenePath)
        {
            string normalizedPath = scenePath.Replace('\\', '/');
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene candidate = SceneManager.GetSceneAt(i);
                if (candidate.IsValid() &&
                    candidate.isLoaded &&
                    string.Equals(
                        candidate.path.Replace('\\', '/'),
                        normalizedPath,
                        StringComparison.OrdinalIgnoreCase))
                {
                    return candidate;
                }
            }

            return default;
        }

        private static T FindSceneComponent<T>(Scene scene) where T : Component
        {
            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                T component = roots[i].GetComponentInChildren<T>(true);
                if (component != null)
                {
                    return component;
                }
            }

            return null;
        }

        private static int ClearAllTiles(GameObject blockMapRoot)
        {
            if (!MapContentPersistence.IsBlockMapStructureValid(
                    blockMapRoot,
                    out string validationError))
            {
                throw new InvalidOperationException(
                    $"The block-map cannot be cleared safely because {validationError}.");
            }

            Tilemap[] tilemaps = blockMapRoot.GetComponentsInChildren<Tilemap>(true);
            int clearedTileCount = 0;
            for (int i = 0; i < tilemaps.Length; i++)
            {
                Tilemap tilemap = tilemaps[i];
                if (tilemap == null)
                {
                    continue;
                }

                clearedTileCount += CountTiles(tilemap);
                tilemap.ClearAllTiles();
                tilemap.CompressBounds();
                tilemap.RefreshAllTiles();
                EditorUtility.SetDirty(tilemap);
            }

            EditorUtility.SetDirty(blockMapRoot);
            return clearedTileCount;
        }

        private static int ClearLegacyBlockMapPrefab()
        {
            GameObject legacyAsset =
                AssetDatabase.LoadAssetAtPath<GameObject>(LegacyBlockMapPrefabPath);
            if (legacyAsset == null)
            {
                // A missing migration-only asset cannot resurrect starter tiles.
                return 0;
            }

            GameObject prefabContents = PrefabUtility.LoadPrefabContents(LegacyBlockMapPrefabPath);
            try
            {
                if (!MapContentPersistence.IsBlockMapStructureValid(
                        prefabContents,
                        out string validationError))
                {
                    throw new InvalidOperationException(
                        $"The legacy block-map prefab cannot be cleared safely because {validationError}.");
                }

                int clearedTileCount = ClearAllTiles(prefabContents);
                GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(
                    prefabContents,
                    LegacyBlockMapPrefabPath,
                    out bool success);
                if (!success || savedPrefab == null)
                {
                    throw new InvalidOperationException(
                        $"The empty legacy block-map prefab could not be saved: {LegacyBlockMapPrefabPath}");
                }

                return clearedTileCount;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(prefabContents);
            }
        }

        private static int CountTiles(GameObject blockMapRoot)
        {
            int count = 0;
            Tilemap[] tilemaps = blockMapRoot.GetComponentsInChildren<Tilemap>(true);
            for (int i = 0; i < tilemaps.Length; i++)
            {
                if (tilemaps[i] != null)
                {
                    count += CountTiles(tilemaps[i]);
                }
            }

            return count;
        }

        private static int CountTiles(Tilemap tilemap)
        {
            TileBase[] tiles = tilemap.GetTilesBlock(tilemap.cellBounds);
            int count = 0;
            for (int i = 0; i < tiles.Length; i++)
            {
                if (tiles[i] != null)
                {
                    count++;
                }
            }

            return count;
        }

        private static int RemoveDefaultEnemies(Scene scene, Transform environment)
        {
            Transform userObjects = environment.Find(MapContentPersistence.UserObjectsRootName);
            var targets = new HashSet<GameObject>();
            GameObject[] sceneRoots = scene.GetRootGameObjects();

            for (int rootIndex = 0; rootIndex < sceneRoots.Length; rootIndex++)
            {
                GameObject sceneRoot = sceneRoots[rootIndex];
                DummyEnemy[] dummyEnemies = sceneRoot.GetComponentsInChildren<DummyEnemy>(true);
                for (int enemyIndex = 0; enemyIndex < dummyEnemies.Length; enemyIndex++)
                {
                    DummyEnemy enemy = dummyEnemies[enemyIndex];
                    if (enemy == null || IsProtectedContent(enemy.transform, userObjects))
                    {
                        continue;
                    }

                    Transform target = FindNamedEnemyRoot(enemy.transform, environment, userObjects);
                    AddSafeEnemyTarget(target != null ? target.gameObject : enemy.gameObject, userObjects, targets);
                }

                Transform[] transforms = sceneRoot.GetComponentsInChildren<Transform>(true);
                for (int transformIndex = 0; transformIndex < transforms.Length; transformIndex++)
                {
                    Transform candidate = transforms[transformIndex];
                    if (candidate != null &&
                        string.Equals(
                            candidate.name,
                            DefaultEnemyRootName,
                            StringComparison.OrdinalIgnoreCase))
                    {
                        AddSafeEnemyTarget(candidate.gameObject, userObjects, targets);
                    }
                }
            }

            // If both an Enemy Root and one of its DummyEnemy children were discovered, delete
            // only the named root. Counting/removing nested targets twice can leave invalid refs.
            targets.RemoveWhere(candidate =>
            {
                if (candidate == null)
                {
                    return true;
                }

                Transform ancestor = candidate.transform.parent;
                while (ancestor != null)
                {
                    if (targets.Contains(ancestor.gameObject))
                    {
                        return true;
                    }

                    ancestor = ancestor.parent;
                }

                return false;
            });

            int removedCount = targets.Count;
            foreach (GameObject target in targets)
            {
                if (target != null)
                {
                    UnityEngine.Object.DestroyImmediate(target);
                }
            }

            return removedCount;
        }

        private static Transform FindNamedEnemyRoot(
            Transform start,
            Transform environment,
            Transform userObjects)
        {
            Transform current = start;
            while (current != null && current != environment && current != userObjects)
            {
                if (string.Equals(
                        current.name,
                        DefaultEnemyRootName,
                        StringComparison.OrdinalIgnoreCase))
                {
                    return current;
                }

                current = current.parent;
            }

            return null;
        }

        private static void AddSafeEnemyTarget(
            GameObject candidate,
            Transform userObjects,
            HashSet<GameObject> targets)
        {
            if (candidate == null ||
                IsProtectedContent(candidate.transform, userObjects) ||
                candidate.GetComponentInChildren<PlayerController2D>(true) != null)
            {
                return;
            }

            targets.Add(candidate);
        }

        private static bool IsProtectedContent(Transform candidate, Transform userObjects)
        {
            return candidate == null ||
                   (userObjects != null &&
                    (candidate == userObjects || candidate.IsChildOf(userObjects)));
        }

        private static void SynchronizeMapDefinition(
            SpriteRenderer stableRenderer,
            MapBackgroundVariant2D activeVariant)
        {
            if (activeVariant.Far == null || activeVariant.Far.sprite == null)
            {
                throw new InvalidOperationException(
                    $"The active background '{activeVariant.DisplayName}' has no far/background sprite.");
            }

            Sprite far = activeVariant.Far.sprite;
            stableRenderer.sprite = far;
            stableRenderer.enabled = false;
            stableRenderer.sortingOrder = -100;
            EditorUtility.SetDirty(stableRenderer);

            MapDefinition map = AssetDatabase.LoadAssetAtPath<MapDefinition>(MapAssetPath);
            if (map == null)
            {
                throw new InvalidOperationException($"The demo MapDefinition is missing: {MapAssetPath}");
            }

            var layers = new List<Sprite> { far };
            if (!activeVariant.IsSingleLayer)
            {
                if (activeVariant.Mid == null || activeVariant.Near == null)
                {
                    throw new InvalidOperationException(
                        $"The active parallax background '{activeVariant.DisplayName}' is incomplete.");
                }

                layers.Add(activeVariant.Mid.sprite);
                layers.Add(activeVariant.Near.sprite);
            }

            SerializedObject serializedMap = new SerializedObject(map);
            serializedMap.FindProperty("previewImage").objectReferenceValue = far;
            SerializedProperty serializedLayers = serializedMap.FindProperty("parallaxLayers");
            serializedLayers.arraySize = layers.Count;
            for (int i = 0; i < layers.Count; i++)
            {
                serializedLayers.GetArrayElementAtIndex(i).objectReferenceValue = layers[i];
            }

            serializedMap.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(map);
        }
    }
}
