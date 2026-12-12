using System.Collections.Generic;
using PTL.Framework;
using PTL.Framework.Services;

namespace Loadout
{
    /// <summary>
    /// Finds which loadout items a progression change unlocked: snapshot before, diff after. Unlock
    /// rules stay in <see cref="ILoadoutService.IsUnlocked"/>; this only compares its answers, so any
    /// progression-driven unlock type (arena clear, level reached, future ones) is picked up.
    /// </summary>
    public class LoadoutUnlockTracker
    {
        private readonly ILoadoutService _loadout;
        private readonly HashSet<LoadoutItemSO> _before = new();

        private LoadoutUnlockTracker(ILoadoutService loadout)
        {
            _loadout = loadout;
            ForEachItem(item =>
            {
                if (_loadout.IsUnlocked(item)) _before.Add(item);
            });
        }

        /// <summary>Snapshots what is unlocked now. Returns null without a loadout service.</summary>
        public static LoadoutUnlockTracker Snapshot()
        {
            ILoadoutService loadout = ServiceLocator.GetLoadoutService();
            return loadout != null ? new LoadoutUnlockTracker(loadout) : null;
        }

        /// <summary>
        /// Items unlocked since the snapshot, in catalog order (characters, floaties, weapons). Leaves out
        /// Training Ground level-reached items: the FTUE hands those over itself, mid-drill.
        /// </summary>
        public List<LoadoutItemSO> NewlyUnlocked()
        {
            IProgression progression = ServiceLocator.GetProgressionService();
            var result = new List<LoadoutItemSO>();
            ForEachItem(item =>
            {
                if (_before.Contains(item) || !_loadout.IsUnlocked(item)) return;
                if (item.Unlock == UnlockType.LevelReached && progression != null && progression.IsTrainingArena(item.ArenaIndex)) return;
                result.Add(item);
            });
            return result;
        }

        private void ForEachItem(System.Action<LoadoutItemSO> action)
        {
            foreach (LoadoutItemSO item in _loadout.Characters) if (item != null) action(item);
            foreach (LoadoutItemSO item in _loadout.Floaties) if (item != null) action(item);
            foreach (LoadoutItemSO item in _loadout.Weapons) if (item != null) action(item);
        }
    }
}
