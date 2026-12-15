using UnityEngine;

namespace Enemy
{
    /// <summary>
    /// Makes a single-pose swimmer (the turtle) look like it is paddling, with no extra frames:
    /// each stroke surges it forward and squashes it a little, it sways side to side, leans into
    /// turns, and trails a V-shaped wake while it swims at the surface. Everything is driven from
    /// the rigidbody's velocity, so any movement component gets it for free.
    /// <para>Also plays the short "startled" shiver used as the cue just before a dive.</para>
    /// Costs a few transform writes per frame and no allocations.
    /// </summary>
    public class SwimStrokeAnimator : MonoBehaviour
    {
        [Tooltip("Animated transform. Keep it a child of anything else that moves the visual " +
                 "(SubmergeVisual's target) and a parent of the facing sprite, which turns on its own.")]
        [SerializeField] private Transform m_Target;
        [SerializeField] private Rigidbody2D m_Body;
        [Tooltip("Optional: its depth hides the wake while underwater.")]
        [SerializeField] private SubmergeVisual m_Submerge;

        [Header("Strokes")]
        [Tooltip("Strokes per second at the reference speed; scales with speed.")]
        [SerializeField] private float m_StrokeRate = 1.6f;
        [SerializeField] private float m_ReferenceSpeed = 1.4f;
        [Tooltip("Strokes per second when still, so it never freezes.")]
        [SerializeField] private float m_IdleStrokeRate = 0.5f;
        [Tooltip("How far each stroke surges it forward, in world units.")]
        [SerializeField] private float m_SurgeDistance = 0.04f;
        [Tooltip("Squash/stretch per stroke (0.06 = 6%).")]
        [SerializeField] private float m_StrokeSquash = 0.06f;
        [Tooltip("Side-to-side sway, in degrees.")]
        [SerializeField] private float m_SwayAngle = 4f;

        [Header("Turning")]
        [Tooltip("Degrees of lean per degree-per-second of turning.")]
        [SerializeField] private float m_LeanPerTurnRate = 0.06f;
        [SerializeField] private float m_MaxLean = 10f;

        [Header("Kick (burst stroke)")]
        [Tooltip("Length of the big paddle stroke a movement triggers on a burst.")]
        [SerializeField] private float m_KickDuration = 0.35f;
        [Tooltip("Stretch along the body at the peak of a kick (0.12 = 12%).")]
        [SerializeField] private float m_KickStretch = 0.12f;
        [Tooltip("Forward lunge of the visual at the peak of a kick, in world units.")]
        [SerializeField] private float m_KickSurge = 0.07f;

        [Header("Startle (dive cue)")]
        [SerializeField] private float m_StartleShake = 9f;
        [SerializeField] private float m_StartleFrequency = 38f;
        [SerializeField] private float m_StartleSquash = 0.12f;

        [Header("Wake")]
        [Tooltip("Emits backwards along the swim; rotated to trail behind it.")]
        [SerializeField] private ParticleSystem m_Wake;
        [Tooltip("Wake only while shallower than this depth.")]
        [Range(0f, 1f)] [SerializeField] private float m_WakeMaxDepth = 0.3f;
        [SerializeField] private float m_WakeMinSpeed = 0.2f;

        private Vector3 _baseScale;
        private Vector3 _basePosition;
        private float _phase;
        private float _lean;
        private float _lastHeading;
        private float _startleTime;
        private float _startleDuration;
        private bool _wakeOn = true;
        private float _kickTime;
        private float _kickStrength;

        private void Awake()
        {
            if (m_Target == null) m_Target = transform;
            if (m_Body == null) m_Body = GetComponentInParent<Rigidbody2D>();
            _baseScale = m_Target.localScale;
            _basePosition = m_Target.localPosition;
            _phase = Random.value * Mathf.PI * 2f;
        }

        /// <summary>A quick shiver and squash, as the cue right before it dives.</summary>
        public void Startle(float duration)
        {
            _startleDuration = Mathf.Max(0.01f, duration);
            _startleTime = _startleDuration;
        }

        /// <summary>
        /// One big paddle stroke, for movements that swim in bursts (the chasers): a gather,
        /// then a stretch and lunge forward. Overrides the regular stroke while it plays.
        /// </summary>
        public void Kick(float strength = 1f)
        {
            _kickStrength = strength;
            _kickTime = m_KickDuration;
        }

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            Vector2 velocity = m_Body != null ? m_Body.linearVelocity : Vector2.zero;
            float speed = velocity.magnitude;
            Vector2 heading = speed > 0.01f ? velocity / speed : Vector2.zero;

            float rate = Mathf.Max(m_IdleStrokeRate, m_StrokeRate * speed / Mathf.Max(0.01f, m_ReferenceSpeed));
            _phase += rate * Mathf.PI * 2f * dt;

            // A stroke: a quick push then a glide, so mostly the positive half of the wave.
            float stroke = Mathf.Max(0f, Mathf.Sin(_phase));
            float squash = m_StrokeSquash * stroke;
            Vector3 scale = new(_baseScale.x * (1f + squash), _baseScale.y * (1f - squash * 0.6f), _baseScale.z);
            Vector3 offset = (Vector3)(heading * (m_SurgeDistance * stroke));

            if (_kickTime > 0f)
            {
                _kickTime -= dt;
                float u = 1f - Mathf.Clamp01(_kickTime / Mathf.Max(0.01f, m_KickDuration));
                // Gather (squash) for the first fifth, then stretch and ease back out.
                float kick = u < 0.2f ? -Mathf.Sin(u / 0.2f * Mathf.PI) * 0.5f
                                      : Mathf.Sin((u - 0.2f) / 0.8f * Mathf.PI) * (1f - (u - 0.2f) * 0.5f);
                kick *= _kickStrength;
                float stretch = m_KickStretch * kick;
                // Stretch along the swim direction (weighted onto the local axes; no skew needed).
                float wx = heading.x * heading.x, wy = heading.y * heading.y;
                scale = new Vector3(_baseScale.x * (1f + stretch * (wx - 0.5f * wy)),
                                    _baseScale.y * (1f + stretch * (wy - 0.5f * wx)), _baseScale.z);
                offset = (Vector3)(heading * (m_KickSurge * Mathf.Max(0f, kick)));
            }

            // Lean into turns (signed heading change per second), easing back when straight.
            float turnRate = 0f;
            if (speed > 0.05f)
            {
                float headingAngle = Mathf.Atan2(heading.y, heading.x) * Mathf.Rad2Deg;
                if (dt > 0f) turnRate = Mathf.DeltaAngle(_lastHeading, headingAngle) / dt;
                _lastHeading = headingAngle;
            }
            float targetLean = Mathf.Clamp(turnRate * m_LeanPerTurnRate, -m_MaxLean, m_MaxLean);
            _lean = Mathf.Lerp(_lean, targetLean, 1f - Mathf.Exp(-8f * dt));
            float roll = _lean + m_SwayAngle * Mathf.Sin(_phase * 0.5f);

            if (_startleTime > 0f)
            {
                _startleTime -= dt;
                float k = Mathf.Clamp01(_startleTime / _startleDuration);
                roll += m_StartleShake * k * Mathf.Sin(Time.time * m_StartleFrequency);
                float tuck = m_StartleSquash * Mathf.Sin((1f - k) * Mathf.PI);
                scale = new Vector3(scale.x * (1f - tuck), scale.y * (1f - tuck), scale.z);
            }

            m_Target.localScale = scale;
            m_Target.localPosition = _basePosition + offset;
            m_Target.localRotation = Quaternion.Euler(0f, 0f, roll);

            UpdateWake(heading, speed);
        }

        private void UpdateWake(Vector2 heading, float speed)
        {
            if (m_Wake == null)
                return;

            bool on = speed >= m_WakeMinSpeed && (m_Submerge == null || m_Submerge.Depth <= m_WakeMaxDepth);
            if (on)
                m_Wake.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(-heading.y, -heading.x) * Mathf.Rad2Deg);
            if (on == _wakeOn)
                return;

            _wakeOn = on;
            ParticleSystem.EmissionModule emission = m_Wake.emission;
            emission.enabled = on;
        }
    }
}
