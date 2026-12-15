using Enemy.Movement;
using UnityEngine;

namespace Enemy.Death
{
    /// <summary>
    /// Swaps the enemy's whole 8-way look the moment it dies, keeping the way it faces: the
    /// treasure turtle's glass dome shatters and the bare-shelled turtle is what sinks away.
    /// Pair with <see cref="ThrowDeathParticlesOnDeath"/> for the shards.
    /// </summary>
    public class SwapDirectionalSpritesOnDeath : MonoBehaviour, IOnDeathEffect
    {
        [Tooltip("Whose facing sprites are swapped. Defaults to the movement on this enemy.")]
        [SerializeField] private EnemyMovement m_Movement;
        [Tooltip("The look after death. Only the sprites are used; the renderer stays the movement's.")]
        [SerializeField] private DirectionalSpriteSet m_Replacement = new();

        public void Execute(EnemyDeathParameters parameters)
        {
            EnemyMovement movement = m_Movement != null ? m_Movement : GetComponent<EnemyMovement>();
            if (movement == null || !movement.DirectionalSprites.IsAssigned)
                return;

            movement.DirectionalSprites.CopySpritesFrom(m_Replacement);
            movement.DirectionalSprites.Refresh();
        }
    }
}
