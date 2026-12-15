using Movement;
using UnityEngine;

namespace Enemy.Movement
{
    /// <summary>
    /// Swims around the pool at a steady pace in gentle, drifting curves. It looks ahead for walls
    /// and arcs away before reaching them, so it turns smoothly instead of snapping on a bounce.
    /// Bumps from players, enemies and bullets still knock it into a new direction right away,
    /// and it eases the rest of the way round.
    /// </summary>
    [RequireComponent(typeof(BounceMovementHandler))]
    [RequireComponent(typeof(Rigidbody2D))]
    public class SwimWanderMovement : EnemyMovement
    {
        [SerializeField] private float m_Speed = 1.3f;

        [Header("Wander")]
        [Tooltip("How far the drift can bend its course, in degrees per second.")]
        [SerializeField] private float m_WanderTurnRate = 35f;
        [Tooltip("How quickly the drift changes its mind (noise frequency).")]
        [SerializeField] private float m_WanderFrequency = 0.25f;
        [SerializeField] private float m_TurnSpeed = 140f;

        [Header("Walls")]
        [Tooltip("How far ahead it looks for a wall to turn away from.")]
        [SerializeField] private float m_WallLookahead = 1.4f;
        [Tooltip("Turn rate while arcing away from a wall.")]
        [SerializeField] private float m_WallTurnSpeed = 260f;
        [Tooltip("Share of the new direction it snaps to straight away when bumped (the rest it curves).")]
        [Range(0f, 1f)] [SerializeField] private float m_BumpSnap = 0.5f;
        [SerializeField] private float m_WallCheckInterval = 0.1f;

        [Header("Look")]
        [SerializeField] private SwimStrokeAnimator m_Animator;

        private static readonly RaycastHit2D[] _hits = new RaycastHit2D[6];

        private BounceMovementHandler _bounce;
        private Collider2D _collider;
        private float _noiseSeed;
        private float _nextWallCheck;
        private float _avoidUntil;

        protected override void Awake()
        {
            base.Awake();
            _bounce = GetComponent<BounceMovementHandler>();
            _bounce.AssignParticleEmitter(Controller.WaterRippleParticleEmitter);
            _collider = GetComponent<Collider2D>();
            _noiseSeed = Random.value * 100f;
        }

        public override void Tick()
        {
            float dt = Time.deltaTime;

            // Read the bounce result BEFORE ticking the handler, which resets DidBounce.
            if (_bounce.DidBounce)
            {
                MoveDirection = _bounce.NewVelocity.normalized;
                Heading = Vector3.Slerp(Heading, MoveDirection, m_BumpSnap).normalized;
                transform.position = _bounce.NewPosition;
                _avoidUntil = Time.time + 0.4f;
                if (m_Animator != null)
                    m_Animator.Kick(0.6f);
            }
            _bounce.Tick();

            if (Time.time >= _nextWallCheck)
            {
                _nextWallCheck = Time.time + m_WallCheckInterval;
                CheckWallAhead();
            }

            bool avoiding = Time.time < _avoidUntil;
            if (!avoiding)
            {
                // Drift: bend the course a little, left or right, by slowly changing noise.
                float noise = Mathf.PerlinNoise(_noiseSeed, Time.time * m_WanderFrequency) * 2f - 1f;
                MoveDirection = Rotate(Heading, noise * m_WanderTurnRate * dt);
            }
            SteerHeading(avoiding ? m_WallTurnSpeed : m_TurnSpeed, dt);
            FaceHeading();
        }

        public override void FixedTick()
        {
            if (TickKnockback(Time.fixedDeltaTime))
                return;

            Vector2 velocity = Heading * m_Speed;
            Controller.RigidBody.linearVelocity = velocity;
            _bounce.FixedTick(velocity);
        }

        /// <summary>Starts an arc away from the first wall within the lookahead.</summary>
        private void CheckWallAhead()
        {
            // The pool's outer bounds (BounceMovementHandler's hard limits).
            Vector2 ahead = (Vector2)transform.position + Heading * m_WallLookahead;
            Vector2 reflected = Heading;
            if (ahead.x < Constants.EnvironmentConstants.X_MIN || ahead.x > Constants.EnvironmentConstants.X_MAX)
                reflected.x = -reflected.x;
            if (ahead.y < Constants.EnvironmentConstants.Y_MIN || ahead.y > Constants.EnvironmentConstants.Y_MAX)
                reflected.y = -reflected.y;
            if (reflected != Heading)
            {
                MoveDirection = reflected.normalized;
                _avoidUntil = Time.time + 0.5f;
                return;
            }

            if (_collider == null)
                return;

            float radius = _collider.bounds.extents.x;
            int count = Physics2D.CircleCastNonAlloc(transform.position, radius, Heading, _hits, m_WallLookahead);
            for (int i = 0; i < count; i++)
            {
                Collider2D other = _hits[i].collider;
                if (other == null || other == _collider || other.isTrigger || IsDynamicEntity(other))
                    continue;

                MoveDirection = Vector2.Reflect(Heading, _hits[i].normal).normalized;
                _avoidUntil = Time.time + 0.5f;
                return;
            }
        }

        private static bool IsDynamicEntity(Collider2D other) =>
            other.CompareTag(Constants.GameConstants.TAG_Player) ||
            other.CompareTag(Constants.GameConstants.TAG_Enemy) ||
            other.CompareTag(Constants.GameConstants.TAG_Bullet) ||
            other.attachedRigidbody != null && other.attachedRigidbody.bodyType == RigidbodyType2D.Dynamic;

        private static Vector2 Rotate(Vector2 v, float degrees)
        {
            float r = degrees * Mathf.Deg2Rad;
            float c = Mathf.Cos(r), s = Mathf.Sin(r);
            return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
        }
    }
}
