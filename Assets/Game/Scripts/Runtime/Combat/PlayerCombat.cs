using System;
using System.Collections.Generic;
using UnityEngine;

namespace HanRiverRPG
{
    /// <summary>
    /// Handles the player's basic attack, mana, and up to eight data-driven skills.
    /// The component also exposes the small data-source contract consumed by RuntimeGameHud.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerCombat : MonoBehaviour, IPlayerHudDataSource
    {
        private const int MaximumSkillCount = 8;

        [Serializable]
        public sealed class SkillSlot
        {
            [SerializeField] private GameActionId action = GameActionId.Skill1;
            [SerializeField] private SkillDefinition definition;
            [SerializeField, Min(1)] private int level = 1;
            [SerializeField] private Color effectColor = new Color(0.35f, 0.85f, 1f, 0.38f);

            public GameActionId Action => action;
            public SkillDefinition Definition => definition;
            public int Level => Mathf.Max(1, level);
            public Color EffectColor => effectColor;

            public SkillSlot()
            {
            }

            public SkillSlot(GameActionId actionId, SkillDefinition skill, int skillLevel, Color color)
            {
                action = actionId;
                definition = skill;
                level = Mathf.Max(1, skillLevel);
                effectColor = color;
            }

            public void Configure(GameActionId actionId, SkillDefinition skill, int skillLevel, Color color)
            {
                action = actionId;
                definition = skill;
                level = Mathf.Max(1, skillLevel);
                effectColor = color;
            }
        }

        [Header("Data")]
        [SerializeField] private CharacterDefinition characterDefinition;
        [SerializeField] private SkillSlot[] skillSlots = Array.Empty<SkillSlot>();
        [SerializeField, Min(1)] private int playerLevel = 1;

        [Header("References")]
        [SerializeField] private Damageable ownerDamageable;
        [SerializeField] private PlayerController2D movement;
        [SerializeField] private Transform attackOrigin;

        [Header("Targeting")]
        [SerializeField] private LayerMask targetLayers = ~0;
        [SerializeField, Min(0.1f)] private float hitboxHeight = 1.25f;
        [SerializeField, Range(1, 64)] private int maximumTargetsPerAttack = 24;

        [Header("Basic Attack")]
        [SerializeField] private GameActionId basicAttackAction = GameActionId.BasicAttack;
        [SerializeField, Min(0f)] private float basicAttackDamage = 12f;
        [SerializeField, Min(0.1f)] private float basicAttackRange = 1.5f;
        [SerializeField, Min(0f)] private float basicAttackCooldown = 0.35f;
        [SerializeField] private Color basicAttackEffectColor = new Color(1f, 0.85f, 0.25f, 0.38f);

        [Header("Mana")]
        [SerializeField, Min(0f)] private float maxMana = 100f;
        [SerializeField, Min(0f)] private float currentMana = 100f;
        [SerializeField, Min(0f)] private float manaRegenerationPerSecond = 3f;

        private readonly float[] nextSkillReadyTimes = new float[MaximumSkillCount];
        private readonly HashSet<Damageable> uniqueTargets = new HashSet<Damageable>();
        private Collider2D[] hitBuffer;
        private float nextBasicAttackTime;
        private bool combatEnabled = true;
        private bool wasWaitingForRebind;

        public CharacterDefinition Definition => characterDefinition;
        public IReadOnlyList<SkillSlot> SkillSlots => skillSlots;
        public float MaxMana => maxMana;
        public float CurrentMana => currentMana;
        public float NormalizedMana => maxMana <= 0f ? 0f : currentMana / maxMana;
        public bool CombatEnabled => combatEnabled;

        public string HudDisplayName => characterDefinition == null ? gameObject.name : characterDefinition.DisplayName;
        public int HudLevel => Mathf.Max(1, playerLevel);
        public float HudCurrentHp => ownerDamageable == null ? 0f : ownerDamageable.CurrentHealth;
        public float HudMaxHp => ownerDamageable == null ? 1f : ownerDamageable.MaxHealth;
        public float HudCurrentMp => currentMana;
        public float HudMaxMp => maxMana;

        public event Action<float, float> ManaChanged;
        public event Action BasicAttackUsed;
        public event Action<int, SkillDefinition> SkillUsed;

        private void Reset()
        {
            ownerDamageable = GetComponent<Damageable>();
            movement = GetComponent<PlayerController2D>();
            attackOrigin = transform;
        }

        private void Awake()
        {
            if (ownerDamageable == null)
            {
                ownerDamageable = GetComponent<Damageable>();
            }

            if (movement == null)
            {
                movement = GetComponent<PlayerController2D>();
            }

            if (characterDefinition != null && (skillSlots == null || skillSlots.Length == 0))
            {
                SetSkills(characterDefinition.StartingSkills);
            }

            ApplyDefinition(true);
            ResizeHitBuffer();
            TrimSlotsToMaximum();
        }

        private void Update()
        {
            RegenerateMana();
            ReadCombatInput();
        }

        private void OnValidate()
        {
            maximumTargetsPerAttack = Mathf.Clamp(maximumTargetsPerAttack, 1, 64);
            hitboxHeight = Mathf.Max(0.1f, hitboxHeight);
            basicAttackRange = Mathf.Max(0.1f, basicAttackRange);
            basicAttackDamage = Mathf.Max(0f, basicAttackDamage);
            basicAttackCooldown = Mathf.Max(0f, basicAttackCooldown);
            maxMana = Mathf.Max(0f, maxMana);
            currentMana = Mathf.Clamp(currentMana, 0f, maxMana);
            manaRegenerationPerSecond = Mathf.Max(0f, manaRegenerationPerSecond);
            playerLevel = Mathf.Max(1, playerLevel);
            TrimSlotsToMaximum();
        }

        public void Configure(CharacterDefinition definition, SkillDefinition[] equippedSkills)
        {
            Configure(
                definition,
                GetComponent<Damageable>(),
                GetComponent<PlayerController2D>(),
                transform,
                targetLayers,
                equippedSkills);
        }

        public void Configure(CharacterDefinition definition, SkillSlot[] equippedSlots)
        {
            characterDefinition = definition;
            ownerDamageable = GetComponent<Damageable>();
            movement = GetComponent<PlayerController2D>();
            attackOrigin = transform;
            SetSkillSlots(equippedSlots);
            ApplyDefinition(true);
            ConfigureOwnerHealth();
            ResizeHitBuffer();
        }

        public void Configure(
            CharacterDefinition definition,
            Damageable health,
            PlayerController2D controller,
            Transform origin,
            LayerMask damageableLayers,
            SkillDefinition[] equippedSkills)
        {
            characterDefinition = definition;
            ownerDamageable = health;
            movement = controller;
            attackOrigin = origin;
            targetLayers = damageableLayers;
            SetSkills(equippedSkills);
            ApplyDefinition(true);
            ConfigureOwnerHealth();
            ResizeHitBuffer();
        }

        public void Configure(
            CharacterDefinition definition,
            Damageable health,
            PlayerController2D controller,
            Transform origin,
            LayerMask damageableLayers,
            SkillSlot[] equippedSlots)
        {
            characterDefinition = definition;
            ownerDamageable = health;
            movement = controller;
            attackOrigin = origin;
            targetLayers = damageableLayers;
            SetSkillSlots(equippedSlots);
            ApplyDefinition(true);
            ConfigureOwnerHealth();
            ResizeHitBuffer();
        }

        public void ConfigureBasicAttack(float damage, float range, float cooldown, Color effectColor)
        {
            basicAttackDamage = Mathf.Max(0f, damage);
            basicAttackRange = Mathf.Max(0.1f, range);
            basicAttackCooldown = Mathf.Max(0f, cooldown);
            basicAttackEffectColor = effectColor;
        }

        /// <summary>Maps array order to Skill1 through Skill8.</summary>
        public void SetSkills(IReadOnlyList<SkillDefinition> equippedSkills)
        {
            if (equippedSkills == null || equippedSkills.Count == 0)
            {
                skillSlots = Array.Empty<SkillSlot>();
                Array.Clear(nextSkillReadyTimes, 0, nextSkillReadyTimes.Length);
                return;
            }

            int count = Mathf.Min(MaximumSkillCount, equippedSkills.Count);
            skillSlots = new SkillSlot[count];
            for (int i = 0; i < count; i++)
            {
                skillSlots[i] = new SkillSlot(
                    GetActionForSlot(i),
                    equippedSkills[i],
                    1,
                    GetDefaultEffectColor(i));
                nextSkillReadyTimes[i] = 0f;
            }
        }

        public void SetSkillSlots(IReadOnlyList<SkillSlot> equippedSlots)
        {
            if (equippedSlots == null || equippedSlots.Count == 0)
            {
                skillSlots = Array.Empty<SkillSlot>();
                Array.Clear(nextSkillReadyTimes, 0, nextSkillReadyTimes.Length);
                return;
            }

            int count = Mathf.Min(MaximumSkillCount, equippedSlots.Count);
            skillSlots = new SkillSlot[count];
            for (int i = 0; i < count; i++)
            {
                skillSlots[i] = equippedSlots[i];
                nextSkillReadyTimes[i] = 0f;
            }
        }

        public void SetCombatEnabled(bool enabled)
        {
            combatEnabled = enabled;
        }

        public bool TryBasicAttack()
        {
            if (!CanAct() || Time.time < nextBasicAttackTime)
            {
                return false;
            }

            nextBasicAttackTime = Time.time + basicAttackCooldown;
            Vector2 center;
            Vector2 size;
            PerformHit(basicAttackDamage, basicAttackRange, hitboxHeight, 0f, out center, out size);
            SkillEffect2D.Spawn(center, size, basicAttackEffectColor);
            BasicAttackUsed?.Invoke();
            return true;
        }

        public bool TryUseSkill(int slotIndex)
        {
            if (!CanAct() || slotIndex < 0 || skillSlots == null || slotIndex >= skillSlots.Length || slotIndex >= MaximumSkillCount)
            {
                return false;
            }

            SkillSlot slot = skillSlots[slotIndex];
            SkillDefinition skill = slot == null ? null : slot.Definition;
            if (skill == null || Time.time < nextSkillReadyTimes[slotIndex])
            {
                return false;
            }

            float manaCost = Mathf.Max(0f, skill.ResourceCost);
            if (currentMana + 0.0001f < manaCost)
            {
                return false;
            }

            SetMana(currentMana - manaCost);
            nextSkillReadyTimes[slotIndex] = Time.time + Mathf.Max(0f, skill.CooldownSeconds);

            float range = Mathf.Max(0.1f, skill.Range);
            float skillHeight = Mathf.Max(hitboxHeight, skill.AreaRadius * 2f);
            Vector2 center;
            Vector2 size;
            PerformHit(
                Mathf.Max(0f, skill.GetTotalDamage(slot.Level)),
                range,
                skillHeight,
                Mathf.Max(0f, skill.KnockbackForce),
                out center,
                out size);
            SpawnSkillPresentation(skill, slot, center, size);

            SkillUsed?.Invoke(slotIndex, skill);
            return true;
        }

        public bool TryUseSkill(string skillId)
        {
            if (string.IsNullOrWhiteSpace(skillId) || skillSlots == null)
            {
                return false;
            }

            for (int i = 0; i < skillSlots.Length; i++)
            {
                SkillDefinition skill = skillSlots[i] == null ? null : skillSlots[i].Definition;
                if (skill != null && string.Equals(skill.SkillId, skillId, StringComparison.Ordinal))
                {
                    return TryUseSkill(i);
                }
            }

            return false;
        }

        public float GetBasicAttackCooldownRemaining()
        {
            return Mathf.Max(0f, nextBasicAttackTime - Time.time);
        }

        public float GetSkillCooldownRemaining(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= MaximumSkillCount)
            {
                return 0f;
            }

            return Mathf.Max(0f, nextSkillReadyTimes[slotIndex] - Time.time);
        }

        public void RestoreMana(float amount)
        {
            if (amount > 0f && !float.IsNaN(amount))
            {
                SetMana(currentMana + amount);
            }
        }

        public void RefillMana()
        {
            SetMana(maxMana);
        }

        public bool TryGetSkillHudState(GameActionId action, out SkillHudState state)
        {
            if (skillSlots != null)
            {
                for (int i = 0; i < skillSlots.Length; i++)
                {
                    SkillSlot slot = skillSlots[i];
                    if (slot == null || slot.Action != action)
                    {
                        continue;
                    }

                    SkillDefinition skill = slot.Definition;
                    state = new SkillHudState
                    {
                        DisplayName = skill == null ? "Empty" : skill.DisplayName,
                        Icon = skill == null ? null : skill.Icon,
                        CooldownRemaining = GetSkillCooldownRemaining(i),
                        CooldownDuration = skill == null ? 0f : Mathf.Max(0f, skill.CooldownSeconds),
                        IsUnlocked = skill != null,
                        HasEnoughResource = skill != null && currentMana + 0.0001f >= skill.ResourceCost
                    };
                    return true;
                }
            }

            if (IsSkillAction(action))
            {
                state = new SkillHudState
                {
                    DisplayName = "Empty",
                    Icon = null,
                    CooldownRemaining = 0f,
                    CooldownDuration = 0f,
                    IsUnlocked = false,
                    HasEnoughResource = false
                };
                return true;
            }

            state = default;
            return false;
        }

        private bool CanAct()
        {
            return combatEnabled && (ownerDamageable == null || ownerDamageable.IsAlive);
        }

        private void ApplyDefinition(bool refillMana)
        {
            if (characterDefinition != null)
            {
                maxMana = Mathf.Max(0f, characterDefinition.MaxResource);
                basicAttackDamage = Mathf.Max(0f, characterDefinition.AttackPower);
                playerLevel = Mathf.Max(1, characterDefinition.StartingLevel);
            }

            currentMana = refillMana ? maxMana : Mathf.Clamp(currentMana, 0f, maxMana);
            ManaChanged?.Invoke(currentMana, maxMana);
        }

        private void ConfigureOwnerHealth()
        {
            if (ownerDamageable != null && characterDefinition != null)
            {
                ownerDamageable.SetMaxHealth(characterDefinition.MaxHealth, true);
            }
        }

        private void RegenerateMana()
        {
            if (!combatEnabled || manaRegenerationPerSecond <= 0f || currentMana >= maxMana)
            {
                return;
            }

            SetMana(currentMana + manaRegenerationPerSecond * Time.deltaTime);
        }

        private void SetMana(float value)
        {
            float clamped = Mathf.Clamp(value, 0f, maxMana);
            if (Mathf.Approximately(currentMana, clamped))
            {
                return;
            }

            currentMana = clamped;
            ManaChanged?.Invoke(currentMana, maxMana);
        }

        private void ReadCombatInput()
        {
            if (!CanAct())
            {
                return;
            }

            InputBindingService input = InputBindingService.Instance;
            if (input == null)
            {
                return;
            }

            bool waitingForRebind = input.IsWaitingForRebind;
            if (waitingForRebind || wasWaitingForRebind)
            {
                wasWaitingForRebind = waitingForRebind;
                return;
            }
            wasWaitingForRebind = false;

            if (input.WasPressedThisFrame(basicAttackAction))
            {
                TryBasicAttack();
            }

            int count = Mathf.Min(MaximumSkillCount, skillSlots == null ? 0 : skillSlots.Length);
            for (int i = 0; i < count; i++)
            {
                SkillSlot slot = skillSlots[i];
                if (slot != null && slot.Definition != null && input.WasPressedThisFrame(slot.Action))
                {
                    TryUseSkill(i);
                }
            }
        }

        private int PerformHit(
            float damage,
            float range,
            float height,
            float knockbackForce,
            out Vector2 center,
            out Vector2 size)
        {
            ResizeHitBuffer();
            int facingDirection = movement == null ? 1 : movement.FacingDirection;
            Vector2 origin = attackOrigin == null ? transform.position : attackOrigin.position;
            center = origin + Vector2.right * facingDirection * (range * 0.5f);
            size = new Vector2(range, height);

            ContactFilter2D filter = new ContactFilter2D();
            filter.SetLayerMask(targetLayers);
            filter.useTriggers = true;
            int hitCount = Physics2D.OverlapBox(center, size, 0f, filter, hitBuffer);

            uniqueTargets.Clear();
            int damagedTargetCount = 0;
            for (int i = 0; i < hitCount; i++)
            {
                Collider2D hit = hitBuffer[i];
                hitBuffer[i] = null;
                if (hit == null)
                {
                    continue;
                }

                Damageable target = hit.GetComponentInParent<Damageable>();
                if (target == null || target == ownerDamageable || !target.IsAlive || !uniqueTargets.Add(target))
                {
                    continue;
                }

                if (target.transform.root == transform.root)
                {
                    continue;
                }

                if (!target.ApplyDamage(damage, gameObject))
                {
                    continue;
                }

                damagedTargetCount++;
                if (knockbackForce > 0f)
                {
                    Rigidbody2D targetBody = target.GetComponent<Rigidbody2D>();
                    if (targetBody != null && targetBody.simulated)
                    {
                        Vector2 direction = new Vector2(facingDirection, 0.2f).normalized;
                        targetBody.AddForce(direction * knockbackForce, ForceMode2D.Impulse);
                    }
                }
            }

            return damagedTargetCount;
        }

        private void SpawnSkillPresentation(SkillDefinition skill, SkillSlot slot, Vector2 hitCenter, Vector2 hitSize)
        {
            int facingDirection = movement == null ? 1 : movement.FacingDirection;
            Vector2 origin = attackOrigin == null ? transform.position : attackOrigin.position;
            Vector2 localOffset = skill.EffectOffset;
            localOffset.x *= facingDirection;

            if (skill.EffectPrefab != null)
            {
                GameObject effect = Instantiate(skill.EffectPrefab, origin + localOffset, Quaternion.identity);
                Vector3 scale = effect.transform.localScale;
                scale.x = Mathf.Abs(scale.x) * facingDirection;
                effect.transform.localScale = scale;
                Destroy(effect, Mathf.Max(2f, skill.CooldownSeconds + 0.5f));
            }
            else
            {
                SkillEffect2D.Spawn(hitCenter, hitSize, slot.EffectColor, 0.24f);
            }

            if (skill.UseSound != null)
            {
                AudioSource.PlayClipAtPoint(skill.UseSound, origin, 0.8f);
            }
        }

        private void ResizeHitBuffer()
        {
            int desiredSize = Mathf.Clamp(maximumTargetsPerAttack, 1, 64);
            if (hitBuffer == null || hitBuffer.Length != desiredSize)
            {
                hitBuffer = new Collider2D[desiredSize];
            }
        }

        private void TrimSlotsToMaximum()
        {
            if (skillSlots == null)
            {
                skillSlots = Array.Empty<SkillSlot>();
                return;
            }

            if (skillSlots.Length <= MaximumSkillCount)
            {
                return;
            }

            SkillSlot[] trimmed = new SkillSlot[MaximumSkillCount];
            Array.Copy(skillSlots, trimmed, MaximumSkillCount);
            skillSlots = trimmed;
        }

        private static GameActionId GetActionForSlot(int slotIndex)
        {
            int clamped = Mathf.Clamp(slotIndex, 0, MaximumSkillCount - 1);
            return (GameActionId)((int)GameActionId.Skill1 + clamped);
        }

        private static bool IsSkillAction(GameActionId action)
        {
            int value = (int)action;
            return value >= (int)GameActionId.Skill1 && value <= (int)GameActionId.Skill8;
        }

        private static Color GetDefaultEffectColor(int slotIndex)
        {
            Color[] colors =
            {
                new Color32(255, 143, 126, 110),
                new Color32(84, 198, 214, 110),
                new Color32(255, 194, 92, 110),
                new Color32(130, 203, 120, 110),
                new Color32(162, 139, 232, 110),
                new Color32(246, 133, 184, 110),
                new Color32(92, 155, 235, 110),
                new Color32(238, 166, 93, 110)
            };
            return colors[Mathf.Clamp(slotIndex, 0, colors.Length - 1)];
        }

#if UNITY_EDITOR
        private void OnDrawGizmosSelected()
        {
            int facingDirection = movement == null ? 1 : movement.FacingDirection;
            Vector2 origin = attackOrigin == null ? transform.position : attackOrigin.position;
            Vector2 center = origin + Vector2.right * facingDirection * (basicAttackRange * 0.5f);
            Gizmos.color = basicAttackEffectColor;
            Gizmos.DrawWireCube(center, new Vector3(basicAttackRange, hitboxHeight, 0f));
        }
#endif
    }
}
