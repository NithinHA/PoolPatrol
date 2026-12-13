using System.Collections.Generic;
using SpawningLogic;
using UnityEngine;

namespace PTL.Framework.Services
{
    public class ProgressionService : IProgression
    {
        private const string PROGRESS_KEY_PREFIX = "Arena_{0}_Level_{1}";
        private const string BEST_SCORE_SUFFIX   = "_BestScore";
        private const string BEST_STREAK_SUFFIX  = "_BestStreak";

        private readonly List<ArenaDefinitionSO> _arenas;

        public ProgressionService(List<ArenaDefinitionSO> arenas)
        {
            _arenas = arenas;
        }

        public int ArenaCount => _arenas.Count;

        public int TrainingArenaIndex { get; private set; } = -1;

        public void Start()
        {
            TrainingArenaIndex = _arenas.FindIndex(a => a != null && a.IsTraining);

            // Registered before the loadout service, so arena-clear / level-reached unlocks it
            // restores already see the migrated keys.
            ProgressSaveMigration.Run(TrainingArenaIndex,
                TrainingArenaIndex >= 0 ? _arenas[TrainingArenaIndex].LevelCount : 0);
        }

        public bool IsTrainingArena(int arenaIndex) => arenaIndex >= 0 && arenaIndex == TrainingArenaIndex;

        public bool TryGetPendingTraining(out int levelIndex)
        {
            levelIndex = 0;
            if (TrainingArenaIndex < 0 || IsArenaCompleted(TrainingArenaIndex))
                return false;

            var arena = _arenas[TrainingArenaIndex];
            for (int i = 0; i < arena.LevelCount; i++)
            {
                if (!IsLevelCompleted(TrainingArenaIndex, i))
                {
                    levelIndex = i;
                    return true;
                }
            }
            return false;
        }
        public void OnDestroy() { }

        public bool IsLevelUnlocked(int arenaIndex, int levelIndex)
        {
            if (arenaIndex == 0 && levelIndex == 0) return true;
            if (levelIndex > 0)
                return IsLevelCompleted(arenaIndex, levelIndex - 1);
            return arenaIndex > 0 && IsArenaCompleted(arenaIndex - 1);
        }

        public void CompleteLevel(int arenaIndex, int levelIndex)
        {
            PlayerPrefs.SetInt(ProgressKey(arenaIndex, levelIndex), 1);
            PlayerPrefs.Save();
        }

        public void SetLevelCompleted(int arenaIndex, int levelIndex, bool completed)
        {
            string key = ProgressKey(arenaIndex, levelIndex);
            if (completed)
                PlayerPrefs.SetInt(key, 1);
            else
                PlayerPrefs.DeleteKey(key);
            PlayerPrefs.Save();
        }

        public void ResetLevelProgress(int arenaIndex, int levelIndex)
        {
            string key = ProgressKey(arenaIndex, levelIndex);
            PlayerPrefs.DeleteKey(key);
            PlayerPrefs.DeleteKey(key + BEST_SCORE_SUFFIX);
            PlayerPrefs.DeleteKey(key + BEST_STREAK_SUFFIX);
            PlayerPrefs.Save();
        }

        public LevelWinResult RecordLevelWin(int arenaIndex, int levelIndex, int score, int streak)
        {
            // Read the "before" state first: both milestones are one-time, and completion flags never
            // revert, so "was not done before, is done now" fires exactly once per level / arena.
            bool firstClear       = !IsLevelCompleted(arenaIndex, levelIndex);
            bool arenaWasComplete = IsArenaCompleted(arenaIndex);

            string key = ProgressKey(arenaIndex, levelIndex);
            PlayerPrefs.SetInt(key, 1);

            bool newBestScore = score > PlayerPrefs.GetInt(key + BEST_SCORE_SUFFIX, 0);
            if (newBestScore)
                PlayerPrefs.SetInt(key + BEST_SCORE_SUFFIX, score);

            bool newBestStreak = streak > PlayerPrefs.GetInt(key + BEST_STREAK_SUFFIX, 0);
            if (newBestStreak)
                PlayerPrefs.SetInt(key + BEST_STREAK_SUFFIX, streak);

            PlayerPrefs.Save();

            bool arenaCompleted = !arenaWasComplete && IsArenaCompleted(arenaIndex);
            return new LevelWinResult(firstClear, arenaCompleted, newBestScore, newBestStreak);
        }

        public LevelProgress GetLevelProgress(int arenaIndex, int levelIndex)
        {
            string key = ProgressKey(arenaIndex, levelIndex);
            return new LevelProgress(
                PlayerPrefs.GetInt(key, 0) == 1,
                PlayerPrefs.GetInt(key + BEST_SCORE_SUFFIX, 0),
                PlayerPrefs.GetInt(key + BEST_STREAK_SUFFIX, 0));
        }

        public int GetHighestUnlockedArena()
        {
            for (int i = _arenas.Count - 1; i >= 0; i--)
            {
                if (IsLevelUnlocked(i, 0)) return i;
            }
            return 0;
        }

        public int GetHighestUnlockedLevel(int arenaIndex)
        {
            var arena = _arenas[arenaIndex];
            for (int i = arena.LevelCount - 1; i >= 0; i--)
            {
                if (IsLevelUnlocked(arenaIndex, i)) return i;
            }
            return 0;
        }

        public ArenaSpawnConfigSO GetLevelConfig(int arenaIndex, int levelIndex)
        {
            if (arenaIndex < 0 || arenaIndex >= _arenas.Count || _arenas[arenaIndex] == null)
                return null;
            var levels = _arenas[arenaIndex].Levels;
            return levelIndex >= 0 && levelIndex < levels.Count ? levels[levelIndex] : null;
        }

        public ArenaDefinitionSO GetArenaDefinition(int arenaIndex)
        {
            return _arenas[arenaIndex];
        }

        public bool IsLevelCompleted(int arenaIndex, int levelIndex)
        {
            return PlayerPrefs.GetInt(ProgressKey(arenaIndex, levelIndex), 0) == 1;
        }

        public bool IsArenaCompleted(int arenaIndex)
        {
            if (arenaIndex < 0 || arenaIndex >= _arenas.Count)
                return false;

            var arena = _arenas[arenaIndex];
            return arena.LevelCount > 0 && IsLevelCompleted(arenaIndex, arena.LevelCount - 1);
        }

        private static string ProgressKey(int arenaIndex, int levelIndex)
        {
            return string.Format(PROGRESS_KEY_PREFIX, arenaIndex, levelIndex);
        }
    }
}
