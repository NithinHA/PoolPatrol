using UnityEngine;

namespace Weapon
{
    /// <summary>
    /// Everything a weapon or aim indicator may need to know about one aiming input. Built by the
    /// controller from the pointer, so direction-based weapons (handgun, shotgun) and point-targeted
    /// ones (grenade launcher) read the same input without the controller knowing which is which.
    /// </summary>
    public readonly struct AimContext
    {
        /// <summary>Centre of the weapon's range: the shooter's position.</summary>
        public readonly Vector2 Origin;

        /// <summary>Where projectiles leave the weapon.</summary>
        public readonly Vector2 FirePoint;

        /// <summary>World point under the player's finger.</summary>
        public readonly Vector2 Pointer;

        /// <summary>
        /// True when the press became a tap-and-hold aim (held past the hold threshold), false for a
        /// quick tap. Weapons may treat the two differently (grenade launcher: an out-of-range tap is
        /// ignored, an out-of-range hold fires at maximum range).
        /// </summary>
        public readonly bool IsHold;

        /// <summary>
        /// Seconds since the hold began (when the aim preview appeared). 0 for a tap. Lets weapons
        /// charge up while the player keeps aiming (grenade launcher blast radius).
        /// </summary>
        public readonly float HoldDuration;

        public AimContext(Vector2 origin, Vector2 firePoint, Vector2 pointer, bool isHold, float holdDuration = 0f)
        {
            Origin = origin;
            FirePoint = firePoint;
            Pointer = pointer;
            IsHold = isHold;
            HoldDuration = isHold ? Mathf.Max(0f, holdDuration) : 0f;
        }

        /// <summary>Unit vector from <see cref="Origin"/> toward <see cref="Pointer"/> (right if they coincide).</summary>
        public Vector2 Direction
        {
            get
            {
                Vector2 delta = Pointer - Origin;
                return delta.sqrMagnitude > 0.000001f ? delta.normalized : Vector2.right;
            }
        }

        /// <summary>Distance from <see cref="Origin"/> to <see cref="Pointer"/>.</summary>
        public float PointerDistance => Vector2.Distance(Origin, Pointer);
    }
}
