using System;
using Enemy.Death;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Enemy.Movement
{
    /// <summary>
    /// Swims after the player in curves: it steers toward them at a limited turn rate and travels
    /// at a cruise speed plus a burst it gets on every stroke, which then fades.
    /// <para>The prefab lists one or more <see cref="Style"/>s and each spawn picks one by weight,
    /// so one chaser prefab can field different chasers:</para>
    /// <list type="bullet">
    /// <item><b>Lunger</b> (cruise 0): glides to a stop, turns to face the player, then lunges
    /// again, the classic stop-start chaser.</item>
    /// <item><b>Cruiser</b> (cruise &gt; 0): keeps swimming at a steady pace and surges every few
    /// seconds.</item>
    /// </list>
    /// Each burst kicks the <see cref="SwimStrokeAnimator"/> so the paddle stroke and the speed match.
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D))]
    public class SwimChaseMovement : EnemyMovement
    {
        [Serializable]
        public class Style
        {
            public string Name = "Lunger";
            [Tooltip("Relative chance of this style at spawn.")]
            [Min(0f)] public float Weight = 1f;

            [Header("Speed")]
            [Tooltip("Steady speed between bursts. 0 = glides to a stop (lunger).")]
            public float CruiseSpeed = 0f;
            [Tooltip("Extra speed each burst adds, fading away afterwards.")]
            public float BurstSpeed = 3.6f;
            [Tooltip("How fast the burst fades, per second (exponential). 1 = ~37% left after a second.")]
            public float BurstFade = 1.6f;

            [Header("Rhythm")]
            public float BurstInterval = 1.5f;
            [Tooltip("Random +/- seconds on each interval, so a group doesn't stroke in lockstep.")]
            public float IntervalJitter = 0.15f;

            [Header("Steering")]
            [Tooltip("Turn rate toward the player, in degrees per second.")]
            public float TurnSpeed = 200f;
            [Tooltip("Extra degrees it can snap toward the player at the moment of a burst.")]
            public float BurstAimCorrection = 25f;

            [Header("Look")]
            [Tooltip("Sprites copied onto the movement's facing set (only the sprites are used).")]
            public DirectionalSpriteSet Sprites;
            public Color DeathParticlesColor = Color.white;
            public float KickStrength = 1f;
        }

        [SerializeField] private Style[] m_Styles = { new() };
        [SerializeField] private float m_StartDelay = 0.5f;

        [Header("Look")]
        [SerializeField] private SwimStrokeAnimator m_Animator;
        [Tooltip("Optional: tinted to the picked style's splash colour.")]
        [SerializeField] private ThrowDeathParticlesOnDeath m_DeathParticles;

        private Style _style;
        private Transform _target;
        private float _burst;
        private float _nextBurstTime;

        /// <summary>The style this enemy picked at spawn.</summary>
        public Style CurrentStyle => _style;

        protected override void Awake()
        {
            base.Awake();
            PickStyle();
            _nextBurstTime = Time.time + m_StartDelay;
        }

        public override void Tick()
        {
            if (_target == null)
                FindTarget();

            float dt = Time.deltaTime;
            if (_target != null)
            {
                Vector2 toTarget = _target.position - transform.position;
                if (toTarget.sqrMagnitude > 0.0001f)
                    MoveDirection = toTarget.normalized;
            }
            SteerHeading(_style.TurnSpeed, dt);

            if (Time.time >= _nextBurstTime)
                Burst();

            FaceHeading();
        }

        public override void FixedTick()
        {
            if (TickKnockback(Time.fixedDeltaTime))
                return;

            _burst *= Mathf.Exp(-_style.BurstFade * Time.fixedDeltaTime);
            Controller.RigidBody.linearVelocity = Heading * (_style.CruiseSpeed + _burst);
        }

        private void Burst()
        {
            // Line up a little better with the player before pushing off.
            float maxRadians = _style.BurstAimCorrection * Mathf.Deg2Rad;
            Heading = Vector3.RotateTowards(Heading, MoveDirection, maxRadians, 0f);

            _burst = _style.BurstSpeed;
            _nextBurstTime = Time.time + _style.BurstInterval + Random.Range(-_style.IntervalJitter, _style.IntervalJitter);
            if (m_Animator != null)
                m_Animator.Kick(_style.KickStrength);
        }

        private void PickStyle()
        {
            if (m_Styles == null || m_Styles.Length == 0)
            {
                Debug.LogError($"[SwimChaseMovement] {name} has no styles.", this);
                m_Styles = new[] { new Style() };
            }

            float total = 0f;
            foreach (Style style in m_Styles)
                total += Mathf.Max(0f, style.Weight);

            _style = m_Styles[0];
            float roll = Random.value * total;
            foreach (Style style in m_Styles)
            {
                roll -= Mathf.Max(0f, style.Weight);
                if (roll <= 0f)
                {
                    _style = style;
                    break;
                }
            }

            if (_style.Sprites != null && DirectionalSprites.IsAssigned)
            {
                DirectionalSprites.CopySpritesFrom(_style.Sprites);
                DirectionalSprites.Refresh();
            }
            if (m_DeathParticles != null)
                m_DeathParticles.DeathParticlesColor = _style.DeathParticlesColor;
        }

        private void FindTarget()
        {
            GameObject player = GameObject.FindWithTag(Constants.GameConstants.TAG_Player);
            if (player != null)
                _target = player.transform;
        }
    }
}
