using UnityEngine;

namespace HanRiverRPG
{
    /// <summary>
    /// Small patrol/chase enemy used for immediately testing movement and combat.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody2D), typeof(Damageable))]
    public sealed class DummyEnemy : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private Damageable damageable;
        [SerializeField] private Rigidbody2D body;
        [SerializeField] private Collider2D bodyCollider;
        [SerializeField] private SpriteRenderer spriteRenderer;
        [SerializeField] private Transform target;

        [Header("Movement")]
        [SerializeField, Min(0f)] private float moveSpeed = 2.25f;
        [SerializeField, Min(0f)] private float detectionRange = 7f;
        [SerializeField, Min(0f)] private float stoppingDistance = 0.6f;
        [SerializeField, Min(0f)] private float patrolDistance = 2f;
        [SerializeField] private bool spriteFacesRight = true;

        [Header("Contact Attack")]
        [SerializeField, Min(0f)] private float contactDamage = 8f;
        [SerializeField, Min(0.05f)] private float contactAttackRange = 1.2f;
        [SerializeField, Min(0.05f)] private float contactCooldown = 0.8f;

        [Header("Feedback")]
        [SerializeField, Min(0f)] private float hitFlashDuration = 0.1f;

        private Vector2 spawnPosition;
        private int patrolDirection = 1;
        private float nextContactAttackTime;
        private float nextTargetSearchTime;
        private float flashUntil;
        private Color normalColor = Color.white;
        private bool subscribed;
        private readonly RaycastHit2D[] sightHits = new RaycastHit2D[12];

        public Transform Target => target;
        public bool IsAlive => damageable == null || damageable.IsAlive;

        private void Reset()
        {
            damageable = GetComponent<Damageable>();
            body = GetComponent<Rigidbody2D>();
            bodyCollider = GetComponent<Collider2D>();
            spriteRenderer = GetComponentInChildren<SpriteRenderer>();
        }

        private void Awake()
        {
            if (damageable == null)
            {
                damageable = GetComponent<Damageable>();
            }

            if (body == null)
            {
                body = GetComponent<Rigidbody2D>();
            }

            if (bodyCollider == null)
            {
                bodyCollider = GetComponent<Collider2D>();
                if (bodyCollider == null)
                {
                    bodyCollider = gameObject.AddComponent<CapsuleCollider2D>();
                }
            }

            if (spriteRenderer == null)
            {
                spriteRenderer = GetComponentInChildren<SpriteRenderer>();
            }

            spawnPosition = transform.position;
            if (spriteRenderer != null)
            {
                normalColor = spriteRenderer.color;
            }

            body.freezeRotation = true;
        }

        private void OnValidate()
        {
            moveSpeed = Mathf.Max(0f, moveSpeed);
            detectionRange = Mathf.Max(0f, detectionRange);
            stoppingDistance = Mathf.Max(0f, stoppingDistance);
            patrolDistance = Mathf.Max(0f, patrolDistance);
            contactDamage = Mathf.Max(0f, contactDamage);
            contactAttackRange = Mathf.Max(0.05f, contactAttackRange);
            contactCooldown = Mathf.Max(0.05f, contactCooldown);
            hitFlashDuration = Mathf.Max(0f, hitFlashDuration);
        }

        private void OnEnable()
        {
            SubscribeToDamageable();
        }

        private void OnDisable()
        {
            UnsubscribeFromDamageable();
            if (body != null)
            {
                Vector2 velocity = body.linearVelocity;
                velocity.x = 0f;
                body.linearVelocity = velocity;
            }
        }

        private void Update()
        {
            if (spriteRenderer != null && IsAlive)
            {
                spriteRenderer.color = Time.time < flashUntil
                    ? Color.Lerp(normalColor, Color.white, 0.8f)
                    : normalColor;
            }

            if (target == null && Time.time >= nextTargetSearchTime)
            {
                nextTargetSearchTime = Time.time + 0.75f;
                PlayerController2D player = FindFirstObjectByType<PlayerController2D>();
                if (player != null)
                {
                    target = player.transform;
                }
            }
        }

        private void FixedUpdate()
        {
            if (body == null || !IsAlive)
            {
                return;
            }

            float horizontalDirection = GetMovementDirection();
            Vector2 velocity = body.linearVelocity;
            velocity.x = horizontalDirection * moveSpeed;
            body.linearVelocity = velocity;

            TryTargetContactDamage();

            if (horizontalDirection > 0.01f)
            {
                SetFacingDirection(1);
            }
            else if (horizontalDirection < -0.01f)
            {
                SetFacingDirection(-1);
            }
        }

        private void OnCollisionStay2D(Collision2D collision)
        {
            TryContactDamage(collision.collider);
        }

        private void OnTriggerStay2D(Collider2D other)
        {
            TryContactDamage(other);
        }

        public void Configure(
            Damageable health,
            Rigidbody2D rigidbody2D,
            SpriteRenderer enemySprite,
            Transform chaseTarget,
            float speed,
            float aggroRange,
            float touchDamage)
        {
            UnsubscribeFromDamageable();
            damageable = health;
            body = rigidbody2D;
            spriteRenderer = enemySprite;
            target = chaseTarget;
            moveSpeed = Mathf.Max(0f, speed);
            detectionRange = Mathf.Max(0f, aggroRange);
            contactDamage = Mathf.Max(0f, touchDamage);
            spawnPosition = transform.position;
            normalColor = spriteRenderer == null ? Color.white : spriteRenderer.color;
            if (isActiveAndEnabled)
            {
                SubscribeToDamageable();
            }
        }

        public void SetTarget(Transform chaseTarget)
        {
            target = chaseTarget;
        }

        public void ConfigureContactAttack(float damage, float range, float cooldown)
        {
            contactDamage = Mathf.Max(0f, damage);
            contactAttackRange = Mathf.Max(0.05f, range);
            contactCooldown = Mathf.Max(0.05f, cooldown);
        }

        private float GetMovementDirection()
        {
            if (target != null)
            {
                float horizontalDistance = target.position.x - transform.position.x;
                float totalDistance = Vector2.Distance(transform.position, target.position);
                if (totalDistance <= detectionRange)
                {
                    return Mathf.Abs(horizontalDistance) <= stoppingDistance ? 0f : Mathf.Sign(horizontalDistance);
                }
            }

            if (patrolDistance <= 0f)
            {
                return 0f;
            }

            float offsetFromSpawn = transform.position.x - spawnPosition.x;
            if (offsetFromSpawn >= patrolDistance)
            {
                patrolDirection = -1;
            }
            else if (offsetFromSpawn <= -patrolDistance)
            {
                patrolDirection = 1;
            }

            return patrolDirection;
        }

        private void TryContactDamage(Collider2D other)
        {
            if (other == null)
            {
                return;
            }

            PlayerController2D player = other.GetComponentInParent<PlayerController2D>();
            TryContactDamage(player);
        }

        private void TryTargetContactDamage()
        {
            if (target == null || !IsAlive || contactDamage <= 0f || Time.time < nextContactAttackTime)
            {
                return;
            }

            PlayerController2D player = target.GetComponentInParent<PlayerController2D>();
            if (player == null)
            {
                player = target.GetComponentInChildren<PlayerController2D>();
            }

            if (player == null || Vector2.Distance(transform.position, player.transform.position) > contactAttackRange)
            {
                return;
            }

            if (!HasClearLineOfSight(player))
            {
                return;
            }

            TryContactDamage(player);
        }

        private bool HasClearLineOfSight(PlayerController2D player)
        {
            Collider2D playerCollider = player.GetComponent<Collider2D>();
            Vector2 origin = bodyCollider == null ? (Vector2)transform.position : bodyCollider.bounds.center;
            Vector2 targetPosition = playerCollider == null
                ? (Vector2)player.transform.position
                : (Vector2)playerCollider.bounds.center;
            Vector2 difference = targetPosition - origin;
            float distance = difference.magnitude;
            if (distance <= 0.001f)
            {
                return true;
            }

            ContactFilter2D filter = new ContactFilter2D();
            filter.useTriggers = false;
            int hitCount = Physics2D.Raycast(origin, difference / distance, filter, sightHits, distance);

            float nearestPlayerHit = float.PositiveInfinity;
            float nearestBlockerHit = float.PositiveInfinity;
            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit2D hit = sightHits[i];
                sightHits[i] = default;
                if (hit.collider == null)
                {
                    continue;
                }

                Transform hitRoot = hit.collider.transform.root;
                if (hitRoot == transform.root)
                {
                    continue;
                }

                if (hitRoot == player.transform.root)
                {
                    nearestPlayerHit = Mathf.Min(nearestPlayerHit, hit.distance);
                }
                else
                {
                    nearestBlockerHit = Mathf.Min(nearestBlockerHit, hit.distance);
                }
            }

            return nearestPlayerHit < float.PositiveInfinity && nearestPlayerHit <= nearestBlockerHit + 0.001f;
        }

        private void TryContactDamage(PlayerController2D player)
        {
            if (!IsAlive || contactDamage <= 0f || Time.time < nextContactAttackTime || player == null)
            {
                return;
            }

            Damageable playerHealth = player.GetComponent<Damageable>();
            if (playerHealth != null && playerHealth.ApplyDamage(contactDamage, gameObject))
            {
                nextContactAttackTime = Time.time + contactCooldown;
            }
        }

        private void SubscribeToDamageable()
        {
            if (subscribed || damageable == null)
            {
                return;
            }

            damageable.Damaged += HandleDamaged;
            damageable.Died += HandleDied;
            subscribed = true;
        }

        private void UnsubscribeFromDamageable()
        {
            if (!subscribed || damageable == null)
            {
                subscribed = false;
                return;
            }

            damageable.Damaged -= HandleDamaged;
            damageable.Died -= HandleDied;
            subscribed = false;
        }

        private void HandleDamaged(float amount, GameObject source)
        {
            flashUntil = Time.time + hitFlashDuration;
            if (source != null)
            {
                target = source.transform;
            }
        }

        private void HandleDied(GameObject source)
        {
            if (body != null)
            {
                body.linearVelocity = Vector2.zero;
                body.simulated = false;
            }

            if (spriteRenderer != null)
            {
                spriteRenderer.color = Color.gray;
            }

            enabled = false;
        }

        private void SetFacingDirection(int direction)
        {
            if (spriteRenderer == null)
            {
                return;
            }

            bool shouldFlip = spriteFacesRight ? direction < 0 : direction > 0;
            spriteRenderer.flipX = shouldFlip;
        }
    }
}
