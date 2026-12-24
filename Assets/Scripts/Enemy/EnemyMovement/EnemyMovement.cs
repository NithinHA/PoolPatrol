using DG.Tweening;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Enemy.Movement
{
    public abstract class EnemyMovement : EnemyComponentBase
    {
        [SerializeField] private float m_RotationSpeed = .6f;

        [Tooltip("Turn to face the move direction. Off for things with no front, like floating trash.")]
        [SerializeField] private bool m_FaceMoveDirection = true;

        [Header("Directional sprites (optional)")]
        [Tooltip("If a renderer is assigned, the enemy faces its move direction by swapping this " +
                 "renderer's sprite (8-way) instead of rotating its transform.")]
        [SerializeField] private DirectionalSpriteSet m_DirectionalSprites = new();
        [Space]

        [Header("Knockback")]
        [Tooltip("How long an externally applied push (e.g. Damage Revenge) overrides this " +
                 "enemy's own movement before it resumes driving its own velocity.")]
        [SerializeField] private float m_KnockbackRecoveryTime = 0.3f;

        /// <summary>Where the movement wants to go.</summary>
        protected Vector2 MoveDirection;

        /// <summary>
        /// The direction it actually travels and faces, eased toward <see cref="MoveDirection"/> by
        /// <see cref="SteerHeading"/> so swimmers turn in curves. Movements that don't steer can
        /// ignore it.
        /// </summary>
        protected Vector2 Heading;

        private Tween _rotationTween;
        private Vector2 _facedHeading;
        private float _knockbackTimeRemaining;

#region Unity callbacks
        
        protected override void Awake()
        {
            base.Awake();
            SetRandomDirection();
            Heading = MoveDirection;
            _facedHeading = MoveDirection;
            AdjustRotation();
        }

        protected virtual void OnDestroy()
        {
            if (_rotationTween != null && _rotationTween.IsActive() && _rotationTween.IsPlaying())
                _rotationTween.Kill();
        }

#endregion

        public abstract void Tick();
        public abstract void FixedTick();

        /// <summary>The 8-way facing sprites, for effects that swap the look (e.g. on death).</summary>
        public DirectionalSpriteSet DirectionalSprites => m_DirectionalSprites;

        /// <summary>True while an external push is overriding this enemy's own movement logic.</summary>
        public bool IsKnockedBack => _knockbackTimeRemaining > 0f;

        /// <summary>
        /// Applies an external knockback (e.g. "Damage Revenge"). Sets velocity directly rather
        /// than <c>AddForce</c>, so it also works on Kinematic rigidbodies (idle-type enemies),
        /// which ignore forces entirely. Every concrete movement type drives its rigidbody's
        /// velocity itself each tick, so without the knockback window below that velocity would
        /// be overwritten within the same or next physics step — subclasses must call
        /// <see cref="TickKnockback"/> and skip their own velocity write while it returns true.
        /// </summary>
        public void PushBack(float pushBackForce, Vector2 direction)
        {
            if (Controller == null || Controller.RigidBody == null || direction.sqrMagnitude < 0.0001f)
                return;
            // Still spawning: nothing ticks the knockback down yet, so a push would drift forever.
            if (!Controller.IsReady)
                return;

            _knockbackTimeRemaining = m_KnockbackRecoveryTime;
            Controller.RigidBody.linearVelocity = direction.normalized * pushBackForce;
        }

        /// <summary>
        /// Call once per Tick/FixedTick (whichever drives this movement type's velocity) before
        /// deciding whether to write velocity normally. Returns true while knockback is still in
        /// effect. Zeroes the rigidbody's velocity the instant the window ends, so a movement type
        /// that doesn't touch velocity every frame (e.g. <c>EnemyNoMovement</c>) doesn't drift
        /// forever — a Kinematic/Dynamic body given a velocity has nothing else to stop it.
        /// </summary>
        protected bool TickKnockback(float dt)
        {
            if (_knockbackTimeRemaining <= 0f)
                return false;

            _knockbackTimeRemaining -= dt;
            if (_knockbackTimeRemaining <= 0f && Controller != null && Controller.RigidBody != null)
                Controller.RigidBody.linearVelocity = Vector2.zero;

            return true;
        }

#region Steering

        /// <summary>Turns <see cref="Heading"/> toward <see cref="MoveDirection"/> by at most <paramref name="degreesPerSecond"/>.</summary>
        protected void SteerHeading(float degreesPerSecond, float deltaTime)
        {
            float maxRadians = degreesPerSecond * Mathf.Deg2Rad * deltaTime;
            Heading = Vector3.RotateTowards(Heading, MoveDirection, maxRadians, 0f);
            if (Heading.sqrMagnitude < 0.0001f)
                Heading = MoveDirection;
        }

        /// <summary>Points <see cref="Heading"/> straight at <see cref="MoveDirection"/> (bumps, bounces).</summary>
        protected void SnapHeading() => Heading = MoveDirection;

        /// <summary>
        /// Faces <see cref="Heading"/>. Directional sprites follow small changes (cheap, and they
        /// turn smoothly between views); the rotation tween is only restarted for bigger ones.
        /// </summary>
        protected void FaceHeading()
        {
            float threshold = m_DirectionalSprites.IsAssigned ? 2f : 20f;
            if (Vector2.Angle(_facedHeading, Heading) < threshold)
                return;
            _facedHeading = Heading;
            FaceDirection(Heading);
        }

#endregion

        protected virtual void SetRandomDirection()
        {
            do
            {
                MoveDirection = Random.insideUnitCircle.normalized;
            } while (MoveDirection == Vector2.zero);
        }
        
        /// <summary>
        /// Updates the enemy's facing to match <see cref="MoveDirection"/>. When directional sprites
        /// are assigned the transform stays upright and the sprite is swapped (8-way); otherwise the
        /// transform is smoothly rotated to face the direction (top-down style).
        /// </summary>
        protected void AdjustRotation() => FaceDirection(MoveDirection);

        private void FaceDirection(Vector2 direction)
        {
            if (!m_FaceMoveDirection || direction.sqrMagnitude < 0.0001f)
                return;

            if (m_DirectionalSprites.IsAssigned)
            {
                m_DirectionalSprites.Face(direction);
                return;
            }

            float targetAngle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg - 90f;

            // Kill existing tween if it's running
            if (_rotationTween != null && _rotationTween.IsActive() && _rotationTween.IsPlaying())
                _rotationTween.Kill();

            // Create and cache the new tween
            _rotationTween = transform.DORotate(new Vector3(0, 0, targetAngle), m_RotationSpeed)
                .SetEase(Ease.OutFlash);
        }
    }
}