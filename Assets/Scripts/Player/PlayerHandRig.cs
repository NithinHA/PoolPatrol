using UnityEngine;
using Weapon;

namespace Player
{
    /// <summary>
    /// The arm and fist that hold the player's weapon. Keeps the fist closed on the gun's handle and the
    /// arm joined to it, and gives both some weight: they trail a turning aim, kick on a shot, dip while
    /// reloading and pump as shells go in. Per-weapon tuning lives on <see cref="WeaponGrip"/>.
    ///
    /// Only pictures move. The holder and the fire point still snap to the aim, so shots are as
    /// immediate and as accurate as without it.
    ///
    /// Sits directly under the weapon holder. Its children are laid out in "aim space": +X is the way
    /// the gun points and +Y is the gun's top, whichever side the player is aiming at.
    /// </summary>
    public class PlayerHandRig : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private PlayerWeaponController m_Weapons;
        [Tooltip("Pivot at the shoulder, reaching along +X.")]
        [SerializeField] private SpriteRenderer m_Arm;
        [Tooltip("Pivot where the handle passes through the fist, barrel along +X.")]
        [SerializeField] private SpriteRenderer m_Fist;

        [Header("Arm")]
        [Tooltip("Shoulder position in aim space. Keep it under the head.")]
        [SerializeField] private Vector2 m_Shoulder = new(0.15f, -0.05f);
        [Tooltip("The arm stops this far short of the grip, tucked under the fist.")]
        [SerializeField] private float m_WristGap = 0.12f;
        [Tooltip("Arm length along its sprite when unstretched, world units.")]
        [Min(0.01f)] [SerializeField] private float m_ArmLength = 0.7f;

        [Header("Motion")]
        [Tooltip("Higher = snappier recoil and reload.")]
        [SerializeField] private float m_Stiffness = 340f;
        [Tooltip("Higher = settles sooner.")]
        [SerializeField] private float m_Damping = 17f;
        [Tooltip("Higher = the gun catches up with the aim sooner.")]
        [SerializeField] private float m_SwayStiffness = 900f;
        [SerializeField] private float m_SwayDamping = 42f;
        [Tooltip("The most the gun may trail behind the aim, degrees.")]
        [Range(0f, 90f)] [SerializeField] private float m_MaxSway = 35f;
        [Tooltip("Fist swell on a shot, as a fraction of its size.")]
        [Range(0f, 0.5f)] [SerializeField] private float m_FistPunch = 0.12f;
        [Tooltip("Gun twitch when the trigger clicks on empty, degrees.")]
        [SerializeField] private float m_DryFireTilt = 6f;

        private WeaponBase _weapon;
        private WeaponGrip _grip;
        private WeaponMagazine _magazine;

        private Spring _back, _tilt, _punch, _sway;
        private float _lastAngle;
        private bool _snapAim;

#region Unity callbacks

        private void Awake()
        {
            if (m_Weapons == null || m_Arm == null || m_Fist == null)
            {
                Debug.LogError("[PlayerHandRig] Weapons, Arm or Fist is not assigned.", this);
                enabled = false;
                return;
            }

            m_Weapons.OnShotFired += OnShotFired;
            _lastAngle = m_Weapons.transform.eulerAngles.z;
        }

        private void OnDestroy()
        {
            if (m_Weapons != null) m_Weapons.OnShotFired -= OnShotFired;
            Unbind();
        }

        // After the frame's input has turned the holder and fired.
        private void LateUpdate()
        {
            if (m_Weapons.ActiveWeapon != _weapon) Bind(m_Weapons.ActiveWeapon);
            if (_grip == null) return;

            TickMotion(Mathf.Min(Time.deltaTime, 0.05f));
            Pose();
        }

#endregion

#region Weapon

        private void Bind(WeaponBase weapon)
        {
            Unbind();
            _weapon = weapon;
            _grip = weapon != null ? weapon.GetComponent<WeaponGrip>() : null;

            bool held = _grip != null && _grip.Gfx != null;
            m_Arm.enabled = m_Fist.enabled = held;
            if (!held)
            {
                if (weapon != null) Debug.LogWarning($"[PlayerHandRig] {weapon.name} has no WeaponGrip; hiding the hand.", weapon);
                _grip = null;
                return;
            }

            _back.Reset(); _tilt.Reset(); _punch.Reset(); _sway.Reset();

            _magazine = weapon.Magazine;
            if (_magazine == null) return;
            _magazine.OnBulletReloaded += OnBulletReloaded;
            _magazine.OnDryFire += OnDryFire;
        }

        private void Unbind()
        {
            if (_magazine == null) return;
            _magazine.OnBulletReloaded -= OnBulletReloaded;
            _magazine.OnDryFire -= OnDryFire;
            _magazine = null;
        }

        private void OnShotFired(WeaponAttack attack, int streak)
        {
            _snapAim = true;
            if (_grip == null) return;
            _back.Kick(_grip.Kick, m_Stiffness);
            _tilt.Kick(_grip.KickTilt, m_Stiffness);
            _punch.Kick(m_FistPunch, m_Stiffness);
        }

        private void OnBulletReloaded(int ammo)
        {
            _back.Kick(_grip.Pump, m_Stiffness);
            _punch.Kick(m_FistPunch * 0.5f, m_Stiffness);
        }

        private void OnDryFire() => _tilt.Kick(m_DryFireTilt, m_Stiffness);

#endregion

        private void TickMotion(float dt)
        {
            // Stay behind by however far the holder has just turned, then catch up.
            float angle = m_Weapons.transform.eulerAngles.z;
            _sway.Value = Mathf.Clamp(_sway.Value - Mathf.DeltaAngle(_lastAngle, angle), -m_MaxSway, m_MaxSway);
            _lastAngle = angle;

            // The muzzle flash and bullet are already at the new aim, so a shot can't wait for it.
            if (_snapAim) _sway.Reset();
            _snapAim = false;

            if (dt <= 0f) return;

            bool lowered = _magazine != null && _magazine.IsReloading && !_magazine.CanFire;
            float dip = lowered ? -_grip.ReloadDip : 0f;
            float pull = lowered ? _grip.ReloadPull : 0f;

            int steps = Mathf.Max(1, Mathf.CeilToInt(dt / Spring.MaxStep));
            float step = dt / steps;
            for (int i = 0; i < steps; i++)
            {
                _back.Step(pull, m_Stiffness, m_Damping, step);
                _tilt.Step(dip, m_Stiffness, m_Damping, step);
                _punch.Step(0f, m_Stiffness, m_Damping, step);
                _sway.Step(0f, m_SwayStiffness, m_SwayDamping, step);
            }
        }

        private void Pose()
        {
            float side = _weapon.IsMirrored ? -1f : 1f;
            float tilt = _tilt.Value;
            float sway = _sway.Value;

            // Aim space → holder space: the barrel is the holder's -X, and the top flips with the side.
            transform.localPosition = Vector3.zero;
            transform.localRotation = Quaternion.Euler(0f, 0f, sway);
            transform.localScale = new Vector3(-1f, side, 1f);

            Vector3 weaponOffset = m_Weapons.transform.InverseTransformPoint(_weapon.transform.position);
            Vector2 grip = ToAim((Vector2)weaponOffset + _grip.GripPoint);
            Vector2 hand = grip + Vector2.left * _back.Value;

            PoseGun(weaponOffset, grip, hand, tilt, sway, side);
            PoseFist(hand, tilt);
            PoseArm(hand);
        }

        /// <summary>The gun turns about the handle, so it never slides through the fist.</summary>
        private void PoseGun(Vector3 weaponOffset, Vector2 grip, Vector2 hand, float tilt, float sway, float side)
        {
            Vector2 rest = ToAim((Vector2)weaponOffset + (Vector2)_grip.RestPosition);
            Vector2 aim = hand + (Vector2)(Quaternion.Euler(0f, 0f, tilt) * (rest - grip));
            Vector2 held = Quaternion.Euler(0f, 0f, sway) * new Vector2(-aim.x, aim.y * side);
            Vector3 scale = _grip.RestScale;

            Transform gfx = _grip.Gfx.transform;
            gfx.localPosition = new Vector3(held.x - weaponOffset.x, held.y - weaponOffset.y, _grip.RestPosition.z);
            gfx.localRotation = Quaternion.Euler(0f, 0f, sway + side * (_grip.RestAngle - tilt));
            gfx.localScale = new Vector3(scale.x, scale.y * side, scale.z);
        }

        private void PoseFist(Vector2 hand, float tilt)
        {
            float size = 1f + Mathf.Clamp(_punch.Value, -0.3f, 0.3f);
            Transform fist = m_Fist.transform;
            // A hair in front of the gun, which shares its sorting order.
            fist.localPosition = new Vector3(hand.x, hand.y, -0.01f);
            fist.localRotation = Quaternion.Euler(0f, 0f, tilt);
            fist.localScale = new Vector3(size, size, 1f);
        }

        /// <summary>Spans shoulder to wrist. A shorter reach fattens the arm, which also deepens its bend.</summary>
        private void PoseArm(Vector2 hand)
        {
            Vector2 reach = hand - m_Shoulder;
            float length = Mathf.Max(0.05f, reach.magnitude - m_WristGap);
            float stretch = length / m_ArmLength;

            Transform arm = m_Arm.transform;
            arm.localPosition = m_Shoulder;
            arm.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(reach.y, reach.x) * Mathf.Rad2Deg);
            arm.localScale = new Vector3(stretch, Mathf.Clamp(1f / Mathf.Sqrt(stretch), 0.85f, 1.3f), 1f);
        }

        private static Vector2 ToAim(Vector2 holder) => new(-holder.x, holder.y);
    }
}
