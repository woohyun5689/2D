using System.Collections.Generic;
using UnityEngine;

namespace HanRiverRPG
{
    /// <summary>Designer-editable identity, art, starting state, and tuning for a character.</summary>
    [CreateAssetMenu(fileName = "Character_New", menuName = "Han River RPG/Data/Character Definition")]
    public sealed class CharacterDefinition : ScriptableObject
    {
        [Header("Identity")]
        [SerializeField, Tooltip("저장 데이터와 코드에서 사용할 고유 ID입니다. 출시 후에는 변경하지 않는 것이 좋습니다.")]
        private string characterId = "character.new";

        [SerializeField, Tooltip("게임 UI에 표시할 캐릭터 이름입니다.")]
        private string displayName = "새 캐릭터";

        [SerializeField, TextArea(3, 8), Tooltip("캐릭터 선택창 등에 표시할 소개입니다.")]
        private string description;

        [SerializeField, Tooltip("캐릭터의 한국 내 출신 지역입니다. 예: 서울 마포구")]
        private string homeRegion = "서울";

        [SerializeField, Tooltip("캐릭터의 직업 또는 역할명입니다.")]
        private string roleName = "모험가";

        [Header("Visuals")]
        [SerializeField, Tooltip("캐릭터 선택창과 대화 UI에 표시할 초상화입니다.")]
        private Sprite portrait;

        [SerializeField, Tooltip("월드에 생성할 플레이어 프리팹입니다.")]
        private GameObject gameplayPrefab;

        [SerializeField, Tooltip("캐릭터가 사용할 Animator Controller입니다.")]
        private RuntimeAnimatorController animatorController;

        [SerializeField, Tooltip("UI 강조색과 캐릭터 테마색으로 사용할 색입니다.")]
        private Color accentColor = Color.white;

        [SerializeField, Tooltip("캐릭터 프리팹에 적용할 기본 로컬 크기입니다.")]
        private Vector2 visualScale = Vector2.one;

        [Header("Base Stats")]
        [SerializeField, Min(1), Tooltip("1레벨 최대 HP입니다.")]
        private int maxHealth = 100;

        [SerializeField, Min(0), Tooltip("1레벨 최대 MP입니다.")]
        private int maxResource = 50;

        [SerializeField, Min(0f), Tooltip("1레벨 기본 공격력입니다.")]
        private float attackPower = 10f;

        [SerializeField, Min(0f), Tooltip("1레벨 기본 방어력입니다.")]
        private float defense;

        [SerializeField, Min(0f), Tooltip("초당 수평 이동 속도입니다.")]
        private float moveSpeed = 6f;

        [SerializeField, Min(0f), Tooltip("점프할 때 적용할 초기 힘입니다.")]
        private float jumpForce = 12f;

        [SerializeField, Min(0f), Tooltip("캐릭터 Rigidbody2D에 사용할 중력 배율입니다.")]
        private float gravityScale = 3f;

        [Header("Starting State")]
        [SerializeField, Min(1), Tooltip("새 게임에서 시작할 레벨입니다.")]
        private int startingLevel = 1;

        [SerializeField, Tooltip("새 게임에서 입장할 맵입니다.")]
        private MapDefinition startingMap;

        [SerializeField, Tooltip("시작 맵에서 사용할 스폰 지점 ID입니다.")]
        private string startingSpawnId = "default";

        [SerializeField, Tooltip("새 게임에서 사용할 수 있는 초기 스킬 목록입니다.")]
        private List<SkillDefinition> startingSkills = new List<SkillDefinition>();

        public string CharacterId => characterId;
        public string DisplayName => displayName;
        public string Description => description;
        public string HomeRegion => homeRegion;
        public string RoleName => roleName;
        public Sprite Portrait => portrait;
        public GameObject GameplayPrefab => gameplayPrefab;
        public RuntimeAnimatorController AnimatorController => animatorController;
        public Color AccentColor => accentColor;
        public Vector2 VisualScale => visualScale;
        public int MaxHealth => maxHealth;
        public int MaxResource => maxResource;
        public float AttackPower => attackPower;
        public float Defense => defense;
        public float MoveSpeed => moveSpeed;
        public float JumpForce => jumpForce;
        public float GravityScale => gravityScale;
        public int StartingLevel => startingLevel;
        public MapDefinition StartingMap => startingMap;
        public string StartingSpawnId => startingSpawnId;
        public IReadOnlyList<SkillDefinition> StartingSkills => startingSkills;

        private void OnValidate()
        {
            characterId = string.IsNullOrWhiteSpace(characterId) ? name : characterId.Trim();
            displayName = string.IsNullOrWhiteSpace(displayName) ? name : displayName.Trim();
            homeRegion = homeRegion == null ? string.Empty : homeRegion.Trim();
            roleName = roleName == null ? string.Empty : roleName.Trim();
            visualScale.x = Mathf.Max(0.01f, visualScale.x);
            visualScale.y = Mathf.Max(0.01f, visualScale.y);
            maxHealth = Mathf.Max(1, maxHealth);
            maxResource = Mathf.Max(0, maxResource);
            attackPower = Mathf.Max(0f, attackPower);
            defense = Mathf.Max(0f, defense);
            moveSpeed = Mathf.Max(0f, moveSpeed);
            jumpForce = Mathf.Max(0f, jumpForce);
            gravityScale = Mathf.Max(0f, gravityScale);
            startingLevel = Mathf.Max(1, startingLevel);
            startingSpawnId = string.IsNullOrWhiteSpace(startingSpawnId)
                ? "default"
                : startingSpawnId.Trim();

            if (startingSkills == null)
            {
                startingSkills = new List<SkillDefinition>();
            }
        }
    }
}
