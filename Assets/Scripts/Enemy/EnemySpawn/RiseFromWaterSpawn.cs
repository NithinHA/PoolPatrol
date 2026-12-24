using System;
using DG.Tweening;
using UnityEngine;

namespace Enemy.Spawn
{
    /// <summary>
    /// The enemy floats up from under the water: it fades in deep down, then rises to the surface
    /// with a little overshoot and a splash. Used by floating trash and turtles.
    /// </summary>
    public class RiseFromWaterSpawn : EnemySpawnSequence
    {
        [SerializeField] private SubmergeVisual m_Visual;

        [Tooltip("Pause before it starts rising, e.g. to let the spawn burst play first.")]
        [Min(0f)] [SerializeField] private float m_StartDelay = 0f;
        [Min(0.01f)] [SerializeField] private float m_RiseDuration = 0.6f;
        [SerializeField] private Ease m_RiseEase = Ease.OutBack;

        [Tooltip("How visible it is when it starts, deep under the water (0 = not at all).")]
        [Range(0f, 1f)] [SerializeField] private float m_StartVisibility = 0f;
        [Tooltip("Share of the rise spent fading in.")]
        [Range(0.05f, 1f)] [SerializeField] private float m_FadeInPortion = 0.6f;

        [Tooltip("Share of the rise after which shots can hit it. It stays harmless to touch until fully up.")]
        [Range(0f, 1f)] [SerializeField] private float m_HittableFrom = 0.3f;

        [Tooltip("Ripples emitted as it breaks the surface.")]
        [Min(0)] [SerializeField] private int m_SplashRipples = 2;

        public override void Play(Action onSurfaced, Action onComplete)
        {
            if (m_Visual == null)
            {
                Debug.LogError($"[RiseFromWaterSpawn] {name} has no SubmergeVisual assigned.", this);
                onComplete?.Invoke();
                return;
            }

            m_Visual.SetState(1f, m_StartVisibility);

            Entrance = DOTween.Sequence();
            Entrance
                .AppendInterval(m_StartDelay + m_RiseDuration)
                .InsertCallback(m_StartDelay, () =>
                {
                    m_Visual.DiveTo(0f, m_RiseDuration, m_RiseEase);
                    m_Visual.FadeTo(1f, m_RiseDuration * m_FadeInPortion);
                })
                .InsertCallback(m_StartDelay + m_RiseDuration * m_HittableFrom, () => onSurfaced?.Invoke())
                .OnComplete(() =>
                {
                    if (m_SplashRipples > 0)
                        Controller.WaterRippleParticleEmitter?.EmitParticles(m_SplashRipples);
                    onComplete?.Invoke();
                })
                .SetLink(gameObject);
        }

        public override void Cancel()
        {
            base.Cancel();
            if (m_Visual != null)
                m_Visual.SetState(0f, 1f);
        }
    }
}
