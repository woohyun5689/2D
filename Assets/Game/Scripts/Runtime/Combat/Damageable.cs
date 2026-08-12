using System;
using UnityEngine;

namespace HanRiverRPG
{
    public interface IDamageable
    {
        bool IsAlive { get; }
        bool ApplyDamage(float amount, GameObject source);
    }

    /// <summary>
    /// Reusable health component for the player, enemies, and destructible map objects.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Damageable : MonoBehaviour, IDamageable
    {
        [SerializeField] private CharacterDefinition characterDefinition;
        [SerializeField, Min(1f)] private float maxHealth = 100f;
        [SerializeField, Min(0f)] private float currentHealth = 100f;
        [SerializeField] private bool destroyOnDeath;
        [SerializeField, Min(0f)] private float invulnerabilitySeconds;

        private float invulnerableUntil;
        private bool initialized;

        public CharacterDefinition Definition => characterDefinition;
        public float MaxHealth => maxHealth;
        public float CurrentHealth => currentHealth;
        public float NormalizedHealth => maxHealth <= 0f ? 0f : currentHealth / maxHealth;
        public bool IsAlive => currentHealth > 0f;
        public bool IsInvulnerable => Time.time < invulnerableUntil;

        public event Action<float, float> HealthChanged;
        public event Action<float, GameObject> Damaged;
        public event Action<float> Healed;
        public event Action<GameObject> Died;

        private void Awake()
        {
            InitializeIfNeeded();
        }

        private void OnValidate()
        {
            maxHealth = Mathf.Max(1f, maxHealth);
            currentHealth = Mathf.Clamp(currentHealth, 0f, maxHealth);
            invulnerabilitySeconds = Mathf.Max(0f, invulnerabilitySeconds);
        }

        public void Configure(CharacterDefinition definition, bool shouldDestroyOnDeath = false)
        {
            characterDefinition = definition;
            destroyOnDeath = shouldDestroyOnDeath;
            if (characterDefinition != null)
            {
                maxHealth = Mathf.Max(1f, characterDefinition.MaxHealth);
            }

            currentHealth = maxHealth;
            initialized = true;
            HealthChanged?.Invoke(currentHealth, maxHealth);
        }

        public void Configure(float maximumHealth, bool shouldDestroyOnDeath = false)
        {
            characterDefinition = null;
            maxHealth = Mathf.Max(1f, maximumHealth);
            currentHealth = maxHealth;
            destroyOnDeath = shouldDestroyOnDeath;
            initialized = true;
            HealthChanged?.Invoke(currentHealth, maxHealth);
        }

        public void SetMaxHealth(float value, bool refill)
        {
            maxHealth = Mathf.Max(1f, value);
            currentHealth = refill ? maxHealth : Mathf.Clamp(currentHealth, 0f, maxHealth);
            initialized = true;
            HealthChanged?.Invoke(currentHealth, maxHealth);
        }

        public void ResetHealth()
        {
            InitializeIfNeeded();
            currentHealth = maxHealth;
            invulnerableUntil = 0f;
            HealthChanged?.Invoke(currentHealth, maxHealth);
        }

        public bool ApplyDamage(float amount, GameObject source = null)
        {
            InitializeIfNeeded();
            if (!IsAlive || IsInvulnerable || amount <= 0f || float.IsNaN(amount))
            {
                return false;
            }

            float appliedDamage = Mathf.Min(currentHealth, amount);
            currentHealth = Mathf.Max(0f, currentHealth - amount);
            if (invulnerabilitySeconds > 0f)
            {
                invulnerableUntil = Time.time + invulnerabilitySeconds;
            }

            Damaged?.Invoke(appliedDamage, source);
            HealthChanged?.Invoke(currentHealth, maxHealth);

            if (currentHealth <= 0f)
            {
                Died?.Invoke(source);
                if (destroyOnDeath)
                {
                    Destroy(gameObject);
                }
            }

            return true;
        }

        public bool TakeDamage(float amount, GameObject source = null)
        {
            return ApplyDamage(amount, source);
        }

        public float Heal(float amount)
        {
            InitializeIfNeeded();
            if (!IsAlive || amount <= 0f || float.IsNaN(amount))
            {
                return 0f;
            }

            float previousHealth = currentHealth;
            currentHealth = Mathf.Min(maxHealth, currentHealth + amount);
            float appliedHealing = currentHealth - previousHealth;
            if (appliedHealing > 0f)
            {
                Healed?.Invoke(appliedHealing);
                HealthChanged?.Invoke(currentHealth, maxHealth);
            }

            return appliedHealing;
        }

        public void Kill(GameObject source = null)
        {
            if (IsAlive)
            {
                invulnerableUntil = 0f;
                ApplyDamage(currentHealth, source);
            }
        }

        public void SetInvulnerableFor(float seconds)
        {
            invulnerableUntil = Mathf.Max(invulnerableUntil, Time.time + Mathf.Max(0f, seconds));
        }

        private void InitializeIfNeeded()
        {
            if (initialized)
            {
                return;
            }

            if (characterDefinition != null)
            {
                maxHealth = Mathf.Max(1f, characterDefinition.MaxHealth);
                currentHealth = maxHealth;
            }
            else
            {
                maxHealth = Mathf.Max(1f, maxHealth);
                currentHealth = currentHealth <= 0f ? maxHealth : Mathf.Clamp(currentHealth, 0f, maxHealth);
            }
            initialized = true;
        }
    }
}
