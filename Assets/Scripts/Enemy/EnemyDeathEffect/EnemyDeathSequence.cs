using System;
using UnityEngine;

namespace Enemy.Death
{
    /// <summary>
    /// How an enemy leaves the pool once dead (trash flung off-screen, a lily pad sinking). Optional:
    /// put at most one on an enemy prefab; without one the enemy vanishes on the spot. Everything a
    /// death means to the game (score, drops, director bookkeeping, <see cref="EnemyController.IsDead"/>)
    /// has already happened when this starts, and the body can no longer be hit or touched, so a
    /// sequence is purely visual. <see cref="EnemyController"/> destroys the enemy once
    /// <c>onComplete</c> is called, or after <see cref="MaxDuration"/> at the latest.
    /// Death effects (<see cref="IOnDeathEffect"/>) still run alongside: drops, particles.
    /// </summary>
    public abstract class EnemyDeathSequence : EnemyComponentBase
    {
        [Tooltip("Hard cap: the enemy is destroyed after this many seconds even if the sequence " +
                 "hasn't finished.")]
        [Min(0.1f)] [SerializeField] private float m_MaxDuration = 4f;

        public float MaxDuration => m_MaxDuration;

        public abstract void Play(EnemyDeathParameters parameters, Action onComplete);
    }
}
