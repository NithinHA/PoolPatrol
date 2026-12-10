using System.Collections.Generic;
using Enemy.Movement;
using Enemy.Attack;
using Enemy.Death;
using Unity.Cinemachine;
using UnityEngine;
using Utils;

namespace Enemy
{
    public class EnemyController : MonoBehaviour
    {
        /// <summary>
        /// Raised whenever any enemy dies, before it is destroyed. The arena director subscribes
        /// to track alive count / threat budget and to pay down spawn debt.
        /// Static, so subscribers must unsubscribe in OnDestroy.
        /// </summary>
        public static event System.Action<EnemyController> OnAnyEnemyDied;

        /// <summary>Raised when any enemy is spawned and ready. Pairs with <see cref="OnAnyEnemyDied"/>.</summary>
        public static event System.Action<EnemyController> OnAnyEnemySpawned;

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

        private EnemyMovement _movement;
        private EnemyAttack _attack;
        private EnemyDeathEffectHandler _deathHandler;
        
        private CinemachineTargetGroup _targetGroup;
        [Space] [SerializeField] private float m_FrameRadius = .5f;

        private bool _isDead;

        /// <summary>
        /// True once <see cref="Die"/> has run. The GameObject is destroyed only at the end of the
        /// frame, so area attacks use this to skip enemies another blast has already killed.
        /// </summary>
        public bool IsDead => _isDead;

        void Awake()
        {
            _movement = GetComponent<EnemyMovement>();
            _attack = GetComponent<EnemyAttack>();
            _deathHandler = GetComponent<EnemyDeathEffectHandler>();
            RigidBody = GetComponent<Rigidbody2D>();

            _targetGroup = FindFirstObjectByType<CinemachineTargetGroup>();
            _targetGroup.AddMember(transform, 1, m_FrameRadius);
        }

        private void Start()
        {
            OnAnyEnemySpawned?.Invoke(this);
        }

        void Update()
        {
            _movement?.Tick();
            _attack?.Tick();
        }

        private void FixedUpdate()
        {
            _movement?.FixedTick();
        }

        public void Die(EnemyDeathParameters parameters)
        {
            // Destroy is deferred to end of frame, so the same enemy can be caught twice in one frame
            // (a piercing bullet plus its own combo shockwave). Die once: one kill, one drop, one score.
            if (_isDead)
                return;
            _isDead = true;

            parameters.Attack?.RegisterKill(this);

            // play enemy death SFX and VFX
            WaterRippleParticleEmitter.EmitParticles();     // TODO: Wouldn't do anything as the object would be destroyed this frame. Need to handle this elsewhere.
            _deathHandler?.TriggerDeathEffects(parameters);
            
            CameraShaker.Instance?.Shake(m_DeathShake);

            OnAnyEnemyDied?.Invoke(this);

            _targetGroup.RemoveMember(transform);
            Destroy(gameObject);
        }

        // void OnCollisionEnter2D(Collision2D col)
        // {
        //     if (col.gameObject.CompareTag(Constants.GameConstants.TAG_Bullet))
        //     {
        //         Bullet bullet = col.gameObject.GetComponent<Bullet>();
        //         if (bullet.BulletSource == BulletSource.Player || bullet.BulletSource == BulletSource.Environment)
        //             Die(col);
        //         bullet.DestroyBullet();
        //     }
        // }
    }
}