using System;
using DG.Tweening;
using UnityEngine;

namespace Enemy.Death
{
    /// <summary>
    /// Some parts vanish on the spot and what is left sinks out of sight: the frog is blown off its
    /// lily pad (death particles come from <see cref="ThrowDeathParticlesOnDeath"/>) and the pad
    /// sinks; the turtle's shell shatters and the bare turtle dives away. Optionally drifts along
    /// the hit direction while it sinks.
    /// </summary>
    public class SinkAwayDeath : EnemyDeathSequence
    {
        [Tooltip("Hidden the moment the enemy dies (the frog on the pad, the turtle's shell).")]
        [SerializeField] private GameObject[] m_HideOnDeath = Array.Empty<GameObject>();

        [Tooltip("What sinks away afterwards (the lily pad, the bare turtle).")]
        [SerializeField] private SubmergeVisual m_Sinker;

        [Min(0f)] [SerializeField] private float m_Delay = 0.25f;
        [Min(0.01f)] [SerializeField] private float m_SinkDuration = 0.9f;
        [Tooltip("Share of the sink spent at the 'underwater' look before fading out completely.")]
        [Range(0.05f, 1f)] [SerializeField] private float m_DivePortion = 0.4f;

        [Tooltip("How far it drifts along the hit direction while sinking. 0 = sinks in place.")]
        [SerializeField] private float m_DriftDistance = 0f;

        public override void Play(EnemyDeathParameters parameters, Action onComplete)
        {
            foreach (GameObject part in m_HideOnDeath)
                if (part != null)
                    part.SetActive(false);

            if (m_Sinker == null)
            {
                onComplete?.Invoke();
                return;
            }

            transform.DOKill();

            float diveTime = m_SinkDuration * m_DivePortion;
            Sequence sequence = DOTween.Sequence()
                .AppendInterval(m_Delay + m_SinkDuration)
                .InsertCallback(m_Delay, () =>
                {
                    m_Sinker.DiveTo(1f, diveTime, Ease.InSine);
                    m_Sinker.FadeTo(0f, m_SinkDuration, Ease.InQuad);
                    Controller.WaterRippleParticleEmitter?.EmitParticles(1);
                });

            Vector2 drift = parameters.CollisionDirection;
            if (m_DriftDistance > 0f && drift.sqrMagnitude > 0.0001f)
                sequence.Insert(m_Delay, transform.DOMove(transform.position + (Vector3)(drift.normalized * m_DriftDistance), m_SinkDuration)
                    .SetEase(Ease.OutSine));

            sequence
                .OnComplete(() => onComplete?.Invoke())
                .SetLink(gameObject);
        }
    }
}
