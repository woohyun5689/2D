using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace HanRiverRPG.Editor
{
    /// <summary>
    /// Shared state and Scene-view interaction for direct map editing. The Scene is the source
    /// of truth while editing; scene-specific layout prefabs are updated only when the Scene is
    /// explicitly saved through Unity.
    /// </summary>
    [InitializeOnLoad]
    internal static class HanRiverScenePlacementController
    {
        internal sealed class PaletteItem
        {
            internal Sprite Sprite;
            internal string DisplayName;
            internal string ThemeName;
            internal bool IsBlock;
            internal string SearchText;
            internal string AssetPath;
        }

        private const string MapObjectsRoot = "Assets/Game/Art/MapObjects";
        private const string MapTilesRoot = "Assets/Game/Art/Tiles";
        private const string ThemePropsRoot = "Assets/Game/Art/MapObjects/Themes/";
        private const string ThemeBlocksRoot = "Assets/Game/Art/Tiles/Themes/";
        private const string BackgroundObjectName = "Pixel Korean Spring Town";
        private const string ParallaxFarObjectName = "Parallax Far";
        private const float PlacementPlaneZ = 0f;

        private static readonly List<PaletteItem> PaletteItems = new List<PaletteItem>();
        private static PaletteItem selectedItem;
        private static bool placementActive;
        private static SceneView placementOwner;
        private static Grid activeGrid;

        internal static event Action StateChanged;

        internal static IReadOnlyList<PaletteItem> Items => PaletteItems;
        internal static PaletteItem SelectedItem => selectedItem;
        internal static bool PlacementActive => placementActive;
        internal static bool IsPlacementOwner(SceneView sceneView) =>
            placementActive && placementOwner == sceneView;
        internal static bool CanEditActiveScene =>
            !EditorApplication.isPlayingOrWillChangePlaymode &&
            MapContentPersistence.CanEditScene(SceneManager.GetActiveScene());

        internal static string SceneLabel
        {
            get
            {
                Scene scene = SceneManager.GetActiveScene();
                if (!scene.IsValid())
                {
                    return "열린 씬 없음";
                }

                string dirty = scene.isDirty ? " • 저장 안 됨" : string.Empty;
                return string.IsNullOrEmpty(scene.path)
                    ? scene.name + " • 먼저 저장 필요"
                    : scene.name + dirty;
            }
        }

        internal static string LayoutLabel
        {
            get
            {
                Scene scene = SceneManager.GetActiveScene();
                string folder = MapContentPersistence.GetSceneLayoutFolder(scene);
                return string.IsNullOrEmpty(folder)
                    ? "씬을 먼저 저장하면 전용 배치가 생성됩니다."
                    : "씬 전용 배치 • " + Path.GetFileName(folder);
            }
        }

        internal static string AppliedTheme => ResolveAppliedTheme(SceneManager.GetActiveScene());

        static HanRiverScenePlacementController()
        {
            SceneView.duringSceneGui -= OnSceneGui;
            SceneView.duringSceneGui += OnSceneGui;
            EditorSceneManager.activeSceneChangedInEditMode -= OnActiveSceneChanged;
            EditorSceneManager.activeSceneChangedInEditMode += OnActiveSceneChanged;
            EditorSceneManager.sceneOpened -= OnSceneOpened;
            EditorSceneManager.sceneOpened += OnSceneOpened;
            EditorSceneManager.sceneSaved -= OnSceneSaved;
            EditorSceneManager.sceneSaved += OnSceneSaved;
            Selection.selectionChanged -= NotifyStateChanged;
            Selection.selectionChanged += NotifyStateChanged;
            Undo.undoRedoPerformed -= OnUndoRedo;
            Undo.undoRedoPerformed += OnUndoRedo;
            EditorApplication.projectChanged -= OnProjectChanged;
            EditorApplication.projectChanged += OnProjectChanged;
            EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
            RefreshCatalog();
        }

        internal static void RefreshCatalog()
        {
            PaletteItems.Clear();
            var uniquePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string[] textureGuids = AssetDatabase.FindAssets(
                "t:Texture2D",
                new[] { MapObjectsRoot, MapTilesRoot });

            for (int guidIndex = 0; guidIndex < textureGuids.Length; guidIndex++)
            {
                string path = AssetDatabase.GUIDToAssetPath(textureGuids[guidIndex]).Replace('\\', '/');
                if (!path.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ||
                    !uniquePaths.Add(path))
                {
                    continue;
                }

                bool isBlock = path.StartsWith(MapTilesRoot + "/", StringComparison.OrdinalIgnoreCase);
                string themeName = ResolveThemeName(path);
                UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath(path);
                for (int assetIndex = 0; assetIndex < assets.Length; assetIndex++)
                {
                    if (!(assets[assetIndex] is Sprite sprite))
                    {
                        continue;
                    }

                    string displayName = Humanize(sprite.name);
                    string kind = isBlock ? "블록 길 지형 blocks" : "설치물 소품 props";
                    PaletteItems.Add(new PaletteItem
                    {
                        Sprite = sprite,
                        DisplayName = displayName,
                        ThemeName = themeName,
                        IsBlock = isBlock,
                        AssetPath = path,
                        SearchText = (displayName + " " + themeName + " " + kind + " " + path)
                            .ToLowerInvariant()
                    });
                }
            }

            PaletteItems.Sort((left, right) =>
            {
                int themeComparison = string.Compare(
                    left.ThemeName,
                    right.ThemeName,
                    StringComparison.CurrentCultureIgnoreCase);
                if (themeComparison != 0)
                {
                    return themeComparison;
                }

                int kindComparison = left.IsBlock.CompareTo(right.IsBlock);
                return kindComparison != 0
                    ? kindComparison
                    : string.Compare(left.DisplayName, right.DisplayName, StringComparison.CurrentCultureIgnoreCase);
            });

            if (selectedItem != null && !PaletteItems.Exists(item => item.Sprite == selectedItem.Sprite))
            {
                selectedItem = null;
                placementActive = false;
                placementOwner = null;
            }

            NotifyStateChanged();
        }

        internal static void Select(PaletteItem item)
        {
            selectedItem = item;
            placementActive = false;
            placementOwner = null;
            NotifyStateChanged();
            SceneView.RepaintAll();
        }

        internal static void SetPlacementActive(bool active)
        {
            SetPlacementActive(active, SceneView.lastActiveSceneView);
        }

        internal static void SetPlacementActive(bool active, SceneView owner)
        {
            bool next = active &&
                        CanEditActiveScene &&
                        selectedItem != null &&
                        selectedItem.Sprite != null &&
                        owner != null;
            if (placementActive == next && (!next || placementOwner == owner))
            {
                return;
            }

            placementActive = next;
            placementOwner = next ? owner : null;
            NotifyStateChanged();
            SceneView.RepaintAll();
        }

        internal static void PrepareSceneView()
        {
            SceneView sceneView = SceneView.lastActiveSceneView ?? EditorWindow.GetWindow<SceneView>();
            sceneView.in2DMode = true;
            FrameMap();
            sceneView.Focus();
        }

        internal static void FrameMap()
        {
            SceneView sceneView = SceneView.lastActiveSceneView ?? EditorWindow.GetWindow<SceneView>();
            Transform environment = MapContentPersistence.FindEnvironmentRoot(SceneManager.GetActiveScene());
            if (environment == null)
            {
                sceneView.LookAt(Vector3.zero, Quaternion.identity, 10f, true, false);
                sceneView.Repaint();
                return;
            }

            Renderer[] renderers = environment.GetComponentsInChildren<Renderer>(true);
            Bounds bounds = default;
            bool hasBounds = false;
            for (int i = 0; i < renderers.Length; i++)
            {
                if (!renderers[i].enabled)
                {
                    continue;
                }

                if (!hasBounds)
                {
                    bounds = renderers[i].bounds;
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(renderers[i].bounds);
                }
            }

            if (hasBounds)
            {
                sceneView.Frame(bounds, false);
            }
            else
            {
                sceneView.LookAt(environment.position, Quaternion.identity, 10f, true, false);
            }

            sceneView.Repaint();
        }

        internal static bool SaveActiveScene()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (!scene.IsValid() || !scene.isLoaded)
            {
                return false;
            }

            bool saved = EditorSceneManager.SaveScene(scene);
            if (saved)
            {
                NotifyStateChanged();
            }

            return saved;
        }

        internal static void OpenFullEditor()
        {
            SetPlacementActive(false);
            HanRiverMapEditorWindow.OpenWindow();
        }

        [MenuItem("Tools/Han River RPG/맵 배치 화면 열기 %#j", false, 1)]
        internal static void ShowScenePlacementOverlay()
        {
            HanRiverMapEditorWindow.OpenWindow();
            SceneView sceneView = SceneView.lastActiveSceneView ?? EditorWindow.GetWindow<SceneView>();
            sceneView.in2DMode = true;
            if (sceneView.TryGetOverlay(HanRiverScenePlacementOverlay.OverlayId, out UnityEditor.Overlays.Overlay overlay))
            {
                // The full docked map editor is the main editing surface. Keep the compact Scene
                // toolbar available through the Overlay menu without forcing it over the Scene.
                overlay.displayed = false;
            }

            sceneView.Repaint();
        }

        internal static void SelectUserObjectsRoot()
        {
            Transform root = MapContentPersistence.FindUserObjectsRoot(SceneManager.GetActiveScene());
            Selection.activeGameObject = root != null ? root.gameObject : null;
            if (root != null)
            {
                EditorGUIUtility.PingObject(root.gameObject);
            }
        }

        internal static void SelectBackgroundRoot()
        {
            Transform environment = MapContentPersistence.FindEnvironmentRoot(SceneManager.GetActiveScene());
            Transform background = environment != null ? environment.Find(BackgroundObjectName) : null;
            Selection.activeGameObject = background != null ? background.gameObject : null;
            if (background != null)
            {
                EditorGUIUtility.PingObject(background.gameObject);
            }
        }

        internal static void CloseLegacyWindow()
        {
            HanRiverMapEditorWindow[] windows = Resources.FindObjectsOfTypeAll<HanRiverMapEditorWindow>();
            for (int i = 0; i < windows.Length; i++)
            {
                windows[i].Close();
            }
        }

        private static void OnSceneGui(SceneView sceneView)
        {
            if (!placementActive || sceneView != placementOwner)
            {
                return;
            }

            if (!CanEditActiveScene || selectedItem == null || selectedItem.Sprite == null)
            {
                SetPlacementActive(false);
                return;
            }

            Event current = Event.current;
            if (current.type == EventType.KeyDown && current.keyCode == KeyCode.Escape)
            {
                SetPlacementActive(false);
                current.Use();
                return;
            }

            if (current.type == EventType.MouseDown && current.button == 1)
            {
                SetPlacementActive(false);
                current.Use();
                return;
            }

            HandleUtility.AddDefaultControl(GUIUtility.GetControlID(FocusType.Passive));
            if (!TryGetWorldPosition(current.mousePosition, out Vector3 worldPosition))
            {
                return;
            }

            worldPosition = SnapPosition(worldPosition, selectedItem.IsBlock);
            DrawPlacementPreview(worldPosition, selectedItem.Sprite);

            if (current.type == EventType.MouseDown && current.button == 0 && !current.alt)
            {
                PlaceSelected(worldPosition);
                current.Use();
            }

            if (current.type == EventType.MouseMove || current.type == EventType.MouseDrag)
            {
                sceneView.Repaint();
            }
        }

        private static void PlaceSelected(Vector3 worldPosition)
        {
            Scene scene = SceneManager.GetActiveScene();
            PaletteItem item = selectedItem;
            if (item == null || item.Sprite == null || !MapContentPersistence.CanEditScene(scene))
            {
                SetPlacementActive(false);
                return;
            }

            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("맵 오브젝트 배치");

            Transform root = MapContentPersistence.EnsureMapRoots(scene, true);
            if (root == null)
            {
                Undo.RevertAllDownToGroup(undoGroup);
                SetPlacementActive(false);
                return;
            }

            GameObject instance = new GameObject(item.Sprite.name);
            SceneManager.MoveGameObjectToScene(instance, scene);
            Undo.RegisterCreatedObjectUndo(instance, "맵 오브젝트 배치");
            Undo.SetTransformParent(instance.transform, root, "맵 오브젝트 부모 설정");

            SpriteRenderer renderer = Undo.AddComponent<SpriteRenderer>(instance);
            Undo.RecordObject(renderer, "맵 스프라이트 설정");
            renderer.sprite = item.Sprite;
            renderer.sortingOrder = item.IsBlock ? 10 : 12;

            Undo.RecordObject(instance.transform, "맵 오브젝트 위치 설정");
            instance.transform.position = worldPosition;
            instance.transform.localScale = Vector3.one;

            if (item.IsBlock)
            {
                Undo.AddComponent<BoxCollider2D>(instance);
            }

            Undo.CollapseUndoOperations(undoGroup);
            Selection.activeGameObject = instance;
            EditorSceneManager.MarkSceneDirty(scene);
            NotifyStateChanged();
            SceneView.RepaintAll();
        }

        private static Vector3 SnapPosition(Vector3 position, bool snapToGrid)
        {
            position.z = PlacementPlaneZ;
            if (!snapToGrid)
            {
                return position;
            }

            Grid grid = ResolveActiveGrid();
            if (grid != null)
            {
                Vector3Int cell = grid.WorldToCell(position);
                Vector3 center = grid.GetCellCenterWorld(cell);
                center.z = PlacementPlaneZ;
                return center;
            }

            position.x = Mathf.Round(position.x);
            position.y = Mathf.Round(position.y);
            return position;
        }

        private static Grid ResolveActiveGrid()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (activeGrid != null && activeGrid.gameObject.scene == scene)
            {
                return activeGrid;
            }

            activeGrid = null;
            GameObject[] roots = scene.IsValid() && scene.isLoaded
                ? scene.GetRootGameObjects()
                : Array.Empty<GameObject>();
            for (int i = 0; i < roots.Length && activeGrid == null; i++)
            {
                activeGrid = roots[i].GetComponentInChildren<Grid>(true);
            }

            return activeGrid;
        }

        private static bool TryGetWorldPosition(Vector2 guiPosition, out Vector3 worldPosition)
        {
            Ray ray = HandleUtility.GUIPointToWorldRay(guiPosition);
            Plane plane = new Plane(Vector3.forward, new Vector3(0f, 0f, PlacementPlaneZ));
            if (plane.Raycast(ray, out float distance))
            {
                worldPosition = ray.GetPoint(distance);
                worldPosition.z = PlacementPlaneZ;
                return true;
            }

            worldPosition = default;
            return false;
        }

        private static void DrawPlacementPreview(Vector3 worldPosition, Sprite sprite)
        {
            Vector3 size = sprite != null ? sprite.bounds.size : Vector3.one;
            size.z = 0f;
            Handles.color = new Color(0.15f, 1f, 0.7f, 0.95f);
            Handles.DrawWireCube(worldPosition, size);
            Handles.DrawLine(worldPosition + Vector3.left * 0.35f, worldPosition + Vector3.right * 0.35f);
            Handles.DrawLine(worldPosition + Vector3.down * 0.35f, worldPosition + Vector3.up * 0.35f);
            Handles.Label(worldPosition + Vector3.up * (size.y * 0.5f + 0.25f), "클릭: 배치  •  Esc: 종료");
        }

        private static string ResolveAppliedTheme(Scene scene)
        {
            Transform environment = MapContentPersistence.FindEnvironmentRoot(scene);
            if (environment == null)
            {
                return string.Empty;
            }

            Transform background = environment.Find(BackgroundObjectName);
            if (background == null)
            {
                return string.Empty;
            }

            Transform far = background.Find(ParallaxFarObjectName);
            SpriteRenderer renderer = far != null
                ? far.GetComponent<SpriteRenderer>()
                : background.GetComponent<SpriteRenderer>();
            if (renderer == null || renderer.sprite == null)
            {
                return string.Empty;
            }

            string path = AssetDatabase.GetAssetPath(renderer.sprite).Replace('\\', '/');
            const string catalogToken = "/Parallax/Catalog/";
            int catalogIndex = path.IndexOf(catalogToken, StringComparison.OrdinalIgnoreCase);
            if (catalogIndex >= 0)
            {
                string relative = path.Substring(catalogIndex + catalogToken.Length);
                int slash = relative.IndexOf('/');
                if (slash > 0)
                {
                    return relative.Substring(0, slash);
                }
            }

            string fileName = Path.GetFileNameWithoutExtension(path);
            int layerSuffix = fileName.LastIndexOf('_');
            return layerSuffix > 0 ? fileName.Substring(0, layerSuffix) : fileName;
        }

        private static string ResolveThemeName(string path)
        {
            string root = null;
            if (path.StartsWith(ThemeBlocksRoot, StringComparison.OrdinalIgnoreCase))
            {
                root = ThemeBlocksRoot;
            }
            else if (path.StartsWith(ThemePropsRoot, StringComparison.OrdinalIgnoreCase))
            {
                root = ThemePropsRoot;
            }

            if (root == null)
            {
                return string.Empty;
            }

            string relative = path.Substring(root.Length);
            int slash = relative.IndexOf('/');
            return slash > 0 ? relative.Substring(0, slash) : string.Empty;
        }

        private static string Humanize(string value)
        {
            return string.IsNullOrEmpty(value) ? string.Empty : value.Replace('_', ' ').Trim();
        }

        private static void OnActiveSceneChanged(Scene previousScene, Scene nextScene)
        {
            placementActive = false;
            placementOwner = null;
            activeGrid = null;
            NotifyStateChanged();
            SceneView.RepaintAll();
        }

        private static void OnSceneOpened(Scene scene, OpenSceneMode mode)
        {
            if (scene == SceneManager.GetActiveScene())
            {
                activeGrid = null;
                NotifyStateChanged();
            }
        }

        private static void OnSceneSaved(Scene scene)
        {
            if (scene == SceneManager.GetActiveScene())
            {
                NotifyStateChanged();
            }
        }

        private static void OnUndoRedo()
        {
            NotifyStateChanged();
            SceneView.RepaintAll();
        }

        private static void OnProjectChanged()
        {
            EditorApplication.delayCall += RefreshCatalog;
        }

        private static void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingEditMode)
            {
                SetPlacementActive(false);
            }
        }

        private static void NotifyStateChanged()
        {
            StateChanged?.Invoke();
        }
    }
}
