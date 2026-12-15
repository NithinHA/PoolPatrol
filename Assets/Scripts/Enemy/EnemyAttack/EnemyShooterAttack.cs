using UnityEngine;
using Movement;
using Weapon;

namespace Enemy.Attack
{
    /// <summary>
    /// Ranged enemy with a gun: swings the weapon toward the player while charging, fires through
    /// the shared weapon system and is knocked back by the recoil.
    /// </summary>
    [RequireComponent(typeof(ImpulseMover))]
    public class EnemyShooterAttack : EnemyTargetedAttack
    {
        [Header("Weapon")]
        [SerializeField] private EnemyWeaponController m_EnemyWeaponController;
        [SerializeField] private float m_WeaponRotationSpeed = 180;

        private ImpulseMover _mover;

        protected override void Awake()
        {
            base.Awake();
            _mover = GetComponent<ImpulseMover>();
        }

        protected override void TrackTarget()
        {
            base.TrackTarget();
            RotateWeaponTowardsTarget();
        }

        protected override void BeginStrike()
        {
            m_EnemyWeaponController.FireWeapon(AimDirection);
            _mover.ApplyImpulse(-AimDirection);
        }

        protected override bool TickStrike(float deltaTime) => true;

        private void RotateWeaponTowardsTarget()
        {
            // The weapon art points left, hence the 180°.
            float targetAngle = Vector2.SignedAngle(Vector2.right, AimDirection) + 180f;
            float currentAngle = m_EnemyWeaponController.transform.eulerAngles.z;
            float maxStep = m_WeaponRotationSpeed * Time.deltaTime;
            float newAngle = Mathf.MoveTowardsAngle(currentAngle, targetAngle, maxStep);
            m_EnemyWeaponController.transform.rotation = Quaternion.Euler(0, 0, newAngle);
        }
    }
}
