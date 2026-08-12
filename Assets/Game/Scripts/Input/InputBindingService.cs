using System;
using System.Collections.Generic;
using UnityEngine;

namespace HanRiverRPG
{
    /// <summary>
    /// Keyboard-only input facade with persistent, runtime-rebindable controls.
    /// Add it to the bootstrap scene, or access <see cref="Instance"/> to create it lazily.
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    [DisallowMultipleComponent]
    public sealed class InputBindingService : MonoBehaviour
    {
        private const string PlayerPrefsKey = "HanRiverRPG.InputBindings.v1";
        private const int SaveVersion = 1;

        private static readonly GameActionId[] AllActions =
            (GameActionId[])Enum.GetValues(typeof(GameActionId));

        private static readonly KeyCode[] KeyboardKeys = BuildKeyboardKeyList();

        private static InputBindingService _instance;
        private static bool _applicationIsQuitting;

        [Header("Lifetime")]
        [SerializeField, Tooltip("씬이 바뀌어도 입력 설정 서비스를 유지합니다.")]
        private bool persistAcrossScenes = true;

        [SerializeField, Tooltip("시작할 때 PlayerPrefs에 저장된 키 설정을 불러옵니다.")]
        private bool loadSavedBindings = true;

        private readonly Dictionary<GameActionId, KeyCode> _bindings =
            new Dictionary<GameActionId, KeyCode>();

        private bool _initialized;
        private bool _isWaitingForRebind;
        private GameActionId _pendingRebindAction;
        private int _rebindStartedFrame = -1;

        /// <summary>Returns the active service, creating one during play mode when necessary.</summary>
        public static InputBindingService Instance
        {
            get
            {
                if (_instance != null)
                {
                    _instance.EnsureInitialized();
                    return _instance;
                }

                if (_applicationIsQuitting)
                {
                    return null;
                }

                _instance = FindFirstObjectByType<InputBindingService>(FindObjectsInactive.Include);
                if (_instance == null && Application.isPlaying)
                {
                    GameObject serviceObject = new GameObject(nameof(InputBindingService));
                    _instance = serviceObject.AddComponent<InputBindingService>();
                }

                if (_instance != null)
                {
                    _instance.EnsureInitialized();
                }

                return _instance;
            }
        }

        /// <summary>True while the service is waiting for the next keyboard key-down.</summary>
        public bool IsWaitingForRebind => _isWaitingForRebind;

        /// <summary>The action currently waiting for a new key.</summary>
        public GameActionId PendingRebindAction => _pendingRebindAction;

        /// <summary>Raised for every action whose assigned key changes.</summary>
        public event Action<GameActionId, KeyCode> BindingChanged;

        /// <summary>Raised after <see cref="BeginRebind"/> starts listening.</summary>
        public event Action<GameActionId> RebindStarted;

        /// <summary>Raised after a pending rebind successfully captures a key.</summary>
        public event Action<GameActionId, KeyCode> RebindCompleted;

        /// <summary>Raised when a pending rebind is cancelled. Escape cancels by default.</summary>
        public event Action<GameActionId> RebindCancelled;

        /// <summary>Raised after all controls have been restored to their defaults.</summary>
        public event Action BindingsReset;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            _instance = null;
            _applicationIsQuitting = false;
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }

            _instance = this;
            EnsureInitialized();

            if (persistAcrossScenes)
            {
                DontDestroyOnLoad(gameObject);
            }
        }

        private void Update()
        {
            if (!_isWaitingForRebind || Time.frameCount <= _rebindStartedFrame)
            {
                return;
            }

            if (UnityEngine.Input.GetKeyDown(KeyCode.Escape))
            {
                CancelRebind();
                return;
            }

            for (int i = 0; i < KeyboardKeys.Length; i++)
            {
                KeyCode key = KeyboardKeys[i];
                if (UnityEngine.Input.GetKeyDown(key))
                {
                    CompleteRebind(key);
                    return;
                }
            }
        }

        private void OnApplicationQuit()
        {
            _applicationIsQuitting = true;
        }

        private void OnDestroy()
        {
            if (_instance == this)
            {
                _instance = null;
            }
        }

        /// <summary>Returns true while the key assigned to an action is held.</summary>
        public bool IsPressed(GameActionId action)
        {
            EnsureInitialized();
            return _bindings.TryGetValue(action, out KeyCode key) &&
                   UnityEngine.Input.GetKey(key);
        }

        /// <summary>Returns true only on the frame the action's assigned key is pressed.</summary>
        public bool WasPressedThisFrame(GameActionId action)
        {
            EnsureInitialized();
            return _bindings.TryGetValue(action, out KeyCode key) &&
                   UnityEngine.Input.GetKeyDown(key);
        }

        /// <summary>Returns true only on the frame the action's assigned key is released.</summary>
        public bool WasReleasedThisFrame(GameActionId action)
        {
            EnsureInitialized();
            return _bindings.TryGetValue(action, out KeyCode key) &&
                   UnityEngine.Input.GetKeyUp(key);
        }

        /// <summary>Gets the keyboard key currently assigned to an action.</summary>
        public KeyCode GetBinding(GameActionId action)
        {
            EnsureInitialized();
            return _bindings.TryGetValue(action, out KeyCode key) ? key : KeyCode.None;
        }

        /// <summary>
        /// Assigns a key immediately. If another action owns the key, the two bindings swap.
        /// Returns false for an unknown action or a non-keyboard key.
        /// </summary>
        public bool SetBinding(GameActionId action, KeyCode key)
        {
            EnsureInitialized();

            if (!_bindings.ContainsKey(action) || !IsKeyboardKey(key))
            {
                return false;
            }

            ApplyBinding(action, key, true);
            SaveBindings();
            return true;
        }

        /// <summary>
        /// Starts listening for the next keyboard key-down for the supplied action.
        /// Escape cancels the operation. Any already-owned key is swapped automatically.
        /// </summary>
        public bool BeginRebind(GameActionId action)
        {
            EnsureInitialized();

            if (!_bindings.ContainsKey(action))
            {
                return false;
            }

            if (_isWaitingForRebind)
            {
                CancelRebind();
            }

            _pendingRebindAction = action;
            _isWaitingForRebind = true;
            _rebindStartedFrame = Time.frameCount;
            RebindStarted?.Invoke(action);
            return true;
        }

        /// <summary>Cancels the active rebind request, if any.</summary>
        public void CancelRebind()
        {
            if (!_isWaitingForRebind)
            {
                return;
            }

            GameActionId cancelledAction = _pendingRebindAction;
            _isWaitingForRebind = false;
            _rebindStartedFrame = -1;
            RebindCancelled?.Invoke(cancelledAction);
        }

        /// <summary>Restores the built-in controls and removes the saved override JSON.</summary>
        public void ResetToDefaults()
        {
            EnsureInitialized();
            CancelRebind();

            Dictionary<GameActionId, KeyCode> previous =
                new Dictionary<GameActionId, KeyCode>(_bindings);

            SetDefaultBindings();
            PlayerPrefs.DeleteKey(PlayerPrefsKey);
            PlayerPrefs.Save();

            for (int i = 0; i < AllActions.Length; i++)
            {
                GameActionId action = AllActions[i];
                KeyCode key = _bindings[action];
                if (!previous.TryGetValue(action, out KeyCode oldKey) || oldKey != key)
                {
                    BindingChanged?.Invoke(action, key);
                }
            }

            BindingsReset?.Invoke();
        }

        /// <summary>Writes the current complete binding table to PlayerPrefs as JSON.</summary>
        public void SaveBindings()
        {
            EnsureInitialized();

            BindingSaveData saveData = new BindingSaveData
            {
                version = SaveVersion,
                bindings = new List<BindingSaveEntry>(AllActions.Length)
            };

            for (int i = 0; i < AllActions.Length; i++)
            {
                GameActionId action = AllActions[i];
                saveData.bindings.Add(new BindingSaveEntry(action, _bindings[action]));
            }

            PlayerPrefs.SetString(PlayerPrefsKey, JsonUtility.ToJson(saveData));
            PlayerPrefs.Save();
        }

        /// <summary>Returns a copy suitable for populating a controls menu.</summary>
        public Dictionary<GameActionId, KeyCode> GetAllBindings()
        {
            EnsureInitialized();
            return new Dictionary<GameActionId, KeyCode>(_bindings);
        }

        /// <summary>Returns the built-in key for an action without changing current settings.</summary>
        public static KeyCode GetDefaultBinding(GameActionId action)
        {
            switch (action)
            {
                case GameActionId.MoveLeft:
                    return KeyCode.LeftArrow;
                case GameActionId.MoveRight:
                    return KeyCode.RightArrow;
                case GameActionId.MoveUp:
                    return KeyCode.UpArrow;
                case GameActionId.MoveDown:
                    return KeyCode.DownArrow;
                case GameActionId.Jump:
                    return KeyCode.LeftAlt;
                case GameActionId.BasicAttack:
                    return KeyCode.LeftControl;
                case GameActionId.Skill1:
                    return KeyCode.LeftShift;
                case GameActionId.Skill2:
                    return KeyCode.Alpha1;
                case GameActionId.Skill3:
                    return KeyCode.Alpha2;
                case GameActionId.Skill4:
                    return KeyCode.Alpha3;
                case GameActionId.Skill5:
                    return KeyCode.Alpha4;
                case GameActionId.Skill6:
                    return KeyCode.Alpha5;
                case GameActionId.Skill7:
                    return KeyCode.Alpha6;
                case GameActionId.Skill8:
                    return KeyCode.Alpha7;
                default:
                    return KeyCode.None;
            }
        }

        private void EnsureInitialized()
        {
            if (_initialized)
            {
                return;
            }

            _initialized = true;
            SetDefaultBindings();

            if (loadSavedBindings)
            {
                LoadBindings();
            }
        }

        private void SetDefaultBindings()
        {
            _bindings.Clear();
            for (int i = 0; i < AllActions.Length; i++)
            {
                GameActionId action = AllActions[i];
                _bindings[action] = GetDefaultBinding(action);
            }
        }

        private void LoadBindings()
        {
            if (!PlayerPrefs.HasKey(PlayerPrefsKey))
            {
                return;
            }

            string json = PlayerPrefs.GetString(PlayerPrefsKey, string.Empty);
            if (string.IsNullOrWhiteSpace(json))
            {
                return;
            }

            try
            {
                BindingSaveData saveData = JsonUtility.FromJson<BindingSaveData>(json);
                if (saveData == null || saveData.version != SaveVersion || saveData.bindings == null)
                {
                    return;
                }

                for (int i = 0; i < saveData.bindings.Count; i++)
                {
                    BindingSaveEntry entry = saveData.bindings[i];
                    if (entry != null && _bindings.ContainsKey(entry.action) && IsKeyboardKey(entry.key))
                    {
                        ApplyBinding(entry.action, entry.key, false);
                    }
                }
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"입력 설정을 불러오지 못했습니다. 기본키를 사용합니다. {exception.Message}", this);
                SetDefaultBindings();
            }
        }

        private void CompleteRebind(KeyCode key)
        {
            GameActionId action = _pendingRebindAction;
            _isWaitingForRebind = false;
            _rebindStartedFrame = -1;

            if (SetBinding(action, key))
            {
                RebindCompleted?.Invoke(action, key);
            }
        }

        private void ApplyBinding(GameActionId action, KeyCode key, bool notify)
        {
            KeyCode previousKey = _bindings[action];
            if (previousKey == key)
            {
                return;
            }

            bool hasConflictingAction = false;
            GameActionId conflictingAction = default;

            foreach (KeyValuePair<GameActionId, KeyCode> pair in _bindings)
            {
                if (pair.Key != action && pair.Value == key)
                {
                    hasConflictingAction = true;
                    conflictingAction = pair.Key;
                    break;
                }
            }

            _bindings[action] = key;
            if (hasConflictingAction)
            {
                _bindings[conflictingAction] = previousKey;
            }

            if (!notify)
            {
                return;
            }

            BindingChanged?.Invoke(action, key);
            if (hasConflictingAction)
            {
                BindingChanged?.Invoke(conflictingAction, previousKey);
            }
        }

        private static bool IsKeyboardKey(KeyCode key)
        {
            int value = (int)key;
            return value > (int)KeyCode.None &&
                   value < (int)KeyCode.Mouse0 &&
                   key != KeyCode.F10 &&
                   Enum.IsDefined(typeof(KeyCode), key);
        }

        private static KeyCode[] BuildKeyboardKeyList()
        {
            Array values = Enum.GetValues(typeof(KeyCode));
            List<KeyCode> keys = new List<KeyCode>(values.Length);
            HashSet<KeyCode> uniqueKeys = new HashSet<KeyCode>();

            for (int i = 0; i < values.Length; i++)
            {
                KeyCode key = (KeyCode)values.GetValue(i);
                if (IsKeyboardKey(key) && uniqueKeys.Add(key))
                {
                    keys.Add(key);
                }
            }

            return keys.ToArray();
        }

        [Serializable]
        private sealed class BindingSaveData
        {
            public int version;
            public List<BindingSaveEntry> bindings;
        }

        [Serializable]
        private sealed class BindingSaveEntry
        {
            public GameActionId action;
            public KeyCode key;

            public BindingSaveEntry(GameActionId action, KeyCode key)
            {
                this.action = action;
                this.key = key;
            }
        }
    }
}
