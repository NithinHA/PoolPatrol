using System;
using System.Collections.Generic;
using Enemy.Movement;
using Enemy.Attack;
using Enemy.Death;
using Enemy.Spawn;
using Player;
using Unity.Cinemachine;
using UnityEngine;
using Utils;

namespace Enemy
{
    /// <summary>
    /// Root of every enemy. Wires the optional composable parts on the same object and drives
    /// their ticks:
    /// <list type="bullet">
    /// <item><see cref="EnemyMovement"/> - how it moves (one per enemy).</item>
    /// <item><see cref="EnemyAttack"/> - how it hurts the player (optional).</item>
    /// <item><see cref="EnemyDeathEffectHandler"/> + <see cref="IOnDeathEffect"/>s - what it leaves behind.</item>
    /// <item><see cref="EnemySpawnSequence"/> - how it enters the pool (optional; default: it is just there).</item>
    /// <item><see cref="EnemyDeathSequence"/> - how it leaves the pool (optional; default: it vanishes on the spot).</item>
    /// </list>
    /// A themed variant (coconut instead of a can, crab instead of a frog) is a prefab that picks
    /// different parts and art; the controller never needs to know which.
    /// </summary>
    public class EnemyController : MonoBehaviour
    {
        /// <summary>
        /// Raised whenever any enemy dies, before it is destroyed. The arena director subscribes
        /// to track alive count / threat budget and to pay down spawn debt.
        /// Static, so subscribers must unsubscribe in OnDestroy.
        /// </summary>
        public static event Action<EnemyController> OnAnyEnemyDied;

        /// <summary>Raised when any enemy is spawned and ready. Pairs with <see cref="OnAnyEnemyDied"/>.</summary>
        public static event Action<EnemyController> OnAnyEnemySpawned;

        /// <summary>Raised once this enemy's spawn sequence has finished and it starts behaving.</summary>
        public event Action OnReady;

        /// <summary>Raised the moment this enemy dies, before its death sequence (if any) plays.</summary>
        public event Action OnDied;

        public EnemyType EnemyType;

        [Tooltip("Intrinsic difficulty rating used by the spawn director: how much this enemy counts " +
                 "toward the on-screen threat budget, and how 'hard' it ranks when biasing spawn " +
                 "selection over a section's difficulty ramp. Idle ~1, chaser/shooter higher.")]
        [Min(0f)] public float ThreatCost = 1f;

        [Tooltip("Base score for killing this enemy, before the streak / multi-kill multiplier. " +
                 "Idle and droppers 10, random move 15, chaser 20, shooter 25.")]
        [Min(0)] public int ScoreValue = 10;

        public RippleCausingParticleEmitter WaterRippleParticleEmitter;
        public Rigidbody2D RigidBody { get; private set; }

        /// <summary>
        /// This enemy's movement component, for systems that need to influence it externally
        /// (e.g. the "Damage Revenge" ability's knockback). Exposed rather than touching
        /// <see cref="RigidBody"/> directly, since most movement types drive velocity every tick
        /// and would otherwise instantly overwrite an external push — <see cref="Movement.EnemyMovement.PushBack"/>
        /// is the one path every movement type respects.
        /// </summary>
        public EnemyMovement Movement => _movement;

        [Header("Effects")]
        [SerializeField] private ShakeIntensity m_DeathShake = ShakeIntensity.Light;

        [Header("Hit colliders")]
        [Tooltip("The colliders that make this enemy hittable and harmful to touch. They are switched " +
                 "off while it can't be targeted (still deep in its spawn, submerged, dying), and only " +
                 "shots reach them until it has fully spawned clear of the player. Leave empty to use " +
                 "every Collider2D on this object.")]
        [SerializeField] private Collider2D[] m_HitColliders;

        private EnemyMovement _movement;
        private EnemyAttack _attack;
        private EnemyDeathEffectHandler _deathHandler;
        private EnemySpawnSequence _spawnSequence;
        private EnemyDeathSequence _deathSequence;

        private CinemachineTargetGroup _targetGroup;
        [Space] [SerializeField] private float m_FrameRadius = .5f;

        private bool _isDead;
        private bool _isReady;
        private bool _isHittable = true;
        private bool _hasSurfaced;
        private bool _isContactArmed;

        /// <summary>Gap to the player needed before a freshly spawned enemy becomes harmful to touch.</summary>
        private const float CONTACT_CLEARANCE = 0.05f;

        private LayerMask[] _authoredExcludes;
        private readonly List<Collider2D> _playerColliders = new();

        /// <summary>
        /// True once <see cref="Die"/> has run. The GameObject is destroyed only at the end of the
        /// frame (or after its death sequence), so area attacks use this to skip enemies another
        /// blast has already killed.
        /// </summary>
        public bool IsDead => _isDead;

        /// <summary>True once the spawn sequence (if any) has finished and the enemy is behaving.</summary>
        public bool IsReady => _isReady;

        /// <summary>
        /// True while shots, blasts and aim assist can reach this enemy: it is alive, not hiding (see
        /// <see cref="SetHittable"/>), and visible enough in its spawn sequence. That can be before
        /// <see cref="IsReady"/>. Touching it only hurts later, once it is ready and clear of the player.
        /// </summary>
        public bool IsTargetable => _hasSurfaced && !_isDead && _isHittable;

        /// <summary>How this enemy died. Default until <see cref="Die"/> runs.</summary>
        public EnemyDeathParameters DeathParameters { get; private set; }

        void Awake()
        {
            _movement = GetComponent<EnemyMovement>();
            _attack = GetComponent<EnemyAttack>();
            _deathHandler = GetComponent<EnemyDeathEffectHandler>();
            _spawnSequence = GetComponent<EnemySpawnSequence>();
            _deathSequence = GetComponent<EnemyDeathSequence>();
            RigidBody = GetComponent<Rigidbody2D>();

            if (m_HitColliders == null || m_HitColliders.Length == 0)
                m_HitColliders = GetComponents<Collider2D>();

            _authoredExcludes = new LayerMask[m_HitColliders.Length];
            for (int i = 0; i < m_HitColliders.Length; i++)
                if (m_HitColliders[i] != null)
                    _authoredExcludes[i] = m_HitColliders[i].excludeLayers;

            _isReady = _hasSurfaced = _isContactArmed = _spawnSequence == null;
            RefreshContactLayers();
            RefreshHitColliders();

            _targetGroup = FindFirstObjectByType<CinemachineTargetGroup>();
            _targetGroup.AddMember(transform, 1, m_FrameRadius);
        }

        private void Start()
        {
            OnAnyEnemySpawned?.Invoke(this);

            if (_spawnSequence != null)
                _spawnSequence.Play(HandleSurfaced, HandleSpawnSequenceComplete);
        }

        void Update()
        {
            if (!_isReady || _isDead)
                return;

            _movement?.Tick();
            _attack?.Tick();
        }

        private void FixedUpdate()
        {
            if (!_isReady || _isDead)
                return;

            if (!_isContactArmed)
                TryArmContact();

            _movement?.FixedTick();
        }

        /// <summary>
        /// Lets a behaviour hide the enemy from everything that could hit or touch it (e.g. a turtle
        /// diving underwater) and bring it back. Its hit colliders follow.
        /// </summary>
        public void SetHittable(bool hittable)
        {
            if (_isHittable == hittable)
                return;
            _isHittable = hittable;
            RefreshHitColliders();
        }

        public void Die(EnemyDeathParameters parameters)
        {
            // Destroy is deferred to end of frame, so the same enemy can be caught twice in one frame
            // (a piercing bullet plus its own combo shockwave). Die once: one kill, one drop, one score.
            if (_isDead)
                return;
            _isDead = true;
            DeathParameters = parameters;
            // Shot while still rising: stop the entrance so it can't fight the death sequence.
            if (!_isReady && _spawnSequence != null)
                _spawnSequence.Cancel();
            RefreshHitColliders();

            parameters.Attack?.RegisterKill(this);

            // play enemy death SFX and VFX
            WaterRippleParticleEmitter.EmitParticles();     // TODO: Without a death sequence this does nothing, as the object is destroyed this frame.
            _deathHandler?.TriggerDeathEffects(parameters);

            CameraShaker.Instance?.Shake(m_DeathShake);

            OnDied?.Invoke();
            OnAnyEnemyDied?.Invoke(this);

            _targetGroup.RemoveMember(transform);

            if (_deathSequence == null)
            {
                Destroy(gameObject);
                return;
            }

            // The body lingers for its exit animation: freeze physics so nothing moves or pushes it,
            // and keep a hard deadline in case the sequence never reports back.
            if (RigidBody != null)
            {
                RigidBody.linearVelocity = Vector2.zero;
                RigidBody.angularVelocity = 0f;
                RigidBody.simulated = false;
            }
            Destroy(gameObject, _deathSequence.MaxDuration);
            _deathSequence.Play(parameters, () =>
            {
                if (this != null)
                    Destroy(gameObject);
            });
        }

        private void HandleSurfaced()
        {
            if (_isDead || _hasSurfaced)
                return;
            _hasSurfaced = true;
            RefreshHitColliders();
        }

        private void HandleSpawnSequenceComplete()
        {
            if (this == null || _isDead)
                return;
            _hasSurfaced = true;
            _isReady = true;
            RefreshContactLayers();
            RefreshHitColliders();
            OnReady?.Invoke();
        }

        /// <summary>
        /// Lets the enemy touch the player once they no longer overlap, so one that surfaces under the
        /// player doesn't hurt them the instant its spawn ends.
        /// </summary>
        private void TryArmContact()
        {
            // Disabled colliders (e.g. a diving turtle) can't be measured; check again once it is back.
            if (!IsTargetable || IsPlayerOverlapping())
                return;
            _isContactArmed = true;
            RefreshContactLayers();
        }

        private bool IsPlayerOverlapping()
        {
            PlayerController player = PlayerController.Local;
            if (player == null || !player.TryGetComponent(out Rigidbody2D body))
                return false;

            body.GetAttachedColliders(_playerColliders);
            foreach (Collider2D playerCollider in _playerColliders)
            {
                if (!playerCollider.enabled || playerCollider.isTrigger)
                    continue;
                foreach (Collider2D col in m_HitColliders)
                {
                    if (col == null || !col.enabled)
                        continue;
                    ColliderDistance2D gap = col.Distance(playerCollider);
                    if (gap.isValid && gap.distance < CONTACT_CLEARANCE)
                        return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Who the hit colliders can physically touch: only bullets while spawning, then everything but
        /// the player until contact is armed. Overlap queries (blasts, shotgun) ignore this.
        /// </summary>
        private void RefreshContactLayers()
        {
            int blocked = 0;
            if (!_isReady)
                blocked = ~LayerMask.GetMask("Bullet");
            else if (!_isContactArmed)
                blocked = LayerMask.GetMask("Player");

            for (int i = 0; i < m_HitColliders.Length; i++)
                if (m_HitColliders[i] != null)
                    m_HitColliders[i].excludeLayers = _authoredExcludes[i] | blocked;
        }

        private void RefreshHitColliders()
        {
            bool enabled = IsTargetable;
            foreach (Collider2D col in m_HitColliders)
                if (col != null)
                    col.enabled = enabled;
        }
    }
}
