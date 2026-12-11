using System.Collections.Generic;
using DG.Tweening;
using Loadout;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Weapon;

namespace UI.Menu
{
    /// <summary>
    /// The selected weapon's info card on the loadout screen: name, icon on an animated glow (turning
    /// rays, a pulsing halo, twinkling sparkles), reload style, starting magazine, how a plain tap fires
    /// and the streak special. Only shown on the Weapon tab; slides in from the right and back out.
    /// </summary>
    public class WeaponInfoPanel : MonoBehaviour
    {
        [Header("Show / hide")]
        [SerializeField] private CanvasGroup m_Group;
        [SerializeField] private RectTransform m_SlideRoot;
        [SerializeField] private float m_SlideOffset = 80f;
        [SerializeField] private float m_ShowDuration = 0.28f;

        [Header("Content")]
        [SerializeField] private TMP_Text m_NameText;
        [SerializeField] private Image m_Icon;
        [SerializeField] private TMP_Text m_ReloadValueText;
        [SerializeField] private TMP_Text m_MagazineValueText;
        [SerializeField] private TMP_Text m_FireText;
        [SerializeField] private TMP_Text m_StreakText;
        [Tooltip("Hidden when the weapon has no streak special text.")]
        [SerializeField] private GameObject m_StreakBlock;

        [Header("Reload labels")]
        [SerializeField] private string m_MagazineAtOnceLabel = "All at once";
        [SerializeField] private string m_BoltActionLabel = "One at a time";

        [Header("Glow")]
        [SerializeField] private RectTransform m_Rays;
        [SerializeField] private float m_RaysSecondsPerTurn = 12f;
        [SerializeField] private Image m_Halo;
        [SerializeField] private float m_HaloPulseScale = 1.12f;
        [SerializeField] private float m_HaloPulseDuration = 1.1f;
        [SerializeField] private RectTransform[] m_Sparkles;
        [SerializeField] private float m_IconBobHeight = 6f;

        private readonly List<Tween> _loops = new();
        private Sequence _showTween;
        private Tween _iconPunch;
        private Vector2 _home;
        private Vector2 _iconHome;
        private bool _initialized;
        private bool _visible;

        private void Awake() => EnsureInitialized();

        private void EnsureInitialized()
        {
            if (_initialized) return;
            _initialized = true;
            if (m_SlideRoot == null) m_SlideRoot = (RectTransform)transform;
            _home = m_SlideRoot.anchoredPosition;
            if (m_Icon != null) _iconHome = m_Icon.rectTransform.anchoredPosition;
        }

        private void OnEnable()
        {
            EnsureInitialized();
            StartLoops();
        }

        private void OnDisable() => StopLoops();

        /// <summary>Fills the card with <paramref name="weapon"/> and slides it in if hidden.</summary>
        public void Show(WeaponDefinitionSO weapon, bool animate)
        {
            EnsureInitialized();
            if (weapon == null)
            {
                Hide(animate);
                return;
            }

            Fill(weapon);

            if (_visible)
            {
                if (animate) PunchIcon();
                return;
            }

            _visible = true;
            gameObject.SetActive(true);
            _showTween?.Kill();

            if (!animate)
            {
                m_SlideRoot.anchoredPosition = _home;
                if (m_Group != null) m_Group.alpha = 1f;
                return;
            }

            m_SlideRoot.anchoredPosition = _home + new Vector2(m_SlideOffset, 0f);
            if (m_Group != null) m_Group.alpha = 0f;

            _showTween = DOTween.Sequence().SetUpdate(true);
            _showTween.Append(m_SlideRoot.DOAnchorPos(_home, m_ShowDuration).SetEase(Ease.OutBack, 1.2f));
            if (m_Group != null) _showTween.Join(m_Group.DOFade(1f, m_ShowDuration * 0.7f));
            _showTween.OnComplete(PunchIcon);
        }

        public void Hide(bool animate)
        {
            EnsureInitialized();
            if (!_visible && !animate)
            {
                gameObject.SetActive(false);
                return;
            }
            if (!_visible) return;

            _visible = false;
            _showTween?.Kill();

            if (!animate || !gameObject.activeInHierarchy)
            {
                m_SlideRoot.anchoredPosition = _home;
                gameObject.SetActive(false);
                return;
            }

            float d = m_ShowDuration * 0.6f;
            _showTween = DOTween.Sequence().SetUpdate(true);
            _showTween.Append(m_SlideRoot.DOAnchorPos(_home + new Vector2(m_SlideOffset, 0f), d).SetEase(Ease.InQuad));
            if (m_Group != null) _showTween.Join(m_Group.DOFade(0f, d));
            _showTween.OnComplete(() =>
            {
                m_SlideRoot.anchoredPosition = _home;
                gameObject.SetActive(false);
            });
        }

        private void Fill(WeaponDefinitionSO weapon)
        {
            if (m_NameText != null) m_NameText.text = weapon.DisplayName;
            if (m_Icon != null)
            {
                m_Icon.sprite = weapon.Icon;
                m_Icon.enabled = weapon.Icon != null;
            }

            if (m_ReloadValueText != null)
                m_ReloadValueText.text = weapon.ReloadStyle == ReloadStyle.BoltAction ? m_BoltActionLabel : m_MagazineAtOnceLabel;
            if (m_MagazineValueText != null) m_MagazineValueText.text = weapon.StartingMagazineSize.ToString();
            if (m_FireText != null) m_FireText.text = weapon.Description;

            bool hasStreak = !string.IsNullOrEmpty(weapon.ComboBonusDescription);
            if (m_StreakText != null) m_StreakText.text = weapon.ComboBonusDescription;
            if (m_StreakBlock != null) m_StreakBlock.SetActive(hasStreak);
        }

        private void PunchIcon()
        {
            if (m_Icon == null) return;
            _iconPunch?.Kill(true);
            m_Icon.rectTransform.localScale = Vector3.one;
            _iconPunch = m_Icon.rectTransform.DOPunchScale(Vector3.one * 0.18f, 0.4f, 7, 0.5f).SetUpdate(true);
        }

        private void StartLoops()
        {
            StopLoops();

            if (m_Rays != null)
            {
                m_Rays.localRotation = Quaternion.identity;
                _loops.Add(m_Rays.DOLocalRotate(new Vector3(0f, 0f, -360f), m_RaysSecondsPerTurn, RotateMode.FastBeyond360)
                    .SetEase(Ease.Linear).SetLoops(-1, LoopType.Restart).SetUpdate(true));
            }

            if (m_Halo != null)
            {
                Transform halo = m_Halo.transform;
                halo.localScale = Vector3.one;
                _loops.Add(halo.DOScale(m_HaloPulseScale, m_HaloPulseDuration)
                    .SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetUpdate(true));
            }

            if (m_Icon != null)
            {
                RectTransform icon = m_Icon.rectTransform;
                icon.anchoredPosition = _iconHome;
                _loops.Add(icon.DOAnchorPosY(_iconHome.y + m_IconBobHeight, 1.4f)
                    .SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetUpdate(true));
            }

            if (m_Sparkles == null) return;
            for (int i = 0; i < m_Sparkles.Length; i++)
            {
                RectTransform sparkle = m_Sparkles[i];
                if (sparkle == null) continue;
                sparkle.localScale = Vector3.zero;
                // Staggered twinkle: grow, spin a little, shrink, rest.
                Sequence s = DOTween.Sequence().SetUpdate(true).SetDelay(i * 0.45f).SetLoops(-1, LoopType.Restart);
                s.Append(sparkle.DOScale(1f, 0.35f).SetEase(Ease.OutBack));
                s.Join(sparkle.DOLocalRotate(new Vector3(0f, 0f, 45f), 0.7f, RotateMode.LocalAxisAdd).SetEase(Ease.Linear));
                s.Append(sparkle.DOScale(0f, 0.35f).SetEase(Ease.InBack));
                s.AppendInterval(0.6f + i * 0.2f);
                _loops.Add(s);
            }
        }

        private void StopLoops()
        {
            foreach (Tween t in _loops) t?.Kill();
            _loops.Clear();
            _iconPunch?.Kill();
            if (m_Icon != null && _initialized)
            {
                m_Icon.rectTransform.anchoredPosition = _iconHome;
                m_Icon.rectTransform.localScale = Vector3.one;
            }
        }

        private void OnDestroy()
        {
            StopLoops();
            _showTween?.Kill();
        }
    }
}
