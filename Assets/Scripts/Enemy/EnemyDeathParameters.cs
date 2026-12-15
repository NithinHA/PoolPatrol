using UnityEngine;
using Weapon;

namespace Enemy.Death
{
    public struct EnemyDeathParameters
    {
        public GameObject CollidingObject;
        public Vector2 CollisionDirection;

        /// <summary>
        /// The player shot this death is credited to, for scoring. Null for deaths no player shot
        /// caused (enemy friendly fire, environment).
        /// </summary>
        public WeaponAttack Attack;

        /// <summary>
        /// Credits a death no player shot caused to the player anyway, at the enemy's base score
        /// with no streak or multi-kill multiplier (e.g. a frog's tongue catching another enemy).
        /// Ignored when <see cref="Attack"/> is set, which already scores the kill.
        /// </summary>
        public bool CreditPlayer;
    }
}
