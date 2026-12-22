using DG.Tweening;
using UnityEngine;

namespace Abilities.Goddess
{
    /// <summary>
    /// The "come and touch me" highlight around the Pool Goddess while she is waiting in the water:
    /// a soft pulsing halo, gold star glints (the same sparkle gems and hearts use, so it already
    /// reads as something good to collect) and slow rings spreading out across the water.
    ///
    /// Deliberately avoids anything an enemy uses as a warning (red, alert marks, strike rings).
    /// Runs on unscaled time (its particle systems too), so it finishes fading out behind the shop,
    /// which pauses the game. <see cref="PoolGoddess"/> drives it: shown once she has surfaced, made more urgent as her
    /// window runs out, popped when she is touched and hidden while she leaves.
    /// </summary>
    public class GoddessBeacon : MonoBehaviour
    {
        [Header("Halo")]
        [SerializeField] private SpriteRenderer m_Halo;
        [SerializeField] private float m_HaloAlpha = 0.55f;
        [Tooltip("Halo scale swings between these, relative to its authored scale.")]
        [SerializeField] private Vector2 m_HaloScaleRange = new(0.9f, 1.1f);
        [Tooltip("Halo breaths per second when calm / when her window is nearly over.")]
        [SerializeField] private Vector2 m_PulseRate = new(0.8f, 2.6f);

        [Header("Particles")]
        [Tooltip("Star glints twinkling around her.")]
        [SerializeField] private ParticleSystem m_Glints;
        [Tooltip("Rings spreading out across the water.")]
        [SerializeField] private ParticleSystem m_Rings;
        [Tooltip("Rings per second when calm / when her window is nearly over.")]
        [SerializeField] private Vector2 m_RingRate = new(1f, 2.2f);
        [Tooltip("One-shot sparkle burst when she is touched.")]
        [SerializeField] private ParticleSystem m_PopBurst;

        [Header("Fade")]
        [SerializeField] private float m_FadeDuration = 0.3f;

        private Vector3 _haloBaseScale;
        private float _presence;
        private float _urgency;
        private float _phase;
        private Tween _fade;

        private void Awake()
        {
            if (m_Halo != null)
                _haloBaseScale = m_Halo.transform.localScale;
            StopParticles(clear: true);
            ApplyHalo();
        }

        private void OnDestroy() => _fade?.Kill();

        private void Update()
        {
            if (_presence <= 0f)
                return;

            // Unscaled: the shop pauses the game right after a touch, and the fade-out must still finish.
            _phase += Time.unscaledDeltaTime * Mathf.Lerp(m_PulseRate.x, m_PulseRate.y, _urgency) * Mathf.PI * 2f;
            ApplyHalo();
        }

        /// <summary>Fades the highlight in and starts the glints and rings.</summary>
        public void Show()
        {
            SetUrgency(0f);
            FadeTo(1f);
            if (m_Glints != null) m_Glints.Play(true);
            if (m_Rings != null)
            {
                m_Rings.Play(true);
                m_Rings.Emit(1); // first ring right away, so she is announced the moment she is up
            }
        }

        /// <summary>Fades the highlight out; particles already in flight finish naturally.</summary>
        public void Hide()
        {
            FadeTo(0f);
            StopParticles(clear: false);
        }

        /// <summary>0 = calm, 1 = her window is about to close: faster pulse, more rings.</summary>
        public void SetUrgency(float urgency)
        {
            _urgency = Mathf.Clamp01(urgency);
            if (m_Rings != null)
            {
                ParticleSystem.EmissionModule emission = m_Rings.emission;
                emission.rateOverTime = Mathf.Lerp(m_RingRate.x, m_RingRate.y, _urgency);
            }
        }

        /// <summary>The touch response: a sparkle burst and one bright halo flash.</summary>
        public void Pop()
        {
            if (m_PopBurst != null)
                m_PopBurst.Play(true);

            _fade?.Kill();
            _presence = 1.6f;
            ApplyHalo();
        }

        private void FadeTo(float presence)
        {
            _fade?.Kill();
            _fade = DOTween.To(() => _presence, v => { _presence = v; ApplyHalo(); }, presence, m_FadeDuration)
                .SetEase(Ease.OutSine)
                .SetUpdate(true)
                .SetLink(gameObject);
        }

        private void ApplyHalo()
        {
            if (m_Halo == null)
                return;

            float wave = 0.5f + 0.5f * Mathf.Sin(_phase);
            float scale = Mathf.Lerp(m_HaloScaleRange.x, m_HaloScaleRange.y, wave);
            m_Halo.transform.localScale = _haloBaseScale * scale * Mathf.Max(_presence, 0.6f);

            Color color = m_Halo.color;
            color.a = m_HaloAlpha * Mathf.Lerp(0.7f, 1f, wave) * _presence;
            m_Halo.color = color;
            m_Halo.enabled = _presence > 0.001f;
        }

        private void StopParticles(bool clear)
        {
            var behaviour = clear
                ? ParticleSystemStopBehavior.StopEmittingAndClear
                : ParticleSystemStopBehavior.StopEmitting;
            if (m_Glints != null) m_Glints.Stop(true, behaviour);
            if (m_Rings != null) m_Rings.Stop(true, behaviour);
        }
    }
}
