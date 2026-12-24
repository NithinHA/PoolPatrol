using System;
using DG.Tweening;
using UnityEngine;

namespace Enemy.Spawn
{
    /// <summary>
    /// A platform surfaces first, then the rider leaps out of the water onto it: a lily pad and its
    /// frog, or a rock and its crab. The rider needs two transforms: <see cref="m_RiderJumpRoot"/>
    /// carries the leap arc, and the <see cref="m_Rider"/> visual under it handles the
    /// underwater-to-surface look, so the two animations never fight over one transform.
    /// Shots can hit it from the moment the rider leaps.
    /// </summary>
    public class PlatformMountSpawn : EnemySpawnSequence
    {
        [Header("Platform")]
        [SerializeField] private SubmergeVisual m_Platform;
        [Min(0.01f)] [SerializeField] private float m_PlatformRiseDuration = 0.5f;
        [SerializeField] private Ease m_PlatformRiseEase = Ease.OutBack;

        [Header("Rider")]
        [SerializeField] private SubmergeVisual m_Rider;
        [Tooltip("Parent of the rider visual. Animated along the leap; rests at its authored position.")]
        [SerializeField] private Transform m_RiderJumpRoot;
        [Tooltip("Pause between the platform settling and the rider leaping on.")]
        [Min(0f)] [SerializeField] private float m_MountDelay = 0.15f;
        [Tooltip("Where the rider breaks the surface, relative to where it sits.")]
        [SerializeField] private Vector2 m_LaunchOffset = new(0.45f, -0.35f);
        [SerializeField] private float m_JumpPower = 0.6f;
        [Min(0.01f)] [SerializeField] private float m_JumpDuration = 0.35f;
        [Tooltip("Squash on landing, as a fraction of its scale.")]
        [SerializeField] private float m_LandingSquash = 0.15f;

        [Min(0)] [SerializeField] private int m_SplashRipples = 2;

        private Vector3 _seat;

        public override void Play(Action onSurfaced, Action onComplete)
        {
            if (m_Platform == null || m_Rider == null || m_RiderJumpRoot == null)
            {
                Debug.LogError($"[PlatformMountSpawn] {name} is missing its platform, rider or jump root.", this);
                onComplete?.Invoke();
                return;
            }

            Vector3 seat = m_RiderJumpRoot.localPosition;
            _seat = seat;
            Vector3 seatScale = m_RiderJumpRoot.localScale;

            m_Platform.SetState(1f, 0f);
            m_Rider.SetState(1f, 0f);
            m_RiderJumpRoot.localPosition = seat + (Vector3)m_LaunchOffset;

            float jumpStart = m_PlatformRiseDuration + m_MountDelay;
            Entrance = DOTween.Sequence();
            Entrance
                .AppendInterval(jumpStart + m_JumpDuration)
                .InsertCallback(0f, () =>
                {
                    m_Platform.DiveTo(0f, m_PlatformRiseDuration, m_PlatformRiseEase);
                    m_Platform.FadeTo(1f, m_PlatformRiseDuration * 0.6f);
                })
                .InsertCallback(m_PlatformRiseDuration, () =>
                    Controller.WaterRippleParticleEmitter?.EmitParticles(1))
                .InsertCallback(jumpStart, () =>
                {
                    onSurfaced?.Invoke();
                    // Out of the water fast, so it reads as a leap rather than a slow rise.
                    m_Rider.DiveTo(0f, m_JumpDuration * 0.4f, Ease.OutQuad);
                    m_Rider.FadeTo(1f, m_JumpDuration * 0.25f);
                    Controller.WaterRippleParticleEmitter?.EmitParticles(1);
                })
                .Insert(jumpStart, m_RiderJumpRoot.DOLocalJump(seat, m_JumpPower, 1, m_JumpDuration));

            Entrance
                .OnComplete(() =>
                {
                    m_RiderJumpRoot.localPosition = seat;
                    if (m_SplashRipples > 0)
                        Controller.WaterRippleParticleEmitter?.EmitParticles(m_SplashRipples);
                    if (m_LandingSquash > 0f)
                        m_RiderJumpRoot.DOPunchScale(new Vector3(m_LandingSquash, -m_LandingSquash, 0f), 0.25f, 6, 0.5f)
                            .OnComplete(() => m_RiderJumpRoot.localScale = seatScale)
                            .SetLink(gameObject);
                    onComplete?.Invoke();
                })
                .SetLink(gameObject);
        }

        public override void Cancel()
        {
            // Null means it never started (or is missing its parts), so there is no pose to restore.
            if (Entrance == null)
                return;
            base.Cancel();
            m_Platform.SetState(0f, 1f);
            m_Rider.SetState(0f, 1f);
            m_RiderJumpRoot.localPosition = _seat;
        }
    }
}
