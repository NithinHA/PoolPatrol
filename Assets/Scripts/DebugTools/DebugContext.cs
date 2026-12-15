#if UNITY_EDITOR || DEVELOPMENT_BUILD
using Abilities.Goddess;
using Player;
using SpawningLogic;
using UnityEngine;

namespace DebugTools
{
    /// <summary>
    /// Cached lookups of the scene objects the debug tabs act on. Scene searches are throttled to
    /// once a second while a reference is missing (e.g. in the menu, where there is no arena).
    /// </summary>
    internal static class DebugContext
    {
        private static ArenaDirector _director;
        private static LevelManager _levelManager;
        private static GoddessEncounterDirector _goddess;
        private static float _nextSearch;

        public static ArenaDirector Director
        {
            get { Refresh(); return _director; }
        }

        public static LevelManager LevelManager
        {
            get { Refresh(); return _levelManager; }
        }

        public static GoddessEncounterDirector Goddess
        {
            get { Refresh(); return _goddess; }
        }

        public static PlayerController Player => PlayerController.Local;

        private static void Refresh()
        {
            if (_director != null && _levelManager != null && _goddess != null)
                return;
            if (Time.unscaledTime < _nextSearch)
                return;

            _nextSearch = Time.unscaledTime + 1f;
            if (_director == null)
                _director = Object.FindFirstObjectByType<ArenaDirector>();
            if (_levelManager == null)
                _levelManager = Object.FindFirstObjectByType<LevelManager>();
            if (_goddess == null)
                _goddess = Object.FindFirstObjectByType<GoddessEncounterDirector>();
        }
    }
}
#endif
