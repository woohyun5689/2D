using UnityEngine;

namespace HanRiverRPG
{
    public enum SkillCategory
    {
        Active = 0,
        Passive = 1,
        Movement = 2,
        Buff = 3,
        Utility = 4
    }

    public enum SkillTargetType
    {
        Self = 0,
        Forward = 1,
        SingleTarget = 2,
        Area = 3
    }

    /// <summary>Designer-editable data for one learnable player skill.</summary>
    [CreateAssetMenu(fileName = "Skill_New", menuName = "Han River RPG/Data/Skill Definition")]
    public sealed class SkillDefinition : ScriptableObject
    {
        [Header("Identity")]
        [SerializeField, Tooltip("저장 데이터와 코드에서 사용할 고유 ID입니다. 출시 후에는 변경하지 않는 것이 좋습니다.")]
        private string skillId = "skill.new";

        [SerializeField, Tooltip("UI에 표시할 스킬 이름입니다.")]
        private string displayName = "새 스킬";

        [SerializeField, TextArea(3, 8), Tooltip("툴팁에 표시할 스킬 설명입니다.")]
        private string description;

        [SerializeField, Tooltip("스킬창과 퀵슬롯에 표시할 아이콘입니다.")]
        private Sprite icon;

        [SerializeField, Tooltip("스킬의 역할 분류입니다.")]
        private SkillCategory category = SkillCategory.Active;

        [SerializeField, Tooltip("스킬이 영향을 주는 대상 방식입니다.")]
        private SkillTargetType targetType = SkillTargetType.Forward;

        [Header("Progression")]
        [SerializeField, Min(1), Tooltip("올릴 수 있는 최대 스킬 레벨입니다.")]
        private int maxLevel = 1;

        [SerializeField, Min(0f), Tooltip("1레벨 기준 피해량입니다.")]
        private float baseDamage = 10f;

        [SerializeField, Min(0f), Tooltip("스킬 레벨이 1 오를 때 추가되는 피해량입니다.")]
        private float damagePerLevel;

        [SerializeField, Min(1), Tooltip("한 번 사용할 때 적용되는 타격 횟수입니다.")]
        private int hitCount = 1;

        [Header("Use Rules")]
        [SerializeField, Min(0f), Tooltip("스킬을 다시 사용할 수 있을 때까지의 시간(초)입니다.")]
        private float cooldownSeconds = 1f;

        [SerializeField, Min(0f), Tooltip("사용 시 소모되는 MP입니다.")]
        private float resourceCost;

        [SerializeField, Min(0f), Tooltip("입력 후 효과가 시작되기까지의 시간(초)입니다.")]
        private float castTimeSeconds;

        [SerializeField, Min(0f), Tooltip("캐릭터 기준 스킬의 유효 거리입니다.")]
        private float range = 2f;

        [SerializeField, Min(0f), Tooltip("범위 공격일 때 효과 반경입니다.")]
        private float areaRadius = 1f;

        [SerializeField, Min(0f), Tooltip("적에게 적용할 밀쳐내기 세기입니다.")]
        private float knockbackForce;

        [Header("Presentation")]
        [SerializeField, Tooltip("Animator에서 실행할 Trigger 파라미터 이름입니다.")]
        private string animationTrigger = "Skill";

        [SerializeField, Tooltip("스킬 사용 시 캐릭터 기준으로 생성할 이펙트 프리팹입니다.")]
        private GameObject effectPrefab;

        [SerializeField, Tooltip("이펙트 프리팹의 캐릭터 기준 위치 보정값입니다.")]
        private Vector2 effectOffset;

        [SerializeField, Tooltip("스킬 사용 시 재생할 효과음입니다.")]
        private AudioClip useSound;

        public string SkillId => skillId;
        public string DisplayName => displayName;
        public string Description => description;
        public Sprite Icon => icon;
        public SkillCategory Category => category;
        public SkillTargetType TargetType => targetType;
        public int MaxLevel => maxLevel;
        public float BaseDamage => baseDamage;
        public float DamagePerLevel => damagePerLevel;
        public int HitCount => hitCount;
        public float CooldownSeconds => cooldownSeconds;
        public float ResourceCost => resourceCost;
        public float CastTimeSeconds => castTimeSeconds;
        public float Range => range;
        public float AreaRadius => areaRadius;
        public float KnockbackForce => knockbackForce;
        public string AnimationTrigger => animationTrigger;
        public GameObject EffectPrefab => effectPrefab;
        public Vector2 EffectOffset => effectOffset;
        public AudioClip UseSound => useSound;

        /// <summary>Returns total damage for a clamped skill level, including all hits.</summary>
        public float GetTotalDamage(int level)
        {
            int validLevel = Mathf.Clamp(level, 1, maxLevel);
            float damagePerHit = baseDamage + damagePerLevel * (validLevel - 1);
            return damagePerHit * hitCount;
        }

        private void OnValidate()
        {
            skillId = string.IsNullOrWhiteSpace(skillId) ? name : skillId.Trim();
            displayName = string.IsNullOrWhiteSpace(displayName) ? name : displayName.Trim();
            maxLevel = Mathf.Max(1, maxLevel);
            baseDamage = Mathf.Max(0f, baseDamage);
            damagePerLevel = Mathf.Max(0f, damagePerLevel);
            hitCount = Mathf.Max(1, hitCount);
            cooldownSeconds = Mathf.Max(0f, cooldownSeconds);
            resourceCost = Mathf.Max(0f, resourceCost);
            castTimeSeconds = Mathf.Max(0f, castTimeSeconds);
            range = Mathf.Max(0f, range);
            areaRadius = Mathf.Max(0f, areaRadius);
            knockbackForce = Mathf.Max(0f, knockbackForce);
            animationTrigger = animationTrigger == null ? string.Empty : animationTrigger.Trim();
        }
    }
}
