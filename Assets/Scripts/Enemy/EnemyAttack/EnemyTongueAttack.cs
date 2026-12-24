using Enemy.Death;
using Movement;
using Player;
using UnityEngine;

namespace Enemy.Attack
{
    /// <summary>
    /// A frog's tongue lash. While charging, the frog turns toward the player and its throat pulses,
    /// faster and faster, while an aim marker leaves its mouth and chases the player at a limited
    /// speed. The aim can only lock once the marker has caught the player, so a dodge that throws it
    /// off makes the frog catch up again first. For the last moment of the charge the aim locks onto
    /// where the player will be when the tongue arrives, so keeping course gets hit and changing it
    /// dodges: the line turns red, a ring marks the target, the frog leans back
    /// and flashes. Then it lunges and the tongue shoots out along the locked aim (so it can be
    /// dodged), and
    /// the first player or enemy it touches is hit: the player loses a life, an enemy dies and the
    /// player gets its base score. Then the tongue reels back in.
    /// <para>The tongue is a transform at the mouth, rotated to the aim, whose local +X is its
    /// length: a body sprite stretched along X (one unit long, pivot at its start) and a tip moved
    /// to its end. Hits are found with a circle cast along the current length every frame, so
    /// it can't skip through anything.</para>
    /// </summary>
    public class EnemyTongueAttack : EnemyTargetedAttack
    {
        private enum TonguePhase { Extending, Holding, Retracting }

        [Header("Tongue")]
        [Tooltip("Rotated to the aim and placed at the mouth. Its local +X is the tongue's length.")]
        [SerializeField] private Transform m_Tongue;
        [Tooltip("One unit long along X with its pivot at its start; stretched to the tongue's length.")]
        [SerializeField] private Transform m_TongueBody;
        [SerializeField] private Transform m_TongueTip;
        [Tooltip("Mouth position: x = distance ahead of the body along the aim, y = height above it " +
                 "(world units). Top-down art, so the mouth simply sits in front, whichever way it faces.")]
        [SerializeField] private Vector2 m_MouthOffset = new(0.28f, 0f);
        [Space]
        [SerializeField] private float m_Reach = 4f;
        [SerializeField] private float m_ExtendSpeed = 24f;
        [Tooltip("Seconds the tongue stays out at full stretch (or stuck to what it hit).")]
        [SerializeField] private float m_HoldTime = 0.08f;
        [SerializeField] private float m_RetractSpeed = 14f;
        [SerializeField] private float m_HitRadius = 0.15f;

        [Header("Aim marker")]
        [Tooltip("How fast the marker chases the player, in units per second. Keep it above the player's " +
                 "drift (3) or it never catches up, and below the kick of a shot (16) so a dodge shakes it off.")]
        [SerializeField] private float m_MarkerSpeed = 5f;
        [Tooltip("The marker is on the player while it is this close to their centre.")]
        [SerializeField] private float m_CatchDistance = 0.1f;
        [Tooltip("Seconds the marker has to stay on the player before the aim may lock. Stops a dodge that " +
                 "merely passes through the marker from counting as caught.")]
        [SerializeField] private float m_SettleTime = 0.12f;
        [Tooltip("Once the marker has caught the player, the aim locks this far toward where the player will be when " +
                 "the tongue arrives. 1 = exactly there, 0 = where the player is at that moment.")]
        [Range(0f, 1f)] [SerializeField] private float m_LeadAmount = 1f;

        [Header("Wind-up")]
        [Tooltip("Animated while charging: swells, pulses, leans back, lunges. Usually the body sprite.")]
        [SerializeField] private Transform m_InflateTarget;
        [Tooltip("Swell at the end of the charge (0.15 = 15% bigger).")]
        [SerializeField] private float m_InflateScale = 1.15f;
        [Tooltip("Throat pulses per second at the start and the end of the charge.")]
        [SerializeField] private Vector2 m_PulseRate = new(2.5f, 9f);
        [SerializeField] private float m_PulseAmount = 0.05f;
        [Tooltip("How far it leans back from the target once the aim locks, in world units.")]
        [SerializeField] private float m_LeanBack = 0.05f;
        [Tooltip("How far it lunges forward as the tongue shoots, in world units.")]
        [SerializeField] private float m_StrikeLunge = 0.08f;
        [SerializeField] private Color m_LockFlashColor = new(1f, 0.55f, 0.55f, 1f);
        [SerializeField] private float m_LockFlashRate = 14f;
        [Tooltip("Optional line + ring showing where the strike will land.")]
        [SerializeField] private StrikeTelegraph m_Telegraph;

        [Header("Idle")]
        [Tooltip("Breathing while not charging (0.025 = 2.5%).")]
        [SerializeField] private float m_BreathAmount = 0.025f;
        [SerializeField] private float m_BreathRate = 0.7f;

        [Header("Sorting")]
        [Tooltip("The tongue is drawn just above this renderer. Also flashes as the aim locks.")]
        [SerializeField] private SpriteRenderer m_BodyRenderer;

        private readonly RaycastHit2D[] _hits = new RaycastHit2D[8];
        private ContactFilter2D _filter;

        private TonguePhase _phase;
        private Vector2 _strikeDirection;
        private float _length;
        private float _holdTimer;
        private bool _hasHit;
        private Vector3 _baseScale;
        private Vector3 _basePosition;
        private Color _baseColor = Color.white;
        private float _swell;            // current extra scale, eased back after a strike
        private Vector2 _offset;         // current world offset (lean back / lunge), eased back to 0
        private float _pulsePhase;
        private float _breathPhase;
        private float _lockedTargetDistance;
        private Vector2 _marker;                 // chases the target while charging
        private float _markerOnTargetTime;
        private Vector2 _aimPoint;
        private Transform _leadTarget;           // the target the two below belong to
        private ImpulseMover _targetMover;
        private float _targetRadius;

        protected override void Awake()
        {
            base.Awake();
            _filter = new ContactFilter2D { useTriggers = false };
            if (m_InflateTarget != null)
            {
                _baseScale = m_InflateTarget.localScale;
                _basePosition = m_InflateTarget.localPosition;
            }
            if (m_BodyRenderer != null)
                _baseColor = m_BodyRenderer.color;
            _breathPhase = Random.value * Mathf.PI * 2f;
            SetTongueVisible(false);
        }

#region Prediction

        protected override Vector2 GetAimPoint()
        {
            if (State != AttackState.Charging)
                _aimPoint = Target.position;
            else
                _aimPoint = IsAimLocked ? PredictTargetAtImpact(StateTimeLeft) : _marker;
            return _aimPoint;
        }

        /// <summary>The frog can't commit until its marker has settled on the player.</summary>
        protected override bool CanLockAim => _markerOnTargetTime >= m_SettleTime;

        private void ChaseWithMarker(float deltaTime)
        {
            if (Target == null)
                return;
            _marker = Vector2.MoveTowards(_marker, Target.position, m_MarkerSpeed * deltaTime);
            bool isOnTarget = Vector2.Distance(_marker, Target.position) <= m_CatchDistance;
            _markerOnTargetTime = isOnTarget ? _markerOnTargetTime + deltaTime : 0f;
        }

        /// <summary>Where the target will be when a strike starting in <paramref name="delay"/> seconds gets to it.</summary>
        private Vector2 PredictTargetAtImpact(float delay)
        {
            Vector2 now = Target.position;
            CacheTarget();
            if (_targetMover == null || m_LeadAmount <= 0f)
                return now;

            // The tongue's flight time depends on the distance and the other way round; this settles fast.
            Vector2 predicted = _targetMover.PredictPosition(delay);
            for (int i = 0; i < 2; i++)
                predicted = _targetMover.PredictPosition(delay + TongueTravelTime(predicted));
            return Vector2.Lerp(now, predicted, m_LeadAmount);
        }

        private float TongueTravelTime(Vector2 point) =>
            Mathf.Clamp(DistanceFromMouth(point) - _targetRadius, 0f, m_Reach) / m_ExtendSpeed;

        private float DistanceFromMouth(Vector2 point) =>
            Vector2.Distance(point, MouthPosition((point - (Vector2)transform.position).normalized));

        private void CacheTarget()
        {
            if (_leadTarget == Target)
                return;
            _leadTarget = Target;
            _targetMover = Target.GetComponentInParent<ImpulseMover>();
            Collider2D body = Target.GetComponentInParent<Collider2D>();
            _targetRadius = body != null ? body.bounds.extents.x : 0f;
        }

#endregion

#region Wind-up

        protected override void OnChargeStarted()
        {
            _pulsePhase = 0f;
            _marker = MouthPosition(AimDirection);
            _markerOnTargetTime = 0f;
            if (m_Telegraph != null)
                m_Telegraph.Show();
        }

        protected override void OnAimLocked()
        {
            _lockedTargetDistance = Vector2.Distance(_aimPoint, MouthPosition(AimDirection));
            if (m_Telegraph != null)
                m_Telegraph.Lock();
        }

        protected override void OnChargeCancelled() => EndWindUp();

        protected override void TickCharge(float progress)
        {
            float dt = Time.deltaTime;
            _pulsePhase += Mathf.Lerp(m_PulseRate.x, m_PulseRate.y, progress * progress) * Mathf.PI * 2f * dt;
            float pulse = 0.5f + 0.5f * Mathf.Sin(_pulsePhase);
            _swell = (m_InflateScale - 1f) * progress * progress + m_PulseAmount * pulse * progress;

            Vector2 targetOffset = IsAimLocked ? -AimDirection * m_LeanBack : Vector2.zero;
            _offset = Vector2.Lerp(_offset, targetOffset, 1f - Mathf.Exp(-20f * dt));
            ApplyPose(1f + _swell, 1f + _swell * 0.7f);

            if (m_BodyRenderer != null)
                m_BodyRenderer.color = IsAimLocked
                    ? Color.Lerp(_baseColor, m_LockFlashColor, 0.5f + 0.5f * Mathf.Sin(Time.time * m_LockFlashRate * Mathf.PI * 2f))
                    : _baseColor;

            if (m_Telegraph != null)
            {
                Vector2 mouth = MouthPosition(AimDirection);
                if (IsAimLocked)
                {
                    m_Telegraph.SetAim(mouth, AimDirection, m_Reach, _lockedTargetDistance);
                }
                else
                {
                    // The line only reaches as far as the marker, so it shows how close it is to catching up.
                    float markerDistance = Mathf.Max(0f, Vector2.Dot(_marker - mouth, AimDirection));
                    m_Telegraph.SetAim(mouth, AimDirection, markerDistance, markerDistance);
                }
            }
        }

        /// <summary>Charging: moves the aim marker. Otherwise: breathing, and easing back from the swell / lunge.</summary>
        protected override void OnTick(float deltaTime)
        {
            if (State == AttackState.Charging && !IsAimLocked)
                ChaseWithMarker(deltaTime);
            if (State == AttackState.Charging || m_InflateTarget == null)
                return;

            float ease = 1f - Mathf.Exp(-12f * deltaTime);
            _swell = Mathf.Lerp(_swell, 0f, ease);
            _offset = Vector2.Lerp(_offset, Vector2.zero, ease);
            _breathPhase += m_BreathRate * Mathf.PI * 2f * deltaTime;
            float breath = m_BreathAmount * (0.5f + 0.5f * Mathf.Sin(_breathPhase));
            ApplyPose(1f + _swell + breath, 1f + _swell * 0.7f + breath * 0.5f);
        }

        private void ApplyPose(float scaleX, float scaleY)
        {
            if (m_InflateTarget == null)
                return;
            m_InflateTarget.localScale = new Vector3(_baseScale.x * scaleX, _baseScale.y * scaleY, _baseScale.z);

            Transform parent = m_InflateTarget.parent;
            Vector3 local = parent != null ? parent.InverseTransformVector(_offset) : (Vector3)_offset;
            m_InflateTarget.localPosition = _basePosition + local;
        }

        private void EndWindUp()
        {
            if (m_BodyRenderer != null)
                m_BodyRenderer.color = _baseColor;
            if (m_Telegraph != null)
                m_Telegraph.Hide();
        }

#endregion

#region Strike

        protected override void BeginStrike()
        {
            _strikeDirection = AimDirection;
            _length = 0f;
            _holdTimer = m_HoldTime;
            _hasHit = false;
            _phase = TonguePhase.Extending;

            EndWindUp();
            _offset = _strikeDirection * m_StrikeLunge;
            PlaceTongue();
            SetTongueVisible(true);
        }

        protected override bool TickStrike(float deltaTime)
        {
            switch (_phase)
            {
                case TonguePhase.Extending:
                    _length = Mathf.Min(_length + m_ExtendSpeed * deltaTime, m_Reach);
                    float hitDistance = CastForHit(_length);
                    if (hitDistance >= 0f)
                    {
                        _length = hitDistance;
                        _phase = TonguePhase.Holding;
                    }
                    else if (_length >= m_Reach)
                    {
                        _phase = TonguePhase.Holding;
                    }
                    break;

                case TonguePhase.Holding:
                    _holdTimer -= deltaTime;
                    if (_holdTimer <= 0f)
                        _phase = TonguePhase.Retracting;
                    break;

                case TonguePhase.Retracting:
                    _length = Mathf.Max(0f, _length - m_RetractSpeed * deltaTime);
                    break;
            }

            ApplyLength();

            if (_phase == TonguePhase.Retracting && _length <= 0f)
            {
                SetTongueVisible(false);
                return true;
            }
            return false;
        }

        /// <summary>
        /// Looks along the tongue for the first player or enemy it touches and hits it. Returns the
        /// distance to it, or -1 if nothing was hit. Only the first thing is ever hit per strike.
        /// </summary>
        private float CastForHit(float length)
        {
            if (_hasHit || length <= 0f)
                return -1f;

            Vector2 origin = m_Tongue.position;
            int count = Physics2D.CircleCast(origin, m_HitRadius, _strikeDirection, _filter, _hits, length);
            System.Array.Sort(_hits, 0, count, HitDistanceComparer.Instance);

            for (int i = 0; i < count; i++)
            {
                Collider2D col = _hits[i].collider;
                if (col == null || col.transform.IsChildOf(transform))
                    continue;

                if (col.CompareTag(Constants.GameConstants.TAG_Player))
                {
                    PlayerController player = col.GetComponentInParent<PlayerController>();
                    if (player == null)
                        continue;
                    player.PlayerHealth.TakeDamage(_hits[i].point);
                    _hasHit = true;
                    return _hits[i].distance;
                }

                if (col.CompareTag(Constants.GameConstants.TAG_Enemy))
                {
                    EnemyController enemy = col.GetComponentInParent<EnemyController>();
                    if (enemy == null || !enemy.IsTargetable)
                        continue;
                    enemy.Die(new EnemyDeathParameters
                    {
                        CollidingObject = gameObject,
                        CollisionDirection = _strikeDirection,
                        CreditPlayer = true,
                    });
                    _hasHit = true;
                    return _hits[i].distance;
                }
            }
            return -1f;
        }

        protected override void OnOwnerDied()
        {
            EndWindUp();
            SetTongueVisible(false);
        }

#endregion

#region Tongue visuals

        /// <summary>World position of the mouth when facing <paramref name="direction"/>.</summary>
        private Vector2 MouthPosition(Vector2 direction)
        {
            Transform anchor = m_Tongue != null && m_Tongue.parent != null ? m_Tongue.parent : transform;
            return (Vector2)anchor.position + direction * m_MouthOffset.x + Vector2.up * m_MouthOffset.y;
        }

        /// <summary>Puts the tongue at the mouth, pointing along the strike, just above the body.</summary>
        private void PlaceTongue()
        {
            m_Tongue.position = MouthPosition(_strikeDirection);
            m_Tongue.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(_strikeDirection.y, _strikeDirection.x) * Mathf.Rad2Deg);

            // The tongue's root sits inside the mouth, so the body strip draws just behind the frog
            // and the tip just in front of it. Re-applied each strike in case the body's order changed.
            if (m_BodyRenderer != null)
            {
                int bodyOrder = m_BodyRenderer.sortingOrder;
                if (m_TongueBody != null && m_TongueBody.TryGetComponent(out SpriteRenderer strip))
                    strip.sortingOrder = bodyOrder - 1;
                if (m_TongueTip != null && m_TongueTip.TryGetComponent(out SpriteRenderer tip))
                    tip.sortingOrder = bodyOrder + 1;
            }
            ApplyLength();
        }

        private void ApplyLength()
        {
            // The tongue lives under scaled visuals; convert world length to its local units.
            float parentScale = m_Tongue.lossyScale.x != 0f ? m_Tongue.lossyScale.x : 1f;
            float localLength = _length / parentScale;

            if (m_TongueBody != null)
            {
                Vector3 s = m_TongueBody.localScale;
                m_TongueBody.localScale = new Vector3(localLength, s.y, s.z);
            }
            if (m_TongueTip != null)
                m_TongueTip.localPosition = new Vector3(localLength, 0f, 0f);
        }

        private void SetTongueVisible(bool visible)
        {
            if (m_Tongue != null)
                m_Tongue.gameObject.SetActive(visible);
        }

#endregion

        private sealed class HitDistanceComparer : System.Collections.Generic.IComparer<RaycastHit2D>
        {
            public static readonly HitDistanceComparer Instance = new();
            public int Compare(RaycastHit2D a, RaycastHit2D b) => a.distance.CompareTo(b.distance);
        }
    }
}
