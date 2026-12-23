using Loadout;
using UnityEngine;

namespace Player.Head
{
    /// <summary>
    /// The in-game character head: a head sprite with an animated eyes sprite as its child, dressed from
    /// a <see cref="CharacterDefinitionSO"/>. Breathes and blinks on its own; everything else is asked
    /// for through the reaction methods (see <see cref="PlayerHeadReactions"/>), so it knows nothing
    /// about the player and can be put on any character.
    ///
    /// Motion is a handful of springs that reactions kick, so overlapping reactions blend instead of
    /// cutting each other off. No tweens, Animator or per-frame allocations. Runs on scaled time: it
    /// freezes with the hit-stop and with a pause.
    /// </summary>
    public class CharacterHead : MonoBehaviour
    {
        /// <summary>Damped spring; <see cref="Kick"/> takes the rough distance it should overshoot to.</summary>
        private struct Spring
        {
            public float Value;
            private float _velocity;

            public void Kick(float distance, float stiffness) => _velocity += distance * Mathf.Sqrt(stiffness) * 1.5f;

            public void Step(float target, float stiffness, float damping, float dt)
            {
                _velocity += ((target - Value) * stiffness - _velocity * damping) * dt;
                Value += _velocity * dt;
            }

            public void Reset() { Value = 0f; _velocity = 0f; }
        }

        /// <summary>
        /// Where the head is this frame relative to rest, in the head sprite's own units, so a copy of
        /// any size (e.g. the HUD avatar) can strike the same pose.
        /// </summary>
        public struct HeadPose
        {
            public Vector2 Offset;
            public float Tilt;
            public float Stretch;
            public Vector2 Look;
        }

        /// <summary>Who is currently worn; null before the first <see cref="Apply"/>.</summary>
        public CharacterDefinitionSO Character { get; private set; }
        public Sprite EyeSprite => _eyes.Current;
        public HeadPose Pose { get; private set; }

        /// <summary>Colour currently on the head, e.g. PlayerDamageFeedback's red hit flash.</summary>
        public Color Tint => m_Head.color;

        private const float MaxSpringStep = 1f / 60f;

        [Header("References")]
        [SerializeField] private SpriteRenderer m_Head;
        [Tooltip("Child of the head.")]
        [SerializeField] private SpriteRenderer m_Eyes;
        [SerializeField] private EyeSetSO m_DefaultEyes;
        [Tooltip("Worn until a loadout is applied (e.g. Game scene played without Bootstrap).")]
        [SerializeField] private CharacterDefinitionSO m_DefaultCharacter;

        [Header("Spring")]
        [Tooltip("Higher = snappier wobble.")]
        [SerializeField] private float m_Stiffness = 340f;
        [Tooltip("Higher = settles sooner.")]
        [SerializeField] private float m_Damping = 15f;

        [Header("Idle")]
        [SerializeField] private float m_BreathsPerSecond = 0.45f;
        [Tooltip("Rise and fall, world units.")]
        [SerializeField] private float m_BreathHeight = 0.015f;
        [Tooltip("Stretch at the top of a breath, as a fraction of the size.")]
        [SerializeField] private float m_BreathStretch = 0.014f;
        [SerializeField] private float m_SwayAngle = 1.5f;
        [Tooltip("How far the eyes wander on an idle glance, world units.")]
        [SerializeField] private float m_GlanceDistance = 0.02f;
        [SerializeField] private Vector2 m_GlanceInterval = new(1.8f, 4.5f);

        [Header("Aim")]
        [Tooltip("Lean toward the aim, world units.")]
        [SerializeField] private float m_AimLean = 0.035f;
        [SerializeField] private float m_AimTilt = 5f;
        [Tooltip("How far the eyes shift toward the aim, world units.")]
        [SerializeField] private float m_AimLook = 0.03f;

        [Header("Shot")]
        [SerializeField] private float m_RecoilDistance = 0.09f;
        [SerializeField] private float m_RecoilTilt = 7f;
        [Range(0f, 0.5f)] [SerializeField] private float m_RecoilSquash = 0.09f;

        [Header("Hurt")]
        [SerializeField] private float m_HurtDistance = 0.14f;
        [SerializeField] private float m_HurtTilt = 20f;

        [Header("Pop (reaching max streak) and bump (wall bounce)")]
        [Range(0f, 0.5f)] [SerializeField] private float m_PopStretch = 0.16f;
        [SerializeField] private float m_BumpDistance = 0.05f;

        private readonly EyeAnimator _eyes = new();
        private Transform _headT;
        private Transform _eyesT;
        private Vector3 _basePosition;
        private Vector3 _baseScale;
        private Vector3 _eyesBase;
        private bool _initialised;

        private Spring _x, _y, _tilt, _stretch, _lookX, _lookY;
        private float _time;
        private float _nextGlance;
        private Vector2 _glance;
        private bool _aiming;
        private bool _locked;
        private Vector2 _aim;

#region Unity callbacks

        private void Awake() => Initialise();

        private void OnDisable()
        {
            if (!_initialised) return;
            _x.Reset(); _y.Reset(); _tilt.Reset(); _stretch.Reset(); _lookX.Reset(); _lookY.Reset();
            _headT.localPosition = _basePosition;
            _headT.localRotation = Quaternion.identity;
            _headT.localScale = _baseScale;
            _eyesT.localPosition = _eyesBase;
            Pose = default;
        }

        private void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (dt <= 0f) return;

            TickMotion(dt);
            if (_eyes.Tick(dt)) m_Eyes.sprite = _eyes.Current;
        }

#endregion

        private void Initialise()
        {
            if (_initialised) return;
            if (m_Head == null || m_Eyes == null)
            {
                Debug.LogError("[CharacterHead] Head or Eyes renderer is not assigned.", this);
                enabled = false;
                return;
            }

            _initialised = true;
            _headT = m_Head.transform;
            _eyesT = m_Eyes.transform;
            _basePosition = _headT.localPosition;
            _baseScale = _headT.localScale;
            _eyesBase = _eyesT.localPosition;
            _time = Random.value * 10f;
            Apply(m_DefaultCharacter);
        }

        /// <summary>Puts on a character's head and places its eyes.</summary>
        public void Apply(CharacterDefinitionSO character)
        {
            Initialise();
            if (!_initialised || character == null || character.HeadSprite == null) return;

            Character = character;
            m_Head.sprite = character.HeadSprite;

            // A hair in front of the head at the same sorting order, so nothing can slip in between.
            _eyesBase = new Vector3(character.EyesOffset.x, character.EyesOffset.y, -0.01f);
            _eyesT.localPosition = _eyesBase;
            _eyesT.localRotation = Quaternion.Euler(0f, 0f, character.EyesTilt);
            _eyesT.localScale = new Vector3(character.EyesScale, character.EyesScale, 1f);

            _eyes.SetEyes(character.EyeSetOverride != null ? character.EyeSetOverride : m_DefaultEyes);
            m_Eyes.sprite = _eyes.Current;
            m_Eyes.enabled = character.ShowEyes;
        }

#region Reactions

        /// <summary>Lean and look along <paramref name="direction"/> with narrowed eyes, until <see cref="StopAim"/>.</summary>
        public void Aim(Vector2 direction)
        {
            _aiming = true;
            _aim = direction;
            RefreshLook();
        }

        public void StopAim()
        {
            _aiming = false;
            RefreshLook();
        }

        /// <summary>Focused eyes as the resting look (max streak). Pops when it begins.</summary>
        public void SetLockedIn(bool locked)
        {
            if (locked == _locked) return;
            _locked = locked;
            RefreshLook();
            if (locked) _stretch.Kick(m_PopStretch, m_Stiffness);
        }

        /// <summary>Kick back from a shot fired along <paramref name="direction"/>, with a quick hard blink.</summary>
        public void Shoot(Vector2 direction)
        {
            Push(-direction * m_RecoilDistance);
            _tilt.Kick(direction.x * m_RecoilTilt, m_Stiffness);
            _stretch.Kick(-m_RecoilSquash, m_Stiffness);
            _eyes.Shoot();
            ShowEyes();
        }

        /// <summary>Head shake away from the hit, eyes screwed shut. They stay shut while <paramref name="knockedOut"/>.</summary>
        public void Hurt(Vector2 away, bool knockedOut)
        {
            Push(away * m_HurtDistance);
            float side = Mathf.Abs(away.x) > 0.1f ? -Mathf.Sign(away.x) : (Random.value < 0.5f ? -1f : 1f);
            _tilt.Kick(side * m_HurtTilt, m_Stiffness);
            _eyes.StayHurt = knockedOut;
            _eyes.Hurt();
            ShowEyes();
        }

        /// <summary>Lets the eyes open again after a knock-out.</summary>
        public void Recover() => _eyes.StayHurt = false;

        /// <summary>Small jolt, e.g. bouncing off the pool's edge.</summary>
        public void Bump(Vector2 direction) => Push(direction * m_BumpDistance);

#endregion

        private void RefreshLook()
        {
            _eyes.Focused = _aiming || _locked;
            _eyes.HoldBlinks = _aiming;
        }

        // Reactions land on the same frame even if the hit-stop is about to freeze time.
        private void ShowEyes() => m_Eyes.sprite = _eyes.Current;

        private void Push(Vector2 distance)
        {
            _x.Kick(distance.x, m_Stiffness);
            _y.Kick(distance.y, m_Stiffness);
        }

        private void TickMotion(float dt)
        {
            _time += dt;
            TickGlance(dt);

            // Fixed small steps: a stiff spring overshoots into nonsense on a long frame.
            int steps = Mathf.Max(1, Mathf.CeilToInt(dt / MaxSpringStep));
            for (int i = 0; i < steps; i++)
                StepSprings(dt / steps);

            float breath = Mathf.Sin(_time * m_BreathsPerSecond * Mathf.PI * 2f);
            float sway = Mathf.Sin(_time * m_BreathsPerSecond * Mathf.PI * 0.9f) * m_SwayAngle;
            float stretch = Mathf.Clamp(_stretch.Value + breath * m_BreathStretch, -0.4f, 0.4f);

            _headT.localPosition = _basePosition + new Vector3(_x.Value, _y.Value + breath * m_BreathHeight, 0f);
            _headT.localRotation = Quaternion.Euler(0f, 0f, _tilt.Value + sway);
            _headT.localScale = new Vector3(_baseScale.x * (1f - stretch), _baseScale.y * (1f + stretch), _baseScale.z);

            // Look is in world units; the eyes live in the head's scaled space.
            float unit = 1f / Mathf.Max(0.0001f, Mathf.Abs(_baseScale.x));
            var look = new Vector2(_lookX.Value * unit, _lookY.Value * unit);
            _eyesT.localPosition = _eyesBase + (Vector3)look;

            Pose = new HeadPose
            {
                Offset = new Vector2(_x.Value, _y.Value + breath * m_BreathHeight) * unit,
                Tilt = _tilt.Value + sway,
                Stretch = stretch,
                Look = look,
            };
        }

        private void StepSprings(float dt)
        {
            Vector2 lean = _aiming ? _aim * m_AimLean : Vector2.zero;
            Vector2 look = _aiming ? _aim * m_AimLook : _glance;
            _x.Step(lean.x, m_Stiffness, m_Damping, dt);
            _y.Step(lean.y, m_Stiffness, m_Damping, dt);
            _tilt.Step(_aiming ? -_aim.x * m_AimTilt : 0f, m_Stiffness, m_Damping, dt);
            _stretch.Step(0f, m_Stiffness, m_Damping, dt);
            // More damping: eyes dart, they don't wobble.
            _lookX.Step(look.x, m_Stiffness, m_Damping * 2.2f, dt);
            _lookY.Step(look.y, m_Stiffness, m_Damping * 2.2f, dt);
        }

        private void TickGlance(float dt)
        {
            _nextGlance -= dt;
            if (_nextGlance > 0f) return;

            _nextGlance = Random.Range(m_GlanceInterval.x, m_GlanceInterval.y);
            // Look back to the middle between glances.
            _glance = _glance == Vector2.zero
                ? new Vector2(Random.value < 0.5f ? -1f : 1f, Random.Range(-0.4f, 0.4f)) * m_GlanceDistance
                : Vector2.zero;
        }
    }
}
