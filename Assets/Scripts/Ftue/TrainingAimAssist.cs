using Enemy;
using Player;
using UnityEngine;
using Weapon;

namespace Ftue
{
    /// <summary>
    /// Beginner-friendly aim for the guided Training drills: a release near a duck (or roughly in
    /// its direction) is bent onto it, leading a moving duck by the shot's travel time. Ducks
    /// beyond the weapon's range are never snapped to, so the range lesson still teaches range,
    /// and a release far from any duck is left alone, so recoil movement stays exactly as tapped.
    /// </summary>
    public class TrainingAimAssist : IAimAssist
    {
        private const float MAX_ANGLE = 32f;
        private const float RANGE_SLACK = 1.05f;

        private readonly PlayerWeaponController _weapons;
        private readonly float _snapRadius;

        public TrainingAimAssist(PlayerWeaponController weapons, float snapRadius)
        {
            _weapons = weapons;
            _snapRadius = snapRadius;
        }

        public Vector2 Adjust(Vector2 shooterPosition, Vector2 pointerWorld)
        {
            WeaponBase weapon = _weapons != null ? _weapons.ActiveWeapon : null;
            float range = weapon != null ? weapon.BulletRange * RANGE_SLACK : float.MaxValue;
            Vector2 aimDir = pointerWorld - shooterPosition;

            EnemyController best = null;
            float bestScore = float.MaxValue;
            foreach (EnemyController enemy in Object.FindObjectsByType<EnemyController>(FindObjectsSortMode.None))
            {
                if (enemy == null || !enemy.IsTargetable)
                    continue;

                Vector2 position = enemy.transform.position;
                if (Vector2.Distance(position, shooterPosition) > range)
                    continue;

                float fromPointer = Vector2.Distance(position, pointerWorld);
                float angle = Vector2.Angle(aimDir, position - shooterPosition);
                if (fromPointer > _snapRadius && angle > MAX_ANGLE)
                    continue;

                // Prefer what the finger was closest to; break ties toward the aimed direction.
                float score = Mathf.Min(fromPointer, _snapRadius) + angle * 0.04f;
                if (score < bestScore)
                {
                    bestScore = score;
                    best = enemy;
                }
            }

            if (best == null)
                return pointerWorld;

            Vector2 target = best.transform.position;
            if (best.RigidBody != null && weapon != null && weapon.BulletSpeed > 0.01f)
            {
                float travel = Vector2.Distance(target, shooterPosition) / weapon.BulletSpeed;
                target += best.RigidBody.linearVelocity * travel;
            }
            return target;
        }
    }
}
