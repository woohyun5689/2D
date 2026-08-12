using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Overlays;
using UnityEditor.Toolbars;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using PaletteItem = HanRiverRPG.Editor.HanRiverScenePlacementController.PaletteItem;

namespace HanRiverRPG.Editor
{
    /// <summary>
    /// A compact Scene View toolbar. The large catalog only exists while its popup is open, so
    /// normal map editing keeps almost the entire Scene View visible.
    /// </summary>
    [Overlay(
        typeof(SceneView),
        OverlayId,
        "맵 직접 배치",
        true,
        defaultDockZone = DockZone.TopToolbar,
        defaultDockPosition = DockPosition.Top,
        defaultDockIndex = 1,
        defaultLayout = Layout.HorizontalToolbar)]
    internal sealed class HanRiverScenePlacementOverlay : Overlay, ICreateHorizontalToolbar
    {
        internal const string OverlayId = "Scene View/Han River Map Toolbar v2";

        private SceneView Owner => containerWindow as SceneView;

        private EditorToolbarButton paletteButton;
        private EditorToolbarButton selectionButton;
        private EditorToolbarButton placementButton;
        private EditorToolbarButton frameButton;
        private EditorToolbarButton saveButton;
        private EditorToolbarButton moreButton;

        public HanRiverScenePlacementOverlay()
        {
            minSize = new Vector2(280f, 24f);
            maxSize = new Vector2(680f, 42f);
            collapsedIcon = EditorGUIUtility.IconContent("Grid.PaintTool").image as Texture2D;
        }

        public override void OnCreated()
        {
            base.OnCreated();
            displayedChanged += OnDisplayedChanged;
            collapsedChanged += OnCollapsedChanged;
            HanRiverScenePlacementController.StateChanged += RefreshToolbar;
        }

        public override void OnWillBeDestroyed()
        {
            displayedChanged -= OnDisplayedChanged;
            collapsedChanged -= OnCollapsedChanged;
            HanRiverScenePlacementController.StateChanged -= RefreshToolbar;
            StopOwnedPlacement();
            base.OnWillBeDestroyed();
        }

        public OverlayToolbar CreateHorizontalToolbarContent()
        {
            var toolbar = new OverlayToolbar();
            BuildToolbar(toolbar);
            return toolbar;
        }

        public override VisualElement CreatePanelContent()
        {
            var root = new VisualElement();
            root.style.flexDirection = FlexDirection.Row;
            root.style.flexWrap = Wrap.NoWrap;
            root.style.paddingLeft = 3f;
            root.style.paddingRight = 3f;
            BuildToolbar(root);
            return root;
        }

        private void BuildToolbar(VisualElement root)
        {
            paletteButton = CreateButton("▦ 팔레트", ShowPalette, "길 블록과 설치물을 고릅니다.");
            selectionButton = CreateButton("선택 없음", ShowPalette, "현재 선택한 배치 소재입니다.");
            placementButton = CreateButton("배치 꺼짐", TogglePlacement, "선택 소재를 Scene 클릭으로 배치합니다.");
            frameButton = CreateButton("전체 보기", FrameMap, "현재 맵 전체가 보이게 맞춥니다.");
            saveButton = CreateButton("저장", SaveScene, "현재 씬과 이 씬 전용 배치를 저장합니다.");
            moreButton = CreateButton("⋮", ShowMoreMenu, "배경·Hierarchy·2D 보기 도구");

            selectionButton.style.maxWidth = 130f;
            selectionButton.style.minWidth = 72f;
            root.Add(paletteButton);
            root.Add(selectionButton);
            root.Add(placementButton);
            root.Add(frameButton);
            root.Add(saveButton);
            root.Add(moreButton);
            RefreshToolbar();
        }

        private static EditorToolbarButton CreateButton(string text, Action action, string tooltip)
        {
            var button = new EditorToolbarButton(action)
            {
                text = text,
                tooltip = tooltip
            };
            return button;
        }

        private void RefreshToolbar()
        {
            if (paletteButton == null)
            {
                return;
            }

            PaletteItem selected = HanRiverScenePlacementController.SelectedItem;
            bool canEdit = HanRiverScenePlacementController.CanEditActiveScene;
            bool isOwner = HanRiverScenePlacementController.IsPlacementOwner(Owner);
            bool isDirty = UnityEngine.SceneManagement.SceneManager.GetActiveScene().isDirty;

            selectionButton.text = selected == null || selected.Sprite == null
                ? "선택 없음"
                : Shorten(selected.DisplayName, 12);
            selectionButton.tooltip = selected == null
                ? "팔레트에서 소재를 선택하세요."
                : $"{selected.DisplayName}\n{(selected.IsBlock ? "길 블록" : "설치물")} · " +
                  (string.IsNullOrEmpty(selected.ThemeName) ? "공용" : selected.ThemeName);
            placementButton.text = isOwner ? "● 배치 켜짐" : "○ 배치 꺼짐";
            placementButton.tooltip = isOwner
                ? "Scene을 클릭하면 계속 배치됩니다. Esc 또는 우클릭으로 종료합니다."
                : "선택한 소재의 Scene 직접 배치를 시작합니다.";
            saveButton.text = isDirty ? "저장 ●" : "저장";

            paletteButton.SetEnabled(canEdit);
            selectionButton.SetEnabled(canEdit);
            placementButton.SetEnabled(canEdit && selected != null && selected.Sprite != null);
            frameButton.SetEnabled(canEdit);
            saveButton.SetEnabled(canEdit);
        }

        private void ShowPalette()
        {
            SceneView owner = Owner ?? SceneView.lastActiveSceneView;
            if (owner == null)
            {
                return;
            }

            HanRiverScenePlacementController.SetPlacementActive(false);
            Rect activator = paletteButton != null ? paletteButton.worldBound : new Rect(8f, 24f, 1f, 1f);
            activator = GUIUtility.GUIToScreenRect(activator);
            UnityEditor.PopupWindow.Show(activator, new MapPalettePopup(owner));
        }

        internal static void ShowPaletteForMenu(SceneView owner)
        {
            if (owner == null)
            {
                return;
            }

            HanRiverScenePlacementController.SetPlacementActive(false);
            Rect activator = GUIUtility.GUIToScreenRect(new Rect(12f, 28f, 1f, 1f));
            UnityEditor.PopupWindow.Show(activator, new MapPalettePopup(owner));
        }

        private void TogglePlacement()
        {
            SceneView owner = Owner ?? SceneView.lastActiveSceneView;
            bool next = !HanRiverScenePlacementController.IsPlacementOwner(owner);
            HanRiverScenePlacementController.SetPlacementActive(next, owner);
        }

        private void FrameMap()
        {
            HanRiverScenePlacementController.FrameMap();
        }

        private void SaveScene()
        {
            HanRiverScenePlacementController.SaveActiveScene();
            RefreshToolbar();
        }

        private void ShowMoreMenu()
        {
            var menu = new GenericMenu();
            menu.AddItem(new GUIContent("2D 보기"), false, HanRiverScenePlacementController.PrepareSceneView);
            menu.AddItem(new GUIContent("맵 전체 보기"), false, HanRiverScenePlacementController.FrameMap);
            menu.AddSeparator(string.Empty);
            menu.AddItem(new GUIContent("배경을 Hierarchy에서 선택"), false,
                HanRiverScenePlacementController.SelectBackgroundRoot);
            menu.AddItem(new GUIContent("배치 목록을 Hierarchy에서 선택"), false,
                HanRiverScenePlacementController.SelectUserObjectsRoot);
            menu.AddSeparator(string.Empty);
            menu.AddItem(new GUIContent("팔레트 목록 새로고침"), false,
                HanRiverScenePlacementController.RefreshCatalog);
            menu.ShowAsContext();
        }

        private void OnDisplayedChanged(bool value)
        {
            if (!value)
            {
                StopOwnedPlacement();
            }
        }

        private void OnCollapsedChanged(bool value)
        {
            if (value)
            {
                StopOwnedPlacement();
            }
        }

        private void StopOwnedPlacement()
        {
            if (HanRiverScenePlacementController.IsPlacementOwner(Owner))
            {
                HanRiverScenePlacementController.SetPlacementActive(false);
            }
        }

        private static string Shorten(string value, int length)
        {
            if (string.IsNullOrEmpty(value) || value.Length <= length)
            {
                return string.IsNullOrEmpty(value) ? "선택됨" : value;
            }

            return value.Substring(0, Mathf.Max(1, length - 1)) + "…";
        }

        private sealed class MapPalettePopup : PopupWindowContent
        {
            private const string AllThemes = "전체 테마";
            private const string SharedTheme = "공용";
            private const string AllKinds = "전체";
            private const string BlocksKind = "길 블록";
            private const string PropsKind = "설치물";
            private const float CardHeight = 112f;
            private const float RowHeight = 116f;

            private sealed class PaletteRow
            {
                internal readonly List<PaletteItem> Items = new List<PaletteItem>();
            }

            private readonly SceneView owner;
            private readonly List<PaletteItem> catalog = new List<PaletteItem>();
            private readonly List<PaletteRow> rows = new List<PaletteRow>();
            private readonly List<string> themeChoices = new List<string>();

            private Vector2 popupSize;
            private int columnCount;
            private string search = string.Empty;
            private string themeFilter = AllThemes;
            private string kindFilter = AllKinds;
            private int initialThemeIndex;

            private ListView list;
            private Label countLabel;
            private Image selectedPreview;
            private Label selectedName;
            private Label selectedDetails;
            private Button startButton;

            internal MapPalettePopup(SceneView sceneView)
            {
                owner = sceneView;
                float availableWidth = sceneView != null ? sceneView.position.width - 36f : 620f;
                float availableHeight = sceneView != null ? sceneView.position.height * 0.55f : 400f;
                popupSize = new Vector2(
                    Mathf.Clamp(availableWidth, 430f, 680f),
                    Mathf.Clamp(availableHeight, 300f, 440f));
                columnCount = popupSize.x >= 610f ? 5 : popupSize.x >= 500f ? 4 : 3;
            }

            public override Vector2 GetWindowSize()
            {
                return popupSize;
            }

            public override void OnOpen()
            {
                HanRiverScenePlacementController.StateChanged += RefreshSelection;
            }

            public override void OnClose()
            {
                HanRiverScenePlacementController.StateChanged -= RefreshSelection;
            }

            public override VisualElement CreateGUI()
            {
                CaptureCatalog();

                var root = new VisualElement();
                root.style.flexGrow = 1f;
                root.style.paddingLeft = 8f;
                root.style.paddingRight = 8f;
                root.style.paddingTop = 8f;
                root.style.paddingBottom = 8f;

                root.Add(BuildFilterBar());
                list = new ListView(rows, RowHeight, MakeRow, BindRow)
                {
                    selectionType = SelectionType.None,
                    virtualizationMethod = CollectionVirtualizationMethod.FixedHeight,
                    horizontalScrollingEnabled = false,
                    showAlternatingRowBackgrounds = AlternatingRowBackground.None,
                    showBorder = false
                };
                list.style.flexGrow = 1f;
                list.style.flexBasis = 0f;
                list.style.minHeight = 120f;
                root.Add(list);
                root.Add(BuildFooter());

                RebuildRows();
                RefreshSelection();
                return root;
            }

            private VisualElement BuildFilterBar()
            {
                var bar = new VisualElement();
                bar.style.flexDirection = FlexDirection.Row;
                bar.style.flexShrink = 0f;
                bar.style.marginBottom = 6f;

                var searchField = new ToolbarSearchField();
                searchField.style.flexGrow = 1f;
                searchField.style.minWidth = 120f;
                searchField.tooltip = "이름·테마 검색";
                searchField.RegisterValueChangedCallback(evt =>
                {
                    search = evt.newValue ?? string.Empty;
                    RebuildRows();
                });
                bar.Add(searchField);

                BuildThemeChoices();
                var themeField = new DropdownField(themeChoices, initialThemeIndex);
                themeField.style.width = 130f;
                themeField.style.marginLeft = 5f;
                themeField.RegisterValueChangedCallback(evt =>
                {
                    themeFilter = evt.newValue ?? AllThemes;
                    RebuildRows();
                });
                bar.Add(themeField);

                var kindField = new DropdownField(
                    new List<string> { AllKinds, BlocksKind, PropsKind }, 0);
                kindField.style.width = 92f;
                kindField.style.marginLeft = 5f;
                kindField.RegisterValueChangedCallback(evt =>
                {
                    kindFilter = evt.newValue ?? AllKinds;
                    RebuildRows();
                });
                bar.Add(kindField);

                countLabel = new Label("0개");
                countLabel.style.minWidth = 52f;
                countLabel.style.unityTextAlign = TextAnchor.MiddleRight;
                countLabel.style.marginLeft = 5f;
                bar.Add(countLabel);
                return bar;
            }

            private VisualElement BuildFooter()
            {
                var footer = new VisualElement();
                footer.style.flexDirection = FlexDirection.Row;
                footer.style.flexShrink = 0f;
                footer.style.height = 58f;
                footer.style.marginTop = 6f;
                footer.style.paddingTop = 5f;
                footer.style.borderTopWidth = 1f;
                footer.style.borderTopColor = EditorGUIUtility.isProSkin
                    ? new Color(0.3f, 0.3f, 0.3f)
                    : new Color(0.65f, 0.65f, 0.65f);

                selectedPreview = new Image { scaleMode = ScaleMode.ScaleToFit };
                selectedPreview.style.width = 52f;
                selectedPreview.style.height = 52f;
                selectedPreview.style.marginRight = 8f;
                selectedPreview.style.backgroundColor = EditorGUIUtility.isProSkin
                    ? new Color(0.11f, 0.11f, 0.11f)
                    : new Color(0.78f, 0.78f, 0.78f);
                footer.Add(selectedPreview);

                var details = new VisualElement();
                details.style.flexGrow = 1f;
                details.style.justifyContent = Justify.Center;
                selectedName = new Label("선택된 소재 없음");
                selectedName.style.unityFontStyleAndWeight = FontStyle.Bold;
                selectedDetails = new Label("카드를 눌러 소재를 선택하세요.");
                selectedDetails.style.fontSize = 10f;
                details.Add(selectedName);
                details.Add(selectedDetails);
                footer.Add(details);

                startButton = new Button(StartPlacement) { text = "배치 시작" };
                startButton.style.width = 100f;
                startButton.style.height = 32f;
                startButton.style.alignSelf = Align.Center;
                footer.Add(startButton);
                return footer;
            }

            private void CaptureCatalog()
            {
                catalog.Clear();
                IReadOnlyList<PaletteItem> items = HanRiverScenePlacementController.Items;
                for (int i = 0; i < items.Count; i++)
                {
                    if (items[i] != null && items[i].Sprite != null)
                    {
                        catalog.Add(items[i]);
                    }
                }
            }

            private void BuildThemeChoices()
            {
                themeChoices.Clear();
                themeChoices.Add(AllThemes);
                var themes = new SortedSet<string>(StringComparer.CurrentCultureIgnoreCase);
                bool hasShared = false;
                for (int i = 0; i < catalog.Count; i++)
                {
                    if (string.IsNullOrEmpty(catalog[i].ThemeName))
                    {
                        hasShared = true;
                    }
                    else
                    {
                        themes.Add(catalog[i].ThemeName);
                    }
                }

                if (hasShared)
                {
                    themeChoices.Add(SharedTheme);
                }

                foreach (string theme in themes)
                {
                    themeChoices.Add(theme);
                }

                string appliedTheme = HanRiverScenePlacementController.AppliedTheme;
                initialThemeIndex = !string.IsNullOrEmpty(appliedTheme)
                    ? themeChoices.FindIndex(choice =>
                        string.Equals(choice, appliedTheme, StringComparison.OrdinalIgnoreCase))
                    : 0;
                if (initialThemeIndex < 0)
                {
                    initialThemeIndex = 0;
                }

                themeFilter = themeChoices[initialThemeIndex];
            }

            private void RebuildRows()
            {
                if (list == null)
                {
                    return;
                }

                rows.Clear();
                PaletteRow row = null;
                int visible = 0;
                for (int i = 0; i < catalog.Count; i++)
                {
                    PaletteItem item = catalog[i];
                    if (!Matches(item))
                    {
                        continue;
                    }

                    if (row == null || row.Items.Count >= columnCount)
                    {
                        row = new PaletteRow();
                        rows.Add(row);
                    }

                    row.Items.Add(item);
                    visible++;
                }

                countLabel.text = $"{visible}개";
                list.itemsSource = rows;
                list.Rebuild();
            }

            private bool Matches(PaletteItem item)
            {
                if (themeFilter != AllThemes)
                {
                    if (themeFilter == SharedTheme)
                    {
                        if (!string.IsNullOrEmpty(item.ThemeName))
                        {
                            return false;
                        }
                    }
                    else if (!string.Equals(themeFilter, item.ThemeName, StringComparison.OrdinalIgnoreCase))
                    {
                        return false;
                    }
                }

                if (kindFilter == BlocksKind && !item.IsBlock)
                {
                    return false;
                }

                if (kindFilter == PropsKind && item.IsBlock)
                {
                    return false;
                }

                string trimmed = string.IsNullOrWhiteSpace(search) ? string.Empty : search.Trim();
                return string.IsNullOrEmpty(trimmed) ||
                       Contains(item.SearchText, trimmed) ||
                       Contains(item.DisplayName, trimmed) ||
                       Contains(item.ThemeName, trimmed) ||
                       Contains(item.Sprite.name, trimmed);
            }

            private VisualElement MakeRow()
            {
                var row = new VisualElement();
                row.style.flexDirection = FlexDirection.Row;
                row.style.height = RowHeight;
                return row;
            }

            private void BindRow(VisualElement rowElement, int index)
            {
                rowElement.Clear();
                if (index < 0 || index >= rows.Count)
                {
                    return;
                }

                PaletteRow row = rows[index];
                float cardWidth = Mathf.Floor((popupSize.x - 28f) / columnCount);
                for (int i = 0; i < row.Items.Count; i++)
                {
                    rowElement.Add(CreateCard(row.Items[i], cardWidth));
                }
            }

            private VisualElement CreateCard(PaletteItem item, float width)
            {
                var card = new Button(() => Select(item));
                card.style.width = width;
                card.style.height = CardHeight;
                card.style.marginLeft = 2f;
                card.style.marginRight = 2f;
                card.style.marginTop = 2f;
                card.style.marginBottom = 2f;
                card.style.paddingLeft = 3f;
                card.style.paddingRight = 3f;
                card.style.paddingTop = 3f;
                card.style.paddingBottom = 3f;
                card.style.flexDirection = FlexDirection.Column;

                var image = new Image { scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
                image.style.height = 76f;
                image.style.flexShrink = 0f;
                SetSprite(image, item.Sprite);
                card.Add(image);

                var name = new Label(Shorten(item.DisplayName, 15));
                name.pickingMode = PickingMode.Ignore;
                name.style.unityTextAlign = TextAnchor.MiddleCenter;
                name.style.unityFontStyleAndWeight = FontStyle.Bold;
                name.style.fontSize = 10f;
                name.style.whiteSpace = WhiteSpace.NoWrap;
                card.Add(name);

                string theme = string.IsNullOrEmpty(item.ThemeName) ? SharedTheme : item.ThemeName;
                var context = new Label($"{(item.IsBlock ? "길" : "설치물")} · {Shorten(theme, 12)}");
                context.pickingMode = PickingMode.Ignore;
                context.style.unityTextAlign = TextAnchor.MiddleCenter;
                context.style.fontSize = 9f;
                context.style.whiteSpace = WhiteSpace.NoWrap;
                card.Add(context);
                card.tooltip = $"{item.DisplayName}\n{(item.IsBlock ? BlocksKind : PropsKind)} · {theme}";
                return card;
            }

            private void Select(PaletteItem item)
            {
                HanRiverScenePlacementController.Select(item);
                RefreshSelection();
                list.RefreshItems();
            }

            private void RefreshSelection()
            {
                if (selectedName == null)
                {
                    return;
                }

                PaletteItem item = HanRiverScenePlacementController.SelectedItem;
                bool selected = item != null && item.Sprite != null;
                startButton.SetEnabled(selected && HanRiverScenePlacementController.CanEditActiveScene);
                if (!selected)
                {
                    selectedPreview.image = null;
                    selectedName.text = "선택된 소재 없음";
                    selectedDetails.text = "카드를 눌러 소재를 선택하세요.";
                    return;
                }

                SetSprite(selectedPreview, item.Sprite);
                selectedName.text = item.DisplayName;
                selectedDetails.text = $"{(item.IsBlock ? BlocksKind : PropsKind)} · " +
                                       (string.IsNullOrEmpty(item.ThemeName) ? SharedTheme : item.ThemeName);
            }

            private void StartPlacement()
            {
                HanRiverScenePlacementController.SetPlacementActive(true, owner);
                editorWindow?.Close();
                owner?.Focus();
            }

            private static bool Contains(string source, string value)
            {
                return !string.IsNullOrEmpty(source) &&
                       source.IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0;
            }

            private static void SetSprite(Image image, Sprite sprite)
            {
                if (image == null || sprite == null || sprite.texture == null)
                {
                    if (image != null)
                    {
                        image.image = null;
                    }
                    return;
                }

                image.image = sprite.texture;
                Rect rect = sprite.textureRect;
                Texture texture = sprite.texture;
                image.uv = new Rect(
                    rect.x / texture.width,
                    rect.y / texture.height,
                    rect.width / texture.width,
                    rect.height / texture.height);
            }
        }
    }

    /// <summary>Menu-backed palette preview used for editor validation and manual discovery.</summary>
    internal static class HanRiverPalettePreviewMenu
    {
        [MenuItem("Tools/Han River RPG/팔레트 열기", false, 1)]
        private static void OpenPalette()
        {
            HanRiverScenePlacementOverlay.ShowPaletteForMenu(SceneView.lastActiveSceneView);
        }
    }
}
