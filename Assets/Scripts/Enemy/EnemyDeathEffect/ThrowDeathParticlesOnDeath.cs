using Pooling;
using UnityEngine;

namespace Enemy.Death
{
    public class ThrowDeathParticlesOnDeath : MonoBehaviour, IOnDeathEffect
    {
        [Tooltip("Pooled death burst. Falls back to instantiating the prefab below if the scene has no such pool.")]
        [SerializeField] private PoolableItemType m_PoolType = PoolableItemType.EnemyDeathParticles;
        [SerializeField] private ParticleSystem m_DeathParticlesPrefab;
        [SerializeField] private Color m_DeathParticlesColor = Color.white;

        /// <summary>Splash colour; set at spawn by enemies that pick their look at random.</summary>
        public Color DeathParticlesColor
        {
            get => m_DeathParticlesColor;
            set => m_DeathParticlesColor = value;
        }

        public void Execute(EnemyDeathParameters parameters)
        {
            if (parameters.CollidingObject == null)
            {
                Debug.Log("Something went wrong in ThrowDeathParticlesOnDeath!");
                return;
            }

            ObjectPoolManager pools = ObjectPoolManager.Instance;
            if (pools != null && pools.HasPool(m_PoolType)
                && pools.SpawnItem(m_PoolType, transform.position, Quaternion.identity) is MonoBehaviour pooled)
            {
                Configure(pooled.gameObject, parameters.CollisionDirection);
                return;
            }

            if (m_DeathParticlesPrefab == null)
                return;
            ParticleSystem deathParticles = Instantiate(m_DeathParticlesPrefab, transform.position, Quaternion.identity);
            Configure(deathParticles.gameObject, parameters.CollisionDirection);
            deathParticles.Play();
        }

        private void Configure(GameObject fx, Vector2 direction)
        {
            if (fx.TryGetComponent(out EnemyDeathFx deathFx))
            {
                deathFx.Configure(m_DeathParticlesColor, direction);
                return;
            }

            if (!fx.TryGetComponent(out ParticleSystem particles))
                return;
            ParticleSystem.MainModule main = particles.main;
            main.startColor = m_DeathParticlesColor;
            EnemyDeathFx.AimCone(particles, direction);
        }
    }
}
