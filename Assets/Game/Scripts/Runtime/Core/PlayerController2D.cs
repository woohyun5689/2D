using System;
using UnityEngine;

namespace HanRiverRPG
{
    /// <summary>
    /// Physics based side-scrolling player movement. Input is read only through
    /// InputBindingService so bindings can be changed without changing this component.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody2D))]
    public sealed class PlayerController2D : MonoBehaviour
    {
        [Header("Data")]
        [SerializeField] private CharacterDefinition characterDefinition;

        [Header("References")]
        [SerializeField] private Rigidbody2D body;
        [SerializeField] private Collider2D bodyCollider;
        [SerializeField] private SpriteRenderer spriteRenderer;
        [SerializeField] private Damageable playerHealth;

        [Header("Movement Fallbacks")]
        [SerializeField, Min(0f)] private float moveSpeed = 7f;
        [SerializeField, Min(0f)] private float jumpForce = 12f;
        [SerializeField] private bool spriteFacesRight = true;

        [Header("Ground Check")]
        [SerializeField] private Transform groundCheck;
        [SerializeField] private LayerMask groundLayers = ~0;
        [SerializeField, Min(0.01f)] private float groundCheckRadius = 0.12f;
        [SerializeField, Min(0.01f)] private float groundCheckDistance = 0.08f;
        [SerializeField, Min(0f)] private float coyoteTime = 0.1f;
        [SerializeField, Min(0f)] private float jumpBufferTime = 0.12f;

        [Header("Actions")]
        [SerializeField] private GameActionId moveLeftAction = GameActionId.MoveLeft;
        [SerializeField] private GameActionId moveRightAction = GameActionId.MoveRight;
        [SerializeField] private GameActionId moveUpAction = GameActionId.MoveUp;
        [SerializeField] private GameActionId moveDownAction = GameActionId.MoveDown;
        [SerializeField] private GameActionId jumpAction = GameActionId.Jump;

        private readonly Collider2D[] groundHits = new Collider2D[8];
        private float lastGroundedTime = float.NegativeInfinity;
        private float lastJumpPressedTime = float.NegativeInfinity;
        private bool controlEnabled = true;
        private bool wasWaitingForRebind;

        public CharacterDefinition Definition => characterDefinition;
        public Rigidbody2D Body => body;
        public bool IsGrounded { get; private set; }
        public bool MoveUp { get; private set; }
        public bool MoveDown { get; private set; }
        public float HorizontalInput { get; private set; }
        public float VerticalInput => (MoveUp ? 1f : 0f) - (MoveDown ? 1f : 0f);
        public int FacingDirection { get; private set; } = 1;
        public bool ControlEnabled => controlEnabled;

        public event Action Jumped;

        private void Reset()
        {
            body = GetComponent<Rigidbody2D>();
            bodyCollider = GetComponent<Collider2D>();
            spriteRenderer = GetComponentInChildren<SpriteRenderer>();
            playerHealth = GetComponentInParent<Damageable>();
        }

        private void Awake()
        {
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

            if (playerHealth == null)
            {
                playerHealth = GetComponentInParent<Damageable>();
            }

            body.freezeRotation = true;
            ApplyDefinition();
            UpdateFacingVisual();
        }

        private void Update()
        {
            ReadInput();
        }

        private void FixedUpdate()
        {
            if (body == null)
            {
                return;
            }

            IsGrounded = CheckGrounded();
            if (IsGrounded)
            {
                lastGroundedTime = Time.time;
            }

            bool canMove = CanMove();
            Vector2 velocity = body.linearVelocity;
            velocity.x = canMove ? HorizontalInput * moveSpeed : 0f;
            body.linearVelocity = velocity;

            bool hasBufferedJump = Time.time - lastJumpPressedTime <= jumpBufferTime;
            bool canUseCoyoteTime = Time.time - lastGroundedTime <= coyoteTime;
            if (canMove && hasBufferedJump && canUseCoyoteTime)
            {
                velocity = body.linearVelocity;
                velocity.y = jumpForce;
                body.linearVelocity = velocity;

                lastJumpPressedTime = float.NegativeInfinity;
                lastGroundedTime = float.NegativeInfinity;
                IsGrounded = false;
                Jumped?.Invoke();
            }
        }

        private void OnDisable()
        {
            HorizontalInput = 0f;
            MoveUp = false;
            MoveDown = false;
        }

        /// <summary>
        /// Used by scene/editor generators to wire all movement dependencies in one call.
        /// </summary>
        public void Configure(
            CharacterDefinition definition,
            Rigidbody2D rigidbody2D,
            Collider2D playerCollider,
            SpriteRenderer playerSprite,
            Transform groundCheckPoint,
            LayerMask walkableLayers)
        {
            characterDefinition = definition;
            body = rigidbody2D;
            bodyCollider = playerCollider;
            spriteRenderer = playerSprite;
            playerHealth = GetComponentInParent<Damageable>();
            groundCheck = groundCheckPoint;
            groundLayers = walkableLayers;
            ApplyDefinition();
            UpdateFacingVisual();
        }

        public void Configure(CharacterDefinition definition, LayerMask walkableLayers)
        {
            Configure(
                definition,
                GetComponent<Rigidbody2D>(),
                GetComponent<Collider2D>(),
                GetComponentInChildren<SpriteRenderer>(),
                groundCheck,
                walkableLayers);
        }

        public void SetControlEnabled(bool enabled)
        {
            controlEnabled = enabled;
            if (!enabled)
            {
                HorizontalInput = 0f;
                MoveUp = false;
                MoveDown = false;
            }
        }

        public void SetFacingDirection(int direction)
        {
            if (direction == 0)
            {
                return;
            }

            FacingDirection = direction > 0 ? 1 : -1;
            UpdateFacingVisual();
        }

        private void ApplyDefinition()
        {
            if (characterDefinition == null)
            {
                return;
            }

            moveSpeed = Mathf.Max(0f, characterDefinition.MoveSpeed);
            jumpForce = Mathf.Max(0f, characterDefinition.JumpForce);
            if (body != null)
            {
                body.gravityScale = Mathf.Max(0f, characterDefinition.GravityScale);
            }
        }

        private void ReadInput()
        {
            if (!CanMove())
            {
                HorizontalInput = 0f;
                MoveUp = false;
                MoveDown = false;
                lastJumpPressedTime = float.NegativeInfinity;
                return;
            }

            InputBindingService input = InputBindingService.Instance;
            if (input == null)
            {
                HorizontalInput = 0f;
                MoveUp = false;
                MoveDown = false;
                return;
            }

            bool waitingForRebind = input.IsWaitingForRebind;
            if (waitingForRebind || wasWaitingForRebind)
            {
                wasWaitingForRebind = waitingForRebind;
                HorizontalInput = 0f;
                MoveUp = false;
                MoveDown = false;
                lastJumpPressedTime = float.NegativeInfinity;
                return;
            }
            wasWaitingForRebind = false;

            bool left = input.IsPressed(moveLeftAction);
            bool right = input.IsPressed(moveRightAction);
            MoveUp = input.IsPressed(moveUpAction);
            MoveDown = input.IsPressed(moveDownAction);
            HorizontalInput = (right ? 1f : 0f) - (left ? 1f : 0f);

            if (HorizontalInput > 0.01f)
            {
                SetFacingDirection(1);
            }
            else if (HorizontalInput < -0.01f)
            {
                SetFacingDirection(-1);
            }

            if (input.WasPressedThisFrame(jumpAction))
            {
                lastJumpPressedTime = Time.time;
            }
        }

        private bool CanMove()
        {
            return controlEnabled && (playerHealth == null || playerHealth.IsAlive);
        }

        private bool CheckGrounded()
        {
            ContactFilter2D filter = new ContactFilter2D();
            filter.SetLayerMask(groundLayers);
            filter.useTriggers = false;

            Vector2 checkCenter;
            Vector2 checkSize;
            if (groundCheck != null)
            {
                checkCenter = groundCheck.position;
                checkSize = Vector2.one * (groundCheckRadius * 2f);
            }
            else if (bodyCollider != null)
            {
                Bounds bounds = bodyCollider.bounds;
                checkCenter = new Vector2(bounds.center.x, bounds.min.y - groundCheckDistance * 0.5f);
                checkSize = new Vector2(Mathf.Max(0.05f, bounds.size.x * 0.75f), groundCheckDistance);
            }
            else
            {
                checkCenter = (Vector2)transform.position + Vector2.down * groundCheckDistance;
                checkSize = Vector2.one * (groundCheckRadius * 2f);
            }

            int count = Physics2D.OverlapBox(checkCenter, checkSize, 0f, filter, groundHits);
            for (int i = 0; i < count; i++)
            {
                Collider2D hit = groundHits[i];
                groundHits[i] = null;
                if (hit == null || hit == bodyCollider)
                {
                    continue;
                }

                Transform hitTransform = hit.transform;
                if (hitTransform == transform || hitTransform.IsChildOf(transform))
                {
                    continue;
                }

                return true;
            }

            return false;
        }

        private void UpdateFacingVisual()
        {
            if (spriteRenderer == null)
            {
                return;
            }

            bool shouldFlip = spriteFacesRight ? FacingDirection < 0 : FacingDirection > 0;
            spriteRenderer.flipX = shouldFlip;
        }

#if UNITY_EDITOR
        private void OnDrawGizmosSelected()
        {
            Gizmos.color = IsGrounded ? Color.green : Color.yellow;
            if (groundCheck != null)
            {
                Gizmos.DrawWireCube(groundCheck.position, Vector3.one * (groundCheckRadius * 2f));
                return;
            }

            Collider2D currentCollider = bodyCollider != null ? bodyCollider : GetComponent<Collider2D>();
            if (currentCollider == null)
            {
                return;
            }

            Bounds bounds = currentCollider.bounds;
            Vector3 center = new Vector3(bounds.center.x, bounds.min.y - groundCheckDistance * 0.5f, transform.position.z);
            Vector3 size = new Vector3(Mathf.Max(0.05f, bounds.size.x * 0.75f), groundCheckDistance, 0f);
            Gizmos.DrawWireCube(center, size);
        }
#endif
    }
}
