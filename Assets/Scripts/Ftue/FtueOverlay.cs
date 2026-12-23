using System;
using System.Collections.Generic;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Ftue
{
    /// <summary>
    /// The Training Ground's presentation layer, one Screen Space Overlay canvas above the HUD:
    /// <list type="bullet">
    /// <item>a full-screen dim with a soft spotlight hole and glowing edge (FtueSpotlight shader) that
    ///   glides between targets,</item>
    /// <item>the coach's speech bubble (typewriter text, "tap to continue"),</item>
    /// <item>gesture hints (tap ripple, hold-and-release ring) over a duck or a spot in the pool,</item>
    /// <item>a world marker ("swim here"), an objective pill, a centre banner and a two-way choice.</item>
    /// </list>
    /// Everything animates on unscaled time, because most of it plays while the game is paused.
    /// Pure view: <see cref="FtueDirector"/> decides what to show and when.
    /// </summary>
    public class FtueOverlay : MonoBehaviour
    {
        public enum Gesture { Tap, Hold }

        [Header("Root")]
        [SerializeField] private RectTransform m_Root;

        [Header("Dim & spotlight")]
        [SerializeField] private Image m_Dim;
        [Range(0f, 1f)] [SerializeField] private float m_DimAlpha = 0.74f;
        [Tooltip("Hole corner radius for rectangular (HUD) targets, in canvas units.")]
        [SerializeField] private float m_CornerRadius = 26f;
        [Tooltip("Soft edge of the hole, in canvas units.")]
        [SerializeField] private float m_Feather = 16f;
        [Tooltip("How fast the hole glides to a new target (higher = snappier).")]
        [SerializeField] private float m_HoleSharpness = 11f;

        [Header("Gesture hint")]
        [SerializeField] private RectTransform m_Gesture;
        [SerializeField] private Image m_GestureRipple;
        [SerializeField] private Image m_GestureDot;
        [SerializeField] private Image m_GestureHoldFill;
        [SerializeField] private TMP_Text m_GestureLabel;

        [Header("World marker")]
        [SerializeField] private RectTransform m_Marker;

        [Header("Coach")]
        [SerializeField] private RectTransform m_Coach;
        [SerializeField] private CanvasGroup m_CoachGroup;
        [SerializeField] private TMP_Text m_CoachText;
        [SerializeField] private TMP_Text m_ContinueHint;
        [SerializeField] private float m_CoachBottomY = 36f;
        [SerializeField] private float m_CoachTopY = -168f;
        [Tooltip("Typewriter speed, characters per second.")]
        [SerializeField] private float m_TypeSpeed = 55f;

        [Header("Objective")]
        [SerializeField] private RectTransform m_Objective;
        [SerializeField] private CanvasGroup m_ObjectiveGroup;
        [SerializeField] private TMP_Text m_ObjectiveText;
        [SerializeField] private Image m_ObjectiveCheck;

        [Header("Banner")]
        [SerializeField] private RectTransform m_Banner;
        [SerializeField] private CanvasGroup m_BannerGroup;
        [SerializeField] private TMP_Text m_BannerTitle;
        [SerializeField] private TMP_Text m_BannerSubtitle;
        [SerializeField] private Image m_BannerIcon;
        [SerializeField] private RectTransform m_BannerRays;

        [Header("Choice")]
        [SerializeField] private CanvasGroup m_ChoicePanel;
        [SerializeField] private TMP_Text m_ChoiceTitle;
        [SerializeField] private List<Button> m_ChoiceButtons = new();
        [SerializeField] private List<Image> m_ChoiceIcons = new();
        [SerializeField] private List<TMP_Text> m_ChoiceLabels = new();

        [Header("Input")]
        [Tooltip("Full-screen invisible button that takes the tap-to-continue while the coach talks.")]
        [SerializeField] private Button m_ContinueCatcher;
        [SerializeField] private Button m_SkipButton;

        /// <summary>The tap-to-continue catcher was pressed (on release).</summary>
        public event Action OnContinue;

        /// <summary>The Skip button was pressed.</summary>
        public event Action OnSkip;

        public bool IsTyping => _typeTween != null && _typeTween.IsActive() && _typeTween.IsPlaying();

        /// <summary>
        /// Something that must stay visible during a non-blocking hint (the player). When it, or
        /// the gesture, passes behind the coach bubble the bubble turns see-through.
        /// </summary>
        public Transform AvoidTarget { get; set; }

        private bool _coachIsHint;
        private Gesture _gestureKind;
        private CanvasGroup _rootGroup;
        private Tween _suppressTween;

        /// <summary>
        /// Hides the whole overlay while another system (the Goddess shop, the pause menu) holds
        /// the game paused, so coach lines and gestures never sit on top of that UI.
        /// </summary>
        public void SetSuppressed(bool suppressed)
        {
            if (_rootGroup == null && !TryGetComponent(out _rootGroup))
                _rootGroup = gameObject.AddComponent<CanvasGroup>();
            _suppressTween?.Kill();
            _rootGroup.blocksRaycasts = !suppressed;
            _rootGroup.interactable = !suppressed;
            _suppressTween = _rootGroup.DOFade(suppressed ? 0f : 1f, suppressed ? 0.1f : 0.25f).SetUpdate(true);
        }

        private static readonly int HoleId = Shader.PropertyToID("_Hole");
        private static readonly int HoleRadiusId = Shader.PropertyToID("_HoleRadius");
        private static readonly int FeatherId = Shader.PropertyToID("_Feather");
        private static readonly int AspectId = Shader.PropertyToID("_Aspect");
        private static readonly int RingOffsetId = Shader.PropertyToID("_RingOffset");
        private static readonly int RingIntensityId = Shader.PropertyToID("_RingIntensity");

        private Material _dimMaterial;
        private Camera _worldCamera;

        private FtueTarget _focus;
        private FtueTarget _gestureTarget;
        private Vector3? _markerWorld;
        private float _markerRadius;

        // Current (animated) hole, in root-local canvas units: centre, half size, corner radius.
        private Vector2 _holeCentre;
        private Vector2 _holeHalf = new(-60f, -60f);
        private float _holeCorner;
        private float _ringIntensity;

        private Tween _dimTween, _typeTween, _coachTween, _objectiveTween, _gestureTween, _bannerTween, _markerTween;
        private Sequence _gestureLoop;

        #region Unity callbacks

        private void Awake()
        {
            if (m_Root == null) m_Root = (RectTransform)transform;

            // Every element is saved inactive so the Game scene stays clean in the editor. The dim is
            // the only one no Show call turns on: it stays active, and invisible until Dim() is called.
            m_Dim.gameObject.SetActive(true);

            // Own material instance: the hole is per-overlay state.
            _dimMaterial = new Material(m_Dim.material);
            m_Dim.material = _dimMaterial;
            SetDimAlpha(0f);
            m_Dim.raycastTarget = false;

            m_ContinueCatcher.onClick.AddListener(() => OnContinue?.Invoke());
            m_SkipButton.onClick.AddListener(() => OnSkip?.Invoke());

            m_ContinueCatcher.gameObject.SetActive(false);
            m_SkipButton.gameObject.SetActive(false);
            m_Coach.gameObject.SetActive(false);
            m_Objective.gameObject.SetActive(false);
            m_Banner.gameObject.SetActive(false);
            m_Gesture.gameObject.SetActive(false);
            m_Marker.gameObject.SetActive(false);
            m_ChoicePanel.gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            KillAll();
            _suppressTween?.Kill();
            if (_dimMaterial != null) Destroy(_dimMaterial);
        }

        private void LateUpdate()
        {
            if (_worldCamera == null) _worldCamera = Camera.main;

            UpdateHole();
            UpdateGesturePosition();
            UpdateMarker();
            UpdateCoachFade();
        }

        #endregion

        #region Dim & spotlight

        /// <summary>Points the spotlight at <paramref name="target"/> (unset = no hole).</summary>
        public void Focus(FtueTarget target) => _focus = target;

        public void ClearFocus() => _focus = default;

        /// <summary>Fades the dim to <paramref name="alpha01"/> of its configured darkness.</summary>
        public void Dim(float alpha01, float duration = 0.35f)
        {
            _dimTween?.Kill();
            float from = _dimMaterial.color.a;
            float to = m_DimAlpha * alpha01;
            _dimTween = DOTween.To(() => from, SetDimAlpha, to, duration).SetUpdate(true).SetEase(Ease.OutQuad);
        }

        /// <summary>While blocking, the dim swallows taps and the continue catcher is live.</summary>
        public void SetBlocking(bool blocking)
        {
            m_Dim.raycastTarget = blocking;
            m_ContinueCatcher.gameObject.SetActive(blocking);
        }

        private void SetDimAlpha(float a)
        {
            Color c = _dimMaterial.color;
            c.a = a;
            _dimMaterial.color = c;
        }

        private void UpdateHole()
        {
            Vector2 size = m_Root.rect.size;
            if (size.x < 1f || size.y < 1f)
                return;

            Vector2 targetCentre = _holeCentre;
            Vector2 targetHalf = new(-60f, -60f);
            float targetCorner = 0f;
            float targetRing = 0f;

            if (_focus.IsSet && TryGetLocalRect(_focus, out Vector2 centre, out Vector2 half))
            {
                targetCentre = centre;
                if (_focus.Circle)
                {
                    float r = Mathf.Max(half.x, half.y);
                    targetHalf = new Vector2(r, r);
                    targetCorner = r;
                }
                else
                {
                    targetHalf = half;
                    targetCorner = Mathf.Min(m_CornerRadius, Mathf.Min(half.x, half.y));
                }
                targetRing = 1f;

                // First frame of a new focus: open the iris from the target itself, not from
                // wherever the last one was.
                if (_holeHalf.x < 0f)
                    _holeCentre = targetCentre;
            }

            float k = 1f - Mathf.Exp(-m_HoleSharpness * Time.unscaledDeltaTime);
            _holeCentre = Vector2.Lerp(_holeCentre, targetCentre, k);
            _holeHalf = Vector2.Lerp(_holeHalf, targetHalf, k);
            _holeCorner = Mathf.Lerp(_holeCorner, targetCorner, k);
            _ringIntensity = Mathf.Lerp(_ringIntensity, targetRing, k);

            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 4.2f);
            _dimMaterial.SetVector(HoleId, new Vector4(
                _holeCentre.x / size.x + 0.5f, _holeCentre.y / size.y + 0.5f,
                _holeHalf.x / size.x, _holeHalf.y / size.y));
            _dimMaterial.SetFloat(HoleRadiusId, _holeCorner / size.y);
            _dimMaterial.SetFloat(FeatherId, m_Feather / size.y);
            _dimMaterial.SetFloat(AspectId, size.x / size.y);
            _dimMaterial.SetFloat(RingOffsetId, (6f + 6f * pulse) / size.y);
            _dimMaterial.SetFloat(RingIntensityId, _ringIntensity * Mathf.Lerp(0.55f, 1f, pulse));
        }

        /// <summary>Target → centre and half size in root-local canvas units (pivot-centred).</summary>
        private bool TryGetLocalRect(FtueTarget target, out Vector2 centre, out Vector2 half)
        {
            centre = default;
            half = default;
            if (!target.TryGetScreenRect(_worldCamera, out Rect screen))
                return false;

            Vector2 min = ScreenToLocal(screen.min);
            Vector2 max = ScreenToLocal(screen.max);
            centre = (min + max) * 0.5f;
            half = (max - min) * 0.5f + Vector2.one * target.Padding;
            return true;
        }

        private Vector2 ScreenToLocal(Vector2 screen)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(m_Root, screen, null, out Vector2 local);
            return local;
        }

        #endregion

        #region Coach

        /// <summary>
        /// Shows the coach bubble and types <paramref name="text"/> in. Placed at the bottom unless
        /// the spotlight sits in the lower half, so it never covers what it talks about.
        /// </summary>
        public void ShowCoach(string text, bool blocking)
        {
            bool top = PreferTop();
            m_Coach.anchorMin = m_Coach.anchorMax = new Vector2(0.5f, top ? 1f : 0f);
            m_Coach.pivot = new Vector2(0.5f, top ? 1f : 0f);
            float y = top ? m_CoachTopY : m_CoachBottomY;

            bool wasVisible = m_Coach.gameObject.activeSelf && m_CoachGroup.alpha > 0.5f;
            m_Coach.gameObject.SetActive(true);
            m_ContinueHint.gameObject.SetActive(blocking);
            m_CoachGroup.blocksRaycasts = false;
            _coachIsHint = !blocking;

            _coachTween?.Kill();
            if (wasVisible && Mathf.Abs(m_Coach.anchoredPosition.y - y) < 1f)
            {
                // Next line in the same spot: a small nudge instead of a full entrance.
                m_Coach.localScale = Vector3.one;
                _coachTween = m_Coach.DOPunchScale(Vector3.one * 0.025f, 0.25f, 6, 0.6f).SetUpdate(true);
            }
            else
            {
                m_Coach.anchoredPosition = new Vector2(0f, y + (top ? 60f : -60f));
                m_CoachGroup.alpha = 0f;
                m_Coach.localScale = Vector3.one * 0.96f;
                _coachTween = DOTween.Sequence().SetUpdate(true)
                    .Join(m_Coach.DOAnchorPosY(y, 0.35f).SetEase(Ease.OutBack))
                    .Join(m_CoachGroup.DOFade(1f, 0.25f))
                    .Join(m_Coach.DOScale(1f, 0.35f).SetEase(Ease.OutBack));
            }

            m_CoachText.text = text;
            m_CoachText.ForceMeshUpdate();
            int total = m_CoachText.textInfo.characterCount;
            m_CoachText.maxVisibleCharacters = 0;
            _typeTween?.Kill();
            _typeTween = DOTween.To(() => m_CoachText.maxVisibleCharacters, v => m_CoachText.maxVisibleCharacters = v,
                    total, Mathf.Max(0.15f, total / m_TypeSpeed))
                .SetEase(Ease.Linear).SetUpdate(true);

            if (blocking)
            {
                m_ContinueHint.alpha = 0f;
                m_ContinueHint.DOKill();
                m_ContinueHint.DOFade(1f, 0.4f).SetDelay(0.5f).SetUpdate(true)
                    .OnComplete(() => m_ContinueHint.DOFade(0.35f, 0.6f).SetLoops(-1, LoopType.Yoyo).SetUpdate(true));
            }
        }

        /// <summary>Reveals the rest of the line at once (first tap while typing).</summary>
        public void FinishTyping()
        {
            if (_typeTween == null) return;
            _typeTween.Complete();
        }

        private void UpdateCoachFade()
        {
            if (!m_Coach.gameObject.activeSelf || (_coachTween != null && _coachTween.IsActive()))
                return;

            float target = 1f;
            if (_coachIsHint && (IsBehindCoach(AvoidTarget, 70f) || (m_Gesture.gameObject.activeSelf && CoachCovers(m_Gesture.position, 50f))))
                target = 0.28f;
            m_CoachGroup.alpha = Mathf.MoveTowards(m_CoachGroup.alpha, target, Time.unscaledDeltaTime * 4f);
        }

        private bool IsBehindCoach(Transform world, float marginPixels)
        {
            if (world == null || _worldCamera == null) return false;
            Vector3 screen = _worldCamera.WorldToScreenPoint(world.position);
            return screen.z > 0f && CoachCovers(screen, marginPixels);
        }

        private bool CoachCovers(Vector2 screenPoint, float marginPixels)
        {
            // Overlay canvas: UI world space is screen pixels.
            var corners = new Vector3[4];
            m_Coach.GetWorldCorners(corners);
            float m = marginPixels * m_Root.lossyScale.x;   // Reference-resolution pixels to screen pixels.
            return screenPoint.x > corners[0].x - m && screenPoint.x < corners[2].x + m &&
                   screenPoint.y > corners[0].y - m && screenPoint.y < corners[2].y + m;
        }

        public void HideCoach()
        {
            if (!m_Coach.gameObject.activeSelf) return;
            _coachTween?.Kill();
            m_ContinueHint.DOKill();
            _coachTween = m_CoachGroup.DOFade(0f, 0.18f).SetUpdate(true)
                .OnComplete(() => m_Coach.gameObject.SetActive(false));
        }

        private bool PreferTop()
        {
            if (_focus.IsSet && TryGetLocalRect(_focus, out Vector2 centre, out Vector2 half))
                return centre.y - half.y < -m_Root.rect.height * 0.12f;
            if (_gestureTarget.IsSet && TryGetLocalRect(_gestureTarget, out Vector2 g, out _))
                return g.y < -m_Root.rect.height * 0.12f;
            return false;
        }

        #endregion

        #region Gesture hint

        /// <summary>Loops a tap ripple, or a hold-and-release ring, over <paramref name="target"/>.</summary>
        public void ShowGesture(FtueTarget target, Gesture gesture, string label = null)
        {
            label ??= gesture == Gesture.Tap ? "TAP" : "HOLD, AIM, RELEASE";
            bool showing = m_Gesture.gameObject.activeSelf && _gestureTarget.IsSet && _gestureLoop != null && _gestureLoop.IsActive();
            _gestureTarget = target;
            if (showing && _gestureKind == gesture && m_GestureLabel.text == label)
            {
                // Same hint, new spot (e.g. a moving "tap here"): glide, don't restart the loop.
                UpdateGesturePosition();
                return;
            }

            _gestureKind = gesture;
            m_Gesture.gameObject.SetActive(true);
            m_GestureLabel.text = label;
            UpdateGesturePosition();

            _gestureLoop?.Kill();
            _gestureTween?.Kill();
            m_Gesture.localScale = Vector3.zero;
            _gestureTween = m_Gesture.DOScale(1f, 0.3f).SetEase(Ease.OutBack).SetUpdate(true);

            m_GestureRipple.rectTransform.localScale = Vector3.one * 0.5f;
            m_GestureHoldFill.fillAmount = 0f;
            SetAlpha(m_GestureRipple, 0f);

            var dot = m_GestureDot.rectTransform;
            var ripple = m_GestureRipple.rectTransform;
            _gestureLoop = DOTween.Sequence().SetUpdate(true).SetLoops(-1);

            if (gesture == Gesture.Tap)
            {
                m_GestureHoldFill.gameObject.SetActive(false);
                _gestureLoop
                    .Append(dot.DOScale(0.72f, 0.16f).SetEase(Ease.OutQuad))
                    .AppendCallback(() => { ripple.localScale = Vector3.one * 0.5f; SetAlpha(m_GestureRipple, 0.95f); })
                    .Append(dot.DOScale(1f, 0.22f).SetEase(Ease.OutBack))
                    .Join(ripple.DOScale(1.7f, 0.6f).SetEase(Ease.OutCubic))
                    .Join(m_GestureRipple.DOFade(0f, 0.6f))
                    .AppendInterval(0.45f);
            }
            else
            {
                m_GestureHoldFill.gameObject.SetActive(true);
                _gestureLoop
                    .AppendCallback(() => m_GestureHoldFill.fillAmount = 0f)
                    .Append(dot.DOScale(0.72f, 0.16f).SetEase(Ease.OutQuad))
                    .Append(DOTween.To(() => m_GestureHoldFill.fillAmount, v => m_GestureHoldFill.fillAmount = v, 1f, 0.85f).SetEase(Ease.InOutSine))
                    .AppendCallback(() => { ripple.localScale = Vector3.one * 0.5f; SetAlpha(m_GestureRipple, 0.95f); m_GestureHoldFill.fillAmount = 0f; })
                    .Append(dot.DOScale(1f, 0.22f).SetEase(Ease.OutBack))
                    .Join(ripple.DOScale(1.8f, 0.6f).SetEase(Ease.OutCubic))
                    .Join(m_GestureRipple.DOFade(0f, 0.6f))
                    .AppendInterval(0.5f);
            }
        }

        public void HideGesture()
        {
            _gestureTarget = default;
            if (!m_Gesture.gameObject.activeSelf) return;
            _gestureLoop?.Kill();
            _gestureTween?.Kill();
            _gestureTween = m_Gesture.DOScale(0f, 0.18f).SetEase(Ease.InBack).SetUpdate(true)
                .OnComplete(() => m_Gesture.gameObject.SetActive(false));
        }

        private void UpdateGesturePosition()
        {
            if (!_gestureTarget.IsSet || !m_Gesture.gameObject.activeSelf)
                return;
            if (TryGetLocalRect(_gestureTarget, out Vector2 centre, out _))
                m_Gesture.anchoredPosition = centre;
        }

        #endregion

        #region World marker

        /// <summary>A pulsing "get here" ring in the pool.</summary>
        public void ShowMarker(Vector3 world, float worldRadius)
        {
            _markerWorld = world;
            _markerRadius = worldRadius;
            m_Marker.gameObject.SetActive(true);
            UpdateMarker();

            _markerTween?.Kill();
            m_Marker.localScale = Vector3.one * 1.4f;
            var image = m_Marker.GetComponent<Image>();
            SetAlpha(image, 0f);
            _markerTween = DOTween.Sequence().SetUpdate(true)
                .Append(m_Marker.DOScale(1f, 0.35f).SetEase(Ease.OutBack))
                .Join(image.DOFade(1f, 0.25f))
                .OnComplete(() => _markerTween = m_Marker.DOScale(1.08f, 0.55f)
                    .SetLoops(-1, LoopType.Yoyo).SetEase(Ease.InOutSine).SetUpdate(true));
        }

        public void HideMarker()
        {
            _markerWorld = null;
            if (!m_Marker.gameObject.activeSelf) return;
            _markerTween?.Kill();
            _markerTween = DOTween.Sequence().SetUpdate(true)
                .Join(m_Marker.DOScale(1.6f, 0.25f))
                .Join(m_Marker.GetComponent<Image>().DOFade(0f, 0.25f))
                .OnComplete(() => m_Marker.gameObject.SetActive(false));
        }

        private void UpdateMarker()
        {
            if (_markerWorld == null || !m_Marker.gameObject.activeSelf)
                return;
            var target = FtueTarget.Point(_markerWorld.Value, _markerRadius);
            if (TryGetLocalRect(target, out Vector2 centre, out Vector2 half))
            {
                m_Marker.anchoredPosition = centre;
                m_Marker.sizeDelta = half * 2f;
            }
        }

        #endregion

        #region Objective

        public void ShowObjective(string text)
        {
            bool wasVisible = m_Objective.gameObject.activeSelf;
            m_Objective.gameObject.SetActive(true);
            m_ObjectiveText.text = text;
            m_ObjectiveCheck.gameObject.SetActive(false);

            _objectiveTween?.Kill();
            if (wasVisible)
            {
                m_ObjectiveGroup.alpha = 1f;
                m_Objective.localScale = Vector3.one;
                _objectiveTween = m_Objective.DOPunchScale(Vector3.one * 0.08f, 0.3f, 6, 0.5f).SetUpdate(true);
                return;
            }

            m_ObjectiveGroup.alpha = 0f;
            m_Objective.localScale = Vector3.one * 0.6f;
            _objectiveTween = DOTween.Sequence().SetUpdate(true)
                .Join(m_ObjectiveGroup.DOFade(1f, 0.25f))
                .Join(m_Objective.DOScale(1f, 0.4f).SetEase(Ease.OutBack));
        }

        /// <summary>Updates the text without the entrance animation (e.g. a "2 / 3" counter).</summary>
        public void SetObjectiveText(string text)
        {
            if (m_ObjectiveText.text == text) return;
            m_ObjectiveText.text = text;
            m_ObjectiveText.rectTransform.DOKill(true);
            m_ObjectiveText.rectTransform.DOPunchScale(Vector3.one * 0.12f, 0.25f, 6, 0.5f).SetUpdate(true);
        }

        /// <summary>Ticks the objective off and fades it out. Returns how long that takes.</summary>
        public float CompleteObjective()
        {
            if (!m_Objective.gameObject.activeSelf) return 0f;

            _objectiveTween?.Kill();
            m_ObjectiveCheck.gameObject.SetActive(true);
            var check = m_ObjectiveCheck.rectTransform;
            check.localScale = Vector3.zero;
            _objectiveTween = DOTween.Sequence().SetUpdate(true)
                .Append(check.DOScale(1f, 0.3f).SetEase(Ease.OutBack))
                .Join(m_Objective.DOPunchScale(Vector3.one * 0.1f, 0.3f, 6, 0.5f))
                .AppendInterval(0.55f)
                .Append(m_ObjectiveGroup.DOFade(0f, 0.25f))
                .OnComplete(() => m_Objective.gameObject.SetActive(false));
            return 1.1f;
        }

        public void HideObjective()
        {
            if (!m_Objective.gameObject.activeSelf) return;
            _objectiveTween?.Kill();
            _objectiveTween = m_ObjectiveGroup.DOFade(0f, 0.2f).SetUpdate(true)
                .OnComplete(() => m_Objective.gameObject.SetActive(false));
        }

        #endregion

        #region Banner

        /// <summary>
        /// Big centre card ("DRILL 1 · First Splash", "SHOTGUN UNLOCKED!"). Plays in, holds and
        /// plays out; returns the total duration.
        /// </summary>
        public float PlayBanner(string title, string subtitle, Sprite icon, float hold = 1.6f)
        {
            m_Banner.gameObject.SetActive(true);
            m_BannerTitle.text = title;
            m_BannerSubtitle.text = subtitle ?? string.Empty;
            m_BannerSubtitle.gameObject.SetActive(!string.IsNullOrEmpty(subtitle));
            m_BannerIcon.gameObject.SetActive(icon != null);
            if (icon != null)
            {
                m_BannerIcon.sprite = icon;
                m_BannerIcon.preserveAspect = true;
            }

            _bannerTween?.Kill();
            m_BannerRays.DOKill();
            m_BannerGroup.alpha = 0f;
            m_Banner.localScale = Vector3.one * 0.5f;
            m_BannerRays.localRotation = Quaternion.identity;
            m_BannerRays.gameObject.SetActive(icon != null);
            m_BannerRays.DORotate(new Vector3(0f, 0f, -360f), 14f, RotateMode.FastBeyond360)
                .SetLoops(-1).SetEase(Ease.Linear).SetUpdate(true);

            const float inTime = 0.45f, outTime = 0.3f;
            _bannerTween = DOTween.Sequence().SetUpdate(true)
                .Join(m_BannerGroup.DOFade(1f, 0.2f))
                .Join(m_Banner.DOScale(1f, inTime).SetEase(Ease.OutBack))
                .AppendInterval(hold)
                .Append(m_BannerGroup.DOFade(0f, outTime))
                .Join(m_Banner.DOScale(1.15f, outTime).SetEase(Ease.InQuad))
                .OnComplete(() =>
                {
                    m_BannerRays.DOKill();
                    m_Banner.gameObject.SetActive(false);
                });
            return inTime + hold + outTime;
        }

        #endregion

        #region Choice

        /// <summary>Shows a titled row of options; <paramref name="onChosen"/> gets the picked index.</summary>
        public void ShowChoice(string title, IReadOnlyList<(string label, Sprite icon)> options, Action<int> onChosen)
        {
            m_ChoicePanel.gameObject.SetActive(true);
            m_ChoiceTitle.text = title;
            m_ChoicePanel.alpha = 0f;
            m_ChoicePanel.blocksRaycasts = true;
            m_ChoicePanel.DOKill();
            m_ChoicePanel.DOFade(1f, 0.25f).SetUpdate(true);

            for (int i = 0; i < m_ChoiceButtons.Count; i++)
            {
                Button button = m_ChoiceButtons[i];
                bool used = i < options.Count;
                button.gameObject.SetActive(used);
                button.onClick.RemoveAllListeners();
                if (!used) continue;

                if (i < m_ChoiceLabels.Count) m_ChoiceLabels[i].text = options[i].label;
                if (i < m_ChoiceIcons.Count)
                {
                    m_ChoiceIcons[i].sprite = options[i].icon;
                    m_ChoiceIcons[i].preserveAspect = true;
                    m_ChoiceIcons[i].enabled = options[i].icon != null;
                }

                var rt = (RectTransform)button.transform;
                rt.DOKill();
                rt.localScale = Vector3.one * 0.7f;
                rt.DOScale(1f, 0.4f).SetEase(Ease.OutBack).SetDelay(0.08f * i).SetUpdate(true);

                int index = i;
                button.onClick.AddListener(() =>
                {
                    m_ChoicePanel.blocksRaycasts = false;
                    rt.DOPunchScale(Vector3.one * 0.12f, 0.25f, 6, 0.5f).SetUpdate(true);
                    m_ChoicePanel.DOFade(0f, 0.25f).SetDelay(0.2f).SetUpdate(true)
                        .OnComplete(() => m_ChoicePanel.gameObject.SetActive(false));
                    onChosen?.Invoke(index);
                });
            }
        }

        #endregion

        #region Skip

        public void SetSkipVisible(bool visible)
        {
            m_SkipButton.gameObject.SetActive(visible);
        }

        #endregion

        /// <summary>Instantly clears every element (skip, teardown).</summary>
        public void HideAll()
        {
            KillAll();
            _suppressTween?.Kill();
            ClearFocus();
            SetBlocking(false);
            SetDimAlpha(0f);
            _gestureTarget = default;
            _markerWorld = null;
            m_Coach.gameObject.SetActive(false);
            m_Objective.gameObject.SetActive(false);
            m_Banner.gameObject.SetActive(false);
            m_Gesture.gameObject.SetActive(false);
            m_Marker.gameObject.SetActive(false);
            m_ChoicePanel.gameObject.SetActive(false);
        }

        private void KillAll()
        {
            _dimTween?.Kill();
            _typeTween?.Kill();
            _coachTween?.Kill();
            _objectiveTween?.Kill();
            _gestureTween?.Kill();
            _gestureLoop?.Kill();
            _bannerTween?.Kill();
            _markerTween?.Kill();
            if (m_ContinueHint != null) m_ContinueHint.DOKill();
            if (m_BannerRays != null) m_BannerRays.DOKill();
            if (m_ChoicePanel != null) m_ChoicePanel.DOKill();
        }

        private static void SetAlpha(Graphic graphic, float a)
        {
            Color c = graphic.color;
            c.a = a;
            graphic.color = c;
        }
    }
}
