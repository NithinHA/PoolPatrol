using System;

namespace Enemy.Spawn
{
    /// <summary>
    /// How an enemy enters the pool (trash bobbing up, a lily pad surfacing and a frog leaping
    /// onto it). Optional: put at most one on an enemy prefab. While it plays the enemy does not
    /// move or attack and cannot be hit or touched; <see cref="EnemyController"/> starts it in
    /// Start and makes the enemy ready once <c>onComplete</c> is called.
    /// </summary>
    public abstract class EnemySpawnSequence : EnemyComponentBase
    {
        public abstract void Play(Action onComplete);
    }
}
