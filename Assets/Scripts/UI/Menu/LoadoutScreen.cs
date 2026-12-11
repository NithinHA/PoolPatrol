using System;
using DG.Tweening;
using PTL.Framework;
using PTL.Framework.Services;
using SpawningLogic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace UI.Menu
{
    /// <summary>
    /// Third menu screen: a guided Character → Floatie → Weapon pick. One tab at a time fills a shared
    /// card grid; each pick is applied to the floating avatar and the screen moves on to the next tab
    /// still to pick. The weapon info card shows only on the Weapon tab. Play turns green once every
    /// category has been picked (or immediately, if <see cref="m_RequirePicksEachVisit"/> is off). The
    /// grid lists unlocked items only; everything else is bought in the Shop. Selections are committed
    /// to the <see cref="ILoadoutService"/> as they change, so the last loadout is preselected next time.
    /// </summary>
    public class LoadoutScreen : MonoBehaviour
    {
        private enum Category { Character = 0, Floatie = 1, Weapon = 2 }

        private const int CategoryCount = 3;

        [Header("Tabs (Character, Floatie, Weapon)")]
        [SerializeField] private LoadoutTabButton[] m_Tabs = new LoadoutTabButton[CategoryCount];
        [SerializeField] private LoadoutGridUI m_Grid;

        [Header("Preview")]
        [SerializeField] private LoadoutAvatarPreview m_Avatar;
        [Tooltip("Optional: the selected character's name under the avatar.")]
        [SerializeField] private TMP_Text m_CharacterNameText;

        [Header("Weapon info")]
        [SerializeField] private WeaponInfoPanel m_WeaponInfo;

        [Header("Arena info (display only)")]
        [SerializeField] private Image m_ArenaThumbnail;
        [SerializeField] private TMP_Text m_ArenaNameText;
        [SerializeField] private TMP_Text m_LevelText;
        [SerializeField] private string m_LevelFormat = "Level {0}";

        [Header("Play")]
        [SerializeField] private Button m_PlayButton;
        [SerializeField] private Image m_PlayBackground;
        [SerializeField] private Sprite m_PlayEnabledSprite;
        [SerializeField] private Sprite m_PlayDisabledSprite;
        [Tooltip("Graphics tinted down while Play is disabled (label, icon).")]
        [SerializeField] private Graphic[] m_PlayContent;
        [SerializeField] private Color m_PlayContentDisabledColor = new(1f, 1f, 1f, 0.6f);

        [Header("Navigation")]
        [SerializeField] private Button m_BackButton;

        [Header("Flow")]
        [Tooltip("On: Play stays grey until the player has picked in every tab this visit (tapping the " +
                 "already-selected card counts). Off: the saved loadout is ready to play straight away.")]
        [SerializeField] private bool m_RequirePicksEachVisit = false;
        [Tooltip("Pause after a pick before moving to the next tab, so the avatar reaction is seen.")]
        [SerializeField] private float m_AutoAdvanceDelay = 0.45f;

        private readonly bool[] _picked = new bool[CategoryCount];
        private ILoadoutService _loadout;
        private Action _onPlay;
        private Action _onBack;
        private Category _tab;
        private Tween _advanceTween;
        private Tween _playPulse;
        private bool _playReady;
        private bool _wired;

        // _picked: categories the player has picked in during this visit. Drives the tab ticks, the
        // auto-advance, and (when picks are required) whether Play is enabled.
        private bool PlayReady => !m_RequirePicksEachVisit || (_picked[0] && _picked[1] && _picked[2]);

        public void Bind(Action onPlay, Action onBack)
        {
            _onPlay = onPlay;
            _onBack = onBack;

            if (m_PlayButton != null)
            {
                m_PlayButton.onClick.RemoveAllListeners();
                m_PlayButton.onClick.AddListener(() =>
                {
                    if (PlayReady) _onPlay?.Invoke();
                });
            }
            if (m_BackButton != null)
            {
                m_BackButton.onClick.RemoveAllListeners();
                m_BackButton.onClick.AddListener(() => _onBack?.Invoke());
            }
        }

        /// <summary>
        /// Called by the navigator as the screen slides in. Shows the saved loadout on the avatar, the
        /// chosen arena and level, and opens the Character tab.
        /// </summary>
        public void Show(int arenaIndex, int levelIndex)
        {
            _loadout = ServiceLocator.GetLoadoutService();
            if (_loadout == null)
            {
                Debug.LogWarning("[LoadoutScreen] No LoadoutService registered.");
                return;
            }

            WireOnce();
            _advanceTween?.Kill();

            for (int i = 0; i < CategoryCount; i++)
            {
                _picked[i] = false;
                if (Tab(i) != null) Tab(i).SetDone(false, false);
            }

            ShowArena(arenaIndex, levelIndex);

            if (m_Avatar != null)
            {
                m_Avatar.SetCharacter(_loadout.SelectedCharacter?.HeadSprite);
                m_Avatar.SetFloatie(_loadout.SelectedFloatie?.BodySprite);
                m_Avatar.SetWeapon(_loadout.SelectedWeapon?.Icon);
            }
            UpdateCharacterName();

            SelectTab(Category.Character, false);
            RefreshPlay(false);
        }

        private void WireOnce()
        {
            if (_wired) return;
            _wired = true;

            for (int i = 0; i < CategoryCount; i++)
            {
                Category captured = (Category)i;
                if (Tab(i) != null) Tab(i).Bind(() => SelectTab(captured, true));
            }
            if (m_Grid != null) m_Grid.OnPicked += OnPicked;
        }

        private LoadoutTabButton Tab(int i) => m_Tabs != null && i < m_Tabs.Length ? m_Tabs[i] : null;

#region Tabs and picking

        private void SelectTab(Category tab, bool animate)
        {
            _advanceTween?.Kill();
            _tab = tab;

            for (int i = 0; i < CategoryCount; i++)
                if (Tab(i) != null) Tab(i).SetSelected(i == (int)tab, animate);

            if (m_Grid != null)
            {
                switch (tab)
                {
                    case Category.Character:
                        m_Grid.Show(_loadout.Characters, _loadout.IsCharacterUnlocked, _loadout.SelectedCharacterIndex);
                        break;
                    case Category.Floatie:
                        m_Grid.Show(_loadout.Floaties, _loadout.IsFloatieUnlocked, _loadout.SelectedFloatieIndex);
                        break;
                    case Category.Weapon:
                        m_Grid.Show(_loadout.Weapons, _loadout.IsWeaponUnlocked, _loadout.SelectedWeaponIndex);
                        break;
                }
            }

            if (m_WeaponInfo != null)
            {
                if (tab == Category.Weapon) m_WeaponInfo.Show(_loadout.SelectedWeapon, animate);
                else m_WeaponInfo.Hide(animate);
            }
        }

        private void OnPicked(int index)
        {
            switch (_tab)
            {
                case Category.Character:
                    _loadout.SelectCharacter(index);
                    if (m_Avatar != null) m_Avatar.SetCharacter(_loadout.SelectedCharacter?.HeadSprite);
                    UpdateCharacterName();
                    break;
                case Category.Floatie:
                    _loadout.SelectFloatie(index);
                    if (m_Avatar != null) m_Avatar.SetFloatie(_loadout.SelectedFloatie?.BodySprite);
                    break;
                case Category.Weapon:
                    _loadout.SelectWeapon(index);
                    if (m_Avatar != null) m_Avatar.SetWeapon(_loadout.SelectedWeapon?.Icon);
                    if (m_WeaponInfo != null) m_WeaponInfo.Show(_loadout.SelectedWeapon, true);
                    break;
            }

            if (m_Avatar != null) m_Avatar.PlayChangeReaction();
            if (m_Grid != null) m_Grid.SetSelected(index, true);

            int t = (int)_tab;
            _picked[t] = true;
            if (Tab(t) != null) Tab(t).SetDone(true, true);
            RefreshPlay(true);

            // Move on to the next tab still to pick this visit. Going back to change an earlier pick
            // doesn't drag the player forward again once everything after it is done.
            _advanceTween?.Kill();
            for (int next = t + 1; next < CategoryCount; next++)
            {
                if (_picked[next]) continue;
                Category target = (Category)next;
                _advanceTween = DOVirtual.DelayedCall(m_AutoAdvanceDelay, () => SelectTab(target, true), true);
                break;
            }
        }

#endregion

        private void UpdateCharacterName()
        {
            if (m_CharacterNameText != null)
                m_CharacterNameText.text = _loadout.SelectedCharacter != null ? _loadout.SelectedCharacter.DisplayName : string.Empty;
        }

        private void ShowArena(int arenaIndex, int levelIndex)
        {
            IProgression progression = ServiceLocator.GetProgressionService();
            ArenaDefinitionSO arena = progression?.GetArenaDefinition(arenaIndex);

            if (m_ArenaNameText != null) m_ArenaNameText.text = arena != null ? arena.ArenaName : string.Empty;
            if (m_LevelText != null) m_LevelText.text = string.Format(m_LevelFormat, levelIndex + 1);
            if (m_ArenaThumbnail != null)
            {
                m_ArenaThumbnail.sprite = arena != null ? arena.CardPreview : null;
                m_ArenaThumbnail.enabled = m_ArenaThumbnail.sprite != null;
            }
        }

        private void RefreshPlay(bool animate)
        {
            bool ready = PlayReady;
            bool changed = ready != _playReady;
            _playReady = ready;

            if (m_PlayButton != null) m_PlayButton.interactable = ready;
            if (m_PlayBackground != null)
            {
                Sprite target = ready ? m_PlayEnabledSprite : m_PlayDisabledSprite;
                if (target != null) m_PlayBackground.sprite = target;
            }
            if (m_PlayContent != null)
                foreach (Graphic g in m_PlayContent)
                    if (g != null) g.color = ready ? Color.white : m_PlayContentDisabledColor;

            if (m_PlayButton == null) return;
            Transform play = m_PlayButton.transform;

            if (!ready)
            {
                _playPulse?.Kill();
                play.DOKill();
                play.localScale = Vector3.one;
                return;
            }

            if (!changed && _playPulse != null && _playPulse.IsActive()) return;

            _playPulse?.Kill();
            play.DOKill();
            play.localScale = Vector3.one;

            // Pop as it turns green, then breathe gently to invite the tap. (Infinite loops can't be
            // nested in a Sequence, so the breath is chained on completion.)
            if (animate && changed)
                _playPulse = play.DOPunchScale(Vector3.one * 0.15f, 0.45f, 6, 0.5f).SetUpdate(true).OnComplete(StartPlayBreath);
            else
                StartPlayBreath();
        }

        private void StartPlayBreath()
        {
            if (m_PlayButton == null) return;
            Transform play = m_PlayButton.transform;
            play.localScale = Vector3.one;
            _playPulse = play.DOScale(1.04f, 0.8f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetUpdate(true);
        }

        private void OnDisable()
        {
            _advanceTween?.Kill();
            _playPulse?.Kill();
            if (m_PlayButton != null)
            {
                m_PlayButton.transform.DOKill();
                m_PlayButton.transform.localScale = Vector3.one;
            }
            _playReady = false;
        }

        private void OnDestroy()
        {
            _advanceTween?.Kill();
            _playPulse?.Kill();
            if (m_Grid != null) m_Grid.OnPicked -= OnPicked;
        }
    }
}
