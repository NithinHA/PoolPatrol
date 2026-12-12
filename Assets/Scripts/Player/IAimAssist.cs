using UnityEngine;

namespace Player
{
    /// <summary>
    /// Bends a shot's release point, e.g. toward the nearest duck. Plugged into
    /// <see cref="PlayerController.AimAssist"/>; null means raw input.
    /// </summary>
    public interface IAimAssist
    {
        /// <param name="shooterPosition">Where the player is.</param>
        /// <param name="pointerWorld">Where the player released, in world space.</param>
        /// <returns>The world point the shot should actually go to.</returns>
        Vector2 Adjust(Vector2 shooterPosition, Vector2 pointerWorld);
    }
}
