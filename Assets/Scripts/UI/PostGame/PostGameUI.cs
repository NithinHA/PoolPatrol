using System.Text;
using DG.Tweening;
using Economy;
using PTL.Framework;
using PTL.Framework.Services;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace UI.PostGame
{
    /// <summary>
    /// End-of-level panel shown by <see cref="LevelManager"/> on win or loss. Shows the run's stats
    /// (score, highest streak, coins earned with their breakdown) and offers Retry (reloads the Game
    /// scene with the same arena/level from <see cref="GameSession"/>) or Main Menu.
    ///
    /// A won Training Ground drill keeps the story moving instead: one button, "Next Drill" into the
    /// next training level, or "Continue" to the main menu after the last one (which has just
    /// unlocked the first real arena).
    /// </summary>
    public class PostGameUI : MonoBehaviour
    {
        [SerializeField] private GameObject m_Root;
        [SerializeField] private TMP_Text m_TitleText;
        [SerializeField] private Button m_RetryButton;
        [SerializeField] private Button m_MainMenuButton;

        [Header("Run stats (optional)")]
        [SerializeField] private TMP_Text m_ScoreText;
        [SerializeField] private TMP_Text m_StreakText;
        [SerializeField] private TMP_Text m_CoinsText;
        [Tooltip("Where the coins came from: conversion, bonuses, pouches.")]
        [SerializeField] private TMP_Text m_CoinBreakdownText;

        [Header("Count-up")]
        [SerializeField] private float m_CountDuration = 0.8f;

        [Header("Unlocks")]
        [Tooltip("Unscaled seconds after the panel opens before the reward screen shows what this win unlocked.")]
        [SerializeField] private float m_UnlockDelay = 0.5f;

        private Sequence _countSequence;

        // Set for a won training drill: what the primary (Retry) button does instead of retrying.
        private System.Action _primaryAction;
        private TMP_Text _retryLabel;
        private string _retryLabelDefault;

        private void Awake()
        {
            m_RetryButton.onClick.AddListener(Retry);
            m_MainMenuButton.onClick.AddListener(GoToMainMenu);
            m_Root.SetActive(false);

            _retryLabel = m_RetryButton.GetComponentInChildren<TMP_Text>(true);
            _retryLabelDefault = _retryLabel != null ? _retryLabel.text : "Retry";
        }

        private void OnDestroy() => _countSequence?.Kill();

        public void Show(bool won, RunSummary summary)
        {
            m_TitleText.text = won ? "Level Complete!" : "Game Over";
            _primaryAction = null;
            SetPrimaryLabel(_retryLabelDefault);
            m_MainMenuButton.gameObject.SetActive(true);

            if (m_StreakText != null)
                m_StreakText.text = $"Highest Streak  {summary.HighestStreak}";
            if (m_CoinBreakdownText != null)
                m_CoinBreakdownText.text = Breakdown(summary);

            if (won)
                ApplyTrainingFlow();

            m_Root.SetActive(true);
            CountUp(summary);

            if (won)
                ShowUnlocks(summary);
        }

        /// <summary>
        /// Celebrates the loadout items this win unlocked on the reward screen, over this panel. It
        /// blocks the buttons until dismissed, so the player sees the unlock before moving on.
        /// </summary>
        private void ShowUnlocks(RunSummary summary)
        {
            if (summary.NewUnlocks == null || summary.NewUnlocks.Count == 0)
                return;
            IRewardService rewards = ServiceLocator.GetRewardService();
            if (rewards == null)
                return;

            string subtitle = UI.Reward.RewardRequest.DefaultSubtitle;
            IProgression progression = ServiceLocator.GetProgressionService();
            foreach (Loadout.LoadoutItemSO item in summary.NewUnlocks)
            {
                if (item.Unlock != Loadout.UnlockType.ArenaClear || progression == null
                    || item.ArenaIndex < 0 || item.ArenaIndex >= progression.ArenaCount)
                    continue;
                // Description holds the player-facing name ("Shallow End"); ArenaName is the asset's id.
                SpawningLogic.ArenaDefinitionSO arena = progression.GetArenaDefinition(item.ArenaIndex);
                string arenaName = !string.IsNullOrEmpty(arena.Description) ? arena.Description : arena.ArenaName;
                if (!string.IsNullOrEmpty(arenaName))
                    subtitle = $"{arenaName} cleared! {subtitle}";
                break;
            }

            var request = UI.Reward.RewardRequest.ForItems(summary.NewUnlocks, UI.Reward.RewardKind.Unlocked, subtitle);
            request.Delay = m_UnlockDelay;
            rewards.Show(request);
        }

        /// <summary>Rolls score and coins up from zero. Unscaled, since the run has just ended.</summary>
        private void CountUp(RunSummary summary)
        {
            _countSequence?.Kill();
            SetScore(0, summary.NewBestScore);
            SetCoins(0);

            int score = 0, coins = 0;
            _countSequence = DOTween.Sequence().SetUpdate(true)
                .Append(DOTween.To(() => score, v => SetScore(score = v, summary.NewBestScore), summary.Score, m_CountDuration))
                .Append(DOTween.To(() => coins, v => SetCoins(coins = v), summary.CoinsEarned, m_CountDuration * 0.6f));
        }

        private void SetScore(int value, bool newBest)
        {
            if (m_ScoreText != null)
                m_ScoreText.text = newBest ? $"Score  {value}   NEW BEST!" : $"Score  {value}";
        }

        private void SetCoins(int value)
        {
            if (m_CoinsText != null)
                m_CoinsText.text = $"Coins Earned  +{value}";
        }

        private static string Breakdown(RunSummary summary)
        {
            RunPayout payout = summary.Payout;
            var sb = new StringBuilder();
            AppendLine(sb, summary.Won ? "Score" : "Score (reduced)", payout.ScoreConversion);
            AppendLine(sb, "Level clear", payout.LevelClearBonus);
            AppendLine(sb, "First clear", payout.FirstClearBonus);
            AppendLine(sb, "Arena complete", payout.ArenaCompletionBonus);
            AppendLine(sb, "Coin pouches", summary.PouchCoins);
            return sb.ToString().TrimEnd();
        }

        private static void AppendLine(StringBuilder sb, string label, int amount)
        {
            if (amount > 0)
                sb.Append(label).Append("  +").Append(amount).Append('\n');
        }

        /// <summary>
        /// Rewires the panel for a won Training Ground drill: the run continues straight into the
        /// next drill, or - after the last one - back to the menu with the next arena now open.
        /// </summary>
        private void ApplyTrainingFlow()
        {
            IProgression progression = ServiceLocator.GetProgressionService();
            int arena = GameSession.SelectedArenaIndex;
            int level = GameSession.SelectedLevelIndex;
            if (progression == null || !progression.IsTrainingArena(arena))
                return;

            bool isLastDrill = level >= progression.GetArenaDefinition(arena).LevelCount - 1;

            // One button left: centre it where the pair used to sit.
            Transform retry = m_RetryButton.transform, menu = m_MainMenuButton.transform;
            if (menu.gameObject.activeSelf)
                retry.position = new Vector3((retry.position.x + menu.position.x) * 0.5f, retry.position.y, retry.position.z);
            m_MainMenuButton.gameObject.SetActive(false);

            if (isLastDrill)
            {
                m_TitleText.text = "Training Complete!";
                SetPrimaryLabel("Continue");
                // The water wipe makes arriving in the menu, next arena open, feel like the reward.
                _primaryAction = () => LoadScene(Constants.SceneNames.MENU, m_RetryButton);

                if (m_CoinBreakdownText != null && arena + 1 < progression.ArenaCount)
                {
                    string next = progression.GetArenaDefinition(arena + 1).Description;
                    m_CoinBreakdownText.text = $"<color=#FFD54A>{next} unlocked!</color>\n" + m_CoinBreakdownText.text;
                }
            }
            else
            {
                m_TitleText.text = "Drill Complete!";
                SetPrimaryLabel("Next Drill");
                _primaryAction = () =>
                {
                    GameSession.SelectedLevelIndex = level + 1;
                    LoadScene(Constants.SceneNames.GAME, m_RetryButton);
                };
            }
        }

        private void SetPrimaryLabel(string text)
        {
            if (_retryLabel != null) _retryLabel.text = text;
        }

        private void Retry()
        {
            if (_primaryAction != null)
            {
                System.Action action = _primaryAction;
                _primaryAction = null;     // one press only
                action();
                return;
            }
            ServiceLocator.GetService<ISceneService>().LoadScene(Constants.SceneNames.GAME);
        }

        /// <summary>Water-wipe into <paramref name="sceneName"/> when the transition canvas exists.</summary>
        private static void LoadScene(string sceneName, Button origin)
        {
            UI.Transition.SceneTransitionController transition = UI.Transition.SceneTransitionController.Instance;
            if (transition != null)
            {
                Vector2 from = origin != null ? (Vector2)origin.transform.position
                    : new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
                transition.TransitionToScene(sceneName, from);
            }
            else
            {
                ServiceLocator.GetService<ISceneService>().LoadScene(sceneName);
            }
        }

        private void GoToMainMenu()
        {
            ServiceLocator.GetService<ISceneService>().LoadScene(Constants.SceneNames.MENU);
        }
    }
}
