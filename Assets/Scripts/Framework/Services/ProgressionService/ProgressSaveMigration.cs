using UnityEngine;

namespace PTL.Framework.Services
{
    /// <summary>
    /// One-time upgrade of level progress saved before the Training Ground existed.
    ///
    /// Progress is keyed by arena <i>position</i> (<c>Arena_{a}_Level_{l}</c>), so inserting the
    /// Training Ground at the front of the arena list would otherwise hand an existing player's
    /// Shallow End progress to Training, and so on down the list. For a save that predates it, this
    /// shifts every arena at or after the Training Ground's slot up by one and marks Training as
    /// finished (that player already knows how to play, and must not be auto-launched into it).
    /// A brand-new install has nothing to shift and is simply stamped with the current version.
    /// </summary>
    public static class ProgressSaveMigration
    {
        private const string VERSION_KEY = "Progress_SaveVersion";

        /// <summary>v2: Training Ground inserted ahead of the original arenas.</summary>
        private const int CURRENT_VERSION = 2;

        private const string LEVEL_KEY = "Arena_{0}_Level_{1}";
        private static readonly string[] Suffixes = { "", "_BestScore", "_BestStreak" };

        // Generous bounds for the legacy layout (it shipped with 4 arenas of up to 5 levels).
        private const int MAX_ARENAS = 12;
        private const int MAX_LEVELS = 10;

        // Keys that only exist once someone has played or bought something.
        private static readonly string[] LegacyMarkers =
            { "Economy_Coins", "Loadout_Character", "Loadout_Floatie", "Loadout_Weapon" };

        public static void Run(int trainingArenaIndex, int trainingLevelCount)
        {
            if (PlayerPrefs.GetInt(VERSION_KEY, 1) >= CURRENT_VERSION)
                return;

            if (trainingArenaIndex >= 0 && HasLegacyData())
            {
                ShiftArenas(trainingArenaIndex);
                for (int level = 0; level < trainingLevelCount; level++)
                    PlayerPrefs.SetInt(Key(trainingArenaIndex, level), 1);

                Debug.Log($"[ProgressSaveMigration] Moved existing level progress past the Training Ground (slot {trainingArenaIndex}) and marked Training as complete.");
            }

            // Without a Training Ground there is nothing to make room for; stamp the version only
            // once one exists, so adding it later still migrates.
            if (trainingArenaIndex >= 0)
            {
                PlayerPrefs.SetInt(VERSION_KEY, CURRENT_VERSION);
                PlayerPrefs.Save();
            }
        }

        private static bool HasLegacyData()
        {
            foreach (string marker in LegacyMarkers)
                if (PlayerPrefs.HasKey(marker))
                    return true;

            for (int arena = 0; arena < MAX_ARENAS; arena++)
                for (int level = 0; level < MAX_LEVELS; level++)
                    if (PlayerPrefs.HasKey(Key(arena, level)))
                        return true;

            return false;
        }

        /// <summary>Moves arena <c>a</c> to <c>a + 1</c> for every a ≥ <paramref name="from"/>, top-down so nothing is overwritten.</summary>
        private static void ShiftArenas(int from)
        {
            for (int arena = MAX_ARENAS - 1; arena >= from; arena--)
            {
                for (int level = 0; level < MAX_LEVELS; level++)
                {
                    foreach (string suffix in Suffixes)
                    {
                        string oldKey = Key(arena, level) + suffix;
                        if (!PlayerPrefs.HasKey(oldKey))
                            continue;

                        PlayerPrefs.SetInt(Key(arena + 1, level) + suffix, PlayerPrefs.GetInt(oldKey));
                        PlayerPrefs.DeleteKey(oldKey);
                    }
                }
            }
        }

        private static string Key(int arena, int level) => string.Format(LEVEL_KEY, arena, level);
    }
}
