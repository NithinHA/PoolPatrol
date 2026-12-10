using UnityEngine;

namespace Enemy.Death
{
    /// <summary>
    /// Root of the pooled enemy death burst. The confetti is thrown along the killing blow's
    /// direction and coloured like the enemy; the accent layers (flash, ring, sparkles, droplets)
    /// are child systems that play with it. Tinting only touches start colours, so every layer
    /// keeps sharing its material and batches.
    /// </summary>
    public class EnemyDeathFx : MonoBehaviour
    {
        [Tooltip("Directional burst. Its cone is aimed along the hit direction.")]
        [SerializeField] private ParticleSystem m_Confetti;
        [Tooltip("Confetti picks a random colour between the enemy colour and this much toward white.")]
        [Range(0f, 1f)] [SerializeField] private float m_ConfettiHighlight = 0.45f;
        [Tooltip("Accent layers tinted with the enemy colour. Their authored alpha is kept.")]
        [SerializeField] private ParticleSystem[] m_Tinted = System.Array.Empty<ParticleSystem>();

        private float[] _tintedAlpha;

        private void Awake()
        {
            _tintedAlpha = new float[m_Tinted.Length];
            for (int i = 0; i < m_Tinted.Length; i++)
                _tintedAlpha[i] = m_Tinted[i] != null ? m_Tinted[i].main.startColor.color.a : 1f;
        }

        public void Configure(Color color, Vector2 direction)
        {
            if (m_Confetti != null)
            {
                ParticleSystem.MainModule main = m_Confetti.main;
                main.startColor = new ParticleSystem.MinMaxGradient(color, Color.Lerp(color, Color.white, m_ConfettiHighlight));
                AimCone(m_Confetti, direction);
            }

            for (int i = 0; i < m_Tinted.Length; i++)
            {
                if (m_Tinted[i] == null)
                    continue;
                ParticleSystem.MainModule main = m_Tinted[i].main;
                Color c = color;
                c.a = _tintedAlpha[i];
                main.startColor = c;
            }
        }

        /// <summary>Points a cone shape along <paramref name="direction"/> (keeps its authored roll).</summary>
        public static void AimCone(ParticleSystem particles, Vector2 direction)
        {
            if (direction.sqrMagnitude < 0.000001f)
                return;
            Vector3 euler = Quaternion.LookRotation(direction).eulerAngles;
            ParticleSystem.ShapeModule shape = particles.shape;
            shape.rotation = new Vector3(euler.x, euler.y, shape.rotation.z);
        }
    }
}
