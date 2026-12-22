using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

namespace UI.Shop
{
    /// <summary>
    /// The glowing mote that flies from a bought bubble into the Goddess's hands, leaving a short
    /// trail of twinkles, then flashes as it lands. Presentation only — <see cref="AbilityShopUI"/>
    /// calls <see cref="Fly"/> and keeps a few instances around so quick purchases can overlap.
    ///
    /// Built from plain UI Images so it sorts with the shop canvas. Every tween is on unscaled
    /// time, because the shop freezes the game through <c>Time.timeScale</c>.
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public class ShopSparkle : MonoBehaviour
    {
        [Header("Parts")]
        [Tooltip("Soft halo behind the star.")]
        [SerializeField] private Image m_Glow;

        [Tooltip("The bright four-point star. Also cloned for the trail twinkles.")]
        [SerializeField] private Image m_Star;

        [Header("Flight")]
        [SerializeField] private float m_FlightDuration = 0.42f;

        [Tooltip("How far the path bows upward, as a fraction of the flight distance.")]
        [SerializeField] private float m_ArcHeight = 0.25f;

        [Tooltip("Star spin over the flight, in degrees.")]
        [SerializeField] private float m_Spin = 300f;

        [Header("Trail")]
        [Tooltip("Seconds between twinkles dropped along the path.")]
        [SerializeField] private float m_TrailInterval = 0.022f;
        [SerializeField] private float m_TrailLifetime = 0.32f;
        [SerializeField] private float m_TrailScale = 0.5f;

        [Tooltip("Random sideways drift of each twinkle while it fades, in canvas units.")]
        [SerializeField] private float m_TrailDrift = 18f;

        [Header("Landing")]
        [SerializeField] private float m_FlashScale = 2.2f;
        [SerializeField] private float m_FlashDuration = 0.28f;

        /// <summary>True from <see cref="Fly"/> until the landing flash has faded.</summary>
        public bool IsBusy { get; private set; }

        private readonly List<Image> _trailPool = new();
        private readonly List<Tween> _trailTweens = new();

        private RectTransform _rect;
        private Sequence _sequence;
        private float _nextTrailAt;

        private void Awake()
        {
            _rect = (RectTransform)transform;
            HideParts();
        }

        private void OnDisable() => Stop();

        /// <summary>Arcs from <paramref name="from"/> to <paramref name="to"/> (world space), then flashes.</summary>
        public void Fly(Vector3 from, Vector3 to)
        {
            Stop();
            IsBusy = true;
            gameObject.SetActive(true);
            transform.SetAsLastSibling();

            Vector3 control = (from + to) * 0.5f + Vector3.up * (Vector3.Distance(from, to) * m_ArcHeight);
            _rect.position = from;
            _rect.localScale = Vector3.one;
            _nextTrailAt = 0f;

            SetAlpha(m_Glow, 1f);
            SetAlpha(m_Star, 1f);
            m_Glow.rectTransform.localScale = Vector3.one * 0.6f;
            m_Star.rectTransform.localScale = Vector3.one * 0.4f;
            m_Star.rectTransform.localRotation = Quaternion.identity;

            float t = 0f;
            Tween flight = DOTween.To(() => t, v =>
                {
                    t = v;
                    _rect.position = Bezier(from, control, to, t);
                    DropTrail(t * m_FlightDuration);
                }, 1f, m_FlightDuration)
                .SetEase(Ease.InOutSine);

            _sequence = DOTween.Sequence().SetUpdate(true)
                .Append(flight)
                .Join(m_Star.rectTransform.DOScale(1f, m_FlightDuration * 0.35f).SetEase(Ease.OutBack))
                .Join(m_Star.rectTransform.DOLocalRotate(new Vector3(0f, 0f, -m_Spin), m_FlightDuration, RotateMode.FastBeyond360)
                    .SetEase(Ease.Linear))
                .Join(m_Glow.rectTransform.DOScale(1f, m_FlightDuration).SetEase(Ease.OutQuad))
                .Append(m_Glow.rectTransform.DOScale(m_FlashScale, m_FlashDuration).SetEase(Ease.OutQuad))
                .Join(m_Star.rectTransform.DOScale(m_FlashScale * 0.8f, m_FlashDuration).SetEase(Ease.OutQuad))
                .Join(m_Glow.DOFade(0f, m_FlashDuration).SetEase(Ease.InQuad))
                .Join(m_Star.DOFade(0f, m_FlashDuration).SetEase(Ease.InQuad))
                .AppendInterval(Mathf.Max(0f, m_TrailLifetime - m_FlashDuration))
                .OnComplete(Finish);
        }

        /// <summary>Cuts the effect short and hides everything.</summary>
        public void Stop()
        {
            _sequence?.Kill();
            _sequence = null;

            foreach (Tween tween in _trailTweens)
                tween?.Kill();
            _trailTweens.Clear();

            foreach (Image mote in _trailPool)
                mote.gameObject.SetActive(false);

            HideParts();
            IsBusy = false;
        }

        private void Finish()
        {
            _sequence = null;
            Stop();
        }

        private void DropTrail(float elapsed)
        {
            if (elapsed < _nextTrailAt)
                return;
            _nextTrailAt = elapsed + m_TrailInterval;

            Image mote = TakeMote();
            RectTransform moteRect = mote.rectTransform;
            moteRect.position = _rect.position;
            moteRect.localScale = Vector3.one * m_TrailScale * UnityEngine.Random.Range(0.6f, 1.1f);
            moteRect.localRotation = Quaternion.Euler(0f, 0f, UnityEngine.Random.Range(0f, 90f));
            SetAlpha(mote, 0.9f);
            mote.gameObject.SetActive(true);

            Vector2 drift = UnityEngine.Random.insideUnitCircle * m_TrailDrift;
            _trailTweens.Add(DOTween.Sequence().SetUpdate(true)
                .Append(moteRect.DOAnchorPos(moteRect.anchoredPosition + drift, m_TrailLifetime).SetEase(Ease.OutQuad))
                .Join(moteRect.DOScale(0f, m_TrailLifetime).SetEase(Ease.InQuad))
                .Join(mote.DOFade(0f, m_TrailLifetime).SetEase(Ease.InQuad))
                .OnComplete(() => mote.gameObject.SetActive(false)));
        }

        /// <summary>A free twinkle, cloned from the star the first time the pool runs dry.</summary>
        private Image TakeMote()
        {
            foreach (Image mote in _trailPool)
            {
                if (!mote.gameObject.activeSelf)
                    return mote;
            }

            // Siblings of the sparkle, not children, so they stay put while it flies on.
            Image clone = Instantiate(m_Star, _rect.parent);
            clone.name = "trail_twinkle";
            clone.raycastTarget = false;
            clone.transform.SetSiblingIndex(_rect.GetSiblingIndex());
            _trailPool.Add(clone);
            return clone;
        }

        private void HideParts()
        {
            if (m_Glow != null) SetAlpha(m_Glow, 0f);
            if (m_Star != null) SetAlpha(m_Star, 0f);
        }

        private static Vector3 Bezier(Vector3 a, Vector3 b, Vector3 c, float t)
        {
            float u = 1f - t;
            return u * u * a + 2f * u * t * b + t * t * c;
        }

        private static void SetAlpha(Graphic graphic, float alpha)
        {
            Color color = graphic.color;
            color.a = alpha;
            graphic.color = color;
        }
    }
}
