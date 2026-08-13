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
    /// Keeps designer-authored map content in a layout owned by the scene asset GUID.
    /// Scene GUIDs survive moves and renames while keeping duplicated scenes independent.
    /// </summary>
    [InitializeOnLoad]
    internal static class MapContentPersistence
    {
        internal const string DemoScenePath = "Assets/Game/Scenes/KoreanTownDemo.unity";
        internal const string EnvironmentRootName = "Environment - Edit Map Here";
        internal const string UserObjectsRootName = "User Objects - Edit Here";
        internal const string BackgroundObjectName = "Pixel Korean Spring Town";
        internal const string BlockMapRootName = "Block Map - Paint Paths Here";

        // Kept as migration inputs for existing projects. New writes always use SceneLayouts.
        internal const string UserObjectsPrefabPath =
            "Assets/Game/Data/Maps/KoreanSpringTown_UserObjects.prefab";
        private const string BackgroundPrefabPath =
            "Assets/Game/Data/Maps/KoreanSpringTown_Background.prefab";
        private const string BlockMapPrefabPath =
            "Assets/Game/Data/Maps/KoreanSpringTown_BlockMap.prefab";

        private const string SceneLayoutsRoot = "Assets/Game/Data/Maps/SceneLayouts";
        private const string UserObjectsFileName = "UserObjects.prefab";
        private const string BackgroundFileName = "Background.prefab";
        private const string BlockMapFileName = "BlockMap.prefab";

        private static bool isSavingLayout;
        private static readonly HashSet<int> CapturedDuringSceneSaving = new HashSet<int>();

        static MapContentPersistence()
        {
            EditorSceneManager.sceneSaving -= HandleSceneSaving;
            EditorSceneManager.sceneSaving += HandleSceneSaving;
            EditorSceneManager.sceneSaved -= HandleSceneSaved;
            EditorSceneManager.sceneSaved += HandleSceneSaved;
        }

        internal static string GetUserObjectsPrefabPath(Scene scene)
        {
            return GetLayoutPrefabPath(scene, null, UserObjectsFileName);
        }

        internal static string GetBackgroundPrefabPath(Scene scene)
        {
            return GetLayoutPrefabPath(scene, null, BackgroundFileName);
        }

        internal static string GetBlockMapPrefabPath(Scene scene)
        {
            return GetLayoutPrefabPath(scene, null, BlockMapFileName);
        }

        internal static bool CanEditScene(Scene scene)
        {
            return TryResolveSceneIdentity(scene, null, out _, out _);
        }

        internal static string GetSceneLayoutFolder(Scene scene)
        {
            return TryResolveSceneIdentity(scene, null, out _, out string sceneGuid)
                ? $"{SceneLayoutsRoot}/{sceneGuid}"
                : string.Empty;
        }

        internal static void EnsureSceneLayoutMigrated(Scene scene)
        {
            TryPrepareLayout(scene, null, out _);
        }

        internal static string DescribeActiveSceneLayout()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (!TryResolveSceneIdentity(scene, null, out string scenePath, out string sceneGuid))
            {
                return "unsaved";
            }

            Transform userRoot = FindUserObjectsRoot(scene);
            return $"scene={scenePath} | guid={sceneGuid} | layout={SceneLayoutsRoot}/{sceneGuid} | " +
                   $"objects={(userRoot != null ? userRoot.childCount : -1)}";
        }

        internal static string GetLayoutPrefabPathForScenePath(string scenePath, string fileName)
        {
            if (!TryNormalizeProjectScenePath(scenePath, out string normalized))
            {
                return string.Empty;
            }

            string guid = AssetDatabase.AssetPathToGUID(normalized);
            return string.IsNullOrEmpty(guid) ? string.Empty : $"{SceneLayoutsRoot}/{guid}/{fileName}";
        }

        internal static string RunPerSceneIsolationSmokeTest()
        {
            Scene originalActive = SceneManager.GetActiveScene();
            UnityEngine.Object previousSelection = Selection.activeObject;
            string suffix = Guid.NewGuid().ToString("N");
            string sceneFolder = $"Assets/Game/Scenes/__MapLayoutSmoke_{suffix}";
            string scenePathA = sceneFolder + "/SameName.unity";
            string scenePathB = sceneFolder + "/Nested/SameName.unity";
            string guidA = string.Empty;
            string guidB = string.Empty;
            Scene sceneA = default;
            Scene sceneB = default;

            try
            {
                EnsureAssetFolder(sceneFolder);
                EnsureAssetFolder(sceneFolder + "/Nested");
                sceneA = CreateSmokeScene("Only In Scene A");
                if (!EditorSceneManager.SaveScene(sceneA, scenePathA))
                {
                    throw new InvalidOperationException("Could not save layout smoke scene A.");
                }

                sceneB = CreateSmokeScene("Only In Scene B");
                if (!EditorSceneManager.SaveScene(sceneB, scenePathB))
                {
                    throw new InvalidOperationException("Could not save layout smoke scene B.");
                }

                guidA = AssetDatabase.AssetPathToGUID(scenePathA);
                guidB = AssetDatabase.AssetPathToGUID(scenePathB);
                if (string.IsNullOrEmpty(guidA) || string.IsNullOrEmpty(guidB) || guidA == guidB)
                {
                    throw new InvalidOperationException("Two saved scenes did not receive independent GUIDs.");
                }

                GameObject layoutA = AssetDatabase.LoadAssetAtPath<GameObject>(
                    $"{SceneLayoutsRoot}/{guidA}/{UserObjectsFileName}");
                GameObject layoutB = AssetDatabase.LoadAssetAtPath<GameObject>(
                    $"{SceneLayoutsRoot}/{guidB}/{UserObjectsFileName}");
                if (layoutA == null || layoutB == null ||
                    layoutA.transform.Find("Only In Scene A") == null ||
                    layoutA.transform.Find("Only In Scene B") != null ||
                    layoutB.transform.Find("Only In Scene B") == null ||
                    layoutB.transform.Find("Only In Scene A") != null)
                {
                    throw new InvalidOperationException("Scene-specific user object layouts were mixed together.");
                }

                return $"Per-scene layouts isolated | same scene names | guidA={guidA} | guidB={guidB}";
            }
            finally
            {
                Selection.activeObject = previousSelection;
                if (originalActive.IsValid() && originalActive.isLoaded)
                {
                    SceneManager.SetActiveScene(originalActive);
                }

                if (sceneA.IsValid() && sceneA.isLoaded)
                {
                    EditorSceneManager.CloseScene(sceneA, true);
                }

                if (sceneB.IsValid() && sceneB.isLoaded)
                {
                    EditorSceneManager.CloseScene(sceneB, true);
                }

                AssetDatabase.DeleteAsset(sceneFolder);
                if (!string.IsNullOrEmpty(guidA))
                {
                    AssetDatabase.DeleteAsset($"{SceneLayoutsRoot}/{guidA}");
                }

                if (!string.IsNullOrEmpty(guidB))
                {
                    AssetDatabase.DeleteAsset($"{SceneLayoutsRoot}/{guidB}");
                }

                AssetDatabase.Refresh();
            }
        }

        private static Scene CreateSmokeScene(string uniqueChildName)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            GameObject environment = new GameObject(EnvironmentRootName);
            SceneManager.MoveGameObjectToScene(environment, scene);
            GameObject userRoot = new GameObject(UserObjectsRootName);
            userRoot.transform.SetParent(environment.transform, false);
            GameObject uniqueChild = new GameObject(uniqueChildName);
            uniqueChild.transform.SetParent(userRoot.transform, false);
            GameObject background = new GameObject(BackgroundObjectName);
            background.transform.SetParent(environment.transform, false);
            GameObject blockMap = new GameObject(BlockMapRootName);
            blockMap.transform.SetParent(environment.transform, false);
            blockMap.AddComponent<Grid>();
            GameObject tilemapObject = new GameObject("Solid Path Blocks");
            tilemapObject.transform.SetParent(blockMap.transform, false);
            tilemapObject.AddComponent<Tilemap>();
            tilemapObject.AddComponent<TilemapRenderer>();
            tilemapObject.AddComponent<TilemapCollider2D>();
            return scene;
        }

        internal static Transform FindEnvironmentRoot()
        {
            return FindEnvironmentRoot(SceneManager.GetActiveScene());
        }

        internal static Transform FindEnvironmentRoot(Scene scene)
        {
            return TryResolveSceneIdentity(scene, null, out _, out _)
                ? FindEnvironmentRootUnchecked(scene)
                : null;
        }

        // Retained for callers while the HUD is generalized beyond the original demo scene.
        internal static bool IsDemoSceneActive()
        {
            return TryResolveSceneIdentity(SceneManager.GetActiveScene(), null, out _, out _);
        }

        internal static Transform EnsureUserObjectsRoot(bool registerUndo)
        {
            return EnsureUserObjectsRoot(SceneManager.GetActiveScene(), registerUndo);
        }

        internal static Transform EnsureUserObjectsRoot(Scene scene, bool registerUndo)
        {
            if (!TryResolveSceneIdentity(scene, null, out _, out _))
            {
                Debug.LogWarning("Han River RPG: save the scene before creating persistent map objects.");
                return null;
            }

            Transform environmentRoot = FindEnvironmentRootUnchecked(scene);
            if (environmentRoot == null)
            {
                return null;
            }

            Transform existing = FindDirectChild(environmentRoot, UserObjectsRootName);
            if (existing != null)
            {
                return existing;
            }

            GameObject rootObject = new GameObject(UserObjectsRootName);
            rootObject.transform.SetParent(environmentRoot, false);
            if (registerUndo)
            {
                Undo.RegisterCreatedObjectUndo(rootObject, "Create user map objects root");
            }

            EditorSceneManager.MarkSceneDirty(scene);
            return rootObject.transform;
        }

        internal static Transform EnsureMapRoots(Scene scene, bool registerUndo)
        {
            if (!TryResolveSceneIdentity(scene, null, out _, out _))
            {
                Debug.LogWarning("Han River RPG: save the scene before initializing map editing.");
                return null;
            }

            Transform environmentRoot = FindEnvironmentRootUnchecked(scene);
            if (environmentRoot == null)
            {
                GameObject environmentObject = new GameObject(EnvironmentRootName);
                SceneManager.MoveGameObjectToScene(environmentObject, scene);
                if (registerUndo)
                {
                    Undo.RegisterCreatedObjectUndo(environmentObject, "Initialize scene map root");
                }

                environmentRoot = environmentObject.transform;
                EditorSceneManager.MarkSceneDirty(scene);
            }

            Transform userRoot = FindDirectChild(environmentRoot, UserObjectsRootName);
            if (userRoot == null)
            {
                GameObject userObject = new GameObject(UserObjectsRootName);
                userObject.transform.SetParent(environmentRoot, false);
                if (registerUndo)
                {
                    Undo.RegisterCreatedObjectUndo(userObject, "Initialize scene object layout");
                }

                userRoot = userObject.transform;
                EditorSceneManager.MarkSceneDirty(scene);
            }

            return userRoot;
        }

        internal static Transform FindUserObjectsRoot()
        {
            return FindUserObjectsRoot(SceneManager.GetActiveScene());
        }

        internal static Transform FindUserObjectsRoot(Scene scene)
        {
            Transform environmentRoot = FindEnvironmentRoot(scene);
            return environmentRoot == null
                ? null
                : FindDirectChild(environmentRoot, UserObjectsRootName);
        }

        /// <summary>
        /// Returns whether a block-map root has the minimum editable Tilemap structure. An empty
        /// Tilemap is valid: designers must be able to intentionally erase every cell without the
        /// persistence layer treating that edit as corruption.
        /// </summary>
        internal static bool IsBlockMapStructureValid(
            GameObject blockMapRoot,
            out string validationError)
        {
            validationError = string.Empty;
            if (blockMapRoot == null)
            {
                validationError = "the block-map root is missing";
                return false;
            }

            if (blockMapRoot.GetComponent<Grid>() == null)
            {
                validationError = "the block-map root has no Grid component";
                return false;
            }

            Tilemap[] tilemaps = blockMapRoot.GetComponentsInChildren<Tilemap>(true);
            if (tilemaps.Length == 0)
            {
                validationError = "the block-map root has no child Tilemap";
                return false;
            }

            for (int i = 0; i < tilemaps.Length; i++)
            {
                Tilemap tilemap = tilemaps[i];
                if (tilemap == null || tilemap.transform == blockMapRoot.transform)
                {
                    continue;
                }

                if (tilemap.GetComponent<TilemapRenderer>() != null &&
                    tilemap.GetComponent<TilemapCollider2D>() != null)
                {
                    return true;
                }
            }

            validationError =
                "no child Tilemap has both TilemapRenderer and TilemapCollider2D components";
            return false;
        }

        /// <summary>
        /// Restores only the active scene's block-map root. The replacement is instantiated and
        /// validated before the current root is touched, and the whole replacement is one Undo
        /// operation when <paramref name="registerUndo"/> is true.
        /// </summary>
        internal static bool TryRestoreActiveSceneBlockMap(
            bool registerUndo,
            out Transform restoredRoot)
        {
            Scene scene = SceneManager.GetActiveScene();
            Transform environmentRoot = FindEnvironmentRoot(scene);
            return TryRestoreBlockMapUnder(
                environmentRoot,
                null,
                registerUndo,
                out restoredRoot);
        }

        /// <summary>
        /// Restores only the block-map root below <paramref name="environmentRoot"/>. A damaged
        /// demo-scene GUID layout automatically falls back to the validated legacy block-map
        /// prefab; saving the repaired scene then refreshes its GUID-owned backup.
        /// </summary>
        internal static bool TryRestoreBlockMapUnder(
            Transform environmentRoot,
            bool registerUndo,
            out Transform restoredRoot)
        {
            return TryRestoreBlockMapUnder(
                environmentRoot,
                null,
                registerUndo,
                out restoredRoot);
        }

        internal static bool SaveUserObjectsPrefab()
        {
            return SaveUserObjectsPrefab(SceneManager.GetActiveScene(), null);
        }

        internal static bool SaveUserObjectsPrefab(Scene scene)
        {
            return SaveUserObjectsPrefab(scene, null);
        }

        internal static void CaptureBeforeRebuild()
        {
            Scene activeScene = SceneManager.GetActiveScene();
            if (!TryResolveSceneIdentity(activeScene, null, out _, out _) ||
                FindEnvironmentRootUnchecked(activeScene) == null)
            {
                return;
            }

            SaveUserObjectsPrefab(activeScene, null);
            SaveGeneratedEditablePrefabs(activeScene, null);
        }

        private static void HandleSceneSaving(Scene scene, string path)
        {
            if (isSavingLayout ||
                !TryResolveSceneIdentity(scene, path, out _, out _) ||
                FindEnvironmentRootUnchecked(scene) == null)
            {
                return;
            }

            isSavingLayout = true;
            try
            {
                // Use the scene supplied by the callback. In additive editing it need not be
                // the active scene and must never write the active scene's layout by accident.
                SaveUserObjectsPrefab(scene, path);
                SaveGeneratedEditablePrefabs(scene, path);
                // During a first Save As the path is not yet a registered asset and therefore
                // has no GUID. Let sceneSaved capture it after Unity creates the scene asset.
                if (TryNormalizeProjectScenePath(path, out string normalizedSavingPath) &&
                    !string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(normalizedSavingPath)))
                {
                    CapturedDuringSceneSaving.Add(scene.handle);
                }
            }
            finally
            {
                isSavingLayout = false;
            }
        }

        private static void HandleSceneSaved(Scene scene)
        {
            if (CapturedDuringSceneSaving.Remove(scene.handle))
            {
                return;
            }

            // A scene's GUID may not exist yet during the first sceneSaving callback. Capture
            // again after Save As so a newly saved or duplicated scene immediately owns a layout.
            if (isSavingLayout ||
                !TryResolveSceneIdentity(scene, null, out _, out _) ||
                FindEnvironmentRootUnchecked(scene) == null)
            {
                return;
            }

            isSavingLayout = true;
            try
            {
                SaveUserObjectsPrefab(scene, null);
                SaveGeneratedEditablePrefabs(scene, null);
            }
            finally
            {
                isSavingLayout = false;
            }
        }

        internal static Transform RestoreUnder(Transform environmentRoot)
        {
            return RestoreUnder(environmentRoot, null);
        }

        /// <summary>
        /// The explicit path is used only by DemoProjectBuilder while its replacement scene has
        /// not yet been saved. Normal editor calls intentionally reject unsaved scenes.
        /// </summary>
        internal static Transform RestoreUnder(Transform environmentRoot, string targetScenePath)
        {
            if (environmentRoot == null ||
                !TryPrepareLayout(
                    environmentRoot.gameObject.scene,
                    targetScenePath,
                    out string layoutFolder))
            {
                return null;
            }

            Transform existing = FindDirectChild(environmentRoot, UserObjectsRootName);
            string prefabPath = layoutFolder + "/" + UserObjectsFileName;
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab == null)
            {
                if (existing != null)
                {
                    return existing;
                }

                GameObject emptyRoot = new GameObject(UserObjectsRootName);
                emptyRoot.transform.SetParent(environmentRoot, false);
                EditorSceneManager.MarkSceneDirty(environmentRoot.gameObject.scene);
                return emptyRoot.transform;
            }

            Transform restored = InstantiateValidatedReplacement(
                environmentRoot,
                existing,
                prefab,
                UserObjectsRootName,
                prefabPath);
            if (restored != null)
            {
                EditorSceneManager.MarkSceneDirty(environmentRoot.gameObject.scene);
            }

            return restored;
        }

        internal static void RestoreGeneratedEditablesUnder(Transform environmentRoot)
        {
            RestoreGeneratedEditablesUnder(environmentRoot, null);
        }

        /// <summary>See <see cref="RestoreUnder(Transform,string)"/>.</summary>
        internal static void RestoreGeneratedEditablesUnder(
            Transform environmentRoot,
            string targetScenePath)
        {
            if (environmentRoot == null ||
                !TryPrepareLayout(
                    environmentRoot.gameObject.scene,
                    targetScenePath,
                    out string layoutFolder))
            {
                return;
            }

            RestoreSavedRoot(
                environmentRoot,
                BackgroundObjectName,
                layoutFolder + "/" + BackgroundFileName);
            TryRestoreBlockMapUnder(
                environmentRoot,
                targetScenePath,
                false,
                out _);
        }

        private static bool TryRestoreBlockMapUnder(
            Transform environmentRoot,
            string targetScenePath,
            bool registerUndo,
            out Transform restoredRoot)
        {
            restoredRoot = environmentRoot == null
                ? null
                : FindDirectChild(environmentRoot, BlockMapRootName);
            if (environmentRoot == null ||
                !TryPrepareLayout(
                    environmentRoot.gameObject.scene,
                    targetScenePath,
                    out string layoutFolder) ||
                !TryResolveSceneIdentity(
                    environmentRoot.gameObject.scene,
                    targetScenePath,
                    out string scenePath,
                    out _))
            {
                return false;
            }

            string sceneLayoutPath = layoutFolder + "/" + BlockMapFileName;
            if (!TryResolveBlockMapRestoreSource(
                    scenePath,
                    sceneLayoutPath,
                    out GameObject sourcePrefab,
                    out string sourcePath,
                    out bool usedLegacyFallback))
            {
                return false;
            }

            Transform replacement = InstantiateValidatedBlockMapReplacement(
                environmentRoot,
                restoredRoot,
                sourcePrefab,
                sourcePath,
                registerUndo);
            if (replacement == null)
            {
                return false;
            }

            restoredRoot = replacement;
            if (usedLegacyFallback)
            {
                Debug.LogWarning(
                    $"Han River RPG: the scene-owned block-map backup at '{sceneLayoutPath}' was invalid. " +
                    $"The scene root was safely restored from '{BlockMapPrefabPath}'. " +
                    "Save the scene to refresh its GUID-owned backup.");
            }

            return true;
        }

        private static bool TryResolveBlockMapRestoreSource(
            string scenePath,
            string sceneLayoutPath,
            out GameObject sourcePrefab,
            out string sourcePath,
            out bool usedLegacyFallback)
        {
            sourcePath = sceneLayoutPath;
            usedLegacyFallback = false;
            sourcePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(sceneLayoutPath);
            if (sourcePrefab != null &&
                IsBlockMapStructureValid(sourcePrefab, out _))
            {
                return true;
            }

            string sceneLayoutError = sourcePrefab == null
                ? "the scene-owned prefab is missing"
                : GetBlockMapValidationError(sourcePrefab);
            if (string.Equals(scenePath, DemoScenePath, StringComparison.OrdinalIgnoreCase))
            {
                GameObject legacyPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BlockMapPrefabPath);
                if (legacyPrefab != null &&
                    IsBlockMapStructureValid(legacyPrefab, out _))
                {
                    sourcePrefab = legacyPrefab;
                    sourcePath = BlockMapPrefabPath;
                    usedLegacyFallback = true;
                    return true;
                }

                string legacyError = legacyPrefab == null
                    ? "the legacy prefab is missing"
                    : GetBlockMapValidationError(legacyPrefab);
                Debug.LogError(
                    $"Han River RPG: no valid demo block-map restore source is available. " +
                    $"Scene layout: {sceneLayoutError}; legacy layout: {legacyError}.");
                sourcePrefab = null;
                sourcePath = string.Empty;
                return false;
            }

            Debug.LogWarning(
                $"Han River RPG: the block-map root was not restored from '{sceneLayoutPath}' because " +
                sceneLayoutError + ". The current scene root was kept unchanged.");
            sourcePrefab = null;
            sourcePath = string.Empty;
            return false;
        }

        private static string GetBlockMapValidationError(GameObject blockMapRoot)
        {
            return IsBlockMapStructureValid(blockMapRoot, out string validationError)
                ? string.Empty
                : validationError;
        }

        private static Transform InstantiateValidatedBlockMapReplacement(
            Transform parent,
            Transform existing,
            GameObject prefab,
            string prefabPath,
            bool registerUndo)
        {
            GameObject restored = null;
            int undoGroup = -1;
            bool undoRegistered = false;
            try
            {
                int siblingIndex = existing != null ? existing.GetSiblingIndex() : parent.childCount;
                Transform activeSelection = Selection.activeTransform;
                bool replaceSelection = existing != null &&
                                        activeSelection != null &&
                                        (activeSelection == existing || activeSelection.IsChildOf(existing));

                restored = PrefabUtility.InstantiatePrefab(
                    prefab,
                    parent.gameObject.scene) as GameObject;
                if (restored == null || restored.scene != parent.gameObject.scene)
                {
                    throw new InvalidOperationException("Prefab instantiation returned no scene object.");
                }

                restored.transform.SetParent(parent, false);
                restored.name = BlockMapRootName;
                if (PrefabUtility.IsPartOfPrefabInstance(restored))
                {
                    PrefabUtility.UnpackPrefabInstance(
                        restored,
                        PrefabUnpackMode.Completely,
                        InteractionMode.AutomatedAction);
                }

                if (restored.transform.parent != parent)
                {
                    throw new InvalidOperationException("Restored block-map root could not be parented correctly.");
                }

                if (!IsBlockMapStructureValid(restored, out string validationError))
                {
                    throw new InvalidOperationException(
                        "The instantiated block-map root failed validation: " + validationError + ".");
                }

                restored.transform.SetSiblingIndex(
                    Mathf.Clamp(siblingIndex, 0, parent.childCount - 1));
                if (registerUndo)
                {
                    Undo.IncrementCurrentGroup();
                    undoGroup = Undo.GetCurrentGroup();
                    Undo.SetCurrentGroupName("Restore map block layout");
                    Undo.RegisterCreatedObjectUndo(restored, "Restore map block layout");
                    undoRegistered = true;
                    if (existing != null)
                    {
                        Undo.DestroyObjectImmediate(existing.gameObject);
                    }

                    Undo.CollapseUndoOperations(undoGroup);
                }
                else if (existing != null)
                {
                    UnityEngine.Object.DestroyImmediate(existing.gameObject);
                }

                if (replaceSelection)
                {
                    Selection.activeGameObject = restored;
                }

                EditorSceneManager.MarkSceneDirty(parent.gameObject.scene);
                return restored.transform;
            }
            catch (Exception exception)
            {
                if (undoRegistered)
                {
                    Undo.RevertAllDownToGroup(undoGroup);
                }
                else if (restored != null)
                {
                    UnityEngine.Object.DestroyImmediate(restored);
                }

                Debug.LogError(
                    $"Han River RPG: could not restore the block-map root from {prefabPath}. " +
                    exception.Message);
                return null;
            }
        }

        private static bool SaveUserObjectsPrefab(Scene scene, string scenePathOverride)
        {
            if (!TryPrepareLayout(scene, scenePathOverride, out string layoutFolder))
            {
                Debug.LogWarning("Han River RPG: the scene must be saved before its layout can be persisted.");
                return false;
            }

            Transform environmentRoot = FindEnvironmentRootUnchecked(scene);
            Transform userObjectsRoot = environmentRoot == null
                ? null
                : FindDirectChild(environmentRoot, UserObjectsRootName);
            if (userObjectsRoot == null)
            {
                Debug.LogWarning(
                    "Han River RPG: the user object root is missing. The existing layout backup was kept unchanged.");
                return false;
            }

            string prefabPath = layoutFolder + "/" + UserObjectsFileName;
            GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(
                userObjectsRoot.gameObject,
                prefabPath,
                out bool success);
            if (!success || savedPrefab == null)
            {
                Debug.LogError("Han River RPG: could not save user map objects to " + prefabPath);
                return false;
            }

            AssetDatabase.SaveAssets();
            return true;
        }

        private static void SaveGeneratedEditablePrefabs(Scene scene, string scenePathOverride)
        {
            if (!TryPrepareLayout(scene, scenePathOverride, out string layoutFolder))
            {
                return;
            }

            Transform environmentRoot = FindEnvironmentRootUnchecked(scene);
            if (environmentRoot == null)
            {
                return;
            }

            SaveExistingRoot(
                environmentRoot,
                BackgroundObjectName,
                layoutFolder + "/" + BackgroundFileName);
            SaveBlockMapRoot(
                environmentRoot,
                layoutFolder + "/" + BlockMapFileName);
        }

        private static bool SaveBlockMapRoot(Transform environmentRoot, string prefabPath)
        {
            Transform blockMapRoot = FindDirectChild(environmentRoot, BlockMapRootName);
            if (blockMapRoot == null)
            {
                Debug.LogWarning(
                    $"Han River RPG: '{BlockMapRootName}' is missing. " +
                    "The previous block-map backup was kept unchanged.");
                return false;
            }

            if (!IsBlockMapStructureValid(blockMapRoot.gameObject, out string validationError))
            {
                Debug.LogWarning(
                    $"Han River RPG: '{BlockMapRootName}' was not saved because {validationError}. " +
                    "The previous block-map backup was kept unchanged.");
                return false;
            }

            return SaveExistingRoot(environmentRoot, BlockMapRootName, prefabPath);
        }

        private static bool SaveExistingRoot(Transform parent, string childName, string prefabPath)
        {
            Transform child = FindDirectChild(parent, childName);
            if (child == null)
            {
                Debug.LogWarning(
                    $"Han River RPG: '{childName}' is missing. The previous backup was kept unchanged.");
                return false;
            }

            GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(
                child.gameObject,
                prefabPath,
                out bool success);
            if (!success || savedPrefab == null)
            {
                Debug.LogError("Han River RPG: could not save editable map content to " + prefabPath);
                return false;
            }

            return true;
        }

        private static Transform RestoreSavedRoot(Transform parent, string childName, string prefabPath)
        {
            Transform existing = FindDirectChild(parent, childName);
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab == null)
            {
                return existing;
            }

            return InstantiateValidatedReplacement(parent, existing, prefab, childName, prefabPath);
        }

        private static Transform InstantiateValidatedReplacement(
            Transform parent,
            Transform existing,
            GameObject prefab,
            string childName,
            string prefabPath)
        {
            GameObject restored = null;
            try
            {
                // Instantiate and validate before deleting the scene copy. A corrupt or invalid
                // backup therefore cannot destroy the only remaining authored layout.
                restored = PrefabUtility.InstantiatePrefab(
                    prefab,
                    parent.gameObject.scene) as GameObject;
                if (restored == null || restored.scene != parent.gameObject.scene)
                {
                    throw new InvalidOperationException("Prefab instantiation returned no scene object.");
                }

                int siblingIndex = existing != null ? existing.GetSiblingIndex() : parent.childCount;
                restored.transform.SetParent(parent, false);
                restored.name = childName;
                if (PrefabUtility.IsPartOfPrefabInstance(restored))
                {
                    PrefabUtility.UnpackPrefabInstance(
                        restored,
                        PrefabUnpackMode.Completely,
                        InteractionMode.AutomatedAction);
                }

                if (restored.transform.parent != parent)
                {
                    throw new InvalidOperationException("Restored root could not be parented correctly.");
                }

                if (existing != null)
                {
                    UnityEngine.Object.DestroyImmediate(existing.gameObject);
                }

                restored.transform.SetSiblingIndex(Mathf.Clamp(siblingIndex, 0, parent.childCount - 1));
                return restored.transform;
            }
            catch (Exception exception)
            {
                if (restored != null)
                {
                    UnityEngine.Object.DestroyImmediate(restored);
                }

                Debug.LogError(
                    $"Han River RPG: could not restore editable map content from {prefabPath}. " +
                    exception.Message);
                return existing;
            }
        }

        private static string GetLayoutPrefabPath(
            Scene scene,
            string scenePathOverride,
            string fileName)
        {
            return TryResolveSceneIdentity(scene, scenePathOverride, out _, out string sceneGuid)
                ? $"{SceneLayoutsRoot}/{sceneGuid}/{fileName}"
                : string.Empty;
        }

        private static bool TryPrepareLayout(
            Scene scene,
            string scenePathOverride,
            out string layoutFolder)
        {
            layoutFolder = string.Empty;
            if (!TryResolveSceneIdentity(scene, scenePathOverride, out string scenePath, out string sceneGuid))
            {
                return false;
            }

            EnsureAssetFolder(SceneLayoutsRoot);
            layoutFolder = $"{SceneLayoutsRoot}/{sceneGuid}";
            EnsureAssetFolder(layoutFolder);
            MigrateLegacyDemoLayout(scenePath, layoutFolder);
            return true;
        }

        private static bool TryResolveSceneIdentity(
            Scene scene,
            string scenePathOverride,
            out string scenePath,
            out string sceneGuid)
        {
            string candidatePath = string.IsNullOrWhiteSpace(scenePathOverride)
                ? scene.path
                : scenePathOverride;
            scenePath = string.Empty;
            sceneGuid = string.Empty;
            // AssetDatabase APIs accept project-relative asset paths only. A layout window can
            // survive a project switch with an external Scene reference, so reject it before any
            // AssetDatabase call instead of letting Unity log an Invalid AssetDatabase path error.
            if (!scene.IsValid() || !scene.isLoaded ||
                !TryNormalizeProjectScenePath(candidatePath, out scenePath))
            {
                return false;
            }

            sceneGuid = AssetDatabase.AssetPathToGUID(scenePath);
            return !string.IsNullOrEmpty(sceneGuid);
        }

        private static bool TryNormalizeProjectScenePath(
            string candidatePath,
            out string normalizedPath)
        {
            normalizedPath = (candidatePath ?? string.Empty).Trim().Replace('\\', '/');
            const string assetsPrefix = "Assets/";
            if (!normalizedPath.StartsWith(assetsPrefix, StringComparison.OrdinalIgnoreCase) ||
                !normalizedPath.EndsWith(".unity", StringComparison.OrdinalIgnoreCase) ||
                normalizedPath.IndexOf(':') >= 0)
            {
                normalizedPath = string.Empty;
                return false;
            }

            string relativePath = normalizedPath.Substring(assetsPrefix.Length);
            string[] segments = relativePath.Split('/');
            if (segments.Length == 0)
            {
                normalizedPath = string.Empty;
                return false;
            }

            for (int i = 0; i < segments.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(segments[i]) ||
                    segments[i] == "." ||
                    segments[i] == "..")
                {
                    normalizedPath = string.Empty;
                    return false;
                }
            }

            normalizedPath = assetsPrefix + string.Join("/", segments);
            return true;
        }

        private static void MigrateLegacyDemoLayout(string scenePath, string layoutFolder)
        {
            if (!string.Equals(scenePath, DemoScenePath, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            CopyLegacyAssetIfDestinationMissing(
                UserObjectsPrefabPath,
                layoutFolder + "/" + UserObjectsFileName);
            CopyLegacyAssetIfDestinationMissing(
                BackgroundPrefabPath,
                layoutFolder + "/" + BackgroundFileName);
            CopyLegacyAssetIfDestinationMissing(
                BlockMapPrefabPath,
                layoutFolder + "/" + BlockMapFileName);
        }

        private static void CopyLegacyAssetIfDestinationMissing(string sourcePath, string destinationPath)
        {
            if (AssetDatabase.LoadMainAssetAtPath(destinationPath) != null ||
                AssetDatabase.LoadMainAssetAtPath(sourcePath) == null)
            {
                return;
            }

            if (!AssetDatabase.CopyAsset(sourcePath, destinationPath))
            {
                Debug.LogError(
                    $"Han River RPG: legacy layout migration failed from {sourcePath} to {destinationPath}.");
            }
        }

        private static void EnsureAssetFolder(string folderPath)
        {
            string normalized = folderPath.Replace('\\', '/').TrimEnd('/');
            if (AssetDatabase.IsValidFolder(normalized))
            {
                return;
            }

            int slashIndex = normalized.LastIndexOf('/');
            if (slashIndex <= 0)
            {
                throw new InvalidOperationException("Invalid asset folder path: " + folderPath);
            }

            string parent = normalized.Substring(0, slashIndex);
            string folderName = normalized.Substring(slashIndex + 1);
            EnsureAssetFolder(parent);
            string guid = AssetDatabase.CreateFolder(parent, folderName);
            if (string.IsNullOrEmpty(guid) && !AssetDatabase.IsValidFolder(normalized))
            {
                throw new InvalidOperationException("Could not create asset folder: " + normalized);
            }
        }

        private static Transform FindEnvironmentRootUnchecked(Scene scene)
        {
            if (!scene.IsValid() || !scene.isLoaded)
            {
                return null;
            }

            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                if (roots[i].name == EnvironmentRootName)
                {
                    return roots[i].transform;
                }
            }

            return null;
        }

        private static Transform FindDirectChild(Transform parent, string childName)
        {
            for (int i = 0; i < parent.childCount; i++)
            {
                Transform child = parent.GetChild(i);
                if (child.name == childName)
                {
                    return child;
                }
            }

            return null;
        }
    }
}
