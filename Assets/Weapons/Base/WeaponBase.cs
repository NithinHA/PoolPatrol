using Abilities;
using PTL.Framework;
using PTL.Framework.Services;
using UnityEngine;
using UnityEngine.Serialization;

namespace Weapon
{
    public class WeaponBase : MonoBehaviour
    {
        [Tooltip("Identity used to filter weapon-specific abilities offered by the Pool Goddess.")]
        [SerializeField] private Abilities.WeaponKind m_Kind = Abilities.WeaponKind.Handgun;

        public Transform FirePoint;
        [SerializeField] protected Bullet m_BulletPrefab;

        [Header("Ammo / Reload / Cooldown")]
        [SerializeField] private WeaponAmmoSettings m_AmmoSettings = new WeaponAmmoSettings
        {
            MagazineSize         = 6,
            ReloadStyle          = ReloadStyle.MagazineAtOnce,
            ReloadTimePerBullet  = 2f,
            CooldownDuration     = 0f
        };

        protected WeaponControllerBase _weaponController;

        public float BulletSpeed = 10;
        public float BulletSizeMultiplier = 1;
        public float BulletColliderSizeMultiplier = 1f;     // makes the bullet collider large/small
        public float BulletRange = 20f;
        
        [Header("Run upgrades")]
        [Tooltip("Enemies a bullet passes through once the \"Piercing Shot\" ability is owned.")]
        [Min(0)] [SerializeField] private int m_PierceCountWhenUpgraded = 2;

        [Tooltip("Wall bounces a bullet gets once the \"Ricochet\" ability is owned.")]
        [Min(0)] [SerializeField] private int m_BounceCountWhenUpgraded = 2;

        [Header("UI")]
        [SerializeField] protected ProjectileIndicatorBase m_ProjectileIndicator;
        public ProjectileIndicatorBase ProjectileIndicator => m_ProjectileIndicator;

        [Tooltip("Keep the always-on range circle visible while the player holds to aim. Useful for " +
                 "point-targeted weapons whose aim is clamped to the range.")]
        [SerializeField] private bool m_ShowRangeWhileAiming;
        public bool ShowRangeWhileAiming => m_ShowRangeWhileAiming;

        /// <summary>
        /// Provides access to ammo count, reload progress, and cooldown progress.
        /// UI classes should poll this directly — no events, no allocations.
        /// </summary>
        public WeaponMagazine Magazine { get; private set; }

        /// <summary>Which weapon this is, for ability filtering.</summary>
        public Abilities.WeaponKind Kind => m_Kind;

        /// <summary>Inspector-authored ammo tuning, before any run upgrades are applied.</summary>
        public WeaponAmmoSettings BaseAmmoSettings => m_AmmoSettings;

        /// <summary>
        /// Rebuilds magazine tuning from upgraded values. Called by WeaponStatBinder whenever
        /// run modifiers change; do not call this from UI.
        /// </summary>
        public void ApplyAmmoSettings(WeaponAmmoSettings settings)
        {
            Magazine?.Reconfigure(settings);
        }

#region Unity callbacks

        protected virtual void Awake()
        {
            Magazine = new WeaponMagazine(m_AmmoSettings);
        }

        protected virtual void Update()
        {
            Magazine.Tick(Time.deltaTime);
        }

        private void OnValidate()
        {
            PlayerWeaponController playerWeaponController = _weaponController as PlayerWeaponController;
            if (playerWeaponController != null)
                playerWeaponController.UpdateRangeIndicator();
        }

#endregion

        /// <summary>
        /// True while the weapon is held the other way up, so that its top still faces up the screen
        /// when aiming right (weapons are drawn aiming left).
        /// </summary>
        public bool IsMirrored { get; private set; }

        /// <summary>
        /// Turns the weapon the other way up. The fire point swaps sides here so shots keep leaving the
        /// muzzle; the picture is flipped by whatever poses it (PlayerHandRig).
        /// </summary>
        public void SetMirrored(bool mirrored)
        {
            if (mirrored == IsMirrored) return;
            IsMirrored = mirrored;
            if (FirePoint == null) return;

            Vector3 position = FirePoint.localPosition;
            position.y = -position.y;
            FirePoint.localPosition = position;
        }

        public void Setup(WeaponControllerBase heldByController)
        {
            _weaponController = heldByController;
        }

        /// <summary>
        /// Attempts to fire the weapon.
        /// Returns null if the weapon cannot fire (cooldown, reloading, or reload interrupted).
        /// Subclasses should call base.FireWeapon first; if it returns null, they must also return null.
        /// </summary>
        public virtual WeaponAttack FireWeapon(Vector2 direction, BulletSource source)
        {
            if (!Magazine.TryConsumeBullet())
                return null;

            Bullet bullet = Instantiate(m_BulletPrefab, FirePoint.position, Quaternion.identity);
            bullet.SetupScale(BulletSizeMultiplier, BulletColliderSizeMultiplier);
            bullet.Configure(BuildBulletTraits(source));

            WeaponAttack attack = new WeaponAttack();
            bullet.Fire(direction, BulletSpeed, source, attack, BulletRange, _weaponController.transform.position);

            return attack;
        }

        /// <summary>
        /// Fires from a full aiming input. Direction-based weapons don't need more than the
        /// direction, so by default this forwards to <see cref="FireWeapon(Vector2, BulletSource)"/>.
        /// Point-targeted weapons override it. Same contract: null means the weapon did not fire.
        /// </summary>
        public virtual WeaponAttack FireWeapon(in AimContext aim, BulletSource source)
        {
            return FireWeapon(aim.Direction, source);
        }

        /// <summary>
        /// True when the pointer is somewhere this weapon can't target. The controller tints the
        /// crosshair to warn the player. Direction-based weapons can fire anywhere, so this is false.
        /// </summary>
        public virtual bool IsOutOfRange(in AimContext aim) => false;

        /// <summary>
        /// The world point this aim actually targets. The crosshair moves there when the shot fires.
        /// Point-targeted weapons clamp it to their range; others return the pointer unchanged.
        /// </summary>
        public virtual Vector2 ResolveAimPoint(in AimContext aim) => aim.Pointer;

        /// <summary>Extra enemies a player's bullet passes through right now, for the aim preview.</summary>
        public int PlayerPierceCount => BuildBulletTraits(BulletSource.Player).Pierces;

        /// <summary>
        /// Translates the run-modifier flag state into per-bullet behaviour. Only the player's
        /// shots are upgraded — enemy fire ignores the player's abilities.
        /// </summary>
        protected BulletTraits BuildBulletTraits(BulletSource source)
        {
            if (source != BulletSource.Player)
                return BulletTraits.Default;

            IRunModifierService modifiers = ServiceLocator.GetRunModifierService();
            if (modifiers == null)
                return BulletTraits.Default;

            int pierces = modifiers.GetFlag(StatId.PiercingShot) ? m_PierceCountWhenUpgraded : 0;
            int bounces = modifiers.GetFlag(StatId.BulletRebound) ? m_BounceCountWhenUpgraded : 0;
            return new BulletTraits(pierces, bounces);
        }
    }
}