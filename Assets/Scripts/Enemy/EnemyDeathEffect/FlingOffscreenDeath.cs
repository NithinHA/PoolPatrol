using System;
using DG.Tweening;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Enemy.Death
{
    /// <summary>
    /// The shot knocks the enemy clean out of the pool: it is tossed up out of the water (its
    /// shadow stays behind on the surface), spins and tumbles through its frames, and sails off
    /// in a random spread around the hit direction until it is off-screen. For junk that isn't
    /// "killed" so much as cleared away (cans, bottles, coconuts), so pair it with no death
    /// particles.
    /// </summary>
    public class FlingOffscreenDeath : EnemyDeathSequence
    {
        [Tooltip("Visual that spins, swells and rises. The root carries the flight.")]
        [SerializeField] private Transform m_Visual;
        [Tooltip("Optional: its shadow and waterline ring fade as it leaves the water.")]
        [SerializeField] private WaterContactFX m_WaterContact;
        [Tooltip("Optional: its look's frames are played as a tumble during the flight.")]
        [SerializeField] private RandomSpriteVariant m_Tumble;
        [SerializeField] private float m_TumbleFps = 14f;
        [Tooltip("Hidden the moment it is hit (hazard effects left on the water).")]
        [SerializeField] private GameObject[] m_HideOnDeath = Array.Empty<GameObject>();

        [Header("Flight")]
        [Tooltip("Distance travelled. Make it long enough to clear the screen from anywhere in the pool.")]
        [SerializeField] private float m_Distance = 24f;
        [Min(0.05f)] [SerializeField] private float m_Duration = 1.3f;
        [SerializeField] private Ease m_FlightEase = Ease.OutSine;
        [Tooltip("Random spread around the hit direction, in degrees.")]
        [SerializeField] private float m_DirectionJitter = 35f;

        [Header("Toss")]
        [Tooltip("Spin speed range, in degrees per second. Its direction is random.")]
        [SerializeField] private Vector2 m_SpinSpeed = new(360f, 720f);
        [Tooltip("Scale at the top of the toss.")]
        [SerializeField] private float m_PeakScale = 1.45f;
        [Tooltip("How high it is tossed above the water (screen-space lift), in world units.")]
        [SerializeField] private float m_TossHeight = 0.7f;
        [Tooltip("Share of the flight spent rising to the top of the toss.")]
        [Range(0.1f, 1f)] [SerializeField] private float m_RisePortion = 0.35f;

        [Min(0)] [SerializeField] private int m_SplashRipples = 2;

        public override void Play(EnemyDeathParameters parameters, Action onComplete)
        {
            Transform visual = m_Visual != null ? m_Visual : transform;

            // Movement tweens (idle bob, facing) must not fight the flight.
            transform.DOKill();
            visual.DOKill();

            foreach (GameObject go in m_HideOnDeath)
                if (go != null)
                    go.SetActive(false);
            if (m_Tumble != null && m_Tumble.Effect != null)
                m_Tumble.Effect.SetActive(false);

            Vector2 direction = parameters.CollisionDirection;
            if (direction.sqrMagnitude < 0.0001f)
                direction = Random.insideUnitCircle;
            direction = Quaternion.Euler(0f, 0f, Random.Range(-m_DirectionJitter, m_DirectionJitter)) * direction.normalized;

            if (m_SplashRipples > 0)
                Controller.WaterRippleParticleEmitter?.EmitParticles(m_SplashRipples);
            if (m_WaterContact != null)
                DOVirtual.Float(1f, 0f, m_Duration * 0.3f, m_WaterContact.SetPresence).SetLink(gameObject);

            float spinSign = Random.value < 0.5f ? -1f : 1f;
            float spin = Random.Range(m_SpinSpeed.x, m_SpinSpeed.y) * m_Duration * spinSign;
            Vector3 baseScale = visual.localScale;
            Vector3 basePos = visual.localPosition;
            Vector3 target = transform.position + (Vector3)(direction * m_Distance);
            float rise = m_Duration * m_RisePortion;

            Sequence sequence = DOTween.Sequence()
                .Append(transform.DOMove(target, m_Duration).SetEase(m_FlightEase))
                .Join(visual.DOLocalRotate(new Vector3(0f, 0f, visual.localEulerAngles.z + spin), m_Duration, RotateMode.FastBeyond360)
                    .SetEase(Ease.OutSine))
                .Join(visual.DOScale(baseScale * m_PeakScale, rise).SetEase(Ease.OutQuad))
                .Join(visual.DOLocalMoveY(basePos.y + m_TossHeight, rise).SetEase(Ease.OutQuad))
                .Insert(rise, visual.DOScale(baseScale * Mathf.Lerp(1f, m_PeakScale, 0.6f), m_Duration - rise).SetEase(Ease.InQuad))
                .Insert(rise, visual.DOLocalMoveY(basePos.y + m_TossHeight * 0.3f, m_Duration - rise).SetEase(Ease.InQuad));

            Sprite[] frames = m_Tumble != null ? m_Tumble.Frames : null;
            if (frames != null && frames.Length > 1 && m_TumbleFps > 0f)
            {
                SpriteRenderer renderer = m_Tumble.Renderer;
                int start = m_Tumble.FrameIndex;
                int step = spinSign > 0f ? 1 : -1;
                int frameCount = Mathf.CeilToInt(m_Duration * m_TumbleFps);
                sequence.Join(DOVirtual.Int(0, frameCount, m_Duration, i =>
                {
                    int index = ((start + i * step) % frames.Length + frames.Length) % frames.Length;
                    if (renderer != null && frames[index] != null)
                        renderer.sprite = frames[index];
                }).SetEase(Ease.Linear));
            }

            sequence
                .OnComplete(() => onComplete?.Invoke())
                .SetLink(gameObject);
        }
    }
}
