using DG.Tweening;
using Movement;
using UnityEngine;

namespace Enemy.Movement
{
    /// <summary>
    /// A shy swimmer (the treasure turtle): it wanders the surface, and when the player gets too
    /// close, or is closing in fast, it dives. Underwater it can't be hit or touched and swims
    /// away from the player; it only comes back up once it has been down a while and the player is
    /// a safe distance off. So it can be shot, but never rammed.
    /// <para>Both changes are telegraphed: it shivers with a '!' a moment before it dives (still
    /// hittable, a last chance for the player), and bubbles and a ripple mark the spot a moment
    /// before it surfaces.</para>
    /// </summary>
    [RequireComponent(typeof(BounceMovementHandler))]
    [RequireComponent(typeof(Rigidbody2D))]
    public class EvasiveDiveMovement : EnemyMovement
    {
        private enum DiveState { Surfaced, Startled, Submerged, SurfaceWarning, Surfacing }

        [Header("Surface swimming")]
        [SerializeField] private float m_SwimSpeed = 1.4f;
        [Tooltip("Seconds between random changes of heading while swimming at the surface.")]
        [SerializeField] private Vector2 m_WanderInterval = new(2.5f, 5f);
        [Tooltip("Largest random change of heading, in degrees.")]
        [SerializeField] private float m_WanderAngle = 70f;
        [Tooltip("How fast it turns toward a new heading, in degrees per second, so it swims in " +
                 "curves instead of snapping. Doubled while fleeing.")]
        [SerializeField] private float m_TurnSpeed = 220f;

        [Header("Evasion")]
        [Tooltip("Dives when the player comes this close.")]
        [SerializeField] private float m_DiveRadius = 2.2f;
        [Tooltip("Also dives if the player, at their current closing speed, would reach the dive " +
                 "radius within this many seconds. Stops a fast dash from ramming it.")]
        [SerializeField] private float m_DiveLookahead = 0.3f;
        [Tooltip("Stays down until the player is at least this far away.")]
        [SerializeField] private float m_SafeRadius = 4.5f;
        [Tooltip("Shortest time spent underwater per dive.")]
        [SerializeField] private float m_MinSubmergedTime = 2.5f;
        [SerializeField] private float m_UnderwaterSpeed = 3f;
        [Tooltip("Keeps away from the pool edges by this much while fleeing underwater.")]
        [SerializeField] private float m_EdgeMargin = 1.5f;

        [Header("Cues")]
        [Tooltip("Seconds it shivers, still at the surface and hittable, before it dives.")]
        [SerializeField] private float m_DiveCueTime = 0.18f;
        [Tooltip("Swim speed while startled, as a multiple of the surface speed.")]
        [SerializeField] private float m_StartledSpeedMultiplier = 1.6f;
        [Tooltip("Seconds bubbles mark the spot before it surfaces.")]
        [SerializeField] private float m_SurfaceCueTime = 0.5f;
        [Tooltip("Swim speed during the surface cue, as a multiple of the underwater speed.")]
        [SerializeField] private float m_SurfaceCueSpeedMultiplier = 0.25f;
        [SerializeField] private SwimStrokeAnimator m_Animator;
        [Tooltip("Bubble burst for the surface cue (a burst-only system, not the underwater trail).")]
        [SerializeField] private ParticleSystem m_SurfaceCueBubbles;

        [Header("Dive look")]
        [SerializeField] private SubmergeVisual m_Visual;
        [SerializeField] private float m_DiveDuration = 0.25f;
        [SerializeField] private float m_SurfaceDuration = 0.5f;
        [Tooltip("Optional '!' that pops up as it dives.")]
        [SerializeField] private Transform m_AlertIcon;
        [SerializeField] private float m_AlertDuration = 0.6f;

        private BounceMovementHandler _bounce;
        private Transform _player;
        private Rigidbody2D _playerBody;
        private DiveState _state;
        private float _stateTime;
        private float _nextWanderTime;
        private float _speed;

        private Tween _alertTween;
        private Vector3 _alertScale;

        protected override void Awake()
        {
            base.Awake();
            _bounce = GetComponent<BounceMovementHandler>();
            _bounce.AssignParticleEmitter(Controller.WaterRippleParticleEmitter);
            _speed = m_SwimSpeed;
            ScheduleWander();

            if (m_AlertIcon != null)
            {
                _alertScale = m_AlertIcon.localScale;
                m_AlertIcon.gameObject.SetActive(false);
            }
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            _alertTween?.Kill();
        }

        public override void Tick()
        {
            if (_player == null)
                FindPlayer();

            _stateTime += Time.deltaTime;
            switch (_state)
            {
                case DiveState.Surfaced:
                    if (IsThreatened())
                        Startle();
                    else
                        Wander();
                    break;

                case DiveState.Startled:
                    Flee();
                    if (_stateTime >= m_DiveCueTime)
                        Dive();
                    break;

                case DiveState.Submerged:
                    Flee();
                    if (_stateTime >= m_MinSubmergedTime && DistanceToPlayer() >= m_SafeRadius)
                        WarnSurfacing();
                    break;

                case DiveState.SurfaceWarning:
                    // Changes its mind if the player comes back.
                    if (DistanceToPlayer() < m_SafeRadius)
                    {
                        SetState(DiveState.Submerged);
                        _speed = m_UnderwaterSpeed;
                    }
                    else if (_stateTime >= m_SurfaceCueTime)
                        Surface();
                    break;

                case DiveState.Surfacing:
                    // Still under until fully up, so a player rushing back in sends it straight down again.
                    if (IsThreatened())
                        Dive();
                    else if (_stateTime >= m_SurfaceDuration)
                        FinishSurfacing();
                    break;
            }

            // Read the bounce result BEFORE ticking the handler, which resets DidBounce.
            if (_bounce.DidBounce)
            {
                MoveDirection = _bounce.NewVelocity.normalized;
                SnapHeading();
                transform.position = _bounce.NewPosition;
            }
            _bounce.Tick();

            bool fleeing = _state is DiveState.Startled or DiveState.Submerged;
            SteerHeading(m_TurnSpeed * (fleeing ? 2f : 1f), Time.deltaTime);

            FaceHeading();
        }

        public override void FixedTick()
        {
            if (TickKnockback(Time.fixedDeltaTime))
                return;

            Vector2 velocity = Heading * _speed;
            Controller.RigidBody.linearVelocity = velocity;
            _bounce.FixedTick(velocity);
        }

#region States

        /// <summary>The dive cue: a '!' and a shiver while it starts to scoot off, still hittable.</summary>
        private void Startle()
        {
            if (m_DiveCueTime <= 0f)
            {
                Dive();
                return;
            }

            SetState(DiveState.Startled);
            _speed = m_SwimSpeed * m_StartledSpeedMultiplier;
            Flee();
            PopAlert();
            if (m_Animator != null)
                m_Animator.Startle(m_DiveCueTime + m_DiveDuration);
        }

        private void Dive()
        {
            bool wasSurfaced = _state is DiveState.Surfaced or DiveState.Startled;
            bool alerted = _state == DiveState.Startled;
            SetState(DiveState.Submerged);
            Controller.SetHittable(false);
            _speed = m_UnderwaterSpeed;
            Flee();

            if (m_Visual != null)
                m_Visual.DiveTo(1f, m_DiveDuration, Ease.InQuad);
            if (wasSurfaced)
            {
                Controller.WaterRippleParticleEmitter?.EmitParticles(2);
                if (!alerted)
                    PopAlert();
            }
        }

        /// <summary>The surface cue: slows down while bubbles and a ripple mark where it will come up.</summary>
        private void WarnSurfacing()
        {
            if (m_SurfaceCueTime <= 0f)
            {
                Surface();
                return;
            }

            SetState(DiveState.SurfaceWarning);
            _speed = m_UnderwaterSpeed * m_SurfaceCueSpeedMultiplier;
            if (m_SurfaceCueBubbles != null)
                m_SurfaceCueBubbles.Play();
            Controller.WaterRippleParticleEmitter?.EmitParticles(1);
        }

        private void Surface()
        {
            SetState(DiveState.Surfacing);
            _speed = m_SwimSpeed;
            if (m_Visual != null)
                m_Visual.DiveTo(0f, m_SurfaceDuration, Ease.OutQuad);
        }

        private void FinishSurfacing()
        {
            SetState(DiveState.Surfaced);
            Controller.SetHittable(true);
            Controller.WaterRippleParticleEmitter?.EmitParticles(1);
            ScheduleWander();
        }

        private void SetState(DiveState state)
        {
            _state = state;
            _stateTime = 0f;
        }

#endregion

#region Steering

        private void Wander()
        {
            _speed = m_SwimSpeed;
            if (Time.time < _nextWanderTime)
                return;

            MoveDirection = Quaternion.Euler(0f, 0f, Random.Range(-m_WanderAngle, m_WanderAngle)) * MoveDirection;
            ScheduleWander();
        }

        /// <summary>Heads straight away from the player, sliding along the pool edges rather than into them.</summary>
        private void Flee()
        {
            if (_player == null)
                return;

            Vector2 away = (Vector2)(transform.position - _player.position);
            if (away.sqrMagnitude < 0.0001f)
                away = MoveDirection;
            away.Normalize();

            Vector2 pos = transform.position;
            float xMin = Constants.EnvironmentConstants.X_MIN + m_EdgeMargin;
            float xMax = Constants.EnvironmentConstants.X_MAX - m_EdgeMargin;
            float yMin = Constants.EnvironmentConstants.Y_MIN + m_EdgeMargin;
            float yMax = Constants.EnvironmentConstants.Y_MAX - m_EdgeMargin;
            if ((pos.x <= xMin && away.x < 0f) || (pos.x >= xMax && away.x > 0f)) away.x = 0f;
            if ((pos.y <= yMin && away.y < 0f) || (pos.y >= yMax && away.y > 0f)) away.y = 0f;

            // Cornered: slip out sideways, on whichever side leads toward the middle of the pool.
            if (away.sqrMagnitude < 0.01f)
            {
                away = Vector2.Perpendicular((Vector2)_player.position - pos);
                if (Vector2.Dot(away, -pos) < 0f)
                    away = -away;
            }

            MoveDirection = away.normalized;
        }

        private void ScheduleWander() =>
            _nextWanderTime = Time.time + Random.Range(m_WanderInterval.x, m_WanderInterval.y);

#endregion

#region Player

        private bool IsThreatened()
        {
            if (_player == null)
                return false;

            Vector2 offset = transform.position - _player.position;
            float distance = offset.magnitude;
            if (distance <= m_DiveRadius)
                return true;

            if (_playerBody == null)
                return false;

            // How fast the gap is shrinking, and how long until the player is within the dive radius.
            Vector2 relative = _playerBody.linearVelocity - Controller.RigidBody.linearVelocity;
            float closingSpeed = Vector2.Dot(relative, offset / distance);
            return closingSpeed > 0f && (distance - m_DiveRadius) / closingSpeed <= m_DiveLookahead;
        }

        private float DistanceToPlayer() =>
            _player != null ? Vector2.Distance(transform.position, _player.position) : float.MaxValue;

        private void FindPlayer()
        {
            GameObject player = GameObject.FindWithTag(Constants.GameConstants.TAG_Player);
            if (player == null)
                return;
            _player = player.transform;
            _playerBody = player.GetComponent<Rigidbody2D>();
        }

#endregion

        private void PopAlert()
        {
            if (m_AlertIcon == null)
                return;

            _alertTween?.Kill();
            m_AlertIcon.gameObject.SetActive(true);
            m_AlertIcon.localScale = Vector3.zero;
            _alertTween = DOTween.Sequence()
                .Append(m_AlertIcon.DOScale(_alertScale, 0.15f).SetEase(Ease.OutBack))
                .AppendInterval(Mathf.Max(0f, m_AlertDuration - 0.3f))
                .Append(m_AlertIcon.DOScale(0f, 0.15f).SetEase(Ease.InBack))
                .OnComplete(() => m_AlertIcon.gameObject.SetActive(false))
                .SetLink(gameObject);
        }
    }
}
