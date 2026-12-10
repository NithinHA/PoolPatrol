using System.Collections.Generic;
using Abilities;
using Enemy;
using Enemy.Death;
using Player;
using Pooling;
using PTL.Framework.Services;
using UnityEngine;
using Utils;

namespace Weapon
{
    /// <summary>
    /// Two fire modes off one magazine:
    /// <list type="bullet">
    /// <item><b>Tap: cannonball.</b> Lobs to the tapped point, blinking in the air. It kills an enemy only
    ///   if it lands right on it; otherwise it splashes and sinks. There's no explosion. A tap outside the
    ///   range is ignored and spends no ammo.</item>
    /// <item><b>Hold: charged grenade.</b> While held, the blast radius grows from
    ///   <see cref="MinExplosionRadius"/> to <see cref="ExplosionRadius"/> over the charge time. The aim
    ///   preview's ring shows it, and the drop marker pops when it's full. On release the grenade lobs
    ///   (clamped to the range), blinks and explodes with whatever radius it had charged.</item>
    /// </list>
    /// <b>Combo bonus: chain reaction.</b> From Mid combo, each landing pops 2/3/4 bomblets around it.
    /// A cannonball pops more cannonballs. A grenade pops grenades with
    /// <see cref="ChainBlastFraction"/> of its own (charged) radius. Every kill in the chain belongs to
    /// the shot. Combo and streak are settled once the whole chain is done (see <see cref="GrenadeVolley"/>).
    ///
    /// Run upgrades: range and magazine/reload go through <see cref="WeaponBase"/>. Max blast radius
    /// (<see cref="StatId.ExplosionRadius"/>) and bomblet fraction (<see cref="StatId.ChainBlastFraction"/>)
    /// come in through <see cref="IRunModifiableWeapon"/>.
    /// </summary>
    public class WeaponGrenadeLauncher : WeaponBase, IComboWeapon, IRunModifiableWeapon
    {
        [System.Serializable]
        private struct ChainCounts
        {
            [Min(0)] public int Low;
            [Min(0)] public int Mid;
            [Min(0)] public int High;
            [Min(0)] public int Max;

            public int For(PlayerCombo.ComboLevel level) => level switch
            {
                PlayerCombo.ComboLevel.Mid  => Mid,
                PlayerCombo.ComboLevel.High => High,
                PlayerCombo.ComboLevel.Max  => Max,
                _                           => Low,
            };
        }

        [Header("Grenade Launcher")]
        [Tooltip("One prefab serves cannonballs, grenades and bomblets. Each shot passes its own profile.")]
        [SerializeField] private Grenade m_GrenadePrefab;
        [SerializeField] private ParticleSystem m_MuzzleFlash;
        [Tooltip("Grenades created when the launcher first activates. One Max-combo volley is 1 + 4.")]
        [Min(0)] [SerializeField] private int m_GrenadePrewarm = 5;
        [Tooltip("Most idle grenades kept for reuse. Extras are destroyed when they finish, which caps memory.")]
        [Min(1)] [SerializeField] private int m_GrenadePoolMax = 10;

        [Header("Tap: cannonball")]
        [SerializeField] private GrenadeProfile m_Cannonball = new()
        {
            Arc = new GrenadeArc { ApexHeightPerUnit = 0.3f, ApexHeightClamp = new Vector2(0.9f, 2.6f), MinFlightTime = 0.25f, ScreenLift = 0.55f, ScalePerHeight = 0.3f },
            VisualScale = 0.9f,
            Landing = GrenadeLanding.Sink,
            BlinkInFlight = true,
            DetonateOnDirectHit = true,
            DirectHitRadius = 0.55f,
        };
        [Tooltip("Bomblets popped by a cannonball at Mid+ combo. These are cannonballs too.")]
        [SerializeField] private GrenadeProfile m_CannonChainBall = new()
        {
            Arc = new GrenadeArc { ApexHeightPerUnit = 0.6f, ApexHeightClamp = new Vector2(0.9f, 1.6f), MinFlightTime = 0.4f, ScreenLift = 0.55f, ScalePerHeight = 0.3f },
            VisualScale = 0.65f,
            Landing = GrenadeLanding.Sink,
            BlinkInFlight = true,
            DetonateOnDirectHit = true,
            DirectHitRadius = 0.45f,
        };
        [Tooltip("Pooled splash when a cannonball misses and sinks.")]
        [SerializeField] private PoolableItemType m_SplashVfx = PoolableItemType.BulletMissedParticles;
        [Tooltip("Pooled burst when a cannonball hits.")]
        [SerializeField] private PoolableItemType m_ImpactHitVfx = PoolableItemType.BulletHitParticles;

        [Header("Hold: charged grenade")]
        [Tooltip("Blast radius at the very start of a hold.")]
        [Min(0.05f)] [SerializeField] private float m_MinExplosionRadius = 0.5f;
        [Tooltip("Fully charged blast radius, before run upgrades (\"Bigger Boom\" scales this).")]
        [Min(0.1f)] [SerializeField] private float m_ExplosionRadius = 2.2f;
        [Tooltip("Seconds of holding to charge from min to full radius. Counted from when the aim preview appears.")]
        [Min(0f)] [SerializeField] private float m_ChargeTime = 2f;
        [Tooltip("Charge progress (x, 0..1 of the charge time) → radius blend (y, 0 = min, 1 = full).")]
        [SerializeField] private AnimationCurve m_ChargeCurve = AnimationCurve.Linear(0f, 0f, 1f, 1f);
        [SerializeField] private GrenadeProfile m_MainGrenade = new()
        {
            Arc = new GrenadeArc { ApexHeightPerUnit = 0.4f, ApexHeightClamp = new Vector2(1.2f, 3.2f), MinFlightTime = 0.3f, ScreenLift = 0.55f, ScalePerHeight = 0.3f },
            VisualScale = 1f,
            Landing = GrenadeLanding.Explode,
            DetonateOnDirectHit = true,
            DirectHitRadius = 0.45f,
            DirectHitDelay = 0.06f,
            FuseDuration = 0.5f,
            FuseBlinks = 2,
        };
        [SerializeField] private GrenadeProfile m_ChainGrenade = new()
        {
            Arc = new GrenadeArc { ApexHeightPerUnit = 0.6f, ApexHeightClamp = new Vector2(0.9f, 1.6f), MinFlightTime = 0.4f, ScreenLift = 0.55f, ScalePerHeight = 0.3f },
            VisualScale = 0.7f,
            Landing = GrenadeLanding.Explode,
            DetonateOnDirectHit = false,
            DirectHitRadius = 0.35f,
            DirectHitDelay = 0.06f,
            FuseDuration = 0.6f,
            FuseBlinks = 2,
        };

        [Header("Chain reaction (combo bonus)")]
        [Tooltip("Bomblets popped by each landing at each combo level.")]
        [SerializeField] private ChainCounts m_ChainCount = new() { Low = 0, Mid = 2, High = 3, Max = 4 };
        [Tooltip("Grenade bomblet blast radius as a fraction of the parent's charged radius, before upgrades.")]
        [Range(0f, 1f)] [SerializeField] private float m_ChainBlastFraction = 0.3f;
        [Tooltip("Upper limit for the fraction after \"Bigger Chain\" upgrades.")]
        [Range(0f, 1f)] [SerializeField] private float m_ChainBlastFractionCap = 0.6f;
        [Tooltip("Bomblet blasts never shrink below this radius, so a barely-charged shot still chains visibly.")]
        [Min(0f)] [SerializeField] private float m_MinChainBlastRadius = 0.3f;
        [Tooltip("Min / max distance bomblets scatter from the parent landing.")]
        [SerializeField] private Vector2 m_ChainScatterDistance = new(1.6f, 3f);
        [Tooltip("0 = bomblets spread at perfectly even angles; 1 = each can drift a full slot either way.")]
        [Range(0f, 1f)] [SerializeField] private float m_ChainAngleJitter = 0.35f;
        [Tooltip("Ground speed of the bomblet pop. Short hops usually hit the profile's minimum flight time.")]
        [Min(0.1f)] [SerializeField] private float m_ChainPopSpeed = 6f;
        [Tooltip("How many generations can pop more bomblets. 1 = only the launched shot chains.")]
        [Min(0)] [SerializeField] private int m_ChainDepth = 1;
        [Tooltip("Keep bomblets inside the camera view (with this margin) so no landing is wasted off-screen.")]
        [SerializeField] private bool m_KeepChainOnScreen = true;
        [Min(0f)] [SerializeField] private float m_ScreenMargin = 0.6f;

        [Header("Combo credit")]
        [Tooltip("Off: a shot whose chain kills anything adds one to the streak, like a shotgun blast.\n" +
                 "On: every enemy the chain kills adds one to the streak.")]
        [SerializeField] private bool m_ComboCreditPerKill;

        [Header("Blast targets")]
        [Tooltip("Layers a landing checks. Enemies, plus the player for enemy-fired grenades.")]
        [SerializeField] private LayerMask m_HitMask = (1 << 8) | (1 << 3);

        [Header("Explosion FX")]
        [SerializeField] private bool m_SpawnExplosionVfx = true;
        [SerializeField] private PoolableItemType m_ExplosionVfx = PoolableItemType.BulletComboExplosion;
        [Tooltip("VFX scale per unit of blast radius (the pooled combo explosion is authored for scale = radius).")]
        [Min(0f)] [SerializeField] private float m_VfxScalePerRadius = 1f;
        [SerializeField] private Color m_ExplosionColor = new(1f, 0.55f, 0.15f, 1f);
        [SerializeField] private Color m_ChainExplosionColor = new(1f, 0.8f, 0.25f, 1f);

        [Header("Camera shake")]
        [SerializeField] private ShakeIntensity m_ShakeBase = ShakeIntensity.Light;
        [Tooltip("Shake amplitude for a full-radius blast that kills nothing. Smaller charges shake proportionally less.")]
        [Min(0f)] [SerializeField] private float m_ShakeAmplitude = 1.5f;
        [Tooltip("Extra amplitude per enemy killed by the blast.")]
        [Min(0f)] [SerializeField] private float m_ShakeAmplitudePerKill = 0.5f;
        [Tooltip("Bomblet shakes are scaled by this, so the chain rumbles without drowning the main blast.")]
        [Range(0f, 1f)] [SerializeField] private float m_ChainShakeMultiplier = 0.6f;
        [Tooltip("Shake when a cannonball hits an enemy (0 = none).")]
        [Min(0f)] [SerializeField] private float m_CannonHitShake = 0.6f;

        private PlayerCombo.ComboLevel _comboLevel = PlayerCombo.ComboLevel.Low;
        private IRunModifierService _modifiers;

        private readonly Stack<Grenade> _grenadePool = new();
        private readonly List<Collider2D> _hits = new();
        private System.Action<Grenade> _releaseGrenade;
        private Vector3 _grenadeBaseScale = Vector3.one;
        private bool _poolReady;

        /// <summary>Fully charged blast radius, including run upgrades.</summary>
        public float ExplosionRadius => _modifiers != null
            ? _modifiers.GetFloat(StatId.ExplosionRadius, m_ExplosionRadius)
            : m_ExplosionRadius;

        /// <summary>Blast radius at the start of a hold (never above the full radius).</summary>
        public float MinExplosionRadius => Mathf.Min(m_MinExplosionRadius, ExplosionRadius);

        /// <summary>Bomblet radius as a fraction of the parent blast, including "Bigger Chain" upgrades.</summary>
        public float ChainBlastFraction
        {
            get
            {
                float fraction = _modifiers != null
                    ? _modifiers.GetFloat(StatId.ChainBlastFraction, m_ChainBlastFraction)
                    : m_ChainBlastFraction;
                return Mathf.Clamp(fraction, 0f, Mathf.Max(m_ChainBlastFraction, m_ChainBlastFractionCap));
            }
        }

        /// <summary>Arc of the charged grenade. The aim preview draws this same arc.</summary>
        public GrenadeArc MainArc => m_MainGrenade.Arc;

        public bool ComboCreditPerKill => m_ComboCreditPerKill;

        /// <summary>Charge progress 0..1 after holding for <paramref name="holdDuration"/> seconds.</summary>
        public float ChargeFraction(float holdDuration)
        {
            return m_ChargeTime <= 0f ? 1f : Mathf.Clamp01(holdDuration / m_ChargeTime);
        }

        /// <summary>Blast radius a grenade released after <paramref name="holdDuration"/> seconds would have.</summary>
        public float ChargedRadius(float holdDuration)
        {
            float blend = Mathf.Clamp01(m_ChargeCurve.Evaluate(ChargeFraction(holdDuration)));
            return Mathf.Lerp(MinExplosionRadius, ExplosionRadius, blend);
        }

        /// <summary>Centre of the throw range: the holder, or the fire point if unheld.</summary>
        private Vector2 RangeOrigin => _weaponController != null
            ? (Vector2)_weaponController.transform.position
            : (Vector2)FirePoint.position;

        protected override void Awake()
        {
            base.Awake();
            EnsureGrenadePool();
        }

        private void EnsureGrenadePool()
        {
            if (_poolReady || m_GrenadePrefab == null)
                return;
            _poolReady = true;
            _releaseGrenade = ReleaseGrenade;
            _grenadeBaseScale = m_GrenadePrefab.transform.localScale;

            int count = Mathf.Min(m_GrenadePrewarm, m_GrenadePoolMax);
            for (int i = 0; i < count; i++)
            {
                Grenade grenade = Instantiate(m_GrenadePrefab);
                grenade.gameObject.SetActive(false);
                _grenadePool.Push(grenade);
            }
        }

        private Grenade GetGrenade(Vector2 position)
        {
            EnsureGrenadePool();
            while (_grenadePool.Count > 0)
            {
                Grenade pooled = _grenadePool.Pop();
                if (pooled == null)
                    continue;   // destroyed with its scene
                pooled.transform.SetPositionAndRotation(position, Quaternion.identity);
                pooled.gameObject.SetActive(true);
                return pooled;
            }
            return Instantiate(m_GrenadePrefab, position, Quaternion.identity);
        }

        private void ReleaseGrenade(Grenade grenade)
        {
            // The launcher can be gone (scene unloaded) while a grenade was still finishing.
            if (this == null || _grenadePool.Count >= m_GrenadePoolMax)
            {
                Destroy(grenade.gameObject);
                return;
            }
            grenade.gameObject.SetActive(false);
            _grenadePool.Push(grenade);
        }

#region Aiming

        public override bool IsOutOfRange(in AimContext aim)
        {
            return (aim.Pointer - aim.Origin).sqrMagnitude > BulletRange * BulletRange;
        }

        public override Vector2 ResolveAimPoint(in AimContext aim)
        {
            return aim.Origin + Vector2.ClampMagnitude(aim.Pointer - aim.Origin, BulletRange);
        }

#endregion

#region Firing

        public override WeaponAttack FireWeapon(in AimContext aim, BulletSource source)
        {
            if (!aim.IsHold)
            {
                // Tap: an out-of-range miss-tap is ignored and spends no ammo.
                if (IsOutOfRange(aim) || !Magazine.TryConsumeBullet())
                    return null;
                return Launch(ResolveAimPoint(aim), 0f, m_Cannonball, source);
            }

            // Hold: out of range is clamped to the edge; the blast is whatever was charged.
            if (!Magazine.TryConsumeBullet())
                return null;
            return Launch(ResolveAimPoint(aim), ChargedRadius(aim.HoldDuration), m_MainGrenade, source);
        }

        /// <summary>
        /// Direction-only fire (enemy AI, legacy callers): a fully charged grenade to full range.
        /// </summary>
        public override WeaponAttack FireWeapon(Vector2 direction, BulletSource source)
        {
            if (!Magazine.TryConsumeBullet())
                return null;

            Vector2 dir = direction.sqrMagnitude > 0.000001f ? direction.normalized : Vector2.right;
            return Launch(RangeOrigin + dir * BulletRange, ExplosionRadius, m_MainGrenade, source);
        }

        private WeaponAttack Launch(Vector2 target, float radius, GrenadeProfile profile, BulletSource source)
        {
            WeaponAttack attack = new WeaponAttack();
            GrenadeVolley volley = new GrenadeVolley(this, attack, source, _comboLevel);

            SpawnGrenade(volley, FirePoint.position, target, BulletSpeed, radius, 0, profile, BulletSizeMultiplier);

            if (m_MuzzleFlash != null)
                m_MuzzleFlash.Play();

            return attack;
        }

        private void SpawnGrenade(GrenadeVolley volley, Vector2 from, Vector2 to, float speed, float radius,
                                  int generation, GrenadeProfile profile, float sizeMultiplier = 1f)
        {
            if (m_GrenadePrefab == null)
            {
                Debug.LogError("[WeaponGrenadeLauncher] No grenade prefab assigned.", this);
                return;
            }

            Grenade grenade = GetGrenade(from);
            grenade.transform.localScale = _grenadeBaseScale * sizeMultiplier;

            volley.Track(grenade);
            grenade.Launch(from, to, speed, radius, generation, profile, volley.DetonateHandler, _releaseGrenade);
        }

#endregion

#region Landing (called by GrenadeVolley)

        /// <summary>
        /// Applies one landing: an area blast for grenades, a direct hit or splash for cannonballs.
        /// Returns how many enemies it killed. Kills are tagged with <paramref name="attack"/> (player
        /// shots only), so they're scored as part of the shot.
        /// </summary>
        public int ResolveLanding(GrenadeVolley volley, Grenade grenade, WeaponAttack attack)
        {
            return grenade.Landing == GrenadeLanding.Sink
                ? Impact(volley, grenade, attack)
                : Explode(volley, grenade, attack);
        }

        private int Impact(GrenadeVolley volley, Grenade ball, WeaponAttack attack)
        {
            Vector2 center = ball.Position;
            int kills = KillInRadius(volley, center, ball.ImpactRadius, attack, spawnHitVfx: true);

            if (kills == 0)
            {
                SpawnPooled(m_SplashVfx, center);
            }
            else if (m_CannonHitShake > 0f)
            {
                CameraShaker.Instance?.Shake(m_ShakeBase, m_CannonHitShake * (ball.Generation > 0 ? m_ChainShakeMultiplier : 1f));
            }

            return kills;
        }

        private int Explode(GrenadeVolley volley, Grenade grenade, WeaponAttack attack)
        {
            Vector2 center = grenade.Position;
            float radius = grenade.Radius;
            bool isChain = grenade.Generation > 0;

            SpawnExplosionVfx(center, radius, isChain ? m_ChainExplosionColor : m_ExplosionColor);

            int kills = KillInRadius(volley, center, radius, attack, spawnHitVfx: false);

            // A half-charged blast should feel smaller than a full one.
            float sizeFactor = ExplosionRadius > 0f ? Mathf.Clamp01(radius / ExplosionRadius) : 1f;
            float amplitude = (m_ShakeAmplitude * Mathf.Lerp(0.4f, 1f, sizeFactor) + kills * m_ShakeAmplitudePerKill)
                              * (isChain ? m_ChainShakeMultiplier : 1f);
            if (amplitude > 0f)
                CameraShaker.Instance?.Shake(m_ShakeBase, amplitude);

            return kills;
        }

        private int KillInRadius(GrenadeVolley volley, Vector2 center, float radius, WeaponAttack attack, bool spawnHitVfx)
        {
            if (radius <= 0f)
                return 0;

            int kills = 0;
            bool playerHit = false;

            OverlapQuery.Circle(center, radius, m_HitMask, _hits);
            foreach (Collider2D col in _hits)
            {
                if (col.CompareTag(Constants.GameConstants.TAG_Enemy))
                {
                    if (!col.TryGetComponent(out EnemyController enemy) || enemy.IsDead)
                        continue;

                    Vector2 away = (Vector2)col.transform.position - center;
                    if (away.sqrMagnitude < 0.0001f)
                        away = Random.insideUnitCircle;

                    if (spawnHitVfx)
                        SpawnPooled(m_ImpactHitVfx, col.transform.position);

                    enemy.Die(new EnemyDeathParameters
                    {
                        CollidingObject = col.gameObject,
                        CollisionDirection = away.normalized,
                        // Only the player's shots earn score; enemy-fired grenades stay unattributed.
                        Attack = volley.Source == BulletSource.Player ? attack : null,
                    });
                    kills++;
                }
                else if (!playerHit && volley.Source == BulletSource.Enemy
                         && col.CompareTag(Constants.GameConstants.TAG_Player)
                         && col.TryGetComponent(out PlayerController player))
                {
                    player.PlayerHealth.TakeDamage();
                    playerHit = true;
                }
            }

            return kills;
        }

        /// <summary>
        /// Pops this landing's bomblets, if the volley's combo level calls for any and the shot is
        /// shallow enough in the chain. Cannonballs pop cannonballs; grenades pop smaller grenades.
        /// Each bomblet is tracked by the volley before it flies.
        /// </summary>
        public void SpawnChain(GrenadeVolley volley, Grenade parent)
        {
            if (parent.Generation >= m_ChainDepth)
                return;

            int count = m_ChainCount.For(volley.ComboLevel);
            if (count <= 0)
                return;

            bool cannon = parent.Landing == GrenadeLanding.Sink;
            GrenadeProfile profile = cannon ? m_CannonChainBall : m_ChainGrenade;
            float radius = cannon ? 0f : Mathf.Max(m_MinChainBlastRadius, parent.Radius * ChainBlastFraction);

            float slot = 360f / count;
            float baseAngle = Random.Range(0f, 360f);
            float minDist = Mathf.Min(m_ChainScatterDistance.x, m_ChainScatterDistance.y);
            float maxDist = Mathf.Max(m_ChainScatterDistance.x, m_ChainScatterDistance.y);

            for (int i = 0; i < count; i++)
            {
                float angle = (baseAngle + i * slot + Random.Range(-0.5f, 0.5f) * slot * m_ChainAngleJitter) * Mathf.Deg2Rad;
                Vector2 offset = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * Random.Range(minDist, maxDist);
                Vector2 target = parent.Position + offset;
                if (m_KeepChainOnScreen)
                    target = ClampToCamera(target);

                SpawnGrenade(volley, parent.Position, target, m_ChainPopSpeed, radius, parent.Generation + 1, profile);
            }
        }

        private void SpawnExplosionVfx(Vector2 center, float radius, Color color)
        {
            if (!m_SpawnExplosionVfx || ObjectPoolManager.Instance == null)
                return;

            if (ObjectPoolManager.Instance.SpawnItem(m_ExplosionVfx, center, Quaternion.identity) is PoolableParticles vfx)
            {
                vfx.transform.localScale = Vector3.one * (radius * m_VfxScalePerRadius);
                if (vfx.Particles != null)
                {
                    ParticleSystem.MainModule main = vfx.Particles.main;
                    main.startColor = color;
                }
            }
        }

        /// <summary>
        /// Spawns shared pooled FX as authored. Don't rescale them: pooled items keep their transform,
        /// so a change would leak into the handgun/shotgun effects that share the pool.
        /// </summary>
        private static void SpawnPooled(PoolableItemType type, Vector2 position)
        {
            if (ObjectPoolManager.Instance != null)
                ObjectPoolManager.Instance.SpawnItem(type, position, Quaternion.identity);
        }

        private Vector2 ClampToCamera(Vector2 point)
        {
            Camera cam = Camera.main;
            if (cam == null || !cam.orthographic)
                return point;

            Vector2 camPos = cam.transform.position;
            float halfH = Mathf.Max(0f, cam.orthographicSize - m_ScreenMargin);
            float halfW = Mathf.Max(0f, cam.orthographicSize * cam.aspect - m_ScreenMargin);
            point.x = Mathf.Clamp(point.x, camPos.x - halfW, camPos.x + halfW);
            point.y = Mathf.Clamp(point.y, camPos.y - halfH, camPos.y + halfH);
            return point;
        }

#endregion

#region IComboWeapon / IRunModifiableWeapon

        public void OnComboLevelChanged(PlayerCombo.ComboLevel newLevel)
        {
            _comboLevel = newLevel;
        }

        /// <summary>
        /// The chain reaction is decided at launch from the combo level, not per hit. The volley's
        /// own landings already do the damage, VFX and shake, so a hit adds nothing here.
        /// </summary>
        public void PerformComboHitEffect(Vector2 hitPosition, PlayerCombo.ComboLevel currentLevel, WeaponAttack attack) { }

        public void ApplyRunModifiers(IRunModifierService modifiers)
        {
            // Radius and chain fraction read through the service on demand, always from the inspector
            // baselines, so upgrades can't compound and live inspector tweaks still apply.
            _modifiers = modifiers;
        }

#endregion
    }
}
