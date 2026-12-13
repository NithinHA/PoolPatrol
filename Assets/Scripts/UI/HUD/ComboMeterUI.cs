using DG.Tweening;
using DG.Tweening.Core;
using Economy;
using Player;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace UI.HUD
{
    /// <summary>
    /// Slim combo meter under the arena progress bar: "COMBO [fill] HIGH". Hidden at Low and appears
    /// once the streak reaches Mid. The fill shows how far the streak is through its current level
    /// and refills in the next level's colour on level-up.
    ///
    /// At Max there is nothing left to fill, so the bar squeezes away and a compact "COMBO MAX!" badge
    /// floats in its place (bobbing, swaying, glowing, shedding sparkles, punching on each hit).
    ///
    /// A miss breaks the streak: from Mid the meter just drains, greys and fades. From High it flashes
    /// red, shakes hard, shatters into sparks and shows "BROKEN!"; from Max the badge does the same.
    ///
    /// Cost: it has its own nested Canvas, so its animation never rebuilds the rest of the HUD, and
    /// that Canvas is disabled while hidden (no draw calls). Visible, it draws about five batches.
    /// Sparks are a fixed set of Images made once in Awake, and no event path allocates.
    /// </summary>
    public class ComboMeterUI : MonoBehaviour
    {
        [Tooltip("Leave empty to auto-find the player in this scene.")]
        [SerializeField] private PlayerController m_PlayerController;
        [SerializeField] private ComboStyleSO m_Style;

        [Header("Parts")]
        [Tooltip("Nested Canvas on this object. Disabled while the meter is hidden.")]
        [SerializeField] private Canvas m_Canvas;
        [SerializeField] private CanvasGroup m_Group;
        [Tooltip("Everything that scales and shakes together.")]
        [SerializeField] private RectTransform m_Body;
        [Tooltip("The bar view (track, title, fill, level). Squeezed away at Max.")]
        [SerializeField] private CanvasGroup m_BarGroup;
        [SerializeField] private Image m_Track;
        [SerializeField] private RectMask2D m_FillMask;
        [Tooltip("Grayscale capsule, tinted with the level colour.")]
        [SerializeField] private Image m_Fill;
        [Tooltip("White overlay over the fill, flashed on hits.")]
        [SerializeField] private Image m_FillFlash;
        [SerializeField] private TMP_Text m_TitleLabel;
        [SerializeField] private TMP_Text m_LevelLabel;
        [Tooltip("Inactive template Image cloned into the spark pool. Its parent holds the sparks.")]
        [SerializeField] private Image m_SparkTemplate;
        [SerializeField] private int m_SparkCount = 14;

        [Header("Max badge")]
        [SerializeField] private RectTransform m_MaxBadge;
        [SerializeField] private CanvasGroup m_MaxBadgeGroup;
        [Tooltip("Capsule behind the badge text, tinted with the Max colour.")]
        [SerializeField] private Image m_MaxBackdrop;
        [Tooltip("Soft halo behind the backdrop; its alpha breathes.")]
        [SerializeField] private Image m_MaxGlow;
        [SerializeField] private TMP_Text m_MaxLabel;
        [SerializeField] private float m_MaxFloatHeight = 6f;
        [SerializeField] private float m_MaxFloatPeriod = 0.9f;
        [SerializeField] private float m_MaxPulseScale = 1.06f;
        [SerializeField] private float m_MaxPulsePeriod = 0.55f;
        [SerializeField] private float m_MaxSway = 3f;
        [SerializeField] private float m_MaxSwayPeriod = 1.3f;
        [SerializeField] private Vector2 m_MaxGlowAlpha = new(0.25f, 0.7f);
        [Tooltip("Seconds between idle sparkles while at Max.")]
        [SerializeField] private float m_MaxSparkleInterval = 0.3f;

        [Header("Hit")]
        [SerializeField] private float m_FillDuration = 0.18f;
        [SerializeField] private float m_HitPunch = 0.06f;
        [SerializeField] private float m_HitLabelPunch = 0.18f;

        [Header("Level up")]
        [Tooltip("Body punch per level (Low, Mid, High, Max).")]
        [SerializeField] private float[] m_LevelUpPunch = { 0f, 0.14f, 0.2f, 0.28f };
        [Tooltip("Sparks per level-up (Low, Mid, High, Max).")]
        [SerializeField] private int[] m_LevelUpSparks = { 0, 6, 9, 14 };
        [SerializeField] private float m_LevelUpDuration = 0.4f;

        [Header("Break, from Mid (mild)")]
        [SerializeField] private float m_MildShake = 7f;
        [SerializeField] private float m_MildDuration = 0.3f;
        [SerializeField] private Color m_MildColor = new(0.65f, 0.7f, 0.8f, 1f);

        [Header("Break, from High or Max (heavy)")]
        [SerializeField] private float m_HeavyShake = 22f;
        [SerializeField] private float m_HeavyShakeDuration = 0.45f;
        [SerializeField] private float m_HeavyPunch = 0.22f;
        [SerializeField] private float m_HeavyHold = 0.55f;
        [SerializeField] private float m_FadeDuration = 0.25f;
        [Tooltip("\"BROKEN!\" is longer than a level name; it settles at this scale to stay inside the meter.")]
        [SerializeField] private float m_BrokenLabelScale = 0.78f;

        private struct Spark
        {
            public RectTransform Rect;
            public Image Image;
        }

        private PlayerCombo _combo;
        private PlayerCombo.ComboLevel _shownLevel;
        private bool _visible;
        private bool _breaking;
        private bool _maxMode;
        private float _progress;

        private Spark[] _sparks;
        private int _nextSpark;
        private RectTransform _sparkRoot;

        private Vector2 _bodyBasePos;
        private Vector2 _badgeBasePos;
        private Color _trackBaseColor = Color.white;
        private Color _titleBaseColor = Color.white;

        private Tween _fadeTween;
        private Tween _fillTween;
        private Tween _bodyTween;
        private Tween _labelTween;
        private Tween _flashTween;
        private Tween _barTween;
        private Tween _badgeTween;
        private Sequence _breakSeq;
        private readonly Tween[] _maxLoops = new Tween[6];

        private DOGetter<float> _getProgress;
        private DOSetter<float> _setProgress;
        private TweenCallback _hideNow;
        private TweenCallback _startMaxLoop;
        private TweenCallback _maxSparkle;

        private void Awake()
        {
            if (m_Canvas == null)
                m_Canvas = GetComponent<Canvas>();
            if (m_Group == null)
                m_Group = GetComponent<CanvasGroup>();
            if (m_Body == null)
                m_Body = (RectTransform)transform;

            _bodyBasePos = m_Body.anchoredPosition;
            if (m_MaxBadge != null)
                _badgeBasePos = m_MaxBadge.anchoredPosition;
            if (m_Track != null)
                _trackBaseColor = m_Track.color;
            if (m_TitleLabel != null)
                _titleBaseColor = m_TitleLabel.color;

            _getProgress = () => _progress;
            _setProgress = ApplyProgress;
            _hideNow = HideNow;
            _startMaxLoop = StartMaxLoop;
            _maxSparkle = MaxSparkle;

            BuildSparks();
            HideNow();
        }

        private void Start()
        {
            if (m_PlayerController == null)
                m_PlayerController = FindInOwnScene<PlayerController>();

            _combo = m_PlayerController != null ? m_PlayerController.PlayerCombo : null;
            if (_combo == null)
            {
                Debug.LogWarning("[ComboMeterUI] No PlayerCombo found. The combo meter stays hidden.", this);
                return;
            }

            _combo.OnComboLevelChanged += OnComboLevelChanged;
            _combo.OnComboBroken += OnComboBroken;
        }

        private void OnDestroy()
        {
            if (_combo != null)
            {
                _combo.OnComboLevelChanged -= OnComboLevelChanged;
                _combo.OnComboBroken -= OnComboBroken;
            }
            KillAll();
        }

        /// <summary>On Retry the outgoing scene's player lives for a frame; bind to the one in our scene.</summary>
        private T FindInOwnScene<T>() where T : Component
        {
            foreach (T candidate in FindObjectsByType<T>(FindObjectsSortMode.None))
                if (candidate.gameObject.scene == gameObject.scene)
                    return candidate;
            return null;
        }

#region Combo events

        private void OnComboLevelChanged(PlayerCombo.ComboLevel level)
        {
            if (_breaking)
            {
                // A break owns the meter until it hides, unless a new streak somehow reaches Mid first.
                if (level < PlayerCombo.ComboLevel.Mid)
                    return;
                _breakSeq?.Kill();
                HideNow();
            }

            if (level < PlayerCombo.ComboLevel.Mid)
            {
                if (_visible)
                    FadeOut(m_FadeDuration);
                return;
            }

            float progress = _combo.LevelProgress01;
            if (!_visible)
                Appear(level, progress);
            else if (level != _shownLevel)
                LevelUp(level, progress);
            else
                Tick(progress);
        }

        private void OnComboBroken(PlayerCombo.ComboLevel lostLevel, int streak)
        {
            if (!_visible || _breaking)
                return;

            if (lostLevel >= PlayerCombo.ComboLevel.High)
                HeavyBreak();
            else
                MildBreak();
        }

#endregion

#region States

        private void Appear(PlayerCombo.ComboLevel level, float progress)
        {
            KillAll();
            _visible = true;
            m_Canvas.enabled = true;
            m_Group.alpha = 0f;
            m_Body.localScale = Vector3.one * 0.6f;

            // Separate tweens: a hit right after appearing resets the body but must not stop the fade-in.
            _fadeTween = m_Group.DOFade(1f, 0.15f);
            _bodyTween = m_Body.DOScale(1f, 0.35f).SetEase(Ease.OutBack, 2.5f);

            LevelUp(level, progress, bodyPunch: false);
        }

        private void LevelUp(PlayerCombo.ComboLevel level, float progress, bool bodyPunch = true)
        {
            _shownLevel = level;
            StopMaxLoop();

            if (level == PlayerCombo.ComboLevel.Max)
            {
                EnterMax();
                return;
            }

            ApplyLevelLook(level);

            // Refill from empty in the new colour.
            _fillTween?.Kill();
            ApplyProgress(0f);
            _fillTween = DOTween.To(_getProgress, _setProgress, progress, m_LevelUpDuration).SetEase(Ease.OutCubic);

            Flash(1f, m_LevelUpDuration);

            RectTransform label = m_LevelLabel.rectTransform;
            _labelTween?.Kill();
            label.localScale = Vector3.one * 1.7f;
            label.localRotation = Quaternion.Euler(0f, 0f, -10f);
            _labelTween = DOTween.Sequence()
                .Join(label.DOScale(1f, m_LevelUpDuration).SetEase(Ease.OutBack, 2f))
                .Join(label.DOLocalRotate(Vector3.zero, m_LevelUpDuration).SetEase(Ease.OutBack));

            if (bodyPunch)
            {
                ResetBody();
                _bodyTween = m_Body.DOPunchScale(Vector3.one * Pick(m_LevelUpPunch, level, 0.15f), m_LevelUpDuration, 6, 0.6f);
            }

            BurstSparks(LabelPoint(), Pick(m_LevelUpSparks, level, 6), LevelColor(level), fall: false, spread: 140f);
        }

        /// <summary>The bar squeezes away and the floating Max badge pops in where it was.</summary>
        private void EnterMax()
        {
            if (m_MaxBadge == null)
                return;

            _maxMode = true;
            Color maxColor = LevelColor(PlayerCombo.ComboLevel.Max);

            // Bar out: a quick full flash, then it pinches to the centre and fades.
            ApplyProgress(1f);
            m_Fill.color = maxColor;
            Flash(1f, 0.2f);
            _barTween?.Kill();
            if (m_BarGroup != null)
            {
                Transform bar = m_BarGroup.transform;
                _barTween = DOTween.Sequence()
                    .Join(bar.DOScaleX(0.2f, 0.25f).SetEase(Ease.InBack, 1.5f))
                    .Join(m_BarGroup.DOFade(0f, 0.22f).SetEase(Ease.InQuad));
            }

            // Badge in.
            m_MaxLabel.text = m_Style != null ? m_Style.MaxBadgeText : "COMBO MAX!";
            m_MaxLabel.color = Color.white;
            m_MaxLabel.rectTransform.localScale = Vector3.one;
            m_MaxLabel.rectTransform.localRotation = Quaternion.identity;
            if (m_MaxBackdrop != null)
                m_MaxBackdrop.color = maxColor;
            SetGlow(maxColor, m_MaxGlowAlpha.y);

            m_MaxBadge.gameObject.SetActive(true);
            m_MaxBadge.anchoredPosition = _badgeBasePos;
            m_MaxBadge.localScale = Vector3.one * 0.2f;
            m_MaxBadge.localRotation = Quaternion.Euler(0f, 0f, -14f);
            if (m_MaxBadgeGroup != null)
                m_MaxBadgeGroup.alpha = 0f;

            const float delay = 0.12f;
            _badgeTween?.Kill();
            Sequence seq = DOTween.Sequence()
                .AppendInterval(delay)
                .Append(m_MaxBadge.DOScale(1f, 0.4f).SetEase(Ease.OutBack, 3f))
                .Join(m_MaxBadge.DOLocalRotate(Vector3.zero, 0.4f).SetEase(Ease.OutBack, 2f));
            if (m_MaxBadgeGroup != null)
                seq.Insert(delay, m_MaxBadgeGroup.DOFade(1f, 0.1f));
            seq.InsertCallback(delay, BurstMaxEntry);
            _badgeTween = seq.OnComplete(_startMaxLoop);
        }

        private void BurstMaxEntry()
        {
            Color maxColor = LevelColor(PlayerCombo.ComboLevel.Max);
            BurstSparks(BadgePoint(), Pick(m_LevelUpSparks, PlayerCombo.ComboLevel.Max, 14), maxColor, fall: false, spread: 170f);
        }

        private void Tick(float progress)
        {
            if (_maxMode)
            {
                // The badge has no fill: punch the text, flare the glow, toss a few sparks.
                RectTransform maxLabel = m_MaxLabel.rectTransform;
                _labelTween?.Kill();
                maxLabel.localScale = Vector3.one;
                _labelTween = maxLabel.DOPunchScale(Vector3.one * 0.16f, 0.25f, 5, 0.5f);
                BurstSparks(BadgePoint(), 3, LevelColor(PlayerCombo.ComboLevel.Max), fall: false, spread: 110f);
                return;
            }

            _fillTween?.Kill();
            _fillTween = DOTween.To(_getProgress, _setProgress, progress, m_FillDuration).SetEase(Ease.OutQuad);

            Flash(0.6f, 0.22f);

            RectTransform label = m_LevelLabel.rectTransform;
            _labelTween?.Kill();
            label.localScale = Vector3.one;
            label.localRotation = Quaternion.identity;
            _labelTween = label.DOPunchScale(Vector3.one * m_HitLabelPunch, 0.22f, 5, 0.5f);

            ResetBody();
            _bodyTween = m_Body.DOPunchScale(Vector3.one * m_HitPunch, 0.2f, 4, 0.5f);

            BurstSparks(FillTipPoint(), 2, LevelColor(_shownLevel), fall: false, spread: 60f);
        }

        private void MildBreak()
        {
            KillAll();
            _breaking = true;

            m_LevelLabel.color = m_MildColor;
            m_Fill.color = m_MildColor;

            _breakSeq = DOTween.Sequence()
                .Join(DOTween.To(_getProgress, _setProgress, 0f, m_MildDuration).SetEase(Ease.InQuad))
                .Join(m_Body.DOShakeAnchorPos(m_MildDuration, new Vector2(m_MildShake, m_MildShake * 0.4f), 18, 90f, false, true))
                .Append(m_Group.DOFade(0f, m_FadeDuration))
                .Join(m_Body.DOScale(0.85f, m_FadeDuration).SetEase(Ease.InQuad))
                .OnComplete(_hideNow);
        }

        private void HeavyBreak()
        {
            bool fromMax = _maxMode;
            KillAll();
            _breaking = true;

            Color broken = m_Style != null ? m_Style.BrokenColor : Color.red;
            Color lostColor = LevelColor(_shownLevel);
            string brokenText = m_Style != null ? m_Style.BrokenText : "BROKEN!";

            TMP_Text label;
            Sequence seq = DOTween.Sequence();
            if (fromMax)
            {
                // The badge itself cracks: red, shaken, dropping away.
                label = m_MaxLabel;
                label.text = brokenText;
                label.color = Color.white;
                if (m_MaxBackdrop != null)
                {
                    m_MaxBackdrop.color = broken;
                    seq.Join(m_MaxBackdrop.DOColor(Color.Lerp(broken, Color.black, 0.35f), m_HeavyShakeDuration + m_HeavyHold));
                }
                SetGlow(broken, 0.9f);
                if (m_MaxGlow != null)
                    seq.Join(m_MaxGlow.DOFade(0f, m_HeavyShakeDuration));
                seq.Join(m_MaxBadge.DOShakeRotation(m_HeavyShakeDuration, new Vector3(0f, 0f, 10f), 20, 90f, true));

                BurstSparks(BadgePoint(), m_SparkCount / 2, lostColor, fall: true, spread: 190f);
                BurstSparks(BadgePoint(), m_SparkCount - m_SparkCount / 2, broken, fall: true, spread: 160f);
            }
            else
            {
                label = m_LevelLabel;
                label.text = brokenText;
                label.color = broken;
                m_Fill.color = broken;
                if (m_Track != null)
                {
                    m_Track.color = broken;
                    seq.Join(m_Track.DOColor(_trackBaseColor, m_HeavyShakeDuration + m_HeavyHold).SetEase(Ease.InQuad));
                }
                seq.Join(DOTween.To(_getProgress, _setProgress, 0f, m_HeavyShakeDuration).SetEase(Ease.InCubic));
                seq.Join(label.rectTransform.DOShakeRotation(m_HeavyShakeDuration, new Vector3(0f, 0f, 14f), 20, 90f, true));

                // The bar's own pieces fly off: sparks in the lost level's colour and red, falling.
                BurstSparks(FillTipPoint(), m_SparkCount / 2, lostColor, fall: true, spread: 170f);
                BurstSparks(LabelPoint(), m_SparkCount - m_SparkCount / 2, broken, fall: true, spread: 150f);
            }

            RectTransform labelRect = label.rectTransform;
            labelRect.localScale = Vector3.one * 1.4f;
            float settle = fromMax ? 1f : m_BrokenLabelScale;

            _breakSeq = seq
                .Join(m_Body.DOShakeAnchorPos(m_HeavyShakeDuration, new Vector2(m_HeavyShake, m_HeavyShake * 0.5f), 28, 90f, false, true))
                .Join(m_Body.DOPunchScale(Vector3.one * m_HeavyPunch, m_HeavyShakeDuration, 8, 0.5f))
                .Join(labelRect.DOScale(settle, 0.3f).SetEase(Ease.OutBack, 3f))
                .AppendInterval(m_HeavyHold * 0.5f)
                .Append(m_Group.DOFade(0f, m_FadeDuration))
                .Join(m_Body.DOAnchorPosY(_bodyBasePos.y - 18f, m_FadeDuration).SetEase(Ease.InQuad))
                .OnComplete(_hideNow);
        }

        private void FadeOut(float duration)
        {
            KillAll();
            _breaking = true;
            _breakSeq = DOTween.Sequence()
                .Join(m_Group.DOFade(0f, duration))
                .OnComplete(_hideNow);
        }

        private void HideNow()
        {
            KillAll();
            _visible = false;
            _breaking = false;
            _maxMode = false;
            _shownLevel = PlayerCombo.ComboLevel.Low;

            if (m_Canvas != null)
                m_Canvas.enabled = false;
            if (m_Group != null)
                m_Group.alpha = 0f;

            ResetBody();
            ApplyProgress(0f);
            if (m_Track != null)
                m_Track.color = _trackBaseColor;
            if (m_TitleLabel != null)
                m_TitleLabel.color = _titleBaseColor;
            if (m_LevelLabel != null)
            {
                m_LevelLabel.rectTransform.localScale = Vector3.one;
                m_LevelLabel.rectTransform.localRotation = Quaternion.identity;
            }
            SetFlashAlpha(0f);

            if (m_BarGroup != null)
            {
                m_BarGroup.alpha = 1f;
                m_BarGroup.transform.localScale = Vector3.one;
            }
            if (m_MaxBadge != null)
            {
                m_MaxBadge.anchoredPosition = _badgeBasePos;
                m_MaxBadge.localScale = Vector3.one;
                m_MaxBadge.localRotation = Quaternion.identity;
                m_MaxBadge.gameObject.SetActive(false);
            }

            if (_sparks != null)
                foreach (Spark spark in _sparks)
                    spark.Image.enabled = false;
        }

#endregion

#region Max idle

        private void StartMaxLoop()
        {
            StopMaxLoop();
            if (!_maxMode || m_MaxBadge == null)
                return;

            m_MaxBadge.anchoredPosition = _badgeBasePos;
            m_MaxBadge.localScale = Vector3.one;
            m_MaxBadge.localRotation = Quaternion.Euler(0f, 0f, -m_MaxSway);

            // Periods differ on purpose so the motion never visibly repeats.
            _maxLoops[0] = m_MaxBadge.DOAnchorPosY(_badgeBasePos.y + m_MaxFloatHeight, m_MaxFloatPeriod)
                .SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo);
            _maxLoops[1] = m_MaxBadge.DOScale(m_MaxPulseScale, m_MaxPulsePeriod)
                .SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo);
            _maxLoops[2] = m_MaxBadge.DOLocalRotate(new Vector3(0f, 0f, m_MaxSway), m_MaxSwayPeriod)
                .SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo);
            if (m_MaxGlow != null)
            {
                SetGlow(LevelColor(PlayerCombo.ComboLevel.Max), m_MaxGlowAlpha.x);
                _maxLoops[3] = m_MaxGlow.DOFade(m_MaxGlowAlpha.y, m_MaxPulsePeriod)
                    .SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo);
            }
            _maxLoops[4] = DOVirtual.DelayedCall(m_MaxSparkleInterval, _maxSparkle, false).SetLoops(-1);
        }

        private void StopMaxLoop()
        {
            for (int i = 0; i < _maxLoops.Length; i++)
            {
                _maxLoops[i]?.Kill();
                _maxLoops[i] = null;
            }
        }

        /// <summary>One sparkle drifting off a random spot along the badge's rim.</summary>
        private void MaxSparkle()
        {
            if (m_MaxBadge == null || _sparkRoot == null)
                return;

            Rect r = m_MaxBadge.rect;
            float angle = Random.Range(0f, Mathf.PI * 2f);
            Vector3 local = new(Mathf.Cos(angle) * r.width * 0.45f, Mathf.Sin(angle) * r.height * 0.45f, 0f);
            Vector2 origin = _sparkRoot.InverseTransformPoint(m_MaxBadge.TransformPoint(local));
            BurstSparks(origin, 1, LevelColor(PlayerCombo.ComboLevel.Max), fall: false, spread: 40f);
        }

        private void SetGlow(Color color, float alpha)
        {
            if (m_MaxGlow == null)
                return;
            color.a = alpha;
            m_MaxGlow.color = color;
        }

#endregion

#region Visual helpers

        private Color LevelColor(PlayerCombo.ComboLevel level) =>
            m_Style != null ? m_Style.Get(level).Color : Color.white;

        private void ApplyLevelLook(PlayerCombo.ComboLevel level)
        {
            if (m_Style == null)
                return;

            ComboStyleSO.LevelStyle look = m_Style.Get(level);
            m_LevelLabel.text = look.Label;
            m_LevelLabel.color = look.Color;
            if (look.FillSprite != null)
                m_Fill.sprite = look.FillSprite;
            m_Fill.color = look.Color;
        }

        private void ApplyProgress(float value01)
        {
            _progress = value01;
            if (m_FillMask == null)
                return;
            float width = m_FillMask.rectTransform.rect.width;
            m_FillMask.padding = new Vector4(0f, 0f, width * (1f - Mathf.Clamp01(value01)), 0f);
        }

        private void Flash(float peak, float duration)
        {
            if (m_FillFlash == null)
                return;
            _flashTween?.Kill();
            SetFlashAlpha(peak);
            _flashTween = m_FillFlash.DOFade(0f, duration).SetEase(Ease.OutQuad);
        }

        private void SetFlashAlpha(float alpha)
        {
            if (m_FillFlash == null)
                return;
            Color c = m_FillFlash.color;
            c.a = alpha;
            m_FillFlash.color = c;
        }

        private void ResetBody()
        {
            _bodyTween?.Kill();
            m_Body.localScale = Vector3.one;
            m_Body.anchoredPosition = _bodyBasePos;
        }

        private void KillAll()
        {
            _fadeTween?.Kill();
            _fillTween?.Kill();
            _bodyTween?.Kill();
            _labelTween?.Kill();
            _flashTween?.Kill();
            _barTween?.Kill();
            _badgeTween?.Kill();
            _breakSeq?.Kill();
            StopMaxLoop();
            if (m_Body != null)
                ResetBody();
            if (m_LevelLabel != null)
            {
                m_LevelLabel.rectTransform.localScale = Vector3.one;
                m_LevelLabel.rectTransform.localRotation = Quaternion.identity;
            }
            if (m_MaxLabel != null)
            {
                m_MaxLabel.rectTransform.localScale = Vector3.one;
                m_MaxLabel.rectTransform.localRotation = Quaternion.identity;
            }
        }

        private static T Pick<T>(T[] values, PlayerCombo.ComboLevel level, T fallback)
        {
            int i = (int)level;
            return values != null && i < values.Length ? values[i] : fallback;
        }

        private Vector2 LabelPoint() =>
            _sparkRoot != null ? (Vector2)_sparkRoot.InverseTransformPoint(m_LevelLabel.rectTransform.position) : Vector2.zero;

        private Vector2 BadgePoint() =>
            _sparkRoot != null && m_MaxBadge != null ? (Vector2)_sparkRoot.InverseTransformPoint(m_MaxBadge.position) : Vector2.zero;

        /// <summary>The fill's leading edge, in spark-root space.</summary>
        private Vector2 FillTipPoint()
        {
            if (_sparkRoot == null || m_FillMask == null)
                return Vector2.zero;
            RectTransform mask = m_FillMask.rectTransform;
            Rect r = mask.rect;
            Vector3 local = new(Mathf.Lerp(r.xMin, r.xMax, _progress), r.center.y, 0f);
            return _sparkRoot.InverseTransformPoint(mask.TransformPoint(local));
        }

#endregion

#region Sparks

        private void BuildSparks()
        {
            if (m_SparkTemplate == null || m_SparkCount <= 0)
                return;

            _sparkRoot = (RectTransform)m_SparkTemplate.transform.parent;
            _sparks = new Spark[m_SparkCount];
            for (int i = 0; i < m_SparkCount; i++)
            {
                Image image = Instantiate(m_SparkTemplate, _sparkRoot);
                image.gameObject.name = "spark";
                image.gameObject.SetActive(true);
                image.enabled = false;
                image.raycastTarget = false;
                _sparks[i] = new Spark { Rect = image.rectTransform, Image = image };
            }
            m_SparkTemplate.gameObject.SetActive(false);
        }

        private void BurstSparks(Vector2 origin, int count, Color color, bool fall, float spread)
        {
            if (_sparks == null)
                return;

            for (int n = 0; n < count; n++)
            {
                Spark spark = _sparks[_nextSpark];
                _nextSpark = (_nextSpark + 1) % _sparks.Length;

                DOTween.Kill(spark.Rect);
                DOTween.Kill(spark.Image);

                float angle = fall
                    ? Random.Range(200f, 340f) * Mathf.Deg2Rad          // mostly downward
                    : (n / (float)count * 360f + Random.Range(-20f, 20f)) * Mathf.Deg2Rad;
                Vector2 dir = new(Mathf.Cos(angle), Mathf.Sin(angle));
                float distance = spread * Random.Range(0.55f, 1f);
                float duration = fall ? Random.Range(0.5f, 0.7f) : Random.Range(0.35f, 0.5f);
                float size = Random.Range(0.6f, 1.1f);

                spark.Rect.anchoredPosition = origin;
                spark.Rect.localScale = Vector3.one * size;
                spark.Rect.localRotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 90f));
                Color c = Color.Lerp(color, Color.white, Random.Range(0f, 0.35f));
                c.a = 1f;
                spark.Image.color = c;
                spark.Image.enabled = true;

                Vector2 target = origin + dir * distance;
                if (fall)
                    target.y -= spread * 0.35f;   // a little gravity

                spark.Rect.DOAnchorPos(target, duration).SetEase(fall ? Ease.OutQuad : Ease.OutCubic);
                spark.Rect.DOScale(0f, duration).SetEase(Ease.InQuad);
                spark.Rect.DOLocalRotate(new Vector3(0f, 0f, Random.Range(-180f, 180f)), duration, RotateMode.LocalAxisAdd);
                spark.Image.DOFade(0f, duration).SetEase(Ease.InQuad);
            }
        }

#endregion
    }
}
