using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;
using Object = UnityEngine.Object;

namespace HanRiverRPG.Editor
{
    /// <summary>
    /// A designer-friendly HUD for changing the main background and stamping Sprite or Prefab
    /// objects into the active 2D map without editing scene hierarchy details by hand.
    /// </summary>
    public sealed class HanRiverMapEditorWindow : EditorWindow
    {
        private const string DemoScenePath = "Assets/Game/Scenes/KoreanTownDemo.unity";
        private const string MapAssetPath = "Assets/Game/Data/Maps/KoreanSpringTown.asset";
        private const string BackgroundLayoutPrefabPath = "Assets/Game/Data/Maps/KoreanSpringTown_Background.prefab";
        private const string BackgroundObjectName = "Pixel Korean Spring Town";
        private const string PathTilemapName = "Solid Path Blocks";
        private const string EnvironmentArtFolder = "Assets/Game/Art/Environment";
        private const string ParallaxArtFolder = "Assets/Game/Art/Parallax";
        private const string ParallaxCatalogFolder = "Assets/Game/Art/Parallax/Catalog/";
        private const string MapObjectArtFolder = "Assets/Game/Art/MapObjects";
        private const string MapTileArtFolder = "Assets/Game/Art/Tiles";
        private const string MapObjectCatalogFolder = "Assets/Game/Art/MapObjects/Catalog/";
        private const string ThemePropsFolder = "Assets/Game/Art/MapObjects/Themes/";
        private const string ThemeBlocksFolder = "Assets/Game/Art/Tiles/Themes/";
        private const string StreetPropsPath = "Assets/Game/Art/MapObjects/KoreanStreet_Props.png";
        private const string RoadBlocksPath = "Assets/Game/Art/Tiles/KoreanRoad_Blocks.png";
        private const string ParallaxFarObjectName = "Parallax Far";
        private const string ParallaxMidObjectName = "Parallax Mid";
        private const string ParallaxNearObjectName = "Parallax Near";
        private const string AllCategoryName = "전체";
        private const float DefaultWindowWidth = 1100f;
        private const float DefaultWindowHeight = 760f;
        private const float MinimumUsableWindowWidth = 860f;
        private const float WorkspaceGap = 8f;
        private const float CanvasMinimumWidth = 430f;
        private const float InspectorColumnWidth = 330f;

        private enum ColliderChoice
        {
            None,
            BoxCollider2D,
            PolygonCollider2D
        }

        private enum SnapChoice
        {
            None,
            MapGrid,
            CustomStep
        }

        private enum CatalogMaterialKind
        {
            Props,
            Blocks
        }

        private enum CatalogMaterialFilter
        {
            All,
            Blocks,
            Props
        }

        private sealed class CatalogSpriteEntry
        {
            public Sprite Sprite;
            public string AssetPath;
            public string Category;
            public string ThemeName;
            public string SearchText;
            public bool IsThemeAsset;
            public CatalogMaterialKind MaterialKind;
        }

        private sealed class ParallaxBackgroundSet
        {
            public string Key;
            public string DisplayName;
            public string ThemeName;
            public string Category;
            public bool IsSingleLayer;
            public Sprite Far;
            public Sprite Mid;
            public Sprite Near;

            public bool IsComplete =>
                Far != null && (IsSingleLayer || (Mid != null && Near != null));
        }

        [SerializeField] private MapDefinition mapDefinition;
        [SerializeField] private bool ownsSceneMapDefinition;
        [SerializeField] private Sprite backgroundSprite;
        [SerializeField] private Object placementSource;
        [SerializeField] private string placedObjectName = string.Empty;
        [SerializeField] private Vector3 placedObjectScale = Vector3.one;
        [SerializeField] private int placementSortingOrder = 12;
        [SerializeField] private float placementZ;
        [SerializeField] private ColliderChoice colliderChoice;
        [SerializeField] private SnapChoice snapChoice = SnapChoice.MapGrid;
        [SerializeField] private float customSnapStep = 0.25f;
        [SerializeField] private bool placementMode;
        [SerializeField] private Vector2 scrollPosition;
        [SerializeField] private Vector2 catalogScrollPosition;
        [SerializeField] private string catalogSearch = string.Empty;
        [SerializeField] private string selectedCatalogCategory = AllCategoryName;
        [SerializeField] private CatalogMaterialFilter catalogMaterialFilter;
        [SerializeField] private bool recommendedThemeOnly;
        [SerializeField] private string selectedParallaxCategory = AllCategoryName;
        [SerializeField] private string selectedParallaxSetKey = string.Empty;
        [SerializeField] private bool showSingleBackground;
        [SerializeField] private Vector2 canvasCenter;
        [SerializeField] private float canvasOrthographicSize = 8f;
        [SerializeField] private bool canvasViewInitialized;
        [SerializeField] private bool showBackgroundLayerEditor = true;
        [SerializeField] private int selectedBackgroundLayerIndex;

        private SpriteRenderer backgroundRenderer;
        private Camera sceneCamera;
        private Grid mapGrid;
        private string activeScenePath = string.Empty;
        private readonly List<CatalogSpriteEntry> catalogSprites = new List<CatalogSpriteEntry>();
        private readonly List<string> catalogCategories = new List<string>();
        private readonly List<ParallaxBackgroundSet> parallaxSets = new List<ParallaxBackgroundSet>();
        private readonly List<string> parallaxCategories = new List<string>();
        private bool assetCatalogsDirty = true;
        private string statusMessage = "배경 또는 오브젝트를 선택해 편집을 시작하세요.";
        private MessageType statusType = MessageType.Info;
        private GUIStyle catalogTileLabelStyle;
        private GUIStyle catalogTileKindStyle;
        private HanRiverMapCanvasRenderer mapCanvas;
        private bool canvasDraggingSelection;
        private Vector3 canvasDragOffset;
        private int canvasDragUndoGroup = -1;
        private int canvasDragControlId;

        [MenuItem("Tools/Han River RPG/맵 배치 화면 %#m", false, 0)]
        public static void OpenWindow()
        {
            // This is a regular Unity Editor tab, not an overlay or utility popup. On first open
            // Unity docks it beside Scene/Game; afterwards Unity restores the user's chosen dock.
            HanRiverMapEditorWindow window = GetWindow<HanRiverMapEditorWindow>(
                "맵 배치",
                true,
                typeof(SceneView));
            window.titleContent = new GUIContent("맵 배치");
            window.minSize = new Vector2(MinimumUsableWindowWidth, 620f);
            window.Focus();
            window.RefreshReferences(false);
        }

        private void OnEnable()
        {
            titleContent = new GUIContent("맵 배치");
            minSize = new Vector2(MinimumUsableWindowWidth, 620f);
            placementMode = false;
            HanRiverScenePlacementController.SetPlacementActive(false);
            // Palette clicks select an asset only. Entering placement mode always requires an
            // explicit button press so a later Scene click cannot stamp an object accidentally.
            Selection.selectionChanged += Repaint;
            Undo.undoRedoPerformed += OnUndoRedo;
            EditorSceneManager.activeSceneChangedInEditMode += OnActiveSceneChanged;
            EditorSceneManager.sceneOpened += OnSceneOpened;
            RefreshReferences(false);
            RefreshAssetCatalogs(true);
            EnsureMapCanvas();
            EditorApplication.delayCall += EnsureWindowAfterRestore;
        }

        private void OnDisable()
        {
            EditorApplication.delayCall -= EnsureWindowAfterRestore;
            Selection.selectionChanged -= Repaint;
            Undo.undoRedoPerformed -= OnUndoRedo;
            EditorSceneManager.activeSceneChangedInEditMode -= OnActiveSceneChanged;
            EditorSceneManager.sceneOpened -= OnSceneOpened;
            placementMode = false;
            EndCanvasSelectionDrag(false);
            DisposeMapCanvas();
            ReleaseOwnedSceneMapDefinition();
        }

        private void ReleaseOwnedSceneMapDefinition()
        {
            if (ownsSceneMapDefinition && mapDefinition != null && !AssetDatabase.Contains(mapDefinition))
            {
                DestroyImmediate(mapDefinition);
            }

            ownsSceneMapDefinition = false;
        }

        private void OnActiveSceneChanged(Scene previousScene, Scene nextScene)
        {
            HandleSceneContextChanged();
        }

        private void OnSceneOpened(Scene scene, OpenSceneMode mode)
        {
            if (scene == SceneManager.GetActiveScene())
            {
                HandleSceneContextChanged();
            }
        }

        private void HandleSceneContextChanged()
        {
            SetPlacementMode(false);
            EndCanvasSelectionDrag(false);
            ReleaseOwnedSceneMapDefinition();
            mapDefinition = null;
            ownsSceneMapDefinition = false;
            backgroundSprite = null;
            backgroundRenderer = null;
            sceneCamera = null;
            mapGrid = null;
            canvasViewInitialized = false;
            DisposeMapCanvas();
            activeScenePath = SceneManager.GetActiveScene().path;
            RefreshReferences(false);
            Repaint();
        }

        private void OnHierarchyChange()
        {
            RefreshReferences(false);
            Repaint();
        }

        private void OnProjectChange()
        {
            assetCatalogsDirty = true;
            Repaint();
        }

        private void OnUndoRedo()
        {
            RefreshReferences(false);
            SceneView.RepaintAll();
            Repaint();
        }

        private void OnGUI()
        {
            RefreshReferences(false);
            RefreshAssetCatalogs(false);
            DrawHeader();
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorGUILayout.HelpBox(
                    "Play Mode에서는 맵 편집이 잠깁니다. Play를 종료한 뒤 배경과 오브젝트를 수정하세요.",
                    MessageType.Warning);
                return;
            }

            float workspaceHeight = Mathf.Max(430f, position.height - 112f);
            float settingsWidth = Mathf.Clamp(position.width * 0.21f, 300f, 360f);
            float inspectorWidth = Mathf.Clamp(position.width * 0.19f, 300f, InspectorColumnWidth);
            float canvasWidth = position.width - settingsWidth - inspectorWidth - WorkspaceGap * 2f - 24f;
            bool showEmbeddedCanvas = canvasWidth >= CanvasMinimumWidth;
            float middleWidth = showEmbeddedCanvas
                ? canvasWidth
                : Mathf.Max(430f, position.width - settingsWidth - WorkspaceGap - 24f);
            bool hasEditableSelection = IsPlacedObjectSelected();
            float detailReserve = hasEditableSelection ? 235f : 92f;
            float paletteHeight = showEmbeddedCanvas
                ? Mathf.Clamp(workspaceHeight * 0.42f, 200f, 330f)
                : Mathf.Max(220f, workspaceHeight - detailReserve - 205f);

            EditorGUILayout.Space(WorkspaceGap);
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUILayout.VerticalScope(GUILayout.Width(settingsWidth), GUILayout.Height(workspaceHeight)))
                {
                    // This scrollbar belongs only to the compact settings column. It is never
                    // nested with the palette scrollbar, so each wheel target has one purpose.
                    scrollPosition = EditorGUILayout.BeginScrollView(
                        scrollPosition,
                        false,
                        true,
                        GUILayout.Height(workspaceHeight));
                    DrawParallaxSection();
                    EditorGUILayout.Space(6f);
                    DrawBackgroundSection();
                    EditorGUILayout.Space(6f);
                    DrawPlacementSection();
                    EditorGUILayout.Space(6f);
                    DrawQuickTools();
                    EditorGUILayout.EndScrollView();
                }

                GUILayout.Space(WorkspaceGap);
                using (new EditorGUILayout.VerticalScope(GUILayout.Width(middleWidth), GUILayout.Height(workspaceHeight)))
                {
                    if (showEmbeddedCanvas)
                    {
                        DrawMapCanvas(workspaceHeight - paletteHeight - 6f);
                        EditorGUILayout.Space(6f);
                    }

                    DrawObjectCatalogSection(paletteHeight, middleWidth);
                    if (!showEmbeddedCanvas)
                    {
                        EditorGUILayout.Space(6f);
                        DrawSelectedObjectSection();
                        DrawPlacedObjectList();
                    }
                }

                if (showEmbeddedCanvas)
                {
                    EditorGUILayout.Space(6f);
                    using (new EditorGUILayout.VerticalScope(GUILayout.Width(inspectorWidth), GUILayout.Height(workspaceHeight)))
                    {
                        DrawSelectedObjectSection();
                        DrawPlacedObjectList();
                    }
                }
            }
        }

        private void EnsureWindowAfterRestore()
        {
            if (this != null)
            {
                EnsureWindowOnMainDisplay(false);
            }
        }

        private void EnsureMapCanvas()
        {
            if (mapCanvas == null)
            {
                mapCanvas = new HanRiverMapCanvasRenderer();
            }
        }

        private void DisposeMapCanvas()
        {
            if (mapCanvas == null)
            {
                return;
            }

            mapCanvas.Dispose();
            mapCanvas = null;
        }

        private void DrawMapCanvas(float requestedHeight)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label("맵 배치 화면", EditorStyles.boldLabel);
                    GUILayout.FlexibleSpace();
                    GUILayout.Label("휠: 확대 · 중클릭/Alt+드래그: 이동", EditorStyles.miniLabel);
                    if (GUILayout.Button("맵 맞춤", GUILayout.Width(72f)))
                    {
                        FrameEmbeddedCanvas();
                    }
                }

                float height = Mathf.Max(240f, requestedHeight - 30f);
                Rect canvasRect = GUILayoutUtility.GetRect(
                    CanvasMinimumWidth,
                    height,
                    GUILayout.ExpandWidth(true));
                EditorGUI.DrawRect(canvasRect, new Color(0.08f, 0.09f, 0.11f, 1f));

                if (!canvasViewInitialized)
                {
                    FrameEmbeddedCanvas();
                }

                EnsureMapCanvas();
                mapCanvas.SetView(canvasCenter, canvasOrthographicSize);
                mapCanvas.Render(canvasRect, SceneManager.GetActiveScene(), sceneCamera);

                DrawCanvasGrid(canvasRect);
                HandleMapCanvasInput(canvasRect);
                DrawCanvasOverlay(canvasRect);
            }
        }

        private void FrameEmbeddedCanvas()
        {
            Bounds bounds = default;
            bool hasBounds = false;
            Transform environment = MapContentPersistence.FindEnvironmentRoot(SceneManager.GetActiveScene());
            if (environment != null)
            {
                Renderer[] renderers = environment.GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < renderers.Length; i++)
                {
                    if (!renderers[i].enabled || !renderers[i].gameObject.activeInHierarchy)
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
            }

            if (!hasBounds && backgroundRenderer != null)
            {
                bounds = backgroundRenderer.bounds;
                hasBounds = true;
            }

            if (backgroundRenderer != null)
            {
                SpriteRenderer[] backgroundLayers = backgroundRenderer.GetComponentsInChildren<SpriteRenderer>(true);
                Bounds backgroundBounds = default;
                bool hasBackgroundBounds = false;
                for (int i = 0; i < backgroundLayers.Length; i++)
                {
                    if (!backgroundLayers[i].enabled ||
                        !backgroundLayers[i].gameObject.activeInHierarchy ||
                        backgroundLayers[i].sprite == null)
                    {
                        continue;
                    }

                    if (!hasBackgroundBounds)
                    {
                        backgroundBounds = backgroundLayers[i].bounds;
                        hasBackgroundBounds = true;
                    }
                    else
                    {
                        backgroundBounds.Encapsulate(backgroundLayers[i].bounds);
                    }
                }

                if (hasBackgroundBounds)
                {
                    bounds = backgroundBounds;
                    hasBounds = true;
                }
            }

            if (hasBounds && bounds.size.y > 0.01f)
            {
                canvasCenter = new Vector2(bounds.center.x, bounds.center.y);
                canvasOrthographicSize = Mathf.Clamp(bounds.extents.y * 1.14f, 1f, 80f);
            }
            else if (sceneCamera != null)
            {
                canvasCenter = new Vector2(sceneCamera.transform.position.x, sceneCamera.transform.position.y);
                canvasOrthographicSize = Mathf.Max(1f, sceneCamera.orthographicSize);
            }
            else
            {
                canvasCenter = Vector2.zero;
                canvasOrthographicSize = 8f;
            }

            canvasViewInitialized = true;
            Repaint();
        }

        private void HandleMapCanvasInput(Rect canvasRect)
        {
            Event current = Event.current;
            if (current.type == EventType.KeyDown && current.keyCode == KeyCode.Escape)
            {
                if (placementMode)
                {
                    SetPlacementMode(false);
                    current.Use();
                    return;
                }

                if (canvasDraggingSelection)
                {
                    EndCanvasSelectionDrag(true);
                    current.Use();
                    return;
                }
            }

            if (current.type == EventType.KeyDown &&
                canvasRect.Contains(current.mousePosition) &&
                GUIUtility.keyboardControl == 0 &&
                (current.keyCode == KeyCode.Delete || current.keyCode == KeyCode.Backspace) &&
                TryDeleteSelectedPlacedObject())
            {
                current.Use();
                Repaint();
                return;
            }

            if (canvasDraggingSelection &&
                (current.rawType == EventType.MouseUp ||
                 (current.type == EventType.MouseUp && current.button == 0)))
            {
                EndCanvasSelectionDrag(true);
                current.Use();
                Repaint();
                return;
            }

            if (!canvasRect.Contains(current.mousePosition))
            {
                return;
            }

            if (current.type == EventType.ScrollWheel)
            {
                float oldSize = canvasOrthographicSize;
                float zoom = Mathf.Exp(current.delta.y * 0.08f);
                float newSize = Mathf.Clamp(oldSize * zoom, 0.35f, 100f);
                mapCanvas.SetView(canvasCenter, oldSize);
                mapCanvas.ZoomAt(current.mousePosition, current.delta.y);
                canvasCenter = mapCanvas.ViewCenter;
                newSize = mapCanvas.OrthographicSize;
                canvasOrthographicSize = newSize;
                current.Use();
                Repaint();
                return;
            }

            bool panGesture = current.button == 2 || (current.button == 0 && current.alt);
            if (current.type == EventType.MouseDrag && panGesture)
            {
                mapCanvas.SetView(canvasCenter, canvasOrthographicSize);
                mapCanvas.Pan(current.delta);
                canvasCenter = mapCanvas.ViewCenter;
                current.Use();
                Repaint();
                return;
            }

            if (current.type == EventType.MouseDown && current.button == 1 && placementMode)
            {
                SetPlacementMode(false);
                current.Use();
                return;
            }

            if (current.type == EventType.MouseDown && current.button == 1 && canvasDraggingSelection)
            {
                EndCanvasSelectionDrag(true);
                current.Use();
                return;
            }

            if (canvasDraggingSelection &&
                current.type == EventType.MouseDrag &&
                current.button == 0 &&
                !current.alt)
            {
                mapCanvas.SetView(canvasCenter, canvasOrthographicSize);
                Vector3 world = mapCanvas.GUIToWorld(current.mousePosition, placementZ);
                DragCanvasSelection(world);
                current.Use();
                Repaint();
                return;
            }

            if (current.type == EventType.MouseDown && current.button == 0 && !current.alt)
            {
                mapCanvas.SetView(canvasCenter, canvasOrthographicSize);
                Vector3 world = mapCanvas.GUIToWorld(current.mousePosition, placementZ);
                if (placementMode)
                {
                    PlaceObject(SnapPosition(world));
                }
                else
                {
                    GameObject selected = SelectPlacedObjectAt(world);
                    if (selected != null && IsCanvasDraggable(selected))
                    {
                        BeginCanvasSelectionDrag(selected, world);
                    }
                }

                current.Use();
                Repaint();
            }
        }

        private GameObject SelectPlacedObjectAt(Vector3 worldPosition)
        {
            Transform root = MapContentPersistence.FindUserObjectsRoot(SceneManager.GetActiveScene());
            if (root != null)
            {
                Collider2D[] hits = Physics2D.OverlapPointAll(worldPosition);
                for (int i = hits.Length - 1; i >= 0; i--)
                {
                    if (hits[i] != null && hits[i].transform.IsChildOf(root))
                    {
                        GameObject topLevel = GetTopLevelPlacedObject(hits[i].transform, root);
                        Selection.activeGameObject = topLevel;
                        return topLevel;
                    }
                }

                SpriteRenderer[] renderers = root.GetComponentsInChildren<SpriteRenderer>(true);
                SpriteRenderer best = null;
                int bestOrder = int.MinValue;
                for (int i = 0; i < renderers.Length; i++)
                {
                    if (renderers[i].enabled &&
                        renderers[i].gameObject.activeInHierarchy &&
                        renderers[i].sprite != null &&
                        ContainsPointXY(renderers[i].bounds, worldPosition) &&
                        renderers[i].sortingOrder >= bestOrder)
                    {
                        best = renderers[i];
                        bestOrder = renderers[i].sortingOrder;
                    }
                }

                if (best != null)
                {
                    GameObject topLevel = GetTopLevelPlacedObject(best.transform, root);
                    Selection.activeGameObject = topLevel;
                    return topLevel;
                }
            }

            MapBackgroundVariant2D active = GetActiveBackgroundVariant();
            if (active != null)
            {
                List<SpriteRenderer> layers = MapBackgroundVariantEditorService.GetRenderers(active);
                SpriteRenderer bestLayer = null;
                int bestLayerOrder = int.MinValue;
                for (int i = 0; i < layers.Count; i++)
                {
                    SpriteRenderer layer = layers[i];
                    if (layer != null &&
                        layer.enabled &&
                        layer.gameObject.activeInHierarchy &&
                        layer.sprite != null &&
                        ContainsPointXY(layer.bounds, worldPosition) &&
                        layer.sortingOrder >= bestLayerOrder)
                    {
                        bestLayer = layer;
                        bestLayerOrder = layer.sortingOrder;
                    }
                }

                if (bestLayer != null)
                {
                    Selection.activeGameObject = bestLayer.gameObject;
                    return bestLayer.gameObject;
                }
            }

            Selection.activeGameObject = null;
            return null;
        }

        private static bool ContainsPointXY(Bounds bounds, Vector3 point)
        {
            return point.x >= bounds.min.x &&
                   point.x <= bounds.max.x &&
                   point.y >= bounds.min.y &&
                   point.y <= bounds.max.y;
        }

        private static GameObject GetTopLevelPlacedObject(Transform hit, Transform root)
        {
            if (hit == null || root == null)
            {
                return null;
            }

            Transform current = hit;
            while (current.parent != null && current.parent != root)
            {
                current = current.parent;
            }

            return current.parent == root ? current.gameObject : null;
        }

        private bool TryDeleteSelectedPlacedObject()
        {
            Transform root = MapContentPersistence.FindUserObjectsRoot(SceneManager.GetActiveScene());
            GameObject selected = Selection.activeGameObject;
            GameObject topLevel = root != null && selected != null
                ? GetTopLevelPlacedObject(selected.transform, root)
                : null;
            if (topLevel == null)
            {
                return false;
            }

            Scene scene = topLevel.scene;
            string deletedName = topLevel.name;
            Undo.DestroyObjectImmediate(topLevel);
            MarkSceneDirty(scene);
            SetStatus($"'{deletedName}' 오브젝트를 삭제했습니다.", MessageType.Info);
            return true;
        }

        private bool IsCanvasDraggable(GameObject target)
        {
            if (target == null)
            {
                return false;
            }

            Transform userRoot = MapContentPersistence.FindUserObjectsRoot(SceneManager.GetActiveScene());
            if (userRoot != null && target.transform.parent == userRoot)
            {
                return true;
            }

            return TryGetBackgroundLayer(target, out _, out _);
        }

        private void BeginCanvasSelectionDrag(GameObject target, Vector3 mouseWorld)
        {
            if (target == null || canvasDraggingSelection)
            {
                return;
            }

            Undo.IncrementCurrentGroup();
            canvasDragUndoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Move Map Object In Canvas");
            Undo.RecordObject(target.transform, "Move Map Object In Canvas");
            canvasDragOffset = target.transform.position - mouseWorld;
            canvasDraggingSelection = true;
            canvasDragControlId = GUIUtility.GetControlID(FocusType.Passive);
            GUIUtility.hotControl = canvasDragControlId;
        }

        private void DragCanvasSelection(Vector3 mouseWorld)
        {
            GameObject selected = Selection.activeGameObject;
            if (!IsCanvasDraggable(selected))
            {
                EndCanvasSelectionDrag(true);
                return;
            }

            Vector3 position = mouseWorld + canvasDragOffset;
            if (!TryGetBackgroundLayer(selected, out _, out SpriteRenderer backgroundLayer))
            {
                position = SnapPosition(position);
            }
            else
            {
                position.z = selected.transform.position.z;
            }

            selected.transform.position = position;
            if (backgroundLayer != null)
            {
                ParallaxLayer2D motion = backgroundLayer.GetComponent<ParallaxLayer2D>();
                if (motion != null)
                {
                    motion.CaptureOrigin();
                }
            }

            RecordPrefabInstanceOverrides(selected);
            MarkSceneDirty(selected.scene);
            SceneView.RepaintAll();
        }

        private void EndCanvasSelectionDrag(bool collapseUndo)
        {
            if (!canvasDraggingSelection)
            {
                return;
            }

            canvasDraggingSelection = false;
            if (GUIUtility.hotControl == canvasDragControlId)
            {
                GUIUtility.hotControl = 0;
            }

            canvasDragControlId = 0;
            if (collapseUndo && canvasDragUndoGroup >= 0)
            {
                Undo.CollapseUndoOperations(canvasDragUndoGroup);
            }

            canvasDragUndoGroup = -1;
        }

        private void DrawCanvasOverlay(Rect canvasRect)
        {
            string mode = placementMode
                ? "배치 모드 · 왼쪽 클릭으로 설치 · 우클릭/Esc 종료"
                : "선택·수정 모드 · 클릭 선택 · 드래그 이동 · Delete 삭제";
            Rect labelRect = new Rect(
                canvasRect.x + 8f,
                canvasRect.y + 8f,
                Mathf.Min(430f, canvasRect.width - 16f),
                22f);
            Color previous = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.72f);
            GUI.DrawTexture(labelRect, EditorGUIUtility.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(new Rect(labelRect.x + 6f, labelRect.y + 2f, labelRect.width - 12f, 18f), mode, EditorStyles.miniLabel);
            GUI.color = previous;

            if (placementMode && TryResolvePlacementSource(out _, out Sprite sprite) && sprite != null)
            {
                Event current = Event.current;
                if (canvasRect.Contains(current.mousePosition))
                {
                    mapCanvas.SetView(canvasCenter, canvasOrthographicSize);
                    Vector3 world = SnapPosition(mapCanvas.GUIToWorld(current.mousePosition, placementZ));
                    Vector2 gui = CanvasWorldToGUI(canvasRect, world);
                    Rect preview = new Rect(gui.x - 28f, gui.y - 28f, 56f, 56f);
                    Color oldColor = GUI.color;
                    GUI.color = new Color(1f, 1f, 1f, 0.68f);
                    DrawSpriteInRect(preview, sprite);
                    GUI.color = oldColor;
                }
            }

            DrawCanvasSelectionOutline(canvasRect);
        }

        private void DrawCanvasSelectionOutline(Rect canvasRect)
        {
            GameObject selected = Selection.activeGameObject;
            if (selected == null || !IsCanvasDraggable(selected))
            {
                return;
            }

            Renderer[] renderers = selected.GetComponentsInChildren<Renderer>(true);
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

            if (!hasBounds)
            {
                return;
            }

            Vector2 topLeft = CanvasWorldToGUI(
                canvasRect,
                new Vector3(bounds.min.x, bounds.max.y, bounds.center.z));
            Vector2 bottomRight = CanvasWorldToGUI(
                canvasRect,
                new Vector3(bounds.max.x, bounds.min.y, bounds.center.z));
            Rect outline = Rect.MinMaxRect(
                Mathf.Min(topLeft.x, bottomRight.x),
                Mathf.Min(topLeft.y, bottomRight.y),
                Mathf.Max(topLeft.x, bottomRight.x),
                Mathf.Max(topLeft.y, bottomRight.y));
            outline = Rect.MinMaxRect(
                Mathf.Max(canvasRect.xMin, outline.xMin),
                Mathf.Max(canvasRect.yMin, outline.yMin),
                Mathf.Min(canvasRect.xMax, outline.xMax),
                Mathf.Min(canvasRect.yMax, outline.yMax));
            if (outline.width <= 1f || outline.height <= 1f)
            {
                return;
            }

            Color color = TryGetBackgroundLayer(selected, out _, out _)
                ? new Color(0.35f, 0.75f, 1f, 0.95f)
                : new Color(0.25f, 1f, 0.65f, 0.95f);
            EditorGUI.DrawRect(new Rect(outline.xMin, outline.yMin, outline.width, 2f), color);
            EditorGUI.DrawRect(new Rect(outline.xMin, outline.yMax - 2f, outline.width, 2f), color);
            EditorGUI.DrawRect(new Rect(outline.xMin, outline.yMin, 2f, outline.height), color);
            EditorGUI.DrawRect(new Rect(outline.xMax - 2f, outline.yMin, 2f, outline.height), color);
        }

        private Vector2 CanvasWorldToGUI(Rect canvasRect, Vector3 world)
        {
            float unitsPerPixel = canvasOrthographicSize * 2f / Mathf.Max(1f, canvasRect.height);
            return canvasRect.center + new Vector2(
                (world.x - canvasCenter.x) / unitsPerPixel,
                -(world.y - canvasCenter.y) / unitsPerPixel);
        }

        private void DrawCanvasGrid(Rect canvasRect)
        {
            if (mapGrid == null || canvasOrthographicSize > 35f)
            {
                return;
            }

            Vector3 cellSize = mapGrid.cellSize;
            if (cellSize.x <= 0f || cellSize.y <= 0f)
            {
                return;
            }

            float unitsPerPixel = canvasOrthographicSize * 2f / Mathf.Max(1f, canvasRect.height);
            float xPixels = cellSize.x / unitsPerPixel;
            float yPixels = cellSize.y / unitsPerPixel;
            if (xPixels < 8f || yPixels < 8f)
            {
                return;
            }

            Handles.BeginGUI();
            Handles.color = new Color(0.4f, 0.85f, 1f, 0.12f);
            Vector3 origin = mapGrid.transform.position;
            float leftWorld = canvasCenter.x - canvasRect.width * unitsPerPixel * 0.5f;
            float rightWorld = canvasCenter.x + canvasRect.width * unitsPerPixel * 0.5f;
            float bottomWorld = canvasCenter.y - canvasOrthographicSize;
            float topWorld = canvasCenter.y + canvasOrthographicSize;
            float startX = Mathf.Floor((leftWorld - origin.x) / cellSize.x) * cellSize.x + origin.x;
            float startY = Mathf.Floor((bottomWorld - origin.y) / cellSize.y) * cellSize.y + origin.y;
            for (float x = startX; x <= rightWorld; x += cellSize.x)
            {
                float gx = CanvasWorldToGUI(canvasRect, new Vector3(x, 0f)).x;
                Handles.DrawLine(new Vector3(gx, canvasRect.y), new Vector3(gx, canvasRect.yMax));
            }
            for (float y = startY; y <= topWorld; y += cellSize.y)
            {
                float gy = CanvasWorldToGUI(canvasRect, new Vector3(0f, y)).y;
                Handles.DrawLine(new Vector3(canvasRect.x, gy), new Vector3(canvasRect.xMax, gy));
            }
            Handles.EndGUI();
        }

        private void EnsureWindowOnMainDisplay(bool preferDefaultSize)
        {
            if (docked)
            {
                return;
            }

            Rect mainWindow = EditorGUIUtility.GetMainWindowPosition();
            const float margin = 18f;
            float maximumWidth = Mathf.Max(MinimumUsableWindowWidth, mainWindow.width - margin * 2f);
            float maximumHeight = Mathf.Max(620f, mainWindow.height - margin * 2f);
            Rect current = position;
            bool legacySmallWindow = current.width < MinimumUsableWindowWidth || current.height < 620f;
            if (preferDefaultSize || legacySmallWindow)
            {
                current.width = Mathf.Min(DefaultWindowWidth, maximumWidth);
                current.height = Mathf.Min(DefaultWindowHeight, maximumHeight);
            }
            else
            {
                current.width = Mathf.Clamp(current.width, MinimumUsableWindowWidth, maximumWidth);
                current.height = Mathf.Clamp(current.height, 620f, maximumHeight);
            }

            bool outsideMainWindow = current.xMax < mainWindow.xMin + 80f ||
                                     current.xMin > mainWindow.xMax - 80f ||
                                     current.yMax < mainWindow.yMin + 80f ||
                                     current.yMin > mainWindow.yMax - 80f;
            if (outsideMainWindow || preferDefaultSize || legacySmallWindow)
            {
                current.x = mainWindow.x + (mainWindow.width - current.width) * 0.5f;
                current.y = mainWindow.y + (mainWindow.height - current.height) * 0.5f;
            }

            current.x = Mathf.Clamp(current.x, mainWindow.xMin + margin, mainWindow.xMax - current.width - margin);
            current.y = Mathf.Clamp(current.y, mainWindow.yMin + margin, mainWindow.yMax - current.height - margin);
            position = current;
        }

        private bool IsPlacedObjectSelected()
        {
            Transform root = MapContentPersistence.FindUserObjectsRoot();
            GameObject selected = Selection.activeGameObject;
            if (root != null &&
                selected != null &&
                selected.transform != root &&
                selected.transform.IsChildOf(root))
            {
                return true;
            }

            return TryGetBackgroundLayer(selected, out _, out _);
        }

        private void DrawHeader()
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                string scenePath = SceneManager.GetActiveScene().path;
                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUILayout.VerticalScope(GUILayout.MinWidth(300f)))
                    {
                        GUILayout.Label("한강 RPG 맵 배치", EditorStyles.boldLabel);
                        GUILayout.Label(
                            string.IsNullOrEmpty(scenePath) ? "저장되지 않은 씬" : Path.GetFileNameWithoutExtension(scenePath),
                            EditorStyles.miniLabel);
                    }

                    GUILayout.FlexibleSpace();
                    using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
                    {
                        if (GUILayout.Button("데모 씬 열기", GUILayout.Width(104f), GUILayout.Height(30f)))
                        {
                            OpenDemoScene();
                        }

                        string initializeLabel = MapContentPersistence.FindEnvironmentRoot() == null
                            ? "이 씬 맵 초기화"
                            : "참조 새로고침";
                        if (GUILayout.Button(initializeLabel, GUILayout.Width(108f), GUILayout.Height(30f)))
                        {
                            Scene activeScene = SceneManager.GetActiveScene();
                            if (!MapContentPersistence.CanEditScene(activeScene))
                            {
                                SetStatus("씬을 먼저 저장한 뒤 맵 편집을 시작하세요.", MessageType.Warning);
                            }
                            else
                            {
                                MapContentPersistence.EnsureMapRoots(activeScene, true);
                                RefreshReferences(true);
                            }
                            RefreshAssetCatalogs(true);
                            SetStatus("맵 편집 참조와 팔레트를 새로고침했습니다.", MessageType.Info);
                        }

                        if (GUILayout.Button("Scene 2D + 전체 보기", GUILayout.Width(142f), GUILayout.Height(30f)))
                        {
                            PrepareSceneViewForMap();
                        }

                        if (GUILayout.Button("씬 + 배치 저장", GUILayout.Width(118f), GUILayout.Height(30f)))
                        {
                            SaveSceneAndLayout();
                        }
                    }
                }

                string appliedTheme = GetAppliedParallaxThemeName();
                Scene layoutScene = SceneManager.GetActiveScene();
                string layoutFolder = MapContentPersistence.GetSceneLayoutFolder(layoutScene);
                EditorGUILayout.LabelField(
                    "씬별 배치",
                    string.IsNullOrEmpty(layoutFolder) ? "씬 저장 필요" : layoutFolder);
                EditorGUILayout.LabelField(
                    "상태",
                    backgroundRenderer == null
                        ? "맵 배경 참조 없음"
                        : HasParallaxLayers()
                            ? $"3-layer 적용 · {(string.IsNullOrEmpty(appliedTheme) ? "테마 확인 필요" : HumanizeName(appliedTheme))}"
                            : "단일 배경 적용");
                EditorGUILayout.HelpBox(statusMessage, statusType);
            }
        }

        private void PrepareSceneViewForMap()
        {
            SceneView sceneView = SceneView.lastActiveSceneView;
            if (sceneView == null)
            {
                sceneView = GetWindow<SceneView>();
            }

            sceneView.in2DMode = true;
            if (backgroundRenderer != null)
            {
                Bounds bounds = new Bounds(backgroundRenderer.transform.position, Vector3.one * 4f);
                bool initialized = false;
                SpriteRenderer[] renderers = backgroundRenderer.GetComponentsInChildren<SpriteRenderer>(true);
                for (int i = 0; i < renderers.Length; i++)
                {
                    if (renderers[i].sprite == null)
                    {
                        continue;
                    }

                    if (!initialized)
                    {
                        bounds = renderers[i].bounds;
                        initialized = true;
                    }
                    else
                    {
                        bounds.Encapsulate(renderers[i].bounds);
                    }
                }

                sceneView.Frame(bounds, false);
            }
            else
            {
                sceneView.LookAt(Vector3.zero, Quaternion.identity, 10f, true, false);
            }

            sceneView.Focus();
            sceneView.Repaint();
            SetStatus("Scene 창을 2D로 전환하고 맵 전체를 화면에 맞췄습니다.", MessageType.Info);
        }

        private void DrawParallaxSection()
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                GUILayout.Label("1. 배경 프리셋 · 패럴랙스 편집", EditorStyles.boldLabel);
                EditorGUILayout.HelpBox(
                    "만들어 둔 모든 배경을 씬 안에 프리셋으로 준비하고 한 개만 표시합니다. " +
                    "배경을 바꿨다가 돌아와도 레이어별 위치·크기·색·속도 수정값이 유지됩니다.",
                    MessageType.None);

                int categoryIndex = GetCategoryIndex(parallaxCategories, selectedParallaxCategory);
                int nextCategoryIndex = EditorGUILayout.Popup(
                    "배경 카테고리",
                    categoryIndex,
                    parallaxCategories.ToArray());
                if (nextCategoryIndex >= 0 && nextCategoryIndex < parallaxCategories.Count &&
                    nextCategoryIndex != categoryIndex)
                {
                    selectedParallaxCategory = parallaxCategories[nextCategoryIndex];
                    selectedParallaxSetKey = string.Empty;
                }

                var visibleSets = new List<ParallaxBackgroundSet>();
                var visibleLabels = new List<string>();
                for (int i = 0; i < parallaxSets.Count; i++)
                {
                    ParallaxBackgroundSet candidate = parallaxSets[i];
                    if (selectedParallaxCategory != AllCategoryName &&
                        candidate.Category != selectedParallaxCategory)
                    {
                        continue;
                    }

                    visibleSets.Add(candidate);
                    visibleLabels.Add(candidate.IsComplete
                        ? candidate.DisplayName + (candidate.IsSingleLayer ? " · 단일" : " · 3장")
                        : candidate.DisplayName + " (레이어 누락)");
                }

                if (visibleSets.Count == 0)
                {
                    EditorGUILayout.HelpBox(
                        "완성된 배경 세트를 찾을 수 없습니다. Parallax 폴더에 *_Far, *_Mid, *_Near PNG를 넣으세요.",
                        MessageType.Warning);
                    if (GUILayout.Button("배경 세트 다시 찾기"))
                    {
                        RefreshAssetCatalogs(true);
                    }

                    return;
                }

                int setIndex = 0;
                for (int i = 0; i < visibleSets.Count; i++)
                {
                    if (visibleSets[i].Key == selectedParallaxSetKey)
                    {
                        setIndex = i;
                        break;
                    }
                }

                int nextSetIndex = EditorGUILayout.Popup("배경 세트", setIndex, visibleLabels.ToArray());
                nextSetIndex = Mathf.Clamp(nextSetIndex, 0, visibleSets.Count - 1);
                ParallaxBackgroundSet selectedSet = visibleSets[nextSetIndex];
                selectedParallaxSetKey = selectedSet.Key;

                using (new EditorGUILayout.HorizontalScope())
                {
                    DrawSpritePreviewCard(selectedSet.Far, "Far", 88f);
                    if (!selectedSet.IsSingleLayer)
                    {
                        DrawSpritePreviewCard(selectedSet.Mid, "Mid", 88f);
                        DrawSpritePreviewCard(selectedSet.Near, "Near", 88f);
                    }
                }

                if (!selectedSet.IsComplete)
                {
                    EditorGUILayout.HelpBox("이 세트는 Far / Mid / Near 중 일부가 없습니다.", MessageType.Warning);
                }

                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUI.DisabledScope(
                               !selectedSet.IsComplete ||
                               backgroundRenderer == null ||
                               mapDefinition == null ||
                               sceneCamera == null))
                    {
                        if (GUILayout.Button("선택 배경 활성화", GUILayout.Height(32f)))
                        {
                            ApplyParallaxSet(selectedSet);
                        }
                    }

                    if (GUILayout.Button("모든 배경 씬에 준비", GUILayout.Height(32f)))
                    {
                        EnsureAllBackgroundVariants(true);
                    }
                }

                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("목록 새로고침"))
                    {
                        RefreshAssetCatalogs(true);
                    }

                    using (new EditorGUI.DisabledScope(GetActiveBackgroundVariant() == null))
                    {
                        if (GUILayout.Button("활성 배경 전체 맞춤"))
                        {
                            FitBackgroundToCamera();
                        }
                    }
                }

                DrawActiveBackgroundVariantEditor();
            }
        }

        private void EnsureAllBackgroundVariants(bool showStatus)
        {
            if (backgroundRenderer == null || sceneCamera == null)
            {
                if (showStatus)
                {
                    SetStatus("이 씬의 배경 루트와 Camera를 먼저 준비하세요.", MessageType.Warning);
                }

                return;
            }

            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Prepare All Map Backgrounds");
            List<MapBackgroundVariant2D> variants =
                MapBackgroundVariantEditorService.EnsureAllVariants(backgroundRenderer, sceneCamera, true);
            MapBackgroundVariant2D active =
                MapBackgroundVariantEditorService.FindActiveVariant(backgroundRenderer);
            if (active != null)
            {
                MapBackgroundVariantEditorService.ActivateVariant(backgroundRenderer, active, true);
                SyncActiveVariantToMapData(active);
            }

            Undo.CollapseUndoOperations(undoGroup);
            MarkSceneDirty(backgroundRenderer.gameObject.scene);
            SceneView.RepaintAll();
            Repaint();
            if (showStatus)
            {
                SetStatus(
                    $"배경 {variants.Count}개를 씬에 준비했습니다. 한 개만 표시되며 각 수정값은 따로 유지됩니다.",
                    variants.Count >= 12 ? MessageType.Info : MessageType.Warning);
            }
        }

        private MapBackgroundVariant2D GetActiveBackgroundVariant()
        {
            return backgroundRenderer == null
                ? null
                : MapBackgroundVariantEditorService.FindActiveVariant(backgroundRenderer);
        }

        private void DrawActiveBackgroundVariantEditor()
        {
            if (backgroundRenderer == null)
            {
                return;
            }

            List<MapBackgroundVariant2D> variants =
                MapBackgroundVariantEditorService.FindVariants(backgroundRenderer);
            if (variants.Count == 0)
            {
                EditorGUILayout.HelpBox(
                    "'모든 배경 씬에 준비'를 누르면 현재 배경을 보존한 채 전체 프리셋을 만듭니다.",
                    MessageType.Info);
                return;
            }

            MapBackgroundVariant2D active = GetActiveBackgroundVariant();
            if (active == null)
            {
                EditorGUILayout.HelpBox("활성 배경 프리셋이 없습니다.", MessageType.Warning);
                return;
            }

            showBackgroundLayerEditor = EditorGUILayout.Foldout(
                showBackgroundLayerEditor,
                $"활성 배경 수정 · {active.DisplayName} ({variants.Count}개 준비됨)",
                true);
            if (!showBackgroundLayerEditor)
            {
                return;
            }

            List<SpriteRenderer> renderers = MapBackgroundVariantEditorService.GetRenderers(active);
            if (renderers.Count == 0)
            {
                EditorGUILayout.HelpBox("활성 배경에 편집할 Renderer가 없습니다.", MessageType.Warning);
                return;
            }

            selectedBackgroundLayerIndex = Mathf.Clamp(
                selectedBackgroundLayerIndex,
                0,
                renderers.Count - 1);
            string[] labels = active.IsSingleLayer
                ? new[] { "Single" }
                : new[] { "Far", "Mid", "Near" };
            selectedBackgroundLayerIndex = GUILayout.Toolbar(
                selectedBackgroundLayerIndex,
                labels,
                GUILayout.Height(24f));

            SpriteRenderer renderer = renderers[selectedBackgroundLayerIndex];
            if (renderer != null)
            {
                DrawBackgroundLayerEditor(active, renderer, labels[selectedBackgroundLayerIndex]);
            }
        }

        private void DrawBackgroundLayerEditor(
            MapBackgroundVariant2D variant,
            SpriteRenderer renderer,
            string layerLabel)
        {
            Transform layerTransform = renderer.transform;
            ParallaxLayer2D motion = renderer.GetComponent<ParallaxLayer2D>();
            DrawAssetPreview(renderer.sprite, 82f);

            EditorGUI.BeginChangeCheck();
            Sprite sprite = (Sprite)EditorGUILayout.ObjectField("Sprite", renderer.sprite, typeof(Sprite), false);
            bool layerEnabled = EditorGUILayout.Toggle("표시", renderer.enabled);
            Color tint = EditorGUILayout.ColorField("색상", renderer.color);
            Vector3 position = EditorGUILayout.Vector3Field("위치", layerTransform.position);
            float rotation = EditorGUILayout.FloatField("회전 Z", layerTransform.eulerAngles.z);
            Vector3 scale = EditorGUILayout.Vector3Field("크기", layerTransform.localScale);
            int sortingOrder = EditorGUILayout.IntField("정렬 순서", renderer.sortingOrder);
            float horizontalFactor = motion != null
                ? EditorGUILayout.Slider("가로 패럴랙스", motion.HorizontalFactor, 0f, 1f)
                : 0f;
            float verticalFactor = motion != null
                ? EditorGUILayout.Slider("세로 패럴랙스", motion.VerticalFactor, 0f, 1f)
                : 0f;
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObjects(
                    motion != null
                        ? new Object[] { renderer, layerTransform, motion }
                        : new Object[] { renderer, layerTransform },
                    "Edit Background Layer");
                renderer.sprite = sprite;
                renderer.enabled = layerEnabled;
                renderer.color = tint;
                layerTransform.position = position;
                layerTransform.rotation = Quaternion.Euler(0f, 0f, rotation);
                layerTransform.localScale = scale;
                renderer.sortingOrder = sortingOrder;
                if (motion != null)
                {
                    motion.Configure(
                        sceneCamera != null ? sceneCamera.transform : null,
                        horizontalFactor,
                        verticalFactor);
                }

                SyncActiveVariantToMapData(variant);
                RecordPrefabInstanceOverrides(renderer.gameObject);
                MarkSceneDirty(renderer.gameObject.scene);
                SceneView.RepaintAll();
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("이 레이어 선택"))
                {
                    Selection.activeGameObject = renderer.gameObject;
                    FrameSelection();
                }

                if (GUILayout.Button("카메라에 맞춤"))
                {
                    FitRendererToCamera(renderer, true);
                    if (motion != null)
                    {
                        motion.CaptureOrigin();
                    }

                    MarkSceneDirty(renderer.gameObject.scene);
                }

                if (GUILayout.Button("레이어 기본값"))
                {
                    ResetBackgroundLayer(renderer, layerLabel);
                    SyncActiveVariantToMapData(variant);
                }
            }
        }

        private void ResetBackgroundLayer(SpriteRenderer renderer, string layerLabel)
        {
            if (renderer == null)
            {
                return;
            }

            ParallaxLayer2D motion = renderer.GetComponent<ParallaxLayer2D>();
            Transform target = renderer.transform;
            Undo.RecordObjects(
                motion != null
                    ? new Object[] { renderer, target, motion }
                    : new Object[] { renderer, target },
                "Reset Background Layer");

            float z = string.Equals(layerLabel, "Far", StringComparison.OrdinalIgnoreCase) ||
                      string.Equals(layerLabel, "Single", StringComparison.OrdinalIgnoreCase)
                ? 2f
                : string.Equals(layerLabel, "Mid", StringComparison.OrdinalIgnoreCase) ? 1f : 0f;
            int order = z >= 2f ? -100 : z >= 1f ? -90 : -80;
            float horizontal = z >= 2f ? 0.05f : z >= 1f ? 0.18f : 0.35f;
            float vertical = z >= 2f ? 0.02f : z >= 1f ? 0.06f : 0.12f;
            Vector3 cameraPosition = sceneCamera != null ? sceneCamera.transform.position : Vector3.zero;
            target.position = new Vector3(cameraPosition.x, cameraPosition.y, z);
            target.rotation = Quaternion.identity;
            target.localScale = Vector3.one;
            renderer.color = Color.white;
            renderer.enabled = true;
            renderer.sortingOrder = order;
            FitRendererToCamera(renderer, false);
            if (motion != null)
            {
                motion.Configure(sceneCamera != null ? sceneCamera.transform : null, horizontal, vertical);
            }

            RecordPrefabInstanceOverrides(renderer.gameObject);
            MarkSceneDirty(renderer.gameObject.scene);
            SceneView.RepaintAll();
        }

        private void SyncActiveVariantToMapData(MapBackgroundVariant2D variant)
        {
            if (variant == null || variant.Far == null || variant.Far.sprite == null)
            {
                return;
            }

            Sprite far = variant.Far.sprite;
            backgroundSprite = far;
            if (backgroundRenderer != null)
            {
                Undo.RecordObject(backgroundRenderer, "Synchronize Active Background");
                backgroundRenderer.sprite = far;
                backgroundRenderer.enabled = false;
                backgroundRenderer.sortingOrder = -100;
                EditorUtility.SetDirty(backgroundRenderer);
            }

            if (mapDefinition != null)
            {
                if (!ownsSceneMapDefinition)
                {
                    Undo.RecordObject(mapDefinition, "Synchronize Map Background Data");
                }

                if (variant.IsSingleLayer)
                {
                    SetMapBackgroundData(far, far);
                }
                else if (variant.Mid != null && variant.Near != null)
                {
                    SetMapBackgroundData(far, far, variant.Mid.sprite, variant.Near.sprite);
                }

                if (!ownsSceneMapDefinition)
                {
                    EditorUtility.SetDirty(mapDefinition);
                }
            }
        }

        private void DrawObjectCatalogSection(float paletteHeight, float availableWidth)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label("오브젝트 팔레트", EditorStyles.boldLabel);
                    GUILayout.FlexibleSpace();
                    GUILayout.Label(
                        placementSource is Sprite
                            ? $"선택: {HumanizeName(placementSource.name)}"
                            : "썸네일을 눌러 선택",
                        EditorStyles.miniLabel);
                }

                using (new EditorGUILayout.HorizontalScope())
                {
                    catalogSearch = EditorGUILayout.TextField("검색", catalogSearch, GUILayout.MinWidth(180f));
                    if (GUILayout.Button("지우기", GUILayout.Width(52f)))
                    {
                        catalogSearch = string.Empty;
                        GUI.FocusControl(null);
                    }
                }

                string selectedTheme = GetSelectedParallaxThemeName();
                string appliedTheme = GetAppliedParallaxThemeName();
                string recommendationTheme = string.IsNullOrEmpty(appliedTheme) ? selectedTheme : appliedTheme;
                using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
                {
                    using (new EditorGUILayout.VerticalScope(GUILayout.MinWidth(210f)))
                    {
                        GUILayout.Label("배경 테마 매칭", EditorStyles.miniBoldLabel);
                        DrawCompactThemeState(
                            "현재 적용",
                            string.IsNullOrEmpty(appliedTheme) ? "알 수 없음 / 단일 배경" : HumanizeName(appliedTheme));
                        DrawCompactThemeState(
                            "선택 후보",
                            string.IsNullOrEmpty(selectedTheme) ? "선택 없음" : HumanizeName(selectedTheme));
                    }

                    using (new EditorGUILayout.VerticalScope(GUILayout.Width(300f)))
                    {
                        EditorGUI.BeginChangeCheck();
                        recommendedThemeOnly = EditorGUILayout.ToggleLeft(
                            "현재 적용 배경의 추천 테마만 보기",
                            recommendedThemeOnly);
                        if (EditorGUI.EndChangeCheck() && recommendedThemeOnly)
                        {
                            selectedCatalogCategory = AllCategoryName;
                            catalogScrollPosition = Vector2.zero;
                        }

                        catalogMaterialFilter = (CatalogMaterialFilter)GUILayout.Toolbar(
                            (int)catalogMaterialFilter,
                            new[] { "전체", "길 블록", "설치물" });
                    }
                }

                using (new EditorGUILayout.HorizontalScope())
                {
                    int categoryIndex = GetCategoryIndex(catalogCategories, selectedCatalogCategory);
                    int nextCategoryIndex = EditorGUILayout.Popup(
                        "카테고리",
                        categoryIndex,
                        catalogCategories.ToArray());
                    if (nextCategoryIndex >= 0 && nextCategoryIndex < catalogCategories.Count)
                    {
                        selectedCatalogCategory = catalogCategories[nextCategoryIndex];
                    }

                    using (new EditorGUI.DisabledScope(!(placementSource is Sprite)))
                    {
                        Color previous = GUI.backgroundColor;
                        GUI.backgroundColor = placementMode
                            ? new Color(1f, 0.67f, 0.42f)
                            : new Color(0.45f, 0.9f, 0.65f);
                        if (GUILayout.Button(
                                placementMode ? "배치 모드 종료 (Esc)" : "선택 항목 배치 시작",
                                GUILayout.Width(170f),
                                GUILayout.Height(24f)))
                        {
                            SetPlacementMode(!placementMode);
                        }

                        GUI.backgroundColor = previous;
                    }
                }

                var visibleEntries = new List<CatalogSpriteEntry>();
                string search = string.IsNullOrWhiteSpace(catalogSearch)
                    ? string.Empty
                    : catalogSearch.Trim().ToLowerInvariant();
                for (int i = 0; i < catalogSprites.Count; i++)
                {
                    CatalogSpriteEntry entry = catalogSprites[i];
                    if (recommendedThemeOnly && !IsRecommendedForTheme(entry, recommendationTheme))
                    {
                        continue;
                    }

                    if (catalogMaterialFilter == CatalogMaterialFilter.Blocks &&
                        entry.MaterialKind != CatalogMaterialKind.Blocks)
                    {
                        continue;
                    }

                    if (catalogMaterialFilter == CatalogMaterialFilter.Props &&
                        entry.MaterialKind != CatalogMaterialKind.Props)
                    {
                        continue;
                    }

                    if (selectedCatalogCategory != AllCategoryName &&
                        entry.Category != selectedCatalogCategory)
                    {
                        continue;
                    }

                    if (search.Length > 0 && !entry.SearchText.Contains(search))
                    {
                        continue;
                    }

                    visibleEntries.Add(entry);
                }

                visibleEntries.Sort((left, right) =>
                {
                    bool leftRecommended = IsRecommendedForTheme(left, recommendationTheme);
                    bool rightRecommended = IsRecommendedForTheme(right, recommendationTheme);
                    if (leftRecommended != rightRecommended)
                    {
                        return leftRecommended ? -1 : 1;
                    }

                    int kindComparison = left.MaterialKind.CompareTo(right.MaterialKind);
                    if (kindComparison != 0)
                    {
                        return kindComparison;
                    }

                    int categoryComparison = string.Compare(
                        left.Category,
                        right.Category,
                        StringComparison.CurrentCultureIgnoreCase);
                    return categoryComparison != 0
                        ? categoryComparison
                        : string.Compare(left.Sprite.name, right.Sprite.name, StringComparison.OrdinalIgnoreCase);
                });

                int recommendedCount = 0;
                for (int i = 0; i < catalogSprites.Count; i++)
                {
                    if (IsRecommendedForTheme(catalogSprites[i], recommendationTheme))
                    {
                        recommendedCount++;
                    }
                }

                EditorGUILayout.LabelField(
                    $"표시 {visibleEntries.Count}개 / 전체 {catalogSprites.Count}개 · 적용 테마 추천 {recommendedCount}개",
                    EditorStyles.miniLabel);

                if (catalogSprites.Count == 0)
                {
                    EditorGUILayout.HelpBox(
                        "MapObjects 또는 Tiles 폴더에서 배치 가능한 Sprite를 찾지 못했습니다. 아래 버튼으로 다시 임포트하세요.",
                        MessageType.Warning);
                }
                else if (visibleEntries.Count == 0)
                {
                    EditorGUILayout.HelpBox("검색 조건에 맞는 오브젝트가 없습니다.", MessageType.Info);
                }

                catalogScrollPosition = EditorGUILayout.BeginScrollView(
                    catalogScrollPosition,
                    false,
                    true,
                    GUILayout.Height(paletteHeight));
                const float tileWidth = 124f;
                int columns = Mathf.Max(2, Mathf.FloorToInt((availableWidth - 34f) / (tileWidth + 4f)));
                for (int start = 0; start < visibleEntries.Count; start += columns)
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        for (int column = 0; column < columns; column++)
                        {
                            int itemIndex = start + column;
                            if (itemIndex < visibleEntries.Count)
                            {
                                DrawCatalogTile(visibleEntries[itemIndex], tileWidth);
                            }
                            else
                            {
                                GUILayout.Space(tileWidth);
                            }
                        }
                    }
                }

                EditorGUILayout.EndScrollView();

                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("아틀라스 재임포트 + 팔레트 새로고침"))
                    {
                        int imported = PixelArtTextureImporter.ReimportPixelArtAssets();
                        assetCatalogsDirty = true;
                        RefreshAssetCatalogs(true);
                        SetStatus($"도트 이미지 {imported}개를 재임포트하고 팔레트를 갱신했습니다.", MessageType.Info);
                    }

                    using (new EditorGUI.DisabledScope(!(placementSource is Sprite)))
                    {
                        if (GUILayout.Button("현재 Sprite 찾기", GUILayout.Width(126f)))
                        {
                            EditorGUIUtility.PingObject(placementSource);
                        }
                    }
                }

            }
        }

        private void RestoreDamagedBlockMap()
        {
            try
            {
                GameObject currentRoot = FindSceneObject(MapContentPersistence.BlockMapRootName);
                if (currentRoot != null &&
                    MapContentPersistence.IsBlockMapStructureValid(currentRoot, out _))
                {
                    Tilemap currentTilemap = currentRoot.GetComponentInChildren<Tilemap>(true);
                    Selection.activeGameObject = currentTilemap != null
                        ? currentTilemap.gameObject
                        : currentRoot;
                    FrameSelection();
                    SetStatus("현재 길 Tilemap 구조는 정상입니다. 기존 배치를 그대로 유지했습니다.", MessageType.Info);
                    return;
                }

                if (!MapContentPersistence.TryRestoreActiveSceneBlockMap(true, out Transform restoredRoot) ||
                    restoredRoot == null)
                {
                    SetStatus("유효한 길 백업을 찾지 못해 기존 오브젝트를 변경하지 않았습니다.", MessageType.Error);
                    return;
                }

                RefreshReferences(false);
                Tilemap restoredTilemap = restoredRoot.GetComponentInChildren<Tilemap>(true);
                Selection.activeGameObject = restoredTilemap != null
                    ? restoredTilemap.gameObject
                    : restoredRoot.gameObject;
                FrameSelection();
                SetStatus("손상된 길을 검증된 백업에서 복구했습니다. 저장하면 씬 전용 백업도 갱신됩니다.", MessageType.Info);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                SetStatus("길 복구 실패: " + exception.Message, MessageType.Error);
            }
        }

        private static void DrawCompactThemeState(string label, string value)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(label, EditorStyles.miniLabel, GUILayout.Width(62f));
                GUILayout.Label(value, EditorStyles.miniBoldLabel, GUILayout.MinWidth(110f));
            }
        }

        private void DrawBackgroundSection()
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                showSingleBackground = EditorGUILayout.Foldout(
                    showSingleBackground,
                    "단일 이미지 배경 (선택 사항)",
                    true);
                if (!showSingleBackground)
                {
                    return;
                }

                if (HasParallaxLayers())
                {
                    EditorGUILayout.HelpBox(
                        "현재 3-레이어 패럴랙스가 적용되어 있습니다. 단일 배경을 적용하면 Far / Mid / Near 레이어를 제거하고 한 장 배경으로 전환합니다.",
                        MessageType.Warning);
                }

                EditorGUILayout.HelpBox(
                    "Project의 Sprite를 끌어 넣거나 외부 이미지를 가져온 뒤 적용하세요. " +
                    "씬과 Map 데이터가 함께 바뀌므로 Play에서도 되돌아가지 않습니다.",
                    MessageType.None);

                mapDefinition = (MapDefinition)EditorGUILayout.ObjectField(
                    "맵 데이터",
                    mapDefinition,
                    typeof(MapDefinition),
                    false);

                EditorGUI.BeginChangeCheck();
                backgroundSprite = (Sprite)EditorGUILayout.ObjectField(
                    "배경 Sprite",
                    backgroundSprite,
                    typeof(Sprite),
                    false);
                if (EditorGUI.EndChangeCheck() && backgroundSprite != null)
                {
                    SetStatus("새 배경을 선택했습니다. '주 배경 적용'을 눌러 반영하세요.", MessageType.Info);
                }

                DrawAssetPreview(backgroundSprite, 135f);

                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUI.DisabledScope(backgroundSprite == null || backgroundRenderer == null || mapDefinition == null))
                    {
                        if (GUILayout.Button("주 배경 적용", GUILayout.Height(30f)))
                        {
                            ApplyBackground();
                        }
                    }

                    if (GUILayout.Button("외부 이미지 가져오기", GUILayout.Height(30f)))
                    {
                        ImportExternalBackground();
                    }
                }

                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUI.DisabledScope(backgroundRenderer == null || backgroundRenderer.sprite == null))
                    {
                        if (GUILayout.Button("카메라에 맞춤 (화면 채우기)"))
                        {
                            FitBackgroundToCamera();
                        }

                        if (GUILayout.Button("배경 오브젝트 선택"))
                        {
                            Selection.activeGameObject = backgroundRenderer.gameObject;
                            FrameSelection();
                        }
                    }
                }

                if (backgroundRenderer != null &&
                    backgroundRenderer.enabled &&
                    GetActiveBackgroundVariant() == null)
                {
                    EditorGUI.BeginChangeCheck();
                    Color tint = EditorGUILayout.ColorField("배경 색상", backgroundRenderer.color);
                    Vector3 position = EditorGUILayout.Vector3Field("배경 위치", backgroundRenderer.transform.position);
                    Vector3 scale = EditorGUILayout.Vector3Field("배경 크기", backgroundRenderer.transform.localScale);
                    if (EditorGUI.EndChangeCheck())
                    {
                        Undo.RecordObjects(
                            new Object[] { backgroundRenderer, backgroundRenderer.transform },
                            "Edit Map Background");
                        backgroundRenderer.color = tint;
                        backgroundRenderer.transform.position = position;
                        backgroundRenderer.transform.localScale = scale;
                        EditorSceneManager.MarkSceneDirty(backgroundRenderer.gameObject.scene);
                    }
                }

            }
        }

        private void DrawPlacementSection()
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                GUILayout.Label("3. 배치 세부 설정", EditorStyles.boldLabel);
                EditorGUILayout.HelpBox(
                    "Sprite 또는 Prefab을 넣을 수 있습니다. '씬 클릭 배치'를 켜면 Scene 창에서 " +
                    "왼쪽 클릭으로 계속 놓고, Esc 또는 오른쪽 클릭으로 끝냅니다.",
                    MessageType.None);

                placementSource = EditorGUILayout.ObjectField(
                    "Sprite / Prefab",
                    placementSource,
                    typeof(Object),
                    false);
                DrawAssetPreview(placementSource, 105f);

                bool validSource = TryResolvePlacementSource(out _, out _);
                if (placementSource != null && !validSource)
                {
                    EditorGUILayout.HelpBox("Sprite, Texture2D 또는 Project의 Prefab만 배치할 수 있습니다.", MessageType.Warning);
                }

                placedObjectName = EditorGUILayout.TextField("생성 이름 (선택)", placedObjectName);
                placedObjectScale = EditorGUILayout.Vector3Field("기본 크기", placedObjectScale);
                placementZ = EditorGUILayout.FloatField("Z 위치", placementZ);
                colliderChoice = (ColliderChoice)EditorGUILayout.Popup(
                    "충돌",
                    (int)colliderChoice,
                    new[] { "없음", "사각형 충돌", "스프라이트 외곽 충돌" });
                snapChoice = (SnapChoice)EditorGUILayout.Popup(
                    "스냅",
                    (int)snapChoice,
                    new[] { "사용 안 함", "맵 블록 Grid", "직접 간격 지정" });
                if (snapChoice == SnapChoice.CustomStep)
                {
                    customSnapStep = Mathf.Max(0.01f, EditorGUILayout.FloatField("스냅 간격", customSnapStep));
                }

                GUILayout.Label("정렬 프리셋", EditorStyles.miniBoldLabel);
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("뒷장식 0")) placementSortingOrder = 0;
                    if (GUILayout.Button("월드 12")) placementSortingOrder = 12;
                    if (GUILayout.Button("전경 30")) placementSortingOrder = 30;
                }

                placementSortingOrder = EditorGUILayout.IntField("정렬 순서", placementSortingOrder);
                EditorGUILayout.LabelField("참고", "길 10 / 적 18 / 플레이어 20", EditorStyles.miniLabel);

                using (new EditorGUI.DisabledScope(!validSource || backgroundRenderer == null))
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("Scene 중앙에 1개 배치", GUILayout.Height(32f)))
                    {
                        PlaceAtSceneViewCenter();
                    }

                    Color previous = GUI.backgroundColor;
                    GUI.backgroundColor = placementMode ? new Color(1f, 0.65f, 0.45f) : new Color(0.45f, 0.9f, 0.65f);
                    if (GUILayout.Button(placementMode ? "클릭 배치 종료" : "씬 클릭 배치 시작", GUILayout.Height(32f)))
                    {
                        bool startPlacement = !placementMode;
                        SetPlacementMode(startPlacement);
                        if (!startPlacement)
                        {
                            SetStatus("클릭 배치를 종료했습니다.", MessageType.Info);
                        }
                    }

                    GUI.backgroundColor = previous;
                }

                if (placementMode)
                {
                    EditorGUILayout.HelpBox("배치 모드 활성화: Scene 창 왼쪽 클릭 = 배치, Esc/오른쪽 클릭 = 종료", MessageType.Info);
                }
            }
        }

        private bool TryGetBackgroundLayer(
            GameObject target,
            out MapBackgroundVariant2D variant,
            out SpriteRenderer renderer)
        {
            variant = null;
            renderer = null;
            if (target == null || backgroundRenderer == null)
            {
                return false;
            }

            variant = target.GetComponentInParent<MapBackgroundVariant2D>();
            renderer = target.GetComponent<SpriteRenderer>();
            return variant != null &&
                   renderer != null &&
                   variant.gameObject.activeInHierarchy &&
                   variant.transform.IsChildOf(backgroundRenderer.transform);
        }

        private void DrawSelectedObjectSection()
        {
            GameObject selected = Selection.activeGameObject;
            if (TryGetBackgroundLayer(selected, out MapBackgroundVariant2D selectedVariant, out SpriteRenderer layer))
            {
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    string label = layer == selectedVariant.Far
                        ? (selectedVariant.IsSingleLayer ? "Single" : "Far")
                        : layer == selectedVariant.Mid ? "Mid" : "Near";
                    GUILayout.Label("선택한 배경 레이어 수정", EditorStyles.boldLabel);
                    EditorGUILayout.LabelField("배경", selectedVariant.DisplayName);
                    DrawBackgroundLayerEditor(selectedVariant, layer, label);
                }

                return;
            }

            Transform root = MapContentPersistence.FindUserObjectsRoot();
            if (root == null || selected == null || selected.transform == root || !selected.transform.IsChildOf(root))
            {
                return;
            }

            GameObject topLevel = GetTopLevelPlacedObject(selected.transform, root);
            if (topLevel != null && topLevel != selected)
            {
                selected = topLevel;
                Selection.activeGameObject = selected;
            }

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                GUILayout.Label("4. 선택 오브젝트 빠른 편집", EditorStyles.boldLabel);
                EditorGUILayout.LabelField("선택", selected.name);

                Transform selectedTransform = selected.transform;
                EditorGUI.BeginChangeCheck();
                string newName = EditorGUILayout.TextField("이름", selected.name);
                Vector3 position = EditorGUILayout.Vector3Field("위치", selectedTransform.position);
                float rotation = EditorGUILayout.FloatField("회전 Z", selectedTransform.eulerAngles.z);
                Vector3 scale = EditorGUILayout.Vector3Field("크기", selectedTransform.localScale);
                int order = EditorGUILayout.IntField("정렬 순서", GetSortingOrder(selected));
                SpriteRenderer primaryRenderer = selected.GetComponent<SpriteRenderer>();
                if (primaryRenderer == null)
                {
                    primaryRenderer = selected.GetComponentInChildren<SpriteRenderer>(true);
                }

                Sprite editedSprite = primaryRenderer != null
                    ? (Sprite)EditorGUILayout.ObjectField("Sprite", primaryRenderer.sprite, typeof(Sprite), false)
                    : null;
                Color tint = primaryRenderer != null
                    ? EditorGUILayout.ColorField("색상", primaryRenderer.color)
                    : Color.white;
                bool flipX = primaryRenderer != null && EditorGUILayout.Toggle("좌우 반전", primaryRenderer.flipX);
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(selected, "Edit Placed Object");
                    Undo.RecordObject(selectedTransform, "Edit Placed Object Transform");
                    if (primaryRenderer != null)
                    {
                        Undo.RecordObject(primaryRenderer, "Edit Placed Object Sprite");
                    }

                    selected.name = newName;
                    selectedTransform.position = position;
                    selectedTransform.rotation = Quaternion.Euler(0f, 0f, rotation);
                    selectedTransform.localScale = scale;
                    SetSortingOrder(selected, order);
                    if (primaryRenderer != null)
                    {
                        primaryRenderer.sprite = editedSprite;
                        primaryRenderer.color = tint;
                        primaryRenderer.flipX = flipX;
                        RecordPrefabInstanceOverrides(primaryRenderer.gameObject);
                    }

                    RecordPrefabInstanceOverrides(selected);
                    MarkSceneDirty(selected.scene);
                }

                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("화면 중앙에 보기"))
                    {
                        FrameSelection();
                    }

                    if (selected.GetComponent<Collider2D>() == null)
                    {
                        if (GUILayout.Button("Box 충돌 추가"))
                        {
                            Undo.AddComponent<BoxCollider2D>(selected);
                            MarkSceneDirty(selected.scene);
                        }
                    }
                    else if (GUILayout.Button("충돌 제거"))
                    {
                        Collider2D[] colliders = selected.GetComponents<Collider2D>();
                        for (int i = 0; i < colliders.Length; i++)
                        {
                            Undo.DestroyObjectImmediate(colliders[i]);
                        }

                        MarkSceneDirty(selected.scene);
                    }

                    if (GUILayout.Button("선택 삭제"))
                    {
                        Scene selectedScene = selected.scene;
                        Undo.DestroyObjectImmediate(selected);
                        MarkSceneDirty(selectedScene);
                        SetStatus("선택한 배치 오브젝트를 삭제했습니다.", MessageType.Info);
                    }
                }
            }
        }

        private void DrawPlacedObjectList()
        {
            Transform root = MapContentPersistence.FindUserObjectsRoot();
            int count = root == null ? 0 : root.childCount;

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                GUILayout.Label($"배치된 오브젝트 ({count})", EditorStyles.boldLabel);
                if (root == null)
                {
                    EditorGUILayout.HelpBox("참조 새로고침을 눌러 User Objects 루트를 만드세요.", MessageType.Info);
                    return;
                }

                if (count == 0)
                {
                    EditorGUILayout.LabelField("아직 배치한 오브젝트가 없습니다.", EditorStyles.miniLabel);
                    return;
                }

                int shown = Mathf.Min(count, 12);
                for (int i = 0; i < shown; i++)
                {
                    Transform child = root.GetChild(i);
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        if (GUILayout.Button(child.name, EditorStyles.miniButtonLeft))
                        {
                            Selection.activeGameObject = child.gameObject;
                            FrameSelection();
                        }

                        GUILayout.Label(
                            $"({child.position.x:0.##}, {child.position.y:0.##})",
                            EditorStyles.miniLabel,
                            GUILayout.Width(92f));
                    }
                }

                if (count > shown)
                {
                    EditorGUILayout.LabelField($"외 {count - shown}개", EditorStyles.miniLabel);
                }
            }
        }

        private void DrawQuickTools()
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                GUILayout.Label("길·검증 빠른 도구", EditorStyles.boldLabel);
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("길 Tilemap 선택"))
                    {
                        GameObject tilemapObject = FindSceneObject(PathTilemapName);
                        if (tilemapObject != null)
                        {
                            Selection.activeGameObject = tilemapObject;
                            FrameSelection();
                        }
                        else
                        {
                            SetStatus("Solid Path Blocks Tilemap을 찾을 수 없습니다.", MessageType.Warning);
                        }
                    }

                    if (GUILayout.Button("Tile Palette 열기"))
                    {
                        EditorApplication.ExecuteMenuItem("Window/2D/Tile Palette");
                    }

                    if (GUILayout.Button("데모 검증"))
                    {
                        try
                        {
                            DemoProjectValidator.ValidateFromCommandLine();
                            SetStatus("데모 구조 검증을 통과했습니다.", MessageType.Info);
                        }
                        catch (Exception exception)
                        {
                            Debug.LogException(exception);
                            SetStatus("검증 실패: " + exception.Message, MessageType.Error);
                        }
                    }
                }

                if (GUILayout.Button("손상된 길 안전 복구", GUILayout.Height(28f)))
                {
                    RestoreDamagedBlockMap();
                }
            }
        }

        private void RefreshAssetCatalogs(bool force)
        {
            if (!force && !assetCatalogsDirty)
            {
                return;
            }

            RebuildObjectCatalog();
            RebuildParallaxCatalog();
            assetCatalogsDirty = false;
        }

        private void RebuildObjectCatalog()
        {
            catalogSprites.Clear();
            catalogCategories.Clear();
            catalogCategories.Add(AllCategoryName);

            string[] textureGuids = AssetDatabase.FindAssets(
                "t:Texture2D",
                new[] { MapObjectArtFolder, MapTileArtFolder });
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < textureGuids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(textureGuids[i]).Replace('\\', '/');
                if (!path.EndsWith(".png", StringComparison.OrdinalIgnoreCase) || !paths.Add(path))
                {
                    continue;
                }

                string category = GetObjectCategory(path);
                CatalogMaterialKind materialKind = path.StartsWith(
                    MapTileArtFolder + "/",
                    StringComparison.OrdinalIgnoreCase)
                    ? CatalogMaterialKind.Blocks
                    : CatalogMaterialKind.Props;
                bool isThemeAsset = TryGetThemeName(path, out string themeName);
                if (!catalogCategories.Contains(category))
                {
                    catalogCategories.Add(category);
                }

                Object[] assets = AssetDatabase.LoadAllAssetsAtPath(path);
                for (int assetIndex = 0; assetIndex < assets.Length; assetIndex++)
                {
                    if (!(assets[assetIndex] is Sprite sprite))
                    {
                        continue;
                    }

                    string humanName = HumanizeName(sprite.name);
                    catalogSprites.Add(new CatalogSpriteEntry
                    {
                        Sprite = sprite,
                        AssetPath = path,
                        Category = category,
                        ThemeName = themeName,
                        IsThemeAsset = isThemeAsset,
                        MaterialKind = materialKind,
                        SearchText = (humanName + " " + category + " " + themeName + " " +
                                      (materialKind == CatalogMaterialKind.Blocks ? "블록 길 blocks" : "설치물 소품 props") +
                                      " " + path).ToLowerInvariant()
                    });
                }
            }

            catalogCategories.Sort(1, catalogCategories.Count - 1, StringComparer.CurrentCultureIgnoreCase);
            catalogSprites.Sort((left, right) =>
            {
                int categoryComparison = string.Compare(
                    left.Category,
                    right.Category,
                    StringComparison.CurrentCultureIgnoreCase);
                if (categoryComparison != 0)
                {
                    return categoryComparison;
                }

                int pathComparison = string.Compare(
                    left.AssetPath,
                    right.AssetPath,
                    StringComparison.OrdinalIgnoreCase);
                return pathComparison != 0
                    ? pathComparison
                    : string.Compare(left.Sprite.name, right.Sprite.name, StringComparison.OrdinalIgnoreCase);
            });

            if (!catalogCategories.Contains(selectedCatalogCategory))
            {
                selectedCatalogCategory = AllCategoryName;
            }
        }

        private void RebuildParallaxCatalog()
        {
            parallaxSets.Clear();
            parallaxCategories.Clear();
            parallaxCategories.Add(AllCategoryName);

            string[] textureGuids = AssetDatabase.FindAssets("t:Texture2D", new[] { ParallaxArtFolder });
            var setsByKey = new Dictionary<string, ParallaxBackgroundSet>(StringComparer.OrdinalIgnoreCase);
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < textureGuids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(textureGuids[i]).Replace('\\', '/');
                if (!path.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ||
                    !paths.Add(path) ||
                    !TryParseParallaxPath(path, out string setKey, out string setName, out string layerName))
                {
                    continue;
                }

                if (!setsByKey.TryGetValue(setKey, out ParallaxBackgroundSet set))
                {
                    set = new ParallaxBackgroundSet
                    {
                        Key = setKey,
                        DisplayName = HumanizeName(setName),
                        ThemeName = setName,
                        Category = GetParallaxCategory(path, setName)
                    };
                    setsByKey.Add(setKey, set);
                }

                Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                if (string.Equals(layerName, "Far", StringComparison.OrdinalIgnoreCase))
                {
                    set.Far = sprite;
                }
                else if (string.Equals(layerName, "Mid", StringComparison.OrdinalIgnoreCase))
                {
                    set.Mid = sprite;
                }
                else
                {
                    set.Near = sprite;
                }
            }

            const string koreanSpringPath = EnvironmentArtFolder + "/KoreanSpringTown.png";
            Sprite koreanSpring = AssetDatabase.LoadAssetAtPath<Sprite>(koreanSpringPath);
            if (koreanSpring != null)
            {
                const string singleKey = EnvironmentArtFolder + "/KoreanSpringTown";
                setsByKey[singleKey] = new ParallaxBackgroundSet
                {
                    Key = singleKey,
                    DisplayName = "Korean Spring Town",
                    ThemeName = "KoreanSpringTown",
                    Category = "단일 배경",
                    IsSingleLayer = true,
                    Far = koreanSpring
                };
            }

            foreach (ParallaxBackgroundSet set in setsByKey.Values)
            {
                parallaxSets.Add(set);
                if (!parallaxCategories.Contains(set.Category))
                {
                    parallaxCategories.Add(set.Category);
                }
            }

            parallaxCategories.Sort(1, parallaxCategories.Count - 1, StringComparer.CurrentCultureIgnoreCase);
            parallaxSets.Sort((left, right) =>
            {
                if (left.IsComplete != right.IsComplete)
                {
                    return left.IsComplete ? -1 : 1;
                }

                int categoryComparison = string.Compare(
                    left.Category,
                    right.Category,
                    StringComparison.CurrentCultureIgnoreCase);
                return categoryComparison != 0
                    ? categoryComparison
                    : string.Compare(left.DisplayName, right.DisplayName, StringComparison.CurrentCultureIgnoreCase);
            });

            if (!parallaxCategories.Contains(selectedParallaxCategory))
            {
                selectedParallaxCategory = AllCategoryName;
            }

            bool selectedSetExists = false;
            for (int i = 0; i < parallaxSets.Count; i++)
            {
                if (parallaxSets[i].Key == selectedParallaxSetKey)
                {
                    selectedSetExists = true;
                    break;
                }
            }

            if (!selectedSetExists)
            {
                selectedParallaxSetKey = parallaxSets.Count > 0 ? parallaxSets[0].Key : string.Empty;
            }
        }

        private static string GetObjectCategory(string path)
        {
            if (TryGetThemeName(path, out string themeName))
            {
                string typeLabel = path.StartsWith(ThemeBlocksFolder, StringComparison.OrdinalIgnoreCase)
                    ? "길 블록"
                    : "설치물";
                return HumanizeName(themeName) + " · " + typeLabel;
            }

            if (string.Equals(path, StreetPropsPath, StringComparison.OrdinalIgnoreCase))
            {
                return "기본 거리 소품";
            }

            if (string.Equals(path, RoadBlocksPath, StringComparison.OrdinalIgnoreCase))
            {
                return "도로 블록";
            }

            if (path.StartsWith(MapObjectCatalogFolder, StringComparison.OrdinalIgnoreCase))
            {
                string relative = path.Substring(MapObjectCatalogFolder.Length);
                int slashIndex = relative.IndexOf('/');
                string categorySource = slashIndex >= 0
                    ? relative.Substring(0, slashIndex)
                    : Path.GetFileNameWithoutExtension(relative);
                return HumanizeName(categorySource);
            }

            return "기타 오브젝트";
        }

        private static bool TryGetThemeName(string path, out string themeName)
        {
            string root;
            if (path.StartsWith(ThemeBlocksFolder, StringComparison.OrdinalIgnoreCase))
            {
                root = ThemeBlocksFolder;
            }
            else if (path.StartsWith(ThemePropsFolder, StringComparison.OrdinalIgnoreCase))
            {
                root = ThemePropsFolder;
            }
            else
            {
                themeName = string.Empty;
                return false;
            }

            string relative = path.Substring(root.Length);
            int slashIndex = relative.IndexOf('/');
            if (slashIndex <= 0)
            {
                themeName = string.Empty;
                return false;
            }

            themeName = relative.Substring(0, slashIndex);
            return !string.IsNullOrWhiteSpace(themeName);
        }

        private static string GetParallaxCategory(string path, string setName)
        {
            if (!path.StartsWith(ParallaxCatalogFolder, StringComparison.OrdinalIgnoreCase))
            {
                return "기본 배경";
            }

            string relative = path.Substring(ParallaxCatalogFolder.Length);
            int slashIndex = relative.IndexOf('/');
            return HumanizeName(slashIndex >= 0 ? relative.Substring(0, slashIndex) : setName);
        }

        private static bool TryParseParallaxPath(
            string assetPath,
            out string setKey,
            out string setName,
            out string layerName)
        {
            string fileName = Path.GetFileNameWithoutExtension(assetPath);
            string[] layerSuffixes = { "_Far", "_Mid", "_Near" };
            for (int i = 0; i < layerSuffixes.Length; i++)
            {
                string suffix = layerSuffixes[i];
                if (!fileName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                setName = fileName.Substring(0, fileName.Length - suffix.Length);
                layerName = suffix.Substring(1);
                setKey = Path.GetDirectoryName(assetPath)?.Replace('\\', '/') + "/" + setName;
                return true;
            }

            setKey = string.Empty;
            setName = string.Empty;
            layerName = string.Empty;
            return false;
        }

        private string GetSelectedParallaxThemeName()
        {
            for (int i = 0; i < parallaxSets.Count; i++)
            {
                if (parallaxSets[i].Key == selectedParallaxSetKey)
                {
                    return parallaxSets[i].IsSingleLayer
                        ? string.Empty
                        : parallaxSets[i].ThemeName;
                }
            }

            return string.Empty;
        }

        private string GetAppliedParallaxThemeName()
        {
            if (backgroundRenderer == null)
            {
                return string.Empty;
            }

            MapBackgroundVariant2D active = GetActiveBackgroundVariant();
            if (active != null)
            {
                if (active.IsSingleLayer)
                {
                    return string.Empty;
                }

                for (int i = 0; i < parallaxSets.Count; i++)
                {
                    if (string.Equals(parallaxSets[i].Key, active.Key, StringComparison.OrdinalIgnoreCase))
                    {
                        return parallaxSets[i].ThemeName;
                    }
                }

                return active.Key;
            }

            Transform farLayer = FindDirectChild(backgroundRenderer.transform, ParallaxFarObjectName);
            Transform midLayer = FindDirectChild(backgroundRenderer.transform, ParallaxMidObjectName);
            Transform nearLayer = FindDirectChild(backgroundRenderer.transform, ParallaxNearObjectName);
            Sprite far = farLayer != null ? farLayer.GetComponent<SpriteRenderer>()?.sprite : backgroundRenderer.sprite;
            Sprite mid = midLayer != null ? midLayer.GetComponent<SpriteRenderer>()?.sprite : null;
            Sprite near = nearLayer != null ? nearLayer.GetComponent<SpriteRenderer>()?.sprite : null;
            for (int i = 0; i < parallaxSets.Count; i++)
            {
                ParallaxBackgroundSet candidate = parallaxSets[i];
                if (candidate.Far == far &&
                    (candidate.IsSingleLayer || (candidate.Mid == mid && candidate.Near == near)))
                {
                    return candidate.ThemeName;
                }
            }

            return string.Empty;
        }

        private static bool IsRecommendedForTheme(CatalogSpriteEntry entry, string themeName)
        {
            return entry != null &&
                   entry.IsThemeAsset &&
                   !string.IsNullOrEmpty(themeName) &&
                   string.Equals(entry.ThemeName, themeName, StringComparison.OrdinalIgnoreCase);
        }

        private void DrawCatalogTile(CatalogSpriteEntry entry, float width)
        {
            const float previewHeight = 78f;
            const float textHeight = 38f;
            Rect tileRect = GUILayoutUtility.GetRect(
                width,
                previewHeight + textHeight,
                GUILayout.Width(width),
                GUILayout.Height(previewHeight + textHeight));
            bool selected = placementSource == entry.Sprite;
            string appliedTheme = GetAppliedParallaxThemeName();
            string recommendationTheme = string.IsNullOrEmpty(appliedTheme)
                ? GetSelectedParallaxThemeName()
                : appliedTheme;
            bool recommended = IsRecommendedForTheme(entry, recommendationTheme);
            EditorGUI.DrawRect(
                tileRect,
                selected
                    ? new Color(0.18f, 0.58f, 0.88f, 0.92f)
                    : recommended
                        ? new Color(0.31f, 0.26f, 0.16f, 1f)
                        : new Color(0.17f, 0.19f, 0.22f, 1f));

            Rect previewRect = new Rect(tileRect.x + 4f, tileRect.y + 4f, tileRect.width - 8f, previewHeight - 4f);
            DrawSpriteInRect(previewRect, entry.Sprite);
            EnsureCatalogStyles();
            Rect labelRect = new Rect(tileRect.x + 5f, tileRect.y + previewHeight + 1f, tileRect.width - 10f, 22f);
            GUI.Label(labelRect, GetCatalogDisplayName(entry), catalogTileLabelStyle);
            Rect kindRect = new Rect(tileRect.x + 5f, tileRect.yMax - 16f, tileRect.width - 10f, 14f);
            GUI.Label(
                kindRect,
                GetCatalogContextLabel(entry),
                catalogTileKindStyle);
            if (recommended)
            {
                Rect badgeRect = new Rect(tileRect.x + 4f, tileRect.y + 3f, 18f, 18f);
                GUI.Label(badgeRect, "★", EditorStyles.boldLabel);
            }

            if (GUI.Button(
                    tileRect,
                    new GUIContent(
                        string.Empty,
                        entry.Category + " / " + HumanizeName(entry.Sprite.name) +
                        (recommended ? " / 현재 배경 추천" : string.Empty)),
                    GUIStyle.none))
            {
                SelectCatalogSprite(entry);
            }
        }

        private void EnsureCatalogStyles()
        {
            if (catalogTileLabelStyle == null)
            {
                catalogTileLabelStyle = new GUIStyle(EditorStyles.miniLabel)
                {
                    alignment = TextAnchor.MiddleCenter,
                    wordWrap = false,
                    clipping = TextClipping.Clip,
                    fontStyle = FontStyle.Bold
                };
            }

            if (catalogTileKindStyle == null)
            {
                catalogTileKindStyle = new GUIStyle(EditorStyles.centeredGreyMiniLabel)
                {
                    alignment = TextAnchor.MiddleCenter
                };
            }
        }

        private static string GetCatalogDisplayName(CatalogSpriteEntry entry)
        {
            string spriteName = entry.Sprite != null ? entry.Sprite.name : string.Empty;
            string themePrefix = string.IsNullOrEmpty(entry.ThemeName) ? string.Empty : entry.ThemeName + "_";
            if (themePrefix.Length > 0 && spriteName.StartsWith(themePrefix, StringComparison.OrdinalIgnoreCase))
            {
                spriteName = spriteName.Substring(themePrefix.Length);
            }

            return HumanizeName(spriteName);
        }

        private static string GetCatalogContextLabel(CatalogSpriteEntry entry)
        {
            string kind = entry.MaterialKind == CatalogMaterialKind.Blocks ? "길 블록" : "설치물";
            return entry.IsThemeAsset && !string.IsNullOrEmpty(entry.ThemeName)
                ? HumanizeName(entry.ThemeName) + " · " + kind
                : entry.Category;
        }

        private void SelectCatalogSprite(CatalogSpriteEntry entry)
        {
            placementSource = entry.Sprite;
            placedObjectName = entry.Sprite.name;
            if (entry.MaterialKind == CatalogMaterialKind.Blocks)
            {
                placementSortingOrder = 10;
                colliderChoice = ColliderChoice.BoxCollider2D;
                snapChoice = SnapChoice.MapGrid;
            }
            else if (entry.IsThemeAsset || placementSortingOrder == 10)
            {
                placementSortingOrder = 12;
                colliderChoice = ColliderChoice.None;
                snapChoice = SnapChoice.None;
            }

            SetPlacementMode(false);
            SetStatus(
                $"'{HumanizeName(entry.Sprite.name)}' 선택됨. 팔레트 위의 '선택 항목 배치 시작'을 눌러 배치하세요.",
                MessageType.Info);
        }

        private void SetPlacementMode(bool enabled)
        {
            placementMode = enabled &&
                            !EditorApplication.isPlayingOrWillChangePlaymode &&
                            TryResolvePlacementSource(out _, out _);
            SceneView.RepaintAll();
            if (enabled && !placementMode)
            {
                SetStatus("배치할 Sprite 또는 Prefab을 먼저 선택하세요.", MessageType.Warning);
            }
            else if (placementMode)
            {
                SetStatus("배치 모드 활성화: Scene 창에서 왼쪽 클릭으로 배치하고 Esc로 끝냅니다.", MessageType.Info);
            }
        }

        private static void DrawSpritePreviewCard(Sprite sprite, string label, float height)
        {
            using (new EditorGUILayout.VerticalScope(GUILayout.MinWidth(70f)))
            {
                Rect previewRect = GUILayoutUtility.GetRect(60f, height, GUILayout.ExpandWidth(true));
                EditorGUI.DrawRect(previewRect, new Color(0.11f, 0.13f, 0.16f, 1f));
                if (sprite != null)
                {
                    DrawSpriteInRect(previewRect, sprite);
                }

                GUILayout.Label(label, EditorStyles.centeredGreyMiniLabel);
            }
        }

        private static void DrawSpriteInRect(Rect destination, Sprite sprite)
        {
            if (sprite == null || sprite.texture == null)
            {
                return;
            }

            Rect source = sprite.textureRect;
            Texture2D texture = sprite.texture;
            Rect uv = new Rect(
                source.x / texture.width,
                source.y / texture.height,
                source.width / texture.width,
                source.height / texture.height);

            float sourceAspect = source.width / Mathf.Max(1f, source.height);
            float destinationAspect = destination.width / Mathf.Max(1f, destination.height);
            Rect fitted = destination;
            if (sourceAspect > destinationAspect)
            {
                float fittedHeight = destination.width / sourceAspect;
                fitted.y += (destination.height - fittedHeight) * 0.5f;
                fitted.height = fittedHeight;
            }
            else
            {
                float fittedWidth = destination.height * sourceAspect;
                fitted.x += (destination.width - fittedWidth) * 0.5f;
                fitted.width = fittedWidth;
            }

            GUI.DrawTextureWithTexCoords(fitted, texture, uv, true);
        }

        private static int GetCategoryIndex(List<string> categories, string selectedCategory)
        {
            if (categories.Count == 0)
            {
                categories.Add(AllCategoryName);
            }

            int index = categories.IndexOf(selectedCategory);
            return index >= 0 ? index : 0;
        }

        private static string HumanizeName(string value)
        {
            return string.IsNullOrEmpty(value) ? string.Empty : value.Replace('_', ' ').Trim();
        }

        private void RefreshReferences(bool createObjectRoot)
        {
            Scene activeScene = SceneManager.GetActiveScene();
            string nextScenePath = activeScene.path;
            if (!string.Equals(activeScenePath, nextScenePath, StringComparison.Ordinal))
            {
                placementMode = false;
                mapDefinition = null;
                backgroundSprite = null;
                activeScenePath = nextScenePath;
            }

            if (!MapContentPersistence.CanEditScene(activeScene))
            {
                backgroundRenderer = null;
                sceneCamera = null;
                mapGrid = null;
                return;
            }

            MapContentPersistence.EnsureSceneLayoutMigrated(activeScene);

            MapRuntimeContext runtimeContext = FindSceneComponent<MapRuntimeContext>(activeScene);
            if (runtimeContext != null && runtimeContext.Definition != null)
            {
                mapDefinition = runtimeContext.Definition;
                ownsSceneMapDefinition = false;
            }
            else if (mapDefinition == null &&
                     string.Equals(nextScenePath.Replace('\\', '/'), DemoScenePath, StringComparison.Ordinal))
            {
                mapDefinition = AssetDatabase.LoadAssetAtPath<MapDefinition>(MapAssetPath);
                ownsSceneMapDefinition = false;
            }
            else if (mapDefinition == null)
            {
                mapDefinition = CreateInstance<MapDefinition>();
                mapDefinition.name = Path.GetFileNameWithoutExtension(nextScenePath) + " (Scene Map)";
                ownsSceneMapDefinition = true;
            }

            GameObject backgroundObject = FindSceneObject(BackgroundObjectName);
            backgroundRenderer = backgroundObject != null ? backgroundObject.GetComponent<SpriteRenderer>() : null;
            if (backgroundSprite == null && backgroundRenderer != null)
            {
                backgroundSprite = backgroundRenderer.sprite;
            }

            sceneCamera = FindSceneComponent<Camera>(activeScene);
            mapGrid = FindSceneComponent<Grid>(activeScene);

            if (createObjectRoot)
            {
                Transform root = MapContentPersistence.EnsureMapRoots(activeScene, true);
                if (root != null)
                {
                    MarkSceneDirty(root.gameObject.scene);
                }
            }
        }

        private void ApplyParallaxSet(ParallaxBackgroundSet set)
        {
            if (set == null || !set.IsComplete || backgroundRenderer == null || mapDefinition == null || sceneCamera == null)
            {
                SetStatus("완성된 배경 세트와 현재 씬 참조를 확인하세요.", MessageType.Error);
                return;
            }

            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Activate Map Background Variant");

            MapBackgroundVariantEditorService.EnsureAllVariants(backgroundRenderer, sceneCamera, true);
            MapBackgroundVariant2D variant =
                MapBackgroundVariantEditorService.FindVariantByKey(backgroundRenderer, set.Key);
            if (variant == null)
            {
                Undo.RevertAllDownToGroup(undoGroup);
                SetStatus($"'{set.DisplayName}' 배경 프리셋을 만들 수 없습니다.", MessageType.Error);
                return;
            }

            MapBackgroundVariantEditorService.ActivateVariant(backgroundRenderer, variant, true);
            SyncActiveVariantToMapData(variant);
            selectedParallaxSetKey = set.Key;
            foreach (SpriteRenderer renderer in MapBackgroundVariantEditorService.GetRenderers(variant))
            {
                if (renderer != null)
                {
                    RecordPrefabInstanceOverrides(renderer.gameObject);
                }
            }

            RecordPrefabInstanceOverrides(backgroundRenderer.gameObject);
            MarkSceneDirty(backgroundRenderer.gameObject.scene);
            Undo.CollapseUndoOperations(undoGroup);
            SceneView.RepaintAll();
            Repaint();
            SetStatus(
                $"'{set.DisplayName}' 배경을 활성화했습니다. 기존 레이어 수정값은 유지됩니다.",
                MessageType.Info);
        }

        private Transform EnsureParallaxLayer(Transform parent, string layerName)
        {
            Transform layer = FindDirectChild(parent, layerName);
            if (layer != null)
            {
                Undo.RecordObject(layer.gameObject, "Enable Parallax Layer");
                layer.gameObject.SetActive(true);
                return layer;
            }

            GameObject layerObject = new GameObject(layerName);
            Undo.RegisterCreatedObjectUndo(layerObject, "Create Parallax Layer");
            Undo.SetTransformParent(layerObject.transform, parent, "Parent Parallax Layer");
            return layerObject.transform;
        }

        private void ConfigureParallaxLayer(
            Transform layer,
            Sprite sprite,
            int sortingOrder,
            float horizontalFactor,
            float verticalFactor,
            float zPosition)
        {
            SpriteRenderer renderer = layer.GetComponent<SpriteRenderer>();
            if (renderer == null)
            {
                renderer = Undo.AddComponent<SpriteRenderer>(layer.gameObject);
            }

            ParallaxLayer2D motion = layer.GetComponent<ParallaxLayer2D>();
            if (motion == null)
            {
                motion = Undo.AddComponent<ParallaxLayer2D>(layer.gameObject);
            }

            Undo.RecordObject(layer, "Configure Parallax Layer Transform");
            Undo.RecordObject(renderer, "Configure Parallax Layer Renderer");
            Undo.RecordObject(motion, "Configure Parallax Layer Motion");
            layer.localRotation = Quaternion.identity;
            layer.position = new Vector3(
                sceneCamera.transform.position.x,
                sceneCamera.transform.position.y,
                zPosition);
            renderer.sprite = sprite;
            renderer.color = Color.white;
            renderer.sortingOrder = sortingOrder;
            renderer.enabled = true;
            FitRendererToCamera(renderer, false);
            motion.Configure(sceneCamera.transform, horizontalFactor, verticalFactor);

            RemoveBackgroundColliders(layer.gameObject);
            EditorUtility.SetDirty(renderer);
            EditorUtility.SetDirty(motion);
        }

        private void SetMapBackgroundData(Sprite preview, params Sprite[] layers)
        {
            SerializedObject serializedMap = new SerializedObject(mapDefinition);
            serializedMap.Update();
            SerializedProperty previewImage = serializedMap.FindProperty("previewImage");
            if (previewImage != null)
            {
                previewImage.objectReferenceValue = preview;
            }

            SerializedProperty parallaxLayers = serializedMap.FindProperty("parallaxLayers");
            if (parallaxLayers != null)
            {
                parallaxLayers.arraySize = layers.Length;
                for (int i = 0; i < layers.Length; i++)
                {
                    parallaxLayers.GetArrayElementAtIndex(i).objectReferenceValue = layers[i];
                }
            }

            serializedMap.ApplyModifiedProperties();
        }

        private static void RemoveBackgroundColliders(GameObject target)
        {
            Collider2D[] colliders = target.GetComponents<Collider2D>();
            for (int i = 0; i < colliders.Length; i++)
            {
                Undo.DestroyObjectImmediate(colliders[i]);
            }
        }

        private void ApplyBackground()
        {
            if (backgroundSprite == null || backgroundRenderer == null || mapDefinition == null)
            {
                SetStatus("배경 Sprite, 씬 배경, 맵 데이터를 모두 확인하세요.", MessageType.Error);
                return;
            }

            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Apply Single Map Background");

            RemoveParallaxLayers();
            Undo.RecordObject(backgroundRenderer.gameObject, "Enable Single Map Background");
            Undo.RecordObject(backgroundRenderer.transform, "Configure Single Map Background");
            Undo.RecordObject(backgroundRenderer, "Change Main Map Background");
            if (!ownsSceneMapDefinition)
            {
                Undo.RecordObject(mapDefinition, "Change Map Preview Image");
            }
            backgroundRenderer.gameObject.name = BackgroundObjectName;
            backgroundRenderer.enabled = true;
            backgroundRenderer.sprite = backgroundSprite;
            backgroundRenderer.sortingOrder = -100;
            RemoveBackgroundColliders(backgroundRenderer.gameObject);
            SetMapBackgroundData(backgroundSprite, backgroundSprite);

            if (!ownsSceneMapDefinition)
            {
                EditorUtility.SetDirty(mapDefinition);
            }
            EditorUtility.SetDirty(backgroundRenderer);
            FitBackgroundToCamera();
            AssetDatabase.SaveAssets();
            RecordPrefabInstanceOverrides(backgroundRenderer.gameObject);
            MarkSceneDirty(backgroundRenderer.gameObject.scene);
            Undo.CollapseUndoOperations(undoGroup);
            SetStatus("주 배경을 씬과 Map 데이터에 함께 적용했습니다.", MessageType.Info);
        }

        private void FitBackgroundToCamera()
        {
            if (backgroundRenderer == null || sceneCamera == null)
            {
                SetStatus("배경 또는 Camera를 찾을 수 없습니다.", MessageType.Warning);
                return;
            }

            MapBackgroundVariant2D activeVariant = GetActiveBackgroundVariant();
            if (activeVariant != null)
            {
                List<SpriteRenderer> renderers =
                    MapBackgroundVariantEditorService.GetRenderers(activeVariant);
                for (int i = 0; i < renderers.Count; i++)
                {
                    SpriteRenderer renderer = renderers[i];
                    if (renderer != null && renderer.sprite != null)
                    {
                        FitRendererToCamera(renderer, true);
                        ParallaxLayer2D motion = renderer.GetComponent<ParallaxLayer2D>();
                        if (motion != null)
                        {
                            motion.CaptureOrigin();
                        }
                    }
                }

                MarkSceneDirty(backgroundRenderer.gameObject.scene);
                SceneView.RepaintAll();
                SetStatus("활성 배경 레이어를 현재 Camera 화면에 맞췄습니다.", MessageType.Info);
                return;
            }

            if (HasParallaxLayers())
            {
                Transform root = backgroundRenderer.transform;
                string[] layerNames = { ParallaxFarObjectName, ParallaxMidObjectName, ParallaxNearObjectName };
                for (int i = 0; i < layerNames.Length; i++)
                {
                    Transform child = FindDirectChild(root, layerNames[i]);
                    SpriteRenderer renderer = child != null ? child.GetComponent<SpriteRenderer>() : null;
                    if (renderer != null && renderer.sprite != null)
                    {
                        FitRendererToCamera(renderer, true);
                    }
                }

                MarkSceneDirty(backgroundRenderer.gameObject.scene);
                return;
            }

            if (backgroundRenderer.sprite == null)
            {
                SetStatus("배경 Sprite를 찾을 수 없습니다.", MessageType.Warning);
                return;
            }

            FitRendererToCamera(backgroundRenderer, true);
            Vector3 position = backgroundRenderer.transform.position;
            position.z = 2f;
            backgroundRenderer.transform.position = position;
            MarkSceneDirty(backgroundRenderer.gameObject.scene);
            SceneView.RepaintAll();
            SetStatus("배경을 현재 Camera 화면에 맞췄습니다.", MessageType.Info);
        }

        private void FitRendererToCamera(SpriteRenderer renderer, bool registerUndo)
        {
            if (renderer == null || renderer.sprite == null || sceneCamera == null)
            {
                return;
            }

            Vector2 spriteSize = renderer.sprite.bounds.size;
            float targetHeight = sceneCamera.orthographicSize * 2f;
            float aspect = sceneCamera.aspect;
            if (aspect <= 0f || float.IsNaN(aspect) || float.IsInfinity(aspect))
            {
                aspect = 16f / 9f;
            }

            float targetWidth = targetHeight * aspect;
            float scale = Mathf.Max(
                targetWidth / Mathf.Max(0.01f, spriteSize.x),
                targetHeight / Mathf.Max(0.01f, spriteSize.y));

            if (registerUndo)
            {
                Undo.RecordObject(renderer.transform, "Fit Map Background To Camera");
            }

            renderer.transform.localScale = Vector3.one * scale;
            RecordPrefabInstanceOverrides(renderer.gameObject);
        }

        private void RemoveParallaxLayers()
        {
            if (backgroundRenderer == null)
            {
                return;
            }

            List<MapBackgroundVariant2D> variants =
                MapBackgroundVariantEditorService.FindVariants(backgroundRenderer);
            if (variants.Count > 0)
            {
                for (int i = 0; i < variants.Count; i++)
                {
                    Undo.RecordObject(variants[i].gameObject, "Disable Background Variant");
                    variants[i].SetVisible(false);
                }

                return;
            }

            string[] layerNames = { ParallaxFarObjectName, ParallaxMidObjectName, ParallaxNearObjectName };
            for (int i = 0; i < layerNames.Length; i++)
            {
                Transform child = FindDirectChild(backgroundRenderer.transform, layerNames[i]);
                if (child != null)
                {
                    Undo.DestroyObjectImmediate(child.gameObject);
                }
            }
        }

        private bool HasParallaxLayers()
        {
            if (backgroundRenderer == null)
            {
                return false;
            }

            MapBackgroundVariant2D active = GetActiveBackgroundVariant();
            if (active != null)
            {
                return !active.IsSingleLayer &&
                       active.Far != null &&
                       active.Mid != null &&
                       active.Near != null;
            }

            return FindDirectChild(backgroundRenderer.transform, ParallaxFarObjectName) != null &&
                   FindDirectChild(backgroundRenderer.transform, ParallaxMidObjectName) != null &&
                   FindDirectChild(backgroundRenderer.transform, ParallaxNearObjectName) != null;
        }

        private void ImportExternalBackground()
        {
            string sourcePath = EditorUtility.OpenFilePanel("배경 이미지 선택", string.Empty, string.Empty);
            if (string.IsNullOrEmpty(sourcePath))
            {
                return;
            }

            string extension = Path.GetExtension(sourcePath).ToLowerInvariant();
            if (extension != ".png" && extension != ".jpg" && extension != ".jpeg")
            {
                SetStatus("PNG 또는 JPG 이미지만 가져올 수 있습니다.", MessageType.Warning);
                return;
            }

            string destinationAssetPath = AssetDatabase.GenerateUniqueAssetPath(
                EnvironmentArtFolder + "/" + Path.GetFileName(sourcePath));
            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            string destinationAbsolutePath = Path.GetFullPath(Path.Combine(projectRoot, destinationAssetPath));

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(destinationAbsolutePath));
                File.Copy(sourcePath, destinationAbsolutePath, false);
                AssetDatabase.ImportAsset(
                    destinationAssetPath,
                    ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                backgroundSprite = AssetDatabase.LoadAssetAtPath<Sprite>(destinationAssetPath);

                if (backgroundSprite == null)
                {
                    SetStatus("이미지를 가져왔지만 Sprite로 임포트되지 않았습니다.", MessageType.Error);
                    return;
                }

                SetStatus("이미지를 가져왔습니다. '주 배경 적용'을 눌러 반영하세요.", MessageType.Info);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                SetStatus("이미지 가져오기 실패: " + exception.Message, MessageType.Error);
            }
        }

        private void PlaceAtSceneViewCenter()
        {
            Vector3 position = SceneView.lastActiveSceneView != null
                ? SceneView.lastActiveSceneView.pivot
                : Vector3.zero;
            position.z = placementZ;
            PlaceObject(SnapPosition(position));
        }

        private void OnSceneGui(SceneView sceneView)
        {
            if (!placementMode || EditorApplication.isPlayingOrWillChangePlaymode)
            {
                placementMode = false;
                return;
            }

            if (!TryResolvePlacementSource(out _, out _))
            {
                placementMode = false;
                Repaint();
                return;
            }

            Event current = Event.current;
            if (current.type == EventType.KeyDown && current.keyCode == KeyCode.Escape)
            {
                placementMode = false;
                current.Use();
                Repaint();
                return;
            }

            if (current.type == EventType.MouseDown && current.button == 1)
            {
                placementMode = false;
                current.Use();
                Repaint();
                return;
            }

            HandleUtility.AddDefaultControl(GUIUtility.GetControlID(FocusType.Passive));
            if (!TryGetWorldPosition(current.mousePosition, out Vector3 worldPosition))
            {
                return;
            }

            worldPosition = SnapPosition(worldPosition);
            Handles.color = new Color(0.2f, 1f, 0.75f, 0.95f);
            Handles.DrawWireDisc(worldPosition, Vector3.forward, 0.28f);
            Handles.DrawLine(worldPosition + Vector3.left * 0.4f, worldPosition + Vector3.right * 0.4f);
            Handles.DrawLine(worldPosition + Vector3.down * 0.4f, worldPosition + Vector3.up * 0.4f);
            Handles.Label(worldPosition + Vector3.up * 0.5f, "클릭 배치 / Esc 종료");

            if (current.type == EventType.MouseDown && current.button == 0 && !current.alt)
            {
                PlaceObject(worldPosition);
                current.Use();
            }

            if (current.type == EventType.MouseMove)
            {
                sceneView.Repaint();
            }
        }

        private bool TryGetWorldPosition(Vector2 guiPosition, out Vector3 worldPosition)
        {
            Ray ray = HandleUtility.GUIPointToWorldRay(guiPosition);
            Plane plane = new Plane(Vector3.forward, new Vector3(0f, 0f, placementZ));
            if (plane.Raycast(ray, out float distance))
            {
                worldPosition = ray.GetPoint(distance);
                worldPosition.z = placementZ;
                return true;
            }

            worldPosition = default;
            return false;
        }

        private Vector3 SnapPosition(Vector3 position)
        {
            position.z = placementZ;
            if (snapChoice == SnapChoice.MapGrid && mapGrid != null)
            {
                Vector3Int cell = mapGrid.WorldToCell(position);
                Vector3 center = mapGrid.GetCellCenterWorld(cell);
                center.z = placementZ;
                return center;
            }

            if (snapChoice == SnapChoice.CustomStep)
            {
                float step = Mathf.Max(0.01f, customSnapStep);
                position.x = Mathf.Round(position.x / step) * step;
                position.y = Mathf.Round(position.y / step) * step;
            }

            return position;
        }

        private void PlaceObject(Vector3 worldPosition)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                placementMode = false;
                SetStatus("Play Mode를 종료한 뒤 오브젝트를 배치하세요.", MessageType.Warning);
                return;
            }

            if (!TryResolvePlacementSource(out GameObject prefab, out Sprite sprite))
            {
                SetStatus("배치할 Sprite 또는 Prefab을 선택하세요.", MessageType.Warning);
                return;
            }

            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Place Map Object");

            Transform root = MapContentPersistence.EnsureUserObjectsRoot(true);
            if (root == null)
            {
                Undo.CollapseUndoOperations(undoGroup);
                SetStatus("이 씬을 저장한 뒤 상단의 '이 씬 맵 초기화'를 눌러주세요.", MessageType.Error);
                return;
            }

            GameObject instance;
            if (prefab != null)
            {
                instance = PrefabUtility.InstantiatePrefab(prefab, root.gameObject.scene) as GameObject;
                if (instance == null)
                {
                    SetStatus("Prefab을 생성하지 못했습니다.", MessageType.Error);
                    return;
                }

                Undo.RegisterCreatedObjectUndo(instance, "Place Map Prefab");
                Undo.SetTransformParent(instance.transform, root, "Parent Map Prefab");
                SortingGroup sortingGroup = instance.GetComponent<SortingGroup>();
                if (sortingGroup == null)
                {
                    sortingGroup = Undo.AddComponent<SortingGroup>(instance);
                }

                Undo.RecordObject(sortingGroup, "Set Map Prefab Sorting");
                sortingGroup.sortingOrder = placementSortingOrder;
            }
            else
            {
                instance = new GameObject(sprite.name);
                Undo.RegisterCreatedObjectUndo(instance, "Place Map Sprite");
                Undo.SetTransformParent(instance.transform, root, "Parent Map Sprite");
                SpriteRenderer renderer = Undo.AddComponent<SpriteRenderer>(instance);
                Undo.RecordObject(renderer, "Configure Map Sprite");
                renderer.sprite = sprite;
                renderer.sortingOrder = placementSortingOrder;
            }

            Undo.RecordObject(instance, "Name Map Object");
            Undo.RecordObject(instance.transform, "Position Map Object");
            instance.name = string.IsNullOrWhiteSpace(placedObjectName)
                ? (prefab != null ? prefab.name : sprite.name)
                : placedObjectName.Trim();
            instance.transform.position = worldPosition;
            instance.transform.localScale = placedObjectScale;

            if (colliderChoice == ColliderChoice.BoxCollider2D && instance.GetComponent<Collider2D>() == null)
            {
                Undo.AddComponent<BoxCollider2D>(instance);
            }
            else if (colliderChoice == ColliderChoice.PolygonCollider2D && instance.GetComponent<Collider2D>() == null)
            {
                Undo.AddComponent<PolygonCollider2D>(instance);
            }

            RecordPrefabInstanceOverrides(instance);
            Undo.CollapseUndoOperations(undoGroup);
            Selection.activeGameObject = instance;
            MarkSceneDirty(instance.scene);
            SceneView.RepaintAll();
            SetStatus($"'{instance.name}' 오브젝트를 배치했습니다.", MessageType.Info);
        }

        private bool TryResolvePlacementSource(out GameObject prefab, out Sprite sprite)
        {
            prefab = null;
            sprite = null;

            if (placementSource is GameObject gameObject && AssetDatabase.Contains(gameObject))
            {
                prefab = gameObject;
                return true;
            }

            if (placementSource is Sprite directSprite)
            {
                sprite = directSprite;
                return true;
            }

            if (placementSource is Texture2D texture)
            {
                string path = AssetDatabase.GetAssetPath(texture);
                Object[] assets = AssetDatabase.LoadAllAssetsAtPath(path);
                for (int i = 0; i < assets.Length; i++)
                {
                    if (assets[i] is Sprite importedSprite)
                    {
                        sprite = importedSprite;
                        return true;
                    }
                }
            }

            return false;
        }

        private static int GetSortingOrder(GameObject target)
        {
            SortingGroup group = target.GetComponent<SortingGroup>();
            if (group != null)
            {
                return group.sortingOrder;
            }

            SpriteRenderer renderer = target.GetComponent<SpriteRenderer>();
            return renderer != null ? renderer.sortingOrder : 0;
        }

        private static void SetSortingOrder(GameObject target, int order)
        {
            SortingGroup group = target.GetComponent<SortingGroup>();
            if (group != null)
            {
                Undo.RecordObject(group, "Change Object Sorting Order");
                group.sortingOrder = order;
                RecordPrefabInstanceOverrides(target);
                return;
            }

            SpriteRenderer renderer = target.GetComponent<SpriteRenderer>();
            if (renderer != null)
            {
                Undo.RecordObject(renderer, "Change Object Sorting Order");
                renderer.sortingOrder = order;
                RecordPrefabInstanceOverrides(target);
            }
        }

        private static void RecordPrefabInstanceOverrides(GameObject target)
        {
            if (target == null || !PrefabUtility.IsPartOfPrefabInstance(target))
            {
                return;
            }

            PrefabUtility.RecordPrefabInstancePropertyModifications(target);
            PrefabUtility.RecordPrefabInstancePropertyModifications(target.transform);
            Component[] components = target.GetComponents<Component>();
            for (int i = 0; i < components.Length; i++)
            {
                if (components[i] != null)
                {
                    PrefabUtility.RecordPrefabInstancePropertyModifications(components[i]);
                }
            }
        }

        private void SaveSceneAndLayout()
        {
            try
            {
                Scene activeScene = SceneManager.GetActiveScene();
                if (!MapContentPersistence.CanEditScene(activeScene))
                {
                    SetStatus("씬을 먼저 저장해야 씬별 배치 파일을 만들 수 있습니다.", MessageType.Warning);
                    return;
                }

                bool sceneSaved = EditorSceneManager.SaveScene(activeScene);
                if (sceneSaved)
                {
                    AssetDatabase.SaveAssets();
                }

                SetStatus(
                    sceneSaved
                        ? "씬과 이 씬 전용 배치 데이터를 저장했습니다."
                        : "씬 저장에 실패했습니다. 기존 배치 백업은 유지됩니다.",
                    sceneSaved ? MessageType.Info : MessageType.Error);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                SetStatus("저장 실패: " + exception.Message, MessageType.Error);
            }
        }

        private void OpenDemoScene()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            EditorSceneManager.OpenScene(DemoScenePath, OpenSceneMode.Single);
            RefreshReferences(true);
            SetStatus("데모 씬을 열고 오브젝트 배치 루트를 준비했습니다.", MessageType.Info);
        }

        private static void DrawAssetPreview(Object asset, float height)
        {
            if (asset == null)
            {
                return;
            }

            Texture preview = AssetPreview.GetAssetPreview(asset);
            if (preview == null)
            {
                preview = AssetPreview.GetMiniThumbnail(asset);
            }

            Rect area = GUILayoutUtility.GetRect(10f, height, GUILayout.ExpandWidth(true));
            EditorGUI.DrawRect(area, new Color(0.11f, 0.13f, 0.16f, 1f));
            if (preview != null)
            {
                GUI.DrawTexture(area, preview, ScaleMode.ScaleToFit, true);
            }
        }

        private static GameObject FindSceneObject(string objectName)
        {
            Scene scene = SceneManager.GetActiveScene();
            if (!scene.IsValid() || !scene.isLoaded)
            {
                return null;
            }

            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                Transform match = FindTransformRecursive(roots[i].transform, objectName);
                if (match != null)
                {
                    return match.gameObject;
                }
            }

            return null;
        }

        private static T FindSceneComponent<T>(Scene scene) where T : Component
        {
            if (!scene.IsValid() || !scene.isLoaded)
            {
                return null;
            }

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

        private static Transform FindDirectChild(Transform parent, string objectName)
        {
            if (parent == null)
            {
                return null;
            }

            for (int i = 0; i < parent.childCount; i++)
            {
                Transform child = parent.GetChild(i);
                if (child.name == objectName)
                {
                    return child;
                }
            }

            return null;
        }

        private static Transform FindTransformRecursive(Transform current, string objectName)
        {
            if (current.name == objectName)
            {
                return current;
            }

            for (int i = 0; i < current.childCount; i++)
            {
                Transform match = FindTransformRecursive(current.GetChild(i), objectName);
                if (match != null)
                {
                    return match;
                }
            }

            return null;
        }

        private static void FrameSelection()
        {
            if (SceneView.lastActiveSceneView != null)
            {
                SceneView.lastActiveSceneView.FrameSelected();
                SceneView.lastActiveSceneView.Repaint();
            }
        }

        private static void MarkSceneDirty(Scene scene)
        {
            if (scene.IsValid() && scene.isLoaded)
            {
                EditorSceneManager.MarkSceneDirty(scene);
            }
        }

        public static string RunAssetCatalogSmokeTest()
        {
            int importedTextureCount = PixelArtTextureImporter.ReimportPixelArtAssets();
            int expectedPaletteCount = 0;
            int validatedAtlasCount = 0;
            int themeBlocksAtlasCount = 0;
            int themePropsAtlasCount = 0;
            string[] paletteTextureGuids = AssetDatabase.FindAssets(
                "t:Texture2D",
                new[] { MapObjectArtFolder, MapTileArtFolder });
            var paletteTexturePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < paletteTextureGuids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(paletteTextureGuids[i]).Replace('\\', '/');
                if (!path.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ||
                    !paletteTexturePaths.Add(path))
                {
                    continue;
                }

                if (TryGetExpectedAtlasSpriteCount(path, out int expectedAtlasSprites))
                {
                    expectedPaletteCount += ValidateAtlasSpriteCount(path, expectedAtlasSprites);
                    validatedAtlasCount++;
                    if (path.StartsWith(ThemeBlocksFolder, StringComparison.OrdinalIgnoreCase))
                    {
                        themeBlocksAtlasCount++;
                    }
                    else if (path.StartsWith(ThemePropsFolder, StringComparison.OrdinalIgnoreCase))
                    {
                        themePropsAtlasCount++;
                    }
                }
                else
                {
                    expectedPaletteCount += CountSpritesAtPath(path);
                }
            }

            HanRiverMapEditorWindow window = CreateInstance<HanRiverMapEditorWindow>();
            GameObject temporaryCameraObject = null;
            GameObject temporaryLayerObject = null;
            try
            {
                window.RefreshAssetCatalogs(true);
                if (window.catalogSprites.Count != expectedPaletteCount)
                {
                    throw new InvalidOperationException(
                        $"HUD palette expected {expectedPaletteCount} sprites but indexed {window.catalogSprites.Count}.");
                }

                int completeParallaxSets = 0;
                for (int i = 0; i < window.parallaxSets.Count; i++)
                {
                    if (window.parallaxSets[i].IsComplete)
                    {
                        completeParallaxSets++;
                    }
                }

                if (completeParallaxSets == 0)
                {
                    throw new InvalidOperationException("No complete Far/Mid/Near parallax background set was indexed.");
                }

                temporaryCameraObject = new GameObject("__ParallaxSmokeCamera__");
                temporaryLayerObject = new GameObject("__ParallaxSmokeLayer__");
                temporaryCameraObject.transform.position = new Vector3(10f, 20f, -10f);
                temporaryLayerObject.transform.position = new Vector3(2f, 3f, 4f);
                ParallaxLayer2D motion = temporaryLayerObject.AddComponent<ParallaxLayer2D>();
                motion.Configure(temporaryCameraObject.transform, 0.25f, 0.1f);
                if (motion.TargetCamera != temporaryCameraObject.transform ||
                    !Mathf.Approximately(motion.HorizontalFactor, 0.25f) ||
                    !Mathf.Approximately(motion.VerticalFactor, 0.1f))
                {
                    throw new InvalidOperationException("ParallaxLayer2D did not retain its configured runtime factors.");
                }

                temporaryCameraObject.transform.position += new Vector3(4f, 5f, 7f);
                motion.ApplyCameraMovement();
                Vector3 expectedLayerPosition = new Vector3(3f, 3.5f, 4f);
                if ((temporaryLayerObject.transform.position - expectedLayerPosition).sqrMagnitude > 0.0001f)
                {
                    throw new InvalidOperationException("ParallaxLayer2D did not apply camera-relative movement at runtime.");
                }

                return $"Map HUD assets ready | textures reimported={importedTextureCount} | " +
                       $"palette sprites={window.catalogSprites.Count} | validated atlases={validatedAtlasCount} | " +
                       $"theme blocks={themeBlocksAtlasCount} | theme props={themePropsAtlasCount} | " +
                       $"parallax sets={completeParallaxSets}";
            }
            finally
            {
                if (temporaryLayerObject != null)
                {
                    DestroyImmediate(temporaryLayerObject);
                }

                if (temporaryCameraObject != null)
                {
                    DestroyImmediate(temporaryCameraObject);
                }

                DestroyImmediate(window);
            }
        }

        public static string RunFullThemeAtlasSmokeTest()
        {
            PixelArtTextureImporter.ReimportPixelArtAssets();
            Dictionary<string, string> blockAtlases = FindThemeAtlasPaths(
                ThemeBlocksFolder,
                "_Blocks.png");
            Dictionary<string, string> propAtlases = FindThemeAtlasPaths(
                ThemePropsFolder,
                "_Props.png");

            if (blockAtlases.Count != 11 || propAtlases.Count != 11)
            {
                throw new InvalidOperationException(
                    $"Expected 11 theme block and 11 theme prop atlases, found {blockAtlases.Count} and {propAtlases.Count}.");
            }

            int themeSpriteCount = 0;
            foreach (KeyValuePair<string, string> blockAtlas in blockAtlases)
            {
                if (!propAtlases.TryGetValue(blockAtlas.Key, out string propPath))
                {
                    throw new InvalidOperationException($"Theme '{blockAtlas.Key}' has Blocks but no matching Props atlas.");
                }

                themeSpriteCount += ValidateAtlasSpriteCount(blockAtlas.Value, 16);
                themeSpriteCount += ValidateAtlasSpriteCount(propPath, 12);
            }

            if (themeSpriteCount != 308)
            {
                throw new InvalidOperationException($"Expected 308 new theme sprites, found {themeSpriteCount}.");
            }

            string[] legacyCatalogGuids = AssetDatabase.FindAssets(
                "t:Texture2D",
                new[] { MapObjectCatalogFolder.TrimEnd('/') });
            var legacyCatalogPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < legacyCatalogGuids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(legacyCatalogGuids[i]).Replace('\\', '/');
                if (path.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                {
                    legacyCatalogPaths.Add(path);
                }
            }

            if (legacyCatalogPaths.Count != 10)
            {
                throw new InvalidOperationException(
                    $"Expected 10 existing catalog atlases, found {legacyCatalogPaths.Count}.");
            }

            int existingSpriteCount = ValidateAtlasSpriteCount(StreetPropsPath, 12) +
                                      ValidateAtlasSpriteCount(RoadBlocksPath, 16);
            foreach (string path in legacyCatalogPaths)
            {
                existingSpriteCount += ValidateAtlasSpriteCount(path, 12);
            }

            if (existingSpriteCount != 148)
            {
                throw new InvalidOperationException($"Expected 148 existing palette sprites, found {existingSpriteCount}.");
            }

            HanRiverMapEditorWindow window = CreateInstance<HanRiverMapEditorWindow>();
            try
            {
                window.RefreshAssetCatalogs(true);
                if (window.catalogSprites.Count != 456)
                {
                    throw new InvalidOperationException(
                        $"Expected a 456-sprite combined HUD palette, found {window.catalogSprites.Count}.");
                }

                int completeParallaxSets = 0;
                int completeThemeSets = 0;
                int completeSingleBackgrounds = 0;
                for (int setIndex = 0; setIndex < window.parallaxSets.Count; setIndex++)
                {
                    ParallaxBackgroundSet set = window.parallaxSets[setIndex];
                    if (!set.IsComplete)
                    {
                        continue;
                    }

                    completeParallaxSets++;
                    if (set.IsSingleLayer)
                    {
                        completeSingleBackgrounds++;
                        continue;
                    }

                    completeThemeSets++;
                    if (!blockAtlases.ContainsKey(set.ThemeName) || !propAtlases.ContainsKey(set.ThemeName))
                    {
                        throw new InvalidOperationException(
                            $"Parallax theme '{set.ThemeName}' has no matching Blocks and Props pair.");
                    }

                    int recommendedBlocks = 0;
                    int recommendedProps = 0;
                    for (int entryIndex = 0; entryIndex < window.catalogSprites.Count; entryIndex++)
                    {
                        CatalogSpriteEntry entry = window.catalogSprites[entryIndex];
                        if (!IsRecommendedForTheme(entry, set.ThemeName))
                        {
                            continue;
                        }

                        if (!entry.Sprite.name.StartsWith(set.ThemeName + "_", StringComparison.OrdinalIgnoreCase) ||
                            !entry.Category.Contains(HumanizeName(set.ThemeName)))
                        {
                            throw new InvalidOperationException(
                                $"Theme sprite '{entry.Sprite.name}' does not expose its theme in name and category.");
                        }

                        if (entry.MaterialKind == CatalogMaterialKind.Blocks)
                        {
                            recommendedBlocks++;
                        }
                        else
                        {
                            recommendedProps++;
                        }
                    }

                    if (recommendedBlocks != 16 || recommendedProps != 12)
                    {
                        throw new InvalidOperationException(
                            $"Theme '{set.ThemeName}' expected 16 recommended Blocks and 12 Props, found " +
                            $"{recommendedBlocks} and {recommendedProps}.");
                    }
                }

                if (completeParallaxSets != 12 ||
                    completeThemeSets != 11 ||
                    completeSingleBackgrounds != 1)
                {
                    throw new InvalidOperationException(
                        "Expected 11 complete parallax themes and one complete single background, found " +
                        $"themes={completeThemeSets}, single={completeSingleBackgrounds}, total={completeParallaxSets}.");
                }

                return "Full theme atlas validation passed | backgrounds=12 (themes=11, single=1) | new sprites=308 | " +
                       "existing sprites=148 | HUD palette=456 | recommendations=28 per theme";
            }
            finally
            {
                DestroyImmediate(window);
            }
        }

        public static string RunThemePlacementSmokeTest()
        {
            HanRiverMapEditorWindow window = CreateInstance<HanRiverMapEditorWindow>();
            Scene previewScene = EditorSceneManager.NewPreviewScene();
            Transform root = null;
            Object previousSelection = Selection.activeObject;
            try
            {
                window.RefreshAssetCatalogs(true);
                GameObject rootObject = new GameObject("Theme Placement Preview Root");
                SceneManager.MoveGameObjectToScene(rootObject, previewScene);
                root = rootObject.transform;

                CatalogSpriteEntry blockEntry = null;
                CatalogSpriteEntry propEntry = null;
                string preferredTheme = window.GetAppliedParallaxThemeName();
                if (string.IsNullOrEmpty(preferredTheme))
                {
                    preferredTheme = window.GetSelectedParallaxThemeName();
                }

                FindThemePlacementSamples(
                    window.catalogSprites,
                    preferredTheme,
                    out blockEntry,
                    out propEntry);
                if (blockEntry == null || propEntry == null)
                {
                    FindThemePlacementSamples(
                        window.catalogSprites,
                        string.Empty,
                        out blockEntry,
                        out propEntry);
                }

                if (blockEntry == null || propEntry == null)
                {
                    throw new InvalidOperationException(
                        $"Theme placement samples are missing for '{preferredTheme}'.");
                }

                preferredTheme = blockEntry.ThemeName;

                window.SelectCatalogSprite(blockEntry);
                GameObject blockPreview = CreatePreviewSpritePlacement(
                    root,
                    blockEntry.Sprite,
                    "Theme Block Preview",
                    window.placementSortingOrder,
                    window.colliderChoice);
                ValidateThemePlacement(
                    blockPreview,
                    blockEntry.Sprite,
                    10,
                    typeof(BoxCollider2D));

                window.colliderChoice = ColliderChoice.PolygonCollider2D;
                window.SelectCatalogSprite(propEntry);
                if (window.colliderChoice != ColliderChoice.None ||
                    window.snapChoice != SnapChoice.None ||
                    window.placementSortingOrder != 12)
                {
                    throw new InvalidOperationException(
                        "Theme Props did not switch to free placement without collision at world order 12.");
                }

                GameObject propPreview = CreatePreviewSpritePlacement(
                    root,
                    propEntry.Sprite,
                    "Theme Prop Preview",
                    window.placementSortingOrder,
                    window.colliderChoice);
                ValidateThemePlacement(
                    propPreview,
                    propEntry.Sprite,
                    12,
                    null);

                return $"Theme placement passed | theme={preferredTheme} | " +
                       "Blocks=order10+Box+grid | Props=order12+no collider+free placement | isolated preview scene";
            }
            finally
            {
                Selection.activeObject = previousSelection;
                DestroyImmediate(window);
                if (previewScene.IsValid())
                {
                    EditorSceneManager.ClosePreviewScene(previewScene);
                }
            }
        }

        public static string RunFullThemeIntegrationSmokeTest()
        {
            string atlas = RunFullThemeAtlasSmokeTest();
            string themedPlacement = RunThemePlacementSmokeTest();
            string existingPlacement = RunPlacementSmokeTest();
            string parallaxPersistence = RunParallaxApplicationSmokeTest();
            return atlas + " | " + themedPlacement + " | " + existingPlacement + " | " + parallaxPersistence;
        }

        public static string DescribeActiveSceneLayout()
        {
            return MapContentPersistence.DescribeActiveSceneLayout();
        }

        public static string GetSceneLayoutPath(string scenePath, string fileName)
        {
            return MapContentPersistence.GetLayoutPrefabPathForScenePath(scenePath, fileName);
        }

        public static string RunPerSceneIsolationSmokeTest()
        {
            return MapContentPersistence.RunPerSceneIsolationSmokeTest();
        }

        private static Dictionary<string, string> FindThemeAtlasPaths(string rootFolder, string suffix)
        {
            string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { rootFolder.TrimEnd('/') });
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]).Replace('\\', '/');
                if (!path.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) ||
                    !TryGetThemeName(path, out string themeName))
                {
                    continue;
                }

                string expectedFileName = themeName + suffix;
                if (!string.Equals(Path.GetFileName(path), expectedFileName, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException(
                        $"Theme atlas '{path}' must be named '{expectedFileName}'.");
                }

                if (result.ContainsKey(themeName))
                {
                    throw new InvalidOperationException($"Theme '{themeName}' has duplicate '{suffix}' atlases.");
                }

                result.Add(themeName, path);
            }

            return result;
        }

        private static void ValidateThemePlacement(
            GameObject placed,
            Sprite expectedSprite,
            int expectedOrder,
            Type expectedColliderType)
        {
            SpriteRenderer renderer = placed != null ? placed.GetComponent<SpriteRenderer>() : null;
            Collider2D collider = placed != null ? placed.GetComponent<Collider2D>() : null;
            bool colliderMatches = expectedColliderType == null
                ? collider == null
                : collider != null && collider.GetType() == expectedColliderType;
            if (placed == null ||
                renderer == null ||
                renderer.sprite != expectedSprite ||
                renderer.sortingOrder != expectedOrder ||
                !colliderMatches)
            {
                throw new InvalidOperationException(
                    "A themed palette item was placed with incorrect sprite, order, or collider defaults.");
            }
        }

        private static void FindThemePlacementSamples(
            List<CatalogSpriteEntry> entries,
            string preferredTheme,
            out CatalogSpriteEntry blockEntry,
            out CatalogSpriteEntry propEntry)
        {
            blockEntry = null;
            propEntry = null;
            if (!string.IsNullOrEmpty(preferredTheme))
            {
                for (int i = 0; i < entries.Count; i++)
                {
                    CatalogSpriteEntry entry = entries[i];
                    if (!entry.IsThemeAsset ||
                        !string.Equals(entry.ThemeName, preferredTheme, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (entry.MaterialKind == CatalogMaterialKind.Blocks && blockEntry == null)
                    {
                        blockEntry = entry;
                    }
                    else if (entry.MaterialKind == CatalogMaterialKind.Props && propEntry == null)
                    {
                        propEntry = entry;
                    }
                }

                if (blockEntry != null && propEntry != null)
                {
                    return;
                }

                blockEntry = null;
                propEntry = null;
            }

            for (int i = 0; i < entries.Count; i++)
            {
                CatalogSpriteEntry candidateBlock = entries[i];
                if (!candidateBlock.IsThemeAsset ||
                    candidateBlock.MaterialKind != CatalogMaterialKind.Blocks)
                {
                    continue;
                }

                for (int propIndex = 0; propIndex < entries.Count; propIndex++)
                {
                    CatalogSpriteEntry candidateProp = entries[propIndex];
                    if (candidateProp.IsThemeAsset &&
                        candidateProp.MaterialKind == CatalogMaterialKind.Props &&
                        string.Equals(
                            candidateProp.ThemeName,
                            candidateBlock.ThemeName,
                            StringComparison.OrdinalIgnoreCase))
                    {
                        blockEntry = candidateBlock;
                        propEntry = candidateProp;
                        return;
                    }
                }
            }
        }

        private static GameObject CreatePreviewSpritePlacement(
            Transform root,
            Sprite sprite,
            string objectName,
            int sortingOrder,
            ColliderChoice collider)
        {
            GameObject preview = new GameObject(objectName);
            preview.transform.SetParent(root, false);
            SpriteRenderer renderer = preview.AddComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            renderer.sortingOrder = sortingOrder;
            if (collider == ColliderChoice.BoxCollider2D)
            {
                preview.AddComponent<BoxCollider2D>();
            }
            else if (collider == ColliderChoice.PolygonCollider2D)
            {
                preview.AddComponent<PolygonCollider2D>();
            }

            return preview;
        }

        public static string RunParallaxApplicationSmokeTest()
        {
            HanRiverMapEditorWindow window = CreateInstance<HanRiverMapEditorWindow>();
            Scene previewScene = EditorSceneManager.NewPreviewScene();
            MapDefinition previewMap = null;
            try
            {
                window.RefreshAssetCatalogs(true);
                ParallaxBackgroundSet set = null;
                for (int i = 0; i < window.parallaxSets.Count; i++)
                {
                    if (window.parallaxSets[i].IsComplete)
                    {
                        set = window.parallaxSets[i];
                        break;
                    }
                }

                if (set == null)
                {
                    throw new InvalidOperationException("A complete parallax set is missing.");
                }

                GameObject cameraObject = new GameObject("Parallax Preview Camera");
                SceneManager.MoveGameObjectToScene(cameraObject, previewScene);
                Camera previewCamera = cameraObject.AddComponent<Camera>();
                previewCamera.orthographic = true;
                previewCamera.orthographicSize = 4.7f;
                cameraObject.transform.position = new Vector3(0f, 0f, -10f);

                GameObject backgroundRoot = new GameObject(BackgroundObjectName);
                SceneManager.MoveGameObjectToScene(backgroundRoot, previewScene);
                SpriteRenderer stableRenderer = backgroundRoot.AddComponent<SpriteRenderer>();
                stableRenderer.sprite = set.Far;
                stableRenderer.sortingOrder = -100;
                stableRenderer.enabled = false;

                window.sceneCamera = previewCamera;
                window.backgroundRenderer = stableRenderer;
                previewMap = CreateInstance<MapDefinition>();
                window.mapDefinition = previewMap;
                window.SetMapBackgroundData(set.Far, set.Far, set.Mid, set.Near);

                Transform far = CreatePreviewParallaxLayer(
                    window, backgroundRoot.transform, ParallaxFarObjectName, set.Far, -100, 0.05f, 0.02f, 2f);
                Transform mid = CreatePreviewParallaxLayer(
                    window, backgroundRoot.transform, ParallaxMidObjectName, set.Mid, -90, 0.18f, 0.06f, 1f);
                Transform near = CreatePreviewParallaxLayer(
                    window, backgroundRoot.transform, ParallaxNearObjectName, set.Near, -80, 0.35f, 0.12f, 0f);
                ValidateAppliedParallaxLayer(far, set.Far, -100, 0.05f, 0.02f);
                ValidateAppliedParallaxLayer(mid, set.Mid, -90, 0.18f, 0.06f);
                ValidateAppliedParallaxLayer(near, set.Near, -80, 0.35f, 0.12f);

                if (stableRenderer.enabled ||
                    previewMap.PreviewImage != set.Far ||
                    previewMap.ParallaxLayers.Count != 3 ||
                    previewMap.ParallaxLayers[0] != set.Far ||
                    previewMap.ParallaxLayers[1] != set.Mid ||
                    previewMap.ParallaxLayers[2] != set.Near ||
                    !string.Equals(window.GetAppliedParallaxThemeName(), set.ThemeName, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException("Preview parallax layers and cloned MapDefinition were not synchronized.");
                }

                return $"3-layer preview configuration passed without saving or Undo changes | set={set.DisplayName}";
            }
            finally
            {
                if (previewMap != null)
                {
                    DestroyImmediate(previewMap);
                }

                DestroyImmediate(window);
                if (previewScene.IsValid())
                {
                    EditorSceneManager.ClosePreviewScene(previewScene);
                }
            }
        }

        private static Transform CreatePreviewParallaxLayer(
            HanRiverMapEditorWindow window,
            Transform parent,
            string layerName,
            Sprite sprite,
            int sortingOrder,
            float horizontalFactor,
            float verticalFactor,
            float zPosition)
        {
            GameObject layerObject = new GameObject(layerName);
            layerObject.transform.SetParent(parent, false);
            layerObject.transform.position = new Vector3(0f, 0f, zPosition);
            SpriteRenderer renderer = layerObject.AddComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            renderer.sortingOrder = sortingOrder;
            window.FitRendererToCamera(renderer, false);
            ParallaxLayer2D motion = layerObject.AddComponent<ParallaxLayer2D>();
            motion.Configure(window.sceneCamera.transform, horizontalFactor, verticalFactor);

            return layerObject.transform;
        }

        private static void ValidateAppliedParallaxLayer(
            Transform layer,
            Sprite expectedSprite,
            int expectedOrder,
            float expectedHorizontalFactor,
            float expectedVerticalFactor)
        {
            SpriteRenderer renderer = layer != null ? layer.GetComponent<SpriteRenderer>() : null;
            ParallaxLayer2D motion = layer != null ? layer.GetComponent<ParallaxLayer2D>() : null;
            if (layer == null ||
                renderer == null ||
                renderer.sprite != expectedSprite ||
                renderer.sortingOrder != expectedOrder ||
                motion == null ||
                !Mathf.Approximately(motion.HorizontalFactor, expectedHorizontalFactor) ||
                !Mathf.Approximately(motion.VerticalFactor, expectedVerticalFactor) ||
                layer.GetComponent<Collider2D>() != null)
            {
                throw new InvalidOperationException("A generated parallax layer has incorrect art, sorting, motion, or collision.");
            }
        }

        private static bool TryGetExpectedAtlasSpriteCount(string assetPath, out int expectedCount)
        {
            string path = assetPath.Replace('\\', '/');
            if (string.Equals(path, RoadBlocksPath, StringComparison.OrdinalIgnoreCase) ||
                (path.StartsWith(ThemeBlocksFolder, StringComparison.OrdinalIgnoreCase) &&
                 path.EndsWith("_Blocks.png", StringComparison.OrdinalIgnoreCase)))
            {
                expectedCount = 16;
                return true;
            }

            if (string.Equals(path, StreetPropsPath, StringComparison.OrdinalIgnoreCase) ||
                (path.StartsWith(MapObjectCatalogFolder, StringComparison.OrdinalIgnoreCase) &&
                 path.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) ||
                (path.StartsWith(ThemePropsFolder, StringComparison.OrdinalIgnoreCase) &&
                 path.EndsWith("_Props.png", StringComparison.OrdinalIgnoreCase)))
            {
                expectedCount = 12;
                return true;
            }

            expectedCount = 0;
            return false;
        }

        private static int CountSpritesAtPath(string assetPath)
        {
            Object[] assets = AssetDatabase.LoadAllAssetsAtPath(assetPath);
            int spriteCount = 0;
            for (int i = 0; i < assets.Length; i++)
            {
                if (assets[i] is Sprite)
                {
                    spriteCount++;
                }
            }

            return spriteCount;
        }

        private static int ValidateAtlasSpriteCount(string assetPath, int expectedCount)
        {
            int spriteCount = CountSpritesAtPath(assetPath);

            if (spriteCount != expectedCount)
            {
                throw new InvalidOperationException(
                    $"{assetPath} expected {expectedCount} sliced sprites but found {spriteCount}.");
            }

            return spriteCount;
        }

        internal static string RunPlacementSmokeTest()
        {
            Sprite smokeSprite = AssetDatabase.LoadAssetAtPath<Sprite>(
                "Assets/Game/Art/Generated/TrainingSlime.asset");
            if (smokeSprite == null)
            {
                throw new InvalidOperationException("The placement smoke-test Sprite is missing.");
            }

            GameObject smokePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BackgroundLayoutPrefabPath);
            if (smokePrefab == null)
            {
                throw new InvalidOperationException("The placement smoke-test Prefab is missing.");
            }

            Scene previewScene = EditorSceneManager.NewPreviewScene();
            Object previousSelection = Selection.activeObject;
            try
            {
                GameObject rootObject = new GameObject("Placement Preview Root");
                SceneManager.MoveGameObjectToScene(rootObject, previewScene);
                Transform root = rootObject.transform;
                Vector3 spritePosition = new Vector3(7.25f, 1.25f, 0f);
                GameObject spritePreview = CreatePreviewSpritePlacement(
                    root,
                    smokeSprite,
                    "Sprite Placement Preview",
                    12,
                    ColliderChoice.BoxCollider2D);
                spritePreview.transform.position = spritePosition;
                SpriteRenderer renderer = spritePreview.GetComponent<SpriteRenderer>();
                if (spritePreview.transform.parent != root ||
                    renderer == null ||
                    renderer.sprite != smokeSprite ||
                    renderer.sortingOrder != 12 ||
                    spritePreview.GetComponent<BoxCollider2D>() == null)
                {
                    throw new InvalidOperationException("Isolated Sprite placement preview is incorrect.");
                }

                GameObject prefabPreview = PrefabUtility.InstantiatePrefab(smokePrefab, previewScene) as GameObject;
                if (prefabPreview == null)
                {
                    throw new InvalidOperationException("Could not instantiate the placement Prefab in a preview scene.");
                }

                Vector3 prefabPosition = new Vector3(-6.5f, 1.75f, 0f);
                Vector3 prefabScale = new Vector3(1.25f, 0.8f, 1f);
                prefabPreview.transform.SetParent(root, false);
                prefabPreview.name = "Prefab Placement Preview";
                prefabPreview.transform.position = prefabPosition;
                prefabPreview.transform.localScale = prefabScale;
                SortingGroup prefabSorting = prefabPreview.GetComponent<SortingGroup>();
                if (prefabSorting == null)
                {
                    prefabSorting = prefabPreview.AddComponent<SortingGroup>();
                }

                prefabSorting.sortingOrder = 30;
                if (prefabPreview.GetComponent<Collider2D>() == null)
                {
                    prefabPreview.AddComponent<BoxCollider2D>();
                }

                if (prefabPreview.transform.parent != root ||
                    prefabPreview.transform.position != prefabPosition ||
                    prefabPreview.transform.localScale != prefabScale ||
                    prefabSorting == null ||
                    prefabSorting.sortingOrder != 30 ||
                    prefabPreview.GetComponent<BoxCollider2D>() == null ||
                    !PrefabUtility.IsPartOfPrefabInstance(prefabPreview))
                {
                    throw new InvalidOperationException("Isolated Prefab placement preview did not preserve overrides.");
                }

                return "Sprite/Prefab placement defaults passed in an isolated preview scene without saving or Undo changes";
            }
            finally
            {
                Selection.activeObject = previousSelection;
                if (previewScene.IsValid())
                {
                    EditorSceneManager.ClosePreviewScene(previewScene);
                }
            }
        }

        private void SetStatus(string message, MessageType type)
        {
            statusMessage = message;
            statusType = type;
            Repaint();
        }
    }
}
