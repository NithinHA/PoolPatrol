using System;
using DG.Tweening;
using Enemy;
using UnityEngine;

namespace Abilities.Goddess
{
    /// <summary>
    /// The mid-run shop vendor in the world (doc §2, §5-§7). She surfaces near the centre of the
    /// arena, peeks out of the water for a fixed availability window, and opens the shop when the
    /// player touches her — no hold, no button, no multi-step interaction.
    ///
    /// She is a pure presentation + trigger component: she raises <see cref="OnTouched"/> and lets
    /// <see cref="GoddessEncounterDirector"/> decide what that means. She never damages, blocks or
    /// is damaged; enemies and projectiles pass straight through.
    ///
    /// Her look reuses the enemies' water presentation: <see cref="SubmergeVisual"/> for rising out
    /// of the deep and ducking back under, <see cref="WaterContactFX"/> for her shadow, waterline and
    /// bob, and the pool ripple emitter. <see cref="GoddessBeacon"/> is what marks her as friendly.
    /// </summary>
    [DisallowMultipleComponent]
    public class PoolGoddess : MonoBehaviour
    {
        public enum GoddessState { Hidden, Emerging, Available, Busy, Retreating }

        [Header("Presentation")]
        [SerializeField] private SubmergeVisual m_Submerge;
        [SerializeField] private GoddessBeacon m_Beacon;
        [Tooltip("Pool ripples when she breaks the surface, peeks or dives.")]
        [SerializeField] private RippleCausingParticleEmitter m_Ripples;
        [Tooltip("Visual-only transform punched on touch. Never the physics root.")]
        [SerializeField] private Transform m_PopTarget;

        [Header("Emerge / retreat")]
        [Tooltip("She first shows as a glimmer deep under the water, then rises.")]
        [Min(0f)] [SerializeField] private float m_GlimmerDuration = 0.5f;
        [Min(0.05f)] [SerializeField] private float m_RiseDuration = 0.55f;
        [Min(0.05f)] [SerializeField] private float m_RetreatDuration = 0.45f;
        [Min(0)] [SerializeField] private int m_SurfaceRipples = 3;

        [Header("Peeking")]
        [Tooltip("Seconds between little ducks under the surface.")]
        [SerializeField] private Vector2 m_PeekInterval = new(2.5f, 4.5f);
        [Range(0f, 1f)] [SerializeField] private float m_PeekDepth = 0.35f;
        [Min(0.05f)] [SerializeField] private float m_PeekDownDuration = 0.16f;
        [Min(0.05f)] [SerializeField] private float m_PeekUpDuration = 0.4f;

        [Header("Leaving soon")]
        [Tooltip("For this many seconds before her window ends the highlight hurries and she starts sinking.")]
        [Min(0f)] [SerializeField] private float m_UrgentSeconds = 3f;
        [Tooltip("How far she has sunk (0..1 depth) by the moment her window closes.")]
        [Range(0f, 1f)] [SerializeField] private float m_UrgentSink = 0.3f;

        [Header("Touch")]
        [Tooltip("The happy pop plays for this long before the shop opens.")]
        [Min(0f)] [SerializeField] private float m_TouchPopDuration = 0.25f;
        [SerializeField] private float m_TouchPopPunch = 0.25f;

        [Header("Interaction")]
        [Tooltip("Trigger collider used for the touch check. Defaults to the collider on this object.")]
        [SerializeField] private Collider2D m_TouchTrigger;

        /// <summary>Raised when the player has touched her (after the short pop).</summary>
        public event Action<PoolGoddess> OnTouched;

        /// <summary>
        /// Raised once she is fully gone, whether because the window expired or because the shop
        /// closed. The director uses this to despawn her and schedule the next visit.
        /// </summary>
        public event Action<PoolGoddess> OnRetreated;

        public GoddessState State { get; private set; } = GoddessState.Hidden;

        /// <summary>Seconds left in the availability window. 0 when she is not available.</summary>
        public float WindowRemaining { get; private set; }

        private Sequence _sequence;
        private float _nextPeek;
        private bool _peeking;
        private bool _urgent;

        private void Awake()
        {
            if (m_TouchTrigger == null)
                m_TouchTrigger = GetComponent<Collider2D>();
            if (m_TouchTrigger != null)
                m_TouchTrigger.isTrigger = true;

            SetInteractable(false);

            if (m_Submerge == null)
            {
                Debug.LogError($"[PoolGoddess] {name} has no SubmergeVisual assigned.", this);
                enabled = false;
                return;
            }

            m_Submerge.SetState(1f, 0f);
        }

        private void Update()
        {
            if (State != GoddessState.Available)
                return;

            // Scaled time on purpose: the window must not drain while the game is paused.
            WindowRemaining -= Time.deltaTime;
            if (WindowRemaining <= 0f)
            {
                WindowRemaining = 0f;
                Retreat();
                return;
            }

            if (WindowRemaining <= m_UrgentSeconds)
                UpdateUrgent();
            else if (!_peeking && Time.time >= _nextPeek)
                Peek();
        }

        private void OnDestroy()
        {
            _sequence?.Kill();
            if (m_PopTarget != null)
                m_PopTarget.DOKill();
        }

        /// <summary>
        /// Rises out of the water and stays touchable for <paramref name="windowSeconds"/>
        /// (doc §6 — 15s by default). The window only starts once she has surfaced, so a slow
        /// emerge never eats into the player's reaction time.
        /// </summary>
        public void Appear(float windowSeconds)
        {
            if (State != GoddessState.Hidden || m_Submerge == null)
                return;

            State = GoddessState.Emerging;
            WindowRemaining = Mathf.Max(0f, windowSeconds);

            _sequence?.Kill();
            _sequence = DOTween.Sequence()
                .AppendCallback(() => m_Submerge.FadeTo(1f, m_GlimmerDuration))
                .AppendInterval(m_GlimmerDuration)
                .AppendCallback(() => m_Submerge.DiveTo(0f, m_RiseDuration, Ease.OutBack))
                .AppendInterval(m_RiseDuration * 0.45f)
                .AppendCallback(() => EmitRipples(m_SurfaceRipples))
                .AppendInterval(m_RiseDuration * 0.55f)
                .OnComplete(() =>
                {
                    State = GoddessState.Available;
                    SetInteractable(true);
                    ScheduleNextPeek();
                    if (m_Beacon != null)
                        m_Beacon.Show();
                })
                .SetLink(gameObject);
        }

        /// <summary>Sinks back down and raises <see cref="OnRetreated"/> (doc §6, §21).</summary>
        public void Retreat()
        {
            if (State is GoddessState.Hidden or GoddessState.Retreating || m_Submerge == null)
                return;

            State = GoddessState.Retreating;
            WindowRemaining = 0f;
            SetInteractable(false);
            if (m_Beacon != null)
                m_Beacon.Hide();

            _sequence?.Kill();
            _sequence = DOTween.Sequence()
                .AppendCallback(() =>
                {
                    EmitRipples(m_SurfaceRipples);
                    m_Submerge.DiveTo(1f, m_RetreatDuration, Ease.InBack);
                    m_Submerge.FadeTo(0f, m_RetreatDuration, Ease.InQuad);
                })
                .AppendInterval(m_RetreatDuration)
                .OnComplete(() =>
                {
                    State = GoddessState.Hidden;
                    OnRetreated?.Invoke(this);
                })
                .SetLink(gameObject);
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (State != GoddessState.Available)
                return;
            if (!other.CompareTag(Constants.GameConstants.TAG_Player))
                return;

            // Busy straight away: the window stops draining and she can't be touched twice.
            State = GoddessState.Busy;
            SetInteractable(false);

            _sequence?.Kill();
            m_Submerge.DiveTo(0f, 0.1f);
            if (m_Beacon != null)
                m_Beacon.Pop();
            if (m_PopTarget != null)
            {
                m_PopTarget.DOKill(complete: true);
                m_PopTarget.DOPunchScale(Vector3.one * m_TouchPopPunch, m_TouchPopDuration, 6, 0.6f);
            }

            _sequence = DOTween.Sequence()
                .AppendInterval(m_TouchPopDuration)
                .OnComplete(() =>
                {
                    if (m_Beacon != null)
                        m_Beacon.Hide();
                    OnTouched?.Invoke(this);
                })
                .SetLink(gameObject);
        }

        /// <summary>A quick duck under the surface and back up, like she is peeking at the player.</summary>
        private void Peek()
        {
            _peeking = true;
            _sequence?.Kill();
            _sequence = DOTween.Sequence()
                .AppendCallback(() => m_Submerge.DiveTo(m_PeekDepth, m_PeekDownDuration, Ease.InSine))
                .AppendInterval(m_PeekDownDuration)
                .AppendCallback(() =>
                {
                    EmitRipples(1);
                    m_Submerge.DiveTo(0f, m_PeekUpDuration, Ease.OutBack);
                })
                .AppendInterval(m_PeekUpDuration)
                .OnComplete(() =>
                {
                    _peeking = false;
                    ScheduleNextPeek();
                })
                .SetLink(gameObject);
        }

        /// <summary>The last seconds of her window: the highlight hurries and she slowly sinks.</summary>
        private void UpdateUrgent()
        {
            float urgency = m_UrgentSeconds > 0f ? 1f - WindowRemaining / m_UrgentSeconds : 1f;
            if (m_Beacon != null)
                m_Beacon.SetUrgency(urgency);

            if (_peeking)
                return; // let a peek in progress finish, then sink from where it lands

            if (!_urgent)
            {
                _urgent = true;
                _sequence?.Kill();
            }

            m_Submerge.SetState(urgency * m_UrgentSink, 1f);
        }

        private void ScheduleNextPeek() => _nextPeek = Time.time + UnityEngine.Random.Range(m_PeekInterval.x, m_PeekInterval.y);

        private void EmitRipples(int count)
        {
            if (m_Ripples != null && count > 0)
                m_Ripples.EmitParticles(count);
        }

        private void SetInteractable(bool value)
        {
            if (m_TouchTrigger != null)
                m_TouchTrigger.enabled = value;
        }
    }
}
