using System.Collections.Generic;
using UnityEngine;

namespace Utilities
{
    [RequireComponent(typeof(Rigidbody2D))]
    public class CharacterController2D : MonoBehaviour
    {
        private const float GROUND_STICK_SPEED = -2.0f;
        private const int   MAX_CAST_HITS = 8;

        [Header("Settings")]
        public float        speed               = 2.0f;
        public float        gravity             = -9.81f;
        public float        jumpPower           = 8.0f;
        public int          maxJumpCount        = 2;
        public float        groundCheckDistance = 0.5f;
        public float        skinWidth           = 0.02f;
        public LayerMask    collisionLayer;

        private Rigidbody2D rBody;
        private Collider2D  col;

        private readonly RaycastHit2D[]   castHits        = new RaycastHit2D[MAX_CAST_HITS];
        private readonly List<Collider2D> overlapResults  = new List<Collider2D>();

        private int     jumpCount           = 0;
        private bool    jumpRequested       = false;
        private bool    dashRequested       = false;
        private float   dashPower           = 0.0f;
        private float   dashDuration        = 0.0f;
        private float   dashTimer           = 0.0f;
        private float   dashDirection       = 0.0f;
        private float   dashStartY          = 0.0f;
        private Vector3 externalDelta       = Vector3.zero;
        private float   moveInput           = 0.0f;

        // 외부에서 조회가 가능해야 하므로 읽기 전용 선언
        public float VerticalVelocity { get; private set; } = 0.0f;
        public float HorizontalDashVelocity { get; private set; } = 0.0f;
        public bool IsDashing => dashTimer > 0.0f;
        public bool IsGrounded { get; private set; } = false;


        #region Unity Methods

        private void Awake()
        {
            rBody = GetComponent<Rigidbody2D>();
            rBody.bodyType = RigidbodyType2D.Kinematic;

            col = GetComponent<Collider2D>();
        }

        private void FixedUpdate()
        {
            // Interpolate가 켜져 있으면 transform.position은 보간된 화면 위치이므로,
            // 충돌 검사(col.bounds)와 같은 기준인 Rigidbody 위치에서 계산합니다.
            Vector2 position = rBody.position;

            // 이미 지형에 박혀 있으면 먼저 밀어냅니다. 박힌 채로 캐스트하면
            // 모든 방향에서 거리 0으로 부딪혀 이동이 완전히 멈추기 때문입니다.
            Vector2 offset = ResolvePenetration();

            IsGrounded = CheckGrounded(offset);

            ApplyGravity();
            ApplyJump();
            ApplyDash();

            float horizontalMovement = IsDashing ? 0.0f : moveInput * speed;
            float verticalMovement = IsDashing ? 0.0f : VerticalVelocity;

            Vector3 desireMove =
                new Vector3(horizontalMovement + HorizontalDashVelocity, verticalMovement) * Time.fixedDeltaTime
                + externalDelta;

            if (IsDashing)
                desireMove.y = dashStartY - (position.y + offset.y);

            externalDelta = Vector3.zero;

            // X를 먼저 확정한 뒤, 그만큼 옮긴 위치에서 Y를 검사합니다.
            // 두 축을 같은 출발점에서 따로 검사하면 대각선 이동이 타일 모서리를 파고들 수 있습니다.
            Vector2 moveVector = Vector2.zero;
            moveVector.x = ResolveAxisMovement(desireMove.x, Vector2.right, offset);
            moveVector.y = ResolveAxisMovement(desireMove.y, Vector2.up, offset + new Vector2(moveVector.x, 0.0f));

            if (moveVector.y != desireMove.y) VerticalVelocity = 0.0f;

            rBody.MovePosition(position + offset + moveVector);
        }

        #endregion

        #region Public Methods (명령 통로)

        public void SetMoveInput(float horizontal)
        {
            moveInput = Mathf.Clamp(horizontal, -2.0f, 2.0f);
        }

        public void AddExternalMovement(Vector3 delta)
        {
            externalDelta += delta;
        }

        public bool RequestJump()
        {
            if (jumpCount >= maxJumpCount) return false;
            jumpRequested = true;
            return true;
        }

        public bool RequestDash(int direction, float power, float duration)
        {
            if (direction == 0) return false;

            dashDirection = Mathf.Sign(direction);
            dashPower = power;
            dashDuration = duration;
            dashRequested = true;
            return true;
        }

        /// <summary>
        /// 리스폰·방 이동처럼 순간이동할 때 사용합니다.
        /// transform만 바꾸면 다음 FixedUpdate가 이전 Rigidbody 위치 기준으로 움직여 원래 자리로 되돌아갑니다.
        /// </summary>
        public void Teleport(Vector3 position)
        {
            transform.position = position;

            if (rBody == null)
                rBody = GetComponent<Rigidbody2D>();

            rBody.position = position;

            VerticalVelocity = 0.0f;
            HorizontalDashVelocity = 0.0f;
            dashTimer = 0.0f;
            dashRequested = false;
            jumpRequested = false;
            externalDelta = Vector3.zero;
        }

        #endregion

        #region Private Methods (운동 파이프라인)

        private ContactFilter2D CreateCollisionFilter()
        {
            ContactFilter2D filter = new ContactFilter2D();
            filter.SetLayerMask(collisionLayer);
            // 체크포인트·방 전환 같은 트리거에 막히지 않도록 트리거는 제외합니다.
            filter.useTriggers = false;
            return filter;
        }

        private Vector2 ResolvePenetration()
        {
            Vector2 push = Vector2.zero;

            if (col == null) return push;

            int count = col.Overlap(CreateCollisionFilter(), overlapResults);

            for (int i = 0; i < count; i++)
            {
                Collider2D other = overlapResults[i];
                if (other == null || other == col) continue;

                ColliderDistance2D distance = col.Distance(other);
                if (distance.isValid == false || distance.isOverlapped == false) continue;

                // 바닥에 정상적으로 서 있을 때도 콜라이더의 접촉 여유(Contact Offset) 때문에
                // 약간 겹친 것으로 계산됩니다. 이걸 밀어내면 매 프레임 바닥에서 떠올라 착지 판정이 끊깁니다.
                // 캐스트 박스는 skinWidth만큼 작으므로, 그보다 깊게 박혔을 때만 이동이 막힙니다.
                if (-distance.distance <= skinWidth) continue;

                // pointA는 내 콜라이더, pointB는 상대 콜라이더 위의 점입니다.
                // 겹친 상태에서 (pointB - pointA)만큼 옮기면 서로 맞닿는 위치까지 빠져나옵니다.
                Vector2 separation = distance.pointB - distance.pointA;
                if (Mathf.Abs(separation.x) > Mathf.Abs(push.x)) push.x = separation.x;
                if (Mathf.Abs(separation.y) > Mathf.Abs(push.y)) push.y = separation.y;
            }

            return push;
        }

        private void ApplyGravity()
        {
            if (IsDashing)
            {
                VerticalVelocity = 0.0f;
                return;
            }

            if (IsGrounded && VerticalVelocity <= 0)
            {
                VerticalVelocity += GROUND_STICK_SPEED;
                jumpCount = 0;
                return;
            }

            VerticalVelocity += gravity * Time.fixedDeltaTime;
        }

        private float ResolveAxisMovement(float move, Vector2 axis, Vector2 offset)
        {
            if (move == 0.0f) return 0.0f;

            Vector2 dir = (move > 0.0f ? axis : -axis);
            float distance = Mathf.Abs(move);

            if (TryCast(offset, dir, distance, out float hitDistance) == false) return move;

            float allowed = Mathf.Max(0, hitDistance - skinWidth);

            return Mathf.Sign(move) * allowed;
        }

        private bool TryCast(Vector2 offset, Vector2 direction, float distance, out float hitDistance)
        {
            Bounds box = GetCastBox();

            int count = Physics2D.BoxCast(
                (Vector2)box.center + offset, box.size, 0.0f, direction,
                CreateCollisionFilter(), castHits, distance);

            hitDistance = float.MaxValue;

            for (int i = 0; i < count; i++)
            {
                RaycastHit2D hit = castHits[i];
                if (hit.collider == null || hit.collider == col) continue;

                hitDistance = Mathf.Min(hitDistance, hit.distance);
            }

            return hitDistance < float.MaxValue;
        }

        private Bounds GetCastBox()
        {
            Bounds box = col.bounds;

            Vector3 size = box.size;
            size.x -= skinWidth * 2;
            size.y -= skinWidth * 2;
            box.size = size;

            return box;
        }

        private void ApplyJump()
        {
            if (jumpRequested == false) return;
            jumpRequested = false;

            if (jumpCount >= maxJumpCount) return;

            VerticalVelocity = jumpPower;
            jumpCount++;
            IsGrounded = false;
        }

        private void ApplyDash()
        {
            if (dashRequested)
            {
                dashRequested = false;
                dashTimer = dashDuration;
                dashStartY = rBody.position.y;
                VerticalVelocity = 0.0f;
                HorizontalDashVelocity = dashDirection * dashPower;
            }

            if (dashTimer <= 0.0f)
            {
                HorizontalDashVelocity = 0.0f;
                return;
            }

            dashTimer -= Time.fixedDeltaTime;
        }

        private bool CheckGrounded(Vector2 offset)
        {
            return TryCast(offset, Vector2.down, groundCheckDistance, out _);
        }

        #endregion
    }
}
