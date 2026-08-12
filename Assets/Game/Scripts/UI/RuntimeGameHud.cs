using System;
using System.Collections.Generic;
using UnityEngine;

namespace HanRiverRPG
{
    /// <summary>
    /// Package-free runtime HUD and keyboard binding screen. It bootstraps itself so a
    /// prototype scene does not need a Canvas, EventSystem, or prefab.
    /// </summary>
    [DefaultExecutionOrder(900)]
    [DisallowMultipleComponent]
    public sealed class RuntimeGameHud : MonoBehaviour
    {
        private const float ReferenceWidth = 1920f;
        private const float ReferenceHeight = 1080f;
        private const float SourceSearchInterval = 1f;

        private static readonly GameActionId[] SkillActions =
        {
            GameActionId.Skill1,
            GameActionId.Skill2,
            GameActionId.Skill3,
            GameActionId.Skill4,
            GameActionId.Skill5,
            GameActionId.Skill6,
            GameActionId.Skill7,
            GameActionId.Skill8
        };

        private static readonly BindingRow[] BindingRows =
        {
            new BindingRow(GameActionId.MoveLeft, "왼쪽 이동"),
            new BindingRow(GameActionId.MoveRight, "오른쪽 이동"),
            new BindingRow(GameActionId.MoveUp, "위로 이동 / 포탈"),
            new BindingRow(GameActionId.MoveDown, "아래로 이동"),
            new BindingRow(GameActionId.Jump, "점프"),
            new BindingRow(GameActionId.BasicAttack, "평타"),
            new BindingRow(GameActionId.Skill1, "스킬 1"),
            new BindingRow(GameActionId.Skill2, "스킬 2"),
            new BindingRow(GameActionId.Skill3, "스킬 3"),
            new BindingRow(GameActionId.Skill4, "스킬 4"),
            new BindingRow(GameActionId.Skill5, "스킬 5"),
            new BindingRow(GameActionId.Skill6, "스킬 6"),
            new BindingRow(GameActionId.Skill7, "스킬 7"),
            new BindingRow(GameActionId.Skill8, "스킬 8")
        };

        private static RuntimeGameHud instance;

        [Header("Optional gameplay source")]
        [Tooltip("Assign a MonoBehaviour implementing IPlayerHudDataSource, or register one at runtime.")]
        [SerializeField] private MonoBehaviour dataSourceBehaviour;

        [Header("Fallback / preview values")]
        [SerializeField] private string fallbackPlayerName = "한강 용사";
        [SerializeField, Min(1)] private int fallbackLevel = 1;
        [SerializeField, Min(0f)] private float fallbackCurrentHp = 100f;
        [SerializeField, Min(1f)] private float fallbackMaxHp = 100f;
        [SerializeField, Min(0f)] private float fallbackCurrentMp = 50f;
        [SerializeField, Min(1f)] private float fallbackMaxMp = 50f;
        [SerializeField] private bool showControlGuide = true;

        private readonly Dictionary<GameActionId, SkillHudState> pushedSkillStates =
            new Dictionary<GameActionId, SkillHudState>();

        private IPlayerHudDataSource dataSource;
        private CasualGuiTheme theme;
        private bool settingsOpen;
        private float nextSourceSearchTime;
        private float displayedHp;
        private float displayedMp;
        private string transientMessage;
        private float transientMessageUntil;
        private GameActionId pendingUiAction;
        private bool hasPendingUiAction;

        public static RuntimeGameHud Instance
        {
            get { return instance; }
        }

        public bool IsSettingsOpen
        {
            get { return settingsOpen; }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            RuntimeGameHud existing = FindFirstObjectByType<RuntimeGameHud>();
            if (existing != null)
            {
                return;
            }

            GameObject hudObject = new GameObject("[Runtime Game HUD]");
            hudObject.AddComponent<RuntimeGameHud>();
        }

        private void Awake()
        {
            if (instance != null && instance != this)
            {
                Destroy(this);
                return;
            }

            instance = this;
            DontDestroyOnLoad(gameObject);
            ResolveDataSource();

            displayedHp = GetCurrentHp();
            displayedMp = GetCurrentMp();
        }

        private void Update()
        {
            UnityEngine.Object unitySource = dataSource as UnityEngine.Object;
            if (dataSource != null && !ReferenceEquals(unitySource, null) && unitySource == null)
            {
                dataSource = null;
                dataSourceBehaviour = null;
            }

            if (dataSource == null && Time.unscaledTime >= nextSourceSearchTime)
            {
                ResolveDataSource();
            }

            float hpSpeed = Mathf.Max(30f, GetMaxHp() * 2.5f);
            float mpSpeed = Mathf.Max(20f, GetMaxMp() * 2.5f);
            displayedHp = Mathf.MoveTowards(displayedHp, GetCurrentHp(), hpSpeed * Time.unscaledDeltaTime);
            displayedMp = Mathf.MoveTowards(displayedMp, GetCurrentMp(), mpSpeed * Time.unscaledDeltaTime);
        }

        private void OnDestroy()
        {
            if (instance == this)
            {
                instance = null;
            }

            if (theme != null)
            {
                theme.Dispose();
                theme = null;
            }
        }

        /// <summary>Registers a gameplay source. Passing null returns the HUD to fallback values.</summary>
        public void RegisterDataSource(IPlayerHudDataSource source)
        {
            dataSource = source;
            dataSourceBehaviour = source as MonoBehaviour;
            displayedHp = GetCurrentHp();
            displayedMp = GetCurrentMp();
        }

        public void UnregisterDataSource(IPlayerHudDataSource source)
        {
            if (!ReferenceEquals(dataSource, source))
            {
                return;
            }

            dataSource = null;
            dataSourceBehaviour = null;
            nextSourceSearchTime = Time.unscaledTime + SourceSearchInterval;
        }

        /// <summary>
        /// Push-based alternative for gameplay code that does not want to implement the interface.
        /// </summary>
        public void SetPlayerVitals(
            float currentHp,
            float maxHp,
            float currentMp,
            float maxMp,
            int level,
            string displayName)
        {
            fallbackMaxHp = Mathf.Max(1f, maxHp);
            fallbackCurrentHp = Mathf.Clamp(currentHp, 0f, fallbackMaxHp);
            fallbackMaxMp = Mathf.Max(1f, maxMp);
            fallbackCurrentMp = Mathf.Clamp(currentMp, 0f, fallbackMaxMp);
            fallbackLevel = Mathf.Max(1, level);

            if (!string.IsNullOrWhiteSpace(displayName))
            {
                fallbackPlayerName = displayName;
            }
        }

        /// <summary>Push-based alternative for one skill slot.</summary>
        public void SetSkillState(GameActionId action, SkillHudState state)
        {
            if (!IsSkillAction(action))
            {
                return;
            }

            pushedSkillStates[action] = state;
        }

        public void OpenSettings()
        {
            settingsOpen = true;
        }

        public void CloseSettings()
        {
            if (!IsWaitingForRebind())
            {
                settingsOpen = false;
            }
        }

        private void OnGUI()
        {
            EnsureTheme();

            Event currentEvent = Event.current;
            HandleGlobalKeyboardEvent(currentEvent);

            Matrix4x4 previousMatrix = GUI.matrix;
            float scale = Mathf.Max(0.1f, Mathf.Min(Screen.width / ReferenceWidth, Screen.height / ReferenceHeight));
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));

            float canvasWidth = Screen.width / scale;
            float canvasHeight = Screen.height / scale;

            DrawVitals(new Rect(28f, 26f, 440f, 162f));
            if (!settingsOpen)
            {
                DrawUtilityButtons(canvasWidth);
            }

            if (showControlGuide && !settingsOpen)
            {
                DrawControlGuide(new Rect(canvasWidth - 472f, 92f, 442f, 126f));
            }

            DrawSkillHotbar(canvasWidth, canvasHeight);

            if (settingsOpen)
            {
                DrawSettingsOverlay(canvasWidth, canvasHeight);
            }

            DrawTransientMessage(canvasWidth, canvasHeight);

            GUI.matrix = previousMatrix;
        }

        private void HandleGlobalKeyboardEvent(Event currentEvent)
        {
            if (currentEvent == null || currentEvent.type != EventType.KeyDown)
            {
                return;
            }

            if (currentEvent.keyCode == KeyCode.F10 && !IsWaitingForRebind())
            {
                settingsOpen = !settingsOpen;
                currentEvent.Use();
                return;
            }

        }

        private void DrawVitals(Rect area)
        {
            GUI.Box(area, GUIContent.none, theme.Panel);

            string playerName = GetDisplayName();
            int level = GetLevel();
            GUI.Label(new Rect(area.x + 20f, area.y + 14f, area.width - 40f, 28f),
                "Lv. " + level + "  " + playerName, theme.Title);

            Rect hpBar = new Rect(area.x + 20f, area.y + 56f, area.width - 40f, 34f);
            Rect mpBar = new Rect(area.x + 20f, area.y + 104f, area.width - 40f, 30f);

            DrawResourceBar(hpBar, displayedHp, GetMaxHp(), theme.HpFill, "HP");
            DrawResourceBar(mpBar, displayedMp, GetMaxMp(), theme.MpFill, "MP");
        }

        private void DrawResourceBar(Rect area, float current, float maximum, Texture2D fillTexture, string label)
        {
            GUI.DrawTexture(area, theme.BarBackground);

            float normalized = maximum <= 0f ? 0f : Mathf.Clamp01(current / maximum);
            Rect fill = new Rect(area.x + 3f, area.y + 3f, (area.width - 6f) * normalized, area.height - 6f);
            if (fill.width > 0f)
            {
                GUI.DrawTexture(fill, fillTexture);
            }

            string value = Mathf.CeilToInt(Mathf.Max(0f, current)) + " / " + Mathf.CeilToInt(Mathf.Max(1f, maximum));
            GUI.Label(area, label + "   " + value, theme.BarText);
        }

        private void DrawUtilityButtons(float canvasWidth)
        {
            Rect settingsButton = new Rect(canvasWidth - 232f, 26f, 202f, 52f);
            if (GUI.Button(settingsButton, "키 설정  F10", theme.AccentButton))
            {
                settingsOpen = !settingsOpen;
            }
        }

        private void DrawControlGuide(Rect area)
        {
            GUI.Box(area, GUIContent.none, theme.Panel);
            GUI.Label(new Rect(area.x + 18f, area.y + 12f, area.width - 36f, 26f), "조작 도움말", theme.Subtitle);

            InputBindingService bindings = InputBindingService.Instance;
            string movement = bindings == null
                ? "방향키"
                : FormatKey(bindings.GetBinding(GameActionId.MoveLeft)) + " / " +
                  FormatKey(bindings.GetBinding(GameActionId.MoveRight));
            string jump = bindings == null ? "Alt" : FormatKey(bindings.GetBinding(GameActionId.Jump));
            string attack = bindings == null ? "Ctrl" : FormatKey(bindings.GetBinding(GameActionId.BasicAttack));
            string skill = bindings == null ? "Shift" : FormatKey(bindings.GetBinding(GameActionId.Skill1));

            GUI.Label(new Rect(area.x + 18f, area.y + 44f, area.width - 36f, 60f),
                movement + "  이동     " + jump + "  점프\n" + attack + "  평타     " + skill + "  첫 스킬",
                theme.HelpText);
        }

        private void DrawSkillHotbar(float canvasWidth, float canvasHeight)
        {
            const float slotSize = 88f;
            const float gap = 10f;
            const float padding = 16f;
            float totalWidth = (slotSize * SkillActions.Length) + (gap * (SkillActions.Length - 1)) + (padding * 2f);
            Rect tray = new Rect((canvasWidth - totalWidth) * 0.5f, canvasHeight - 134f, totalWidth, 116f);
            GUI.Box(tray, GUIContent.none, theme.HotbarPanel);

            InputBindingService bindings = InputBindingService.Instance;

            for (int i = 0; i < SkillActions.Length; i++)
            {
                GameActionId action = SkillActions[i];
                Rect slot = new Rect(tray.x + padding + (i * (slotSize + gap)), tray.y + 14f, slotSize, slotSize);
                SkillHudState state = GetSkillState(action, i);
                string keyText = bindings == null ? "-" : FormatKey(bindings.GetBinding(action));
                DrawSkillSlot(slot, action, state, keyText, i + 1);
            }
        }

        private void DrawSkillSlot(Rect area, GameActionId action, SkillHudState state, string keyText, int number)
        {
            GUI.Box(area, GUIContent.none, theme.SkillSlot);
            Rect iconArea = new Rect(area.x + 7f, area.y + 7f, area.width - 14f, area.height - 14f);

            if (state.Icon != null && state.Icon.texture != null)
            {
                DrawSprite(iconArea, state.Icon);
            }
            else
            {
                Color previous = GUI.color;
                GUI.color = SkillColor(number);
                GUI.DrawTexture(iconArea, theme.White);
                GUI.color = previous;

                string fallback = string.IsNullOrWhiteSpace(state.DisplayName)
                    ? "S" + number
                    : GetIconInitials(state.DisplayName, number);
                GUI.Label(iconArea, fallback, theme.SkillInitial);
            }

            if (!state.IsUnlocked)
            {
                GUI.DrawTexture(iconArea, theme.CooldownOverlay);
                GUI.Label(iconArea, "잠김", theme.SkillCooldownText);
            }
            else if (state.CooldownRemaining > 0f)
            {
                float height = iconArea.height * state.CooldownNormalized;
                GUI.DrawTexture(new Rect(iconArea.x, iconArea.y, iconArea.width, height), theme.CooldownOverlay);
                GUI.Label(iconArea, FormatCooldown(state.CooldownRemaining), theme.SkillCooldownText);
            }
            else if (!state.HasEnoughResource)
            {
                GUI.DrawTexture(iconArea, theme.ResourceOverlay);
            }

            Rect keyBadge = new Rect(area.x + 5f, area.y + area.height - 27f, area.width - 10f, 22f);
            GUI.Box(keyBadge, keyText, theme.KeyBadge);

            if (Event.current.type == EventType.Repaint && area.Contains(Event.current.mousePosition))
            {
                string tooltip = string.IsNullOrWhiteSpace(state.DisplayName) ? "스킬 " + number : state.DisplayName;
                GUI.Label(new Rect(area.x - 36f, area.y - 38f, area.width + 72f, 32f), tooltip, theme.Tooltip);
            }
        }

        private void DrawSettingsOverlay(float canvasWidth, float canvasHeight)
        {
            GUI.DrawTexture(new Rect(0f, 0f, canvasWidth, canvasHeight), theme.ModalOverlay);

            const float panelWidth = 980f;
            const float panelHeight = 790f;
            Rect panel = new Rect((canvasWidth - panelWidth) * 0.5f, (canvasHeight - panelHeight) * 0.5f,
                panelWidth, panelHeight);
            GUI.Box(panel, GUIContent.none, theme.SettingsPanel);

            GUI.Label(new Rect(panel.x + 42f, panel.y + 28f, panel.width - 84f, 48f), "키보드 설정", theme.SettingsTitle);
            GUI.Label(new Rect(panel.x + 42f, panel.y + 78f, panel.width - 84f, 30f),
                "바꿀 키를 누른 뒤 새 키를 입력하세요. 이미 사용 중인 키는 서로 교환됩니다.", theme.SettingsHint);

            InputBindingService bindings = InputBindingService.Instance;
            if (bindings == null)
            {
                GUI.Label(new Rect(panel.x + 42f, panel.y + 136f, panel.width - 84f, 120f),
                    "입력 설정 서비스를 찾지 못했습니다.\n게임 입력 오브젝트가 생성되었는지 확인해 주세요.", theme.ErrorText);
                DrawSettingsFooter(panel, null);
                return;
            }

            bool waiting = bindings.IsWaitingForRebind;
            if (!waiting)
            {
                hasPendingUiAction = false;
            }

            const int rowsPerColumn = 7;
            const float columnGap = 34f;
            float columnWidth = (panel.width - 84f - columnGap) * 0.5f;
            float startY = panel.y + 132f;

            for (int i = 0; i < BindingRows.Length; i++)
            {
                int column = i / rowsPerColumn;
                int row = i % rowsPerColumn;
                Rect rowArea = new Rect(
                    panel.x + 42f + (column * (columnWidth + columnGap)),
                    startY + (row * 72f),
                    columnWidth,
                    58f);
                DrawBindingRow(rowArea, BindingRows[i], bindings, waiting);
            }

            if (waiting)
            {
                Rect notice = new Rect(panel.x + 156f, panel.y + panel.height - 142f, panel.width - 312f, 52f);
                string pendingLabel = hasPendingUiAction ? GetBindingLabel(pendingUiAction) : "선택한 동작";
                GUI.Box(notice,
                    pendingLabel + " : 새 키를 눌러 주세요...  (Esc 취소)",
                    theme.WaitingNotice);
            }

            DrawSettingsFooter(panel, bindings);
        }

        private void DrawBindingRow(
            Rect area,
            BindingRow row,
            InputBindingService bindings,
            bool waiting)
        {
            GUI.Box(area, GUIContent.none, theme.BindingRow);
            GUI.Label(new Rect(area.x + 16f, area.y + 12f, area.width - 166f, 34f), row.Label, theme.BindingLabel);

            Rect button = new Rect(area.x + area.width - 144f, area.y + 8f, 132f, 42f);
            bool previousEnabled = GUI.enabled;
            GUI.enabled = !waiting;
            if (GUI.Button(button, FormatKey(bindings.GetBinding(row.Action)), theme.BindingButton))
            {
                if (bindings.BeginRebind(row.Action))
                {
                    pendingUiAction = row.Action;
                    hasPendingUiAction = true;
                }
            }

            GUI.enabled = previousEnabled;
        }

        private void DrawSettingsFooter(Rect panel, InputBindingService bindings)
        {
            Rect reset = new Rect(panel.x + 42f, panel.y + panel.height - 76f, 210f, 46f);
            Rect close = new Rect(panel.x + panel.width - 252f, panel.y + panel.height - 76f, 210f, 46f);

            bool waiting = bindings != null && bindings.IsWaitingForRebind;
            bool previousEnabled = GUI.enabled;
            GUI.enabled = bindings != null && !waiting;
            if (GUI.Button(reset, "기본값으로 초기화", theme.SecondaryButton))
            {
                bindings.ResetToDefaults();
                ShowTransientMessage("기본 키 설정으로 돌아왔습니다.");
            }

            GUI.enabled = !waiting;
            if (GUI.Button(close, "닫기  (F10)", theme.AccentButton))
            {
                settingsOpen = false;
            }

            GUI.enabled = previousEnabled;
        }

        private void DrawTransientMessage(float canvasWidth, float canvasHeight)
        {
            if (string.IsNullOrEmpty(transientMessage) || Time.unscaledTime >= transientMessageUntil)
            {
                return;
            }

            Rect messageArea = new Rect((canvasWidth - 520f) * 0.5f, canvasHeight - 206f, 520f, 48f);
            GUI.Box(messageArea, transientMessage, theme.Toast);
        }

        private void ShowTransientMessage(string message)
        {
            transientMessage = message;
            transientMessageUntil = Time.unscaledTime + 2.25f;
        }

        private void ResolveDataSource()
        {
            nextSourceSearchTime = Time.unscaledTime + SourceSearchInterval;

            if (dataSourceBehaviour != null)
            {
                dataSource = dataSourceBehaviour as IPlayerHudDataSource;
                if (dataSource != null)
                {
                    return;
                }
            }

            MonoBehaviour[] behaviours = FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None);
            for (int i = 0; i < behaviours.Length; i++)
            {
                if (behaviours[i] == this)
                {
                    continue;
                }

                IPlayerHudDataSource candidate = behaviours[i] as IPlayerHudDataSource;
                if (candidate == null)
                {
                    continue;
                }

                dataSource = candidate;
                dataSourceBehaviour = behaviours[i];
                return;
            }
        }

        private string GetDisplayName()
        {
            if (dataSource != null && !string.IsNullOrWhiteSpace(dataSource.HudDisplayName))
            {
                return dataSource.HudDisplayName;
            }

            return fallbackPlayerName;
        }

        private int GetLevel()
        {
            return dataSource == null ? Mathf.Max(1, fallbackLevel) : Mathf.Max(1, dataSource.HudLevel);
        }

        private float GetCurrentHp()
        {
            float maximum = GetMaxHp();
            float value = dataSource == null ? fallbackCurrentHp : dataSource.HudCurrentHp;
            return Mathf.Clamp(value, 0f, maximum);
        }

        private float GetMaxHp()
        {
            return Mathf.Max(1f, dataSource == null ? fallbackMaxHp : dataSource.HudMaxHp);
        }

        private float GetCurrentMp()
        {
            float maximum = GetMaxMp();
            float value = dataSource == null ? fallbackCurrentMp : dataSource.HudCurrentMp;
            return Mathf.Clamp(value, 0f, maximum);
        }

        private float GetMaxMp()
        {
            return Mathf.Max(1f, dataSource == null ? fallbackMaxMp : dataSource.HudMaxMp);
        }

        private SkillHudState GetSkillState(GameActionId action, int index)
        {
            SkillHudState state;
            if (dataSource != null && dataSource.TryGetSkillHudState(action, out state))
            {
                return NormalizeSkillState(state, index);
            }

            if (pushedSkillStates.TryGetValue(action, out state))
            {
                return NormalizeSkillState(state, index);
            }

            return SkillHudState.Ready("스킬 " + (index + 1));
        }

        private static SkillHudState NormalizeSkillState(SkillHudState state, int index)
        {
            if (string.IsNullOrWhiteSpace(state.DisplayName))
            {
                state.DisplayName = "스킬 " + (index + 1);
            }

            state.CooldownDuration = Mathf.Max(0f, state.CooldownDuration);
            state.CooldownRemaining = state.CooldownDuration <= 0f
                ? 0f
                : Mathf.Clamp(state.CooldownRemaining, 0f, state.CooldownDuration);
            return state;
        }

        private bool IsWaitingForRebind()
        {
            InputBindingService bindings = InputBindingService.Instance;
            return bindings != null && bindings.IsWaitingForRebind;
        }

        private static bool IsSkillAction(GameActionId action)
        {
            for (int i = 0; i < SkillActions.Length; i++)
            {
                if (SkillActions[i] == action)
                {
                    return true;
                }
            }

            return false;
        }

        private static string GetBindingLabel(GameActionId action)
        {
            for (int i = 0; i < BindingRows.Length; i++)
            {
                if (BindingRows[i].Action == action)
                {
                    return BindingRows[i].Label;
                }
            }

            return action.ToString();
        }

        private static void DrawSprite(Rect destination, Sprite sprite)
        {
            Texture2D texture = sprite.texture;
            Rect source = sprite.textureRect;
            Rect uv = new Rect(
                source.x / texture.width,
                source.y / texture.height,
                source.width / texture.width,
                source.height / texture.height);
            GUI.DrawTextureWithTexCoords(destination, texture, uv, true);
        }

        private static string GetIconInitials(string displayName, int number)
        {
            string trimmed = displayName.Trim();
            if (trimmed.Length == 0)
            {
                return "S" + number;
            }

            return trimmed.Substring(0, Mathf.Min(2, trimmed.Length));
        }

        private static string FormatCooldown(float seconds)
        {
            if (seconds >= 10f)
            {
                return Mathf.CeilToInt(seconds).ToString();
            }

            return seconds.ToString("0.0");
        }

        public static string FormatKey(KeyCode key)
        {
            switch (key)
            {
                case KeyCode.None: return "미지정";
                case KeyCode.LeftArrow: return "←";
                case KeyCode.RightArrow: return "→";
                case KeyCode.UpArrow: return "↑";
                case KeyCode.DownArrow: return "↓";
                case KeyCode.LeftControl: return "L-Ctrl";
                case KeyCode.RightControl: return "R-Ctrl";
                case KeyCode.LeftAlt: return "L-Alt";
                case KeyCode.RightAlt: return "R-Alt";
                case KeyCode.LeftShift: return "L-Shift";
                case KeyCode.RightShift: return "R-Shift";
                case KeyCode.Space: return "Space";
                case KeyCode.Return: return "Enter";
                case KeyCode.Backspace: return "Backspace";
                case KeyCode.Escape: return "Esc";
                case KeyCode.Delete: return "Delete";
                case KeyCode.Tab: return "Tab";
                case KeyCode.PageUp: return "Page Up";
                case KeyCode.PageDown: return "Page Down";
                case KeyCode.Keypad0: return "Num 0";
                case KeyCode.Keypad1: return "Num 1";
                case KeyCode.Keypad2: return "Num 2";
                case KeyCode.Keypad3: return "Num 3";
                case KeyCode.Keypad4: return "Num 4";
                case KeyCode.Keypad5: return "Num 5";
                case KeyCode.Keypad6: return "Num 6";
                case KeyCode.Keypad7: return "Num 7";
                case KeyCode.Keypad8: return "Num 8";
                case KeyCode.Keypad9: return "Num 9";
                default: return key.ToString();
            }
        }

        private static Color SkillColor(int number)
        {
            Color[] colors =
            {
                new Color32(255, 143, 126, 255),
                new Color32(84, 198, 214, 255),
                new Color32(255, 194, 92, 255),
                new Color32(130, 203, 120, 255),
                new Color32(162, 139, 232, 255),
                new Color32(246, 133, 184, 255),
                new Color32(92, 155, 235, 255),
                new Color32(238, 166, 93, 255)
            };
            return colors[(number - 1) % colors.Length];
        }

        private void EnsureTheme()
        {
            if (theme == null)
            {
                theme = new CasualGuiTheme();
            }
        }

        private readonly struct BindingRow
        {
            public readonly GameActionId Action;
            public readonly string Label;

            public BindingRow(GameActionId action, string label)
            {
                Action = action;
                Label = label;
            }
        }

        private sealed class CasualGuiTheme : IDisposable
        {
            private readonly List<Texture2D> ownedTextures = new List<Texture2D>();

            public readonly Texture2D White;
            public readonly Texture2D BarBackground;
            public readonly Texture2D HpFill;
            public readonly Texture2D MpFill;
            public readonly Texture2D CooldownOverlay;
            public readonly Texture2D ResourceOverlay;
            public readonly Texture2D ModalOverlay;

            public readonly GUIStyle Panel;
            public readonly GUIStyle HotbarPanel;
            public readonly GUIStyle SettingsPanel;
            public readonly GUIStyle Title;
            public readonly GUIStyle Subtitle;
            public readonly GUIStyle HelpText;
            public readonly GUIStyle BarText;
            public readonly GUIStyle AccentButton;
            public readonly GUIStyle SecondaryButton;
            public readonly GUIStyle SkillSlot;
            public readonly GUIStyle SkillInitial;
            public readonly GUIStyle SkillCooldownText;
            public readonly GUIStyle KeyBadge;
            public readonly GUIStyle Tooltip;
            public readonly GUIStyle SettingsTitle;
            public readonly GUIStyle SettingsHint;
            public readonly GUIStyle ErrorText;
            public readonly GUIStyle BindingRow;
            public readonly GUIStyle BindingLabel;
            public readonly GUIStyle BindingButton;
            public readonly GUIStyle WaitingNotice;
            public readonly GUIStyle Toast;

            public CasualGuiTheme()
            {
                White = CreateTexture("HUD White", new Color32(255, 255, 255, 255));
                Texture2D panel = CreateTexture("HUD Navy Panel", new Color32(28, 48, 73, 238));
                Texture2D hotbar = CreateTexture("HUD Hotbar", new Color32(22, 39, 61, 224));
                Texture2D settings = CreateTexture("HUD Settings", new Color32(246, 242, 224, 255));
                Texture2D slot = CreateTexture("HUD Slot", new Color32(247, 244, 229, 255));
                Texture2D row = CreateTexture("HUD Binding Row", new Color32(255, 252, 240, 255));
                Texture2D accent = CreateTexture("HUD Accent", new Color32(255, 176, 72, 255));
                Texture2D accentHover = CreateTexture("HUD Accent Hover", new Color32(255, 195, 101, 255));
                Texture2D accentActive = CreateTexture("HUD Accent Active", new Color32(231, 143, 43, 255));
                Texture2D secondary = CreateTexture("HUD Secondary", new Color32(91, 126, 151, 255));
                Texture2D secondaryHover = CreateTexture("HUD Secondary Hover", new Color32(112, 150, 177, 255));
                Texture2D key = CreateTexture("HUD Key", new Color32(55, 76, 101, 255));
                Texture2D keyHover = CreateTexture("HUD Key Hover", new Color32(68, 101, 131, 255));
                Texture2D waiting = CreateTexture("HUD Waiting", new Color32(255, 228, 164, 255));
                Texture2D toast = CreateTexture("HUD Toast", new Color32(31, 50, 73, 245));

                BarBackground = CreateTexture("HUD Bar Background", new Color32(13, 27, 43, 220));
                HpFill = CreateTexture("HUD HP", new Color32(244, 100, 96, 255));
                MpFill = CreateTexture("HUD MP", new Color32(74, 164, 232, 255));
                CooldownOverlay = CreateTexture("HUD Cooldown", new Color32(9, 17, 27, 185));
                ResourceOverlay = CreateTexture("HUD No Resource", new Color32(44, 83, 158, 130));
                ModalOverlay = CreateTexture("HUD Modal", new Color32(8, 20, 32, 190));

                Panel = BoxStyle(panel, 14);
                HotbarPanel = BoxStyle(hotbar, 12);
                SettingsPanel = BoxStyle(settings, 18);

                Title = LabelStyle(24, FontStyle.Bold, new Color32(255, 244, 209, 255), TextAnchor.MiddleLeft);
                Subtitle = LabelStyle(21, FontStyle.Bold, new Color32(255, 231, 165, 255), TextAnchor.MiddleLeft);
                HelpText = LabelStyle(18, FontStyle.Normal, new Color32(242, 247, 250, 255), TextAnchor.UpperLeft);
                HelpText.wordWrap = true;
                BarText = LabelStyle(17, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter);

                AccentButton = ButtonStyle(accent, accentHover, accentActive, 19, new Color32(49, 57, 65, 255));
                SecondaryButton = ButtonStyle(secondary, secondaryHover, key, 18, Color.white);

                SkillSlot = BoxStyle(slot, 5);
                SkillInitial = LabelStyle(26, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter);
                SkillCooldownText = LabelStyle(22, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter);
                KeyBadge = BoxStyle(key, 4);
                KeyBadge.alignment = TextAnchor.MiddleCenter;
                KeyBadge.fontSize = 14;
                KeyBadge.fontStyle = FontStyle.Bold;
                KeyBadge.normal.textColor = Color.white;

                Tooltip = BoxStyle(panel, 6);
                Tooltip.alignment = TextAnchor.MiddleCenter;
                Tooltip.fontSize = 16;
                Tooltip.fontStyle = FontStyle.Bold;
                Tooltip.normal.textColor = Color.white;

                SettingsTitle = LabelStyle(36, FontStyle.Bold, new Color32(35, 63, 83, 255), TextAnchor.MiddleCenter);
                SettingsHint = LabelStyle(18, FontStyle.Normal, new Color32(77, 92, 102, 255), TextAnchor.MiddleCenter);
                ErrorText = LabelStyle(21, FontStyle.Bold, new Color32(190, 70, 65, 255), TextAnchor.MiddleCenter);
                ErrorText.wordWrap = true;

                BindingRow = BoxStyle(row, 10);
                BindingLabel = LabelStyle(19, FontStyle.Bold, new Color32(45, 66, 81, 255), TextAnchor.MiddleLeft);
                BindingButton = ButtonStyle(key, keyHover, secondary, 16, Color.white);

                WaitingNotice = BoxStyle(waiting, 10);
                WaitingNotice.alignment = TextAnchor.MiddleCenter;
                WaitingNotice.fontSize = 20;
                WaitingNotice.fontStyle = FontStyle.Bold;
                WaitingNotice.normal.textColor = new Color32(92, 65, 31, 255);

                Toast = BoxStyle(toast, 10);
                Toast.alignment = TextAnchor.MiddleCenter;
                Toast.fontSize = 19;
                Toast.fontStyle = FontStyle.Bold;
                Toast.normal.textColor = Color.white;
            }

            public void Dispose()
            {
                for (int i = 0; i < ownedTextures.Count; i++)
                {
                    Texture2D texture = ownedTextures[i];
                    if (texture == null)
                    {
                        continue;
                    }

                    if (Application.isPlaying)
                    {
                        UnityEngine.Object.Destroy(texture);
                    }
                    else
                    {
                        UnityEngine.Object.DestroyImmediate(texture);
                    }
                }

                ownedTextures.Clear();
            }

            private Texture2D CreateTexture(string textureName, Color color)
            {
                Texture2D texture = new Texture2D(1, 1, TextureFormat.RGBA32, false)
                {
                    name = textureName,
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.HideAndDontSave
                };
                texture.SetPixel(0, 0, color);
                texture.Apply(false, true);
                ownedTextures.Add(texture);
                return texture;
            }

            private static GUIStyle BoxStyle(Texture2D background, int padding)
            {
                return new GUIStyle(GUI.skin.box)
                {
                    normal = { background = background },
                    padding = new RectOffset(padding, padding, padding, padding),
                    border = new RectOffset(0, 0, 0, 0)
                };
            }

            private static GUIStyle LabelStyle(int size, FontStyle fontStyle, Color color, TextAnchor alignment)
            {
                return new GUIStyle(GUI.skin.label)
                {
                    fontSize = size,
                    fontStyle = fontStyle,
                    alignment = alignment,
                    normal = { textColor = color },
                    clipping = TextClipping.Clip
                };
            }

            private static GUIStyle ButtonStyle(
                Texture2D normal,
                Texture2D hover,
                Texture2D active,
                int size,
                Color textColor)
            {
                return new GUIStyle(GUI.skin.button)
                {
                    fontSize = size,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter,
                    normal = { background = normal, textColor = textColor },
                    hover = { background = hover, textColor = textColor },
                    active = { background = active, textColor = textColor },
                    focused = { background = normal, textColor = textColor },
                    border = new RectOffset(0, 0, 0, 0),
                    padding = new RectOffset(8, 8, 5, 5)
                };
            }
        }
    }
}
