using System;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Enemy
{
    /// <summary>
    /// Gives one prefab many looks: on spawn it picks a random look from a list (can, bottle, bag,
    /// cup... or coconuts and driftwood for another arena) plus a random frame, tilt and mirror, so
    /// a single "floating trash" enemy never looks copy-pasted.
    /// <para>A look can carry several frames (a tumble cycle, played by
    /// <see cref="Death.FlingOffscreenDeath"/> as it is thrown away) and an effect object that is
    /// switched on only for that look (an oil slick under a can, flies around a bag).</para>
    /// </summary>
    public class RandomSpriteVariant : MonoBehaviour
    {
        [Serializable]
        public class Variant
        {
            [Tooltip("For display only.")]
            public string Name;
            [Tooltip("The look's frames. One is picked at random as its resting pose.")]
            public Sprite[] Frames = Array.Empty<Sprite>();
            [Tooltip("Optional: activated only when this look is picked (and inactive in the prefab).")]
            public GameObject Effect;
        }

        [SerializeField] private SpriteRenderer m_Renderer;
        [SerializeField] private Variant[] m_Variants = Array.Empty<Variant>();

        [Tooltip("Random roll of the renderer's transform, in degrees.")]
        [SerializeField] private Vector2 m_TiltRange = new(-25f, 25f);
        [SerializeField] private bool m_RandomFlipX = true;

        /// <summary>The picked look's frames (empty if none).</summary>
        public Sprite[] Frames { get; private set; } = Array.Empty<Sprite>();

        /// <summary>Index into <see cref="Frames"/> of the resting pose.</summary>
        public int FrameIndex { get; private set; }

        /// <summary>The picked look's effect object, or null.</summary>
        public GameObject Effect { get; private set; }

        public SpriteRenderer Renderer => m_Renderer;

        private void Awake()
        {
            if (m_Renderer == null)
            {
                Debug.LogError($"[RandomSpriteVariant] {name} has no renderer assigned.", this);
                return;
            }

            foreach (Variant v in m_Variants)
                if (v?.Effect != null)
                    v.Effect.SetActive(false);

            if (m_Variants.Length > 0)
            {
                Variant pick = m_Variants[Random.Range(0, m_Variants.Length)];
                if (pick != null)
                {
                    Frames = pick.Frames ?? Array.Empty<Sprite>();
                    Effect = pick.Effect;
                    if (Effect != null)
                        Effect.SetActive(true);
                }
            }

            if (Frames.Length > 0)
            {
                FrameIndex = Random.Range(0, Frames.Length);
                if (Frames[FrameIndex] != null)
                    m_Renderer.sprite = Frames[FrameIndex];
            }

            if (m_RandomFlipX)
                m_Renderer.flipX = Random.value < 0.5f;

            m_Renderer.transform.localRotation = Quaternion.Euler(0f, 0f, Random.Range(m_TiltRange.x, m_TiltRange.y));
        }
    }
}
