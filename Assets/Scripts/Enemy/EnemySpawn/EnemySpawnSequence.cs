using System;
using DG.Tweening;

namespace Enemy.Spawn
{
    /// <summary>
    /// How an enemy enters the pool (trash bobbing up, a lily pad surfacing and a frog leaping
    /// onto it). Optional: put at most one on an enemy prefab. While it plays the enemy does not
    /// move or attack and is harmless to touch. <see cref="EnemyController"/> starts it in Start, lets
    /// shots hit the enemy once <c>onSurfaced</c> is called (call it as soon as the enemy is visible
    /// enough to be a fair target), and makes it ready once <c>onComplete</c> is called.
    /// </summary>
    public abstract class EnemySpawnSequence : EnemyComponentBase
    {
        /// <summary>The running entrance, so <see cref="Cancel"/> can stop it.</summary>
        protected Sequence Entrance;

        public abstract void Play(Action onSurfaced, Action onComplete);

        /// <summary>
        /// Stops the entrance without completing it, because the enemy was killed mid-spawn.
        /// Overrides leave the visuals at their surfaced pose for the death sequence to take over.
        /// </summary>
        public virtual void Cancel() => Entrance?.Kill();
    }
}
