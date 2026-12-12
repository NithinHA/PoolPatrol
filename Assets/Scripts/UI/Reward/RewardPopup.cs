using System;
using System.Collections.Generic;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace UI.Reward
{
    /// <summary>
    /// The "SHOTGUN UNLOCKED!" / "ITEMS PURCHASED!" celebration screen. Lives on its own Screen Space
    /// Overlay canvas in a prefab that <see cref="PTL.Framework.Services.RewardService"/> instantiates
    /// once and keeps across scenes, so it draws over the menu and the in-game HUD alike without
    /// dirtying either canvas. While idle its canvas is disabled and the object inactive: no cost.
    ///
    /// One entry plays the big single layout (rays behind the item, title, subtitle); several play the
    /// row layout, each item with its own rays and name pill. Stays up until tapped, after a short
    /// minimum so a stray tap from the button that caused it doesn't skip it. Runs on unscaled time.
    /// </summary>
    public class RewardPopup : MonoBehaviour
    {
        [SerializeField] private Canvas m_Canvas;
        [SerializeField] private CanvasGroup m_Group;
        [Tooltip("Full-screen dim that also catches the tap to continue.")]
        [SerializeField] private Button m_Catcher;

        [Header("Single item")]
        [SerializeField] private RectTransform m_Single;
        [SerializeField] private RectTransform m_SingleRays;
        [SerializeField] private RectTransform m_SingleIconHolder;
        [SerializeField] private Image m_SingleIcon;
        [SerializeField] private TMP_Text m_SingleTitle;
        [SerializeField] private TMP_Text m_SingleSubtitle;

        [Header("Several items")]
        [SerializeField] private RectTransform m_Multi;
        [SerializeField] private RectTransform m_MultiTitleRect;
        [SerializeField] private TMP_Text m_MultiTitle;
        [SerializeField] private TMP_Text m_MultiSubtitle;
        [SerializeField] private RectTransform m_Row;
        [Tooltip("The row's first slot; cloned for further items.")]
        [SerializeField] private RewardPopupSlot m_SlotTemplate;
        [Tooltip("Centre-to-centre distance between slots. Keep it at least the rays' width so slots never overlap (they batch then).")]
        [SerializeField] private float m_SlotSpacing = 400f;
        [Tooltip("The row scales down to fit this width when there are many items.")]
        [SerializeField] private float m_RowMaxWidth = 1700f;

        [Header("Continue")]
        [SerializeField] private TMP_Text m_ContinueHint;
        [Tooltip("Unscaled seconds before a tap can dismiss the screen.")]
        [SerializeField] private float m_MinShowSeconds = 0.9f;

        private readonly List<RewardPopupSlot> _slots = new();
        private readonly List<Tween> _tweens = new();
        private Action _onDismissed;
        private bool _canDismiss;
        private bool _dismissing;
        private bool _playRequested;

        public bool IsPlaying => gameObject.activeSelf;

        private void Awake()
        {
            _slots.Add(m_SlotTemplate);
            m_Catcher.onClick.AddListener(OnTapped);
            // Play() activating a prefab saved inactive runs Awake mid-Play: don't hide that one.
            if (!_playRequested)
                HideImmediate();
        }

        private void OnDestroy() => KillTweens();

        /// <summary>Plays <paramref name="request"/>; <paramref name="onDismissed"/> runs once it has played out.</summary>
        public void Play(RewardRequest request, Action onDismissed)
        {
            _playRequested = true;
            KillTweens();
            _onDismissed = onDismissed;
            _canDismiss = false;
            _dismissing = false;

            gameObject.SetActive(true);
            m_Canvas.enabled = true;
            m_Group.alpha = 0f;
            m_Group.blocksRaycasts = true;     // also blocks the screen underneath during the delay
            SetAlpha(m_ContinueHint, 0f);

            float delay = Mathf.Max(0f, request.Delay);
            bool single = request.Entries.Count <= 1;
            m_Single.gameObject.SetActive(single);
            m_Multi.gameObject.SetActive(!single);

            Track(m_Group.DOFade(1f, 0.2f).SetDelay(delay));
            if (single)
                PlaySingle(request, delay);
            else
                PlayMulti(request, delay);

            Track(DOVirtual.DelayedCall(delay + m_MinShowSeconds, ShowContinueHint, ignoreTimeScale: true));
        }

        private void PlaySingle(RewardRequest request, float delay)
        {
            RewardEntry entry = request.Entries.Count > 0 ? request.Entries[0] : default;
            m_SingleTitle.text = request.Title;
            SetSubtitle(m_SingleSubtitle, request.Subtitle);

            bool hasIcon = entry.Icon != null;
            m_SingleIcon.gameObject.SetActive(hasIcon);
            m_SingleRays.gameObject.SetActive(hasIcon);
            if (hasIcon)
            {
                m_SingleIcon.sprite = entry.Icon;
                m_SingleIcon.preserveAspect = true;
            }

            m_Single.localScale = Vector3.one * 0.5f;
            m_SingleRays.localRotation = Quaternion.identity;
            m_SingleIconHolder.anchoredPosition = Vector2.zero;

            Track(m_Single.DOScale(1f, 0.45f).SetEase(Ease.OutBack).SetDelay(delay));
            Track(m_SingleRays.DORotate(new Vector3(0f, 0f, -360f), 14f, RotateMode.FastBeyond360)
                .SetLoops(-1).SetEase(Ease.Linear));
            Track(m_SingleIconHolder.DOAnchorPosY(12f, 1.2f).SetEase(Ease.InOutSine)
                .SetLoops(-1, LoopType.Yoyo).SetDelay(delay + 0.45f));
        }

        private void PlayMulti(RewardRequest request, float delay)
        {
            m_MultiTitle.text = request.Title;
            SetSubtitle(m_MultiSubtitle, request.Subtitle);

            int count = request.Entries.Count;
            while (_slots.Count < count)
                _slots.Add(Instantiate(m_SlotTemplate, m_Row));

            for (int i = 0; i < _slots.Count; i++)
            {
                bool used = i < count;
                _slots[i].gameObject.SetActive(used);
                if (!used) continue;

                _slots[i].Bind(request.Entries[i]);
                _slots[i].Rect.anchoredPosition = new Vector2((i - (count - 1) * 0.5f) * m_SlotSpacing, 0f);
                _slots[i].PlayIn(delay + 0.15f + 0.12f * i);
            }

            float width = count * m_SlotSpacing;
            m_Row.localScale = Vector3.one * (width > m_RowMaxWidth ? m_RowMaxWidth / width : 1f);

            m_MultiTitleRect.localScale = Vector3.one * 0.6f;
            Track(m_MultiTitleRect.DOScale(1f, 0.4f).SetEase(Ease.OutBack).SetDelay(delay));
            SetAlpha(m_MultiSubtitle, 0f);
            Track(m_MultiSubtitle.DOFade(1f, 0.3f).SetDelay(delay + 0.3f + 0.12f * count));
        }

        private void ShowContinueHint()
        {
            _canDismiss = true;
            if (m_ContinueHint == null) return;
            // Infinite loops aren't allowed inside a Sequence, so the pulse starts once the fade-in ends.
            Track(m_ContinueHint.DOFade(1f, 0.3f).OnComplete(() =>
                Track(m_ContinueHint.DOFade(0.45f, 0.7f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo))));
        }

        private void OnTapped()
        {
            if (!_canDismiss || _dismissing) return;
            _dismissing = true;

            KillTweens();
            RectTransform content = m_Single.gameObject.activeSelf ? m_Single : m_Multi;
            Track(content.DOScale(content.localScale.x * 1.1f, 0.25f).SetEase(Ease.InQuad));
            Track(m_Group.DOFade(0f, 0.25f).OnComplete(() =>
            {
                content.localScale = Vector3.one;
                Action done = _onDismissed;
                _onDismissed = null;
                HideImmediate();
                done?.Invoke();
            }));
        }

        /// <summary>Clears the screen at once without calling back (teardown).</summary>
        public void HideImmediate()
        {
            KillTweens();
            m_Group.blocksRaycasts = false;
            m_Canvas.enabled = false;
            gameObject.SetActive(false);
        }

        private static void SetSubtitle(TMP_Text text, string value)
        {
            text.text = value ?? string.Empty;
            text.gameObject.SetActive(!string.IsNullOrEmpty(value));
            SetAlpha(text, 1f);
        }

        private static void SetAlpha(Graphic graphic, float a)
        {
            if (graphic == null) return;
            Color c = graphic.color;
            c.a = a;
            graphic.color = c;
        }

        private void Track(Tween tween)
        {
            tween.SetUpdate(true);
            _tweens.Add(tween);
        }

        private void KillTweens()
        {
            foreach (Tween tween in _tweens)
                tween?.Kill();
            _tweens.Clear();
            foreach (RewardPopupSlot slot in _slots)
                if (slot != null) slot.Kill();
        }
    }
}
