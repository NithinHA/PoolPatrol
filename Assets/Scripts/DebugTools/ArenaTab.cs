#if UNITY_EDITOR || DEVELOPMENT_BUILD
using PTL.Framework;
using PTL.Framework.Services;
using SpawningLogic;

namespace DebugTools
{
    /// <summary>
    /// Saved arena / level progress. Every change is written to the real save (through
    /// <see cref="IProgression"/>), so the reset buttons here are how to undo it.
    /// </summary>
    public class ArenaTab : DebugTab
    {
        public override string Title => "Arena";

        private bool[] _expanded;

        public override void Draw(DebugPanel ui)
        {
            IProgression progression = ServiceLocator.GetProgressionService();
            if (progression == null)
            {
                ui.Label("Progression service not available (start from the Bootstrap scene).");
                return;
            }

            int arenaCount = progression.ArenaCount;
            if (_expanded == null || _expanded.Length != arenaCount)
                _expanded = new bool[arenaCount];

            ui.Hint("Changes save immediately. Loadout items tied to clears follow the new progress (items already owned stay owned). The menu refreshes the next time it opens.");

            ui.Header("All arenas");
            ui.BeginRow();
            if (ui.ConfirmButton("Complete all", "arena_all_complete"))
            {
                for (int a = 0; a < arenaCount; a++)
                    SetArena(progression, a, true);
                ui.Notify("All levels marked complete.");
            }
            if (ui.ConfirmButton("Reset all", "arena_all_reset"))
            {
                for (int a = 0; a < arenaCount; a++)
                    ResetArena(progression, a);
                ui.Notify("All level progress reset (including Training).");
            }
            ui.EndRow();
            if (progression.TrainingArenaIndex >= 0 && ui.ConfirmButton("Reset all except Training", "arena_reset_keep_training"))
            {
                for (int a = 0; a < arenaCount; a++)
                    if (!progression.IsTrainingArena(a))
                        ResetArena(progression, a);
                ui.Notify("Level progress reset (Training kept).");
            }

            for (int a = 0; a < arenaCount; a++)
                DrawArena(ui, progression, a);
        }

        private void DrawArena(DebugPanel ui, IProgression progression, int arena)
        {
            ArenaDefinitionSO definition = progression.GetArenaDefinition(arena);
            if (definition == null)
                return;

            int levelCount = definition.LevelCount;
            int completed = 0;
            for (int l = 0; l < levelCount; l++)
                if (progression.IsLevelCompleted(arena, l))
                    completed++;

            string tags = (progression.IsTrainingArena(arena) ? " [Training]" : "")
                        + (progression.IsLevelUnlocked(arena, 0) ? "" : " [locked]");
            ui.Space(4f);
            _expanded[arena] = ui.Foldout(_expanded[arena], $"{arena}. {definition.ArenaName}  {completed}/{levelCount}{tags}");
            if (!_expanded[arena])
                return;

            ui.BeginRow();
            if (ui.Button("Complete"))
            {
                SetArena(progression, arena, true);
                ui.Notify($"{definition.ArenaName}: all levels complete.");
            }
            if (ui.Button("Unlock", arena > 0))
            {
                // An arena unlocks once every earlier arena is complete.
                for (int a = 0; a < arena; a++)
                    SetArena(progression, a, true);
                ui.Notify($"{definition.ArenaName} unlocked (earlier arenas completed).");
            }
            if (ui.ConfirmButton("Reset", $"arena_reset_{arena}"))
            {
                ResetArena(progression, arena);
                ui.Notify($"{definition.ArenaName}: progress reset.");
            }
            ui.EndRow();

            for (int l = 0; l < levelCount; l++)
            {
                LevelProgress progress = progression.GetLevelProgress(arena, l);
                bool unlocked = progression.IsLevelUnlocked(arena, l);
                string state = progress.Completed ? "<color=#7CFC7C>✓</color>" : unlocked ? "·" : "<color=#888888>locked</color>";

                ui.BeginRow();
                ui.Label($"L{l + 1} {state}  best {progress.BestScore} / x{progress.BestStreak}");
                if (ui.Button(progress.Completed ? "Undo" : "Done", true, 68f))
                    progression.SetLevelCompleted(arena, l, !progress.Completed);
                if (ui.Button("Clear", true, 64f))
                    progression.ResetLevelProgress(arena, l);
                if (ui.Button("Play", true, 60f))
                    Play(arena, l);
                ui.EndRow();
            }
        }

        private static void SetArena(IProgression progression, int arena, bool completed)
        {
            ArenaDefinitionSO definition = progression.GetArenaDefinition(arena);
            if (definition == null)
                return;
            for (int l = 0; l < definition.LevelCount; l++)
                progression.SetLevelCompleted(arena, l, completed);
        }

        private static void ResetArena(IProgression progression, int arena)
        {
            ArenaDefinitionSO definition = progression.GetArenaDefinition(arena);
            if (definition == null)
                return;
            for (int l = 0; l < definition.LevelCount; l++)
                progression.ResetLevelProgress(arena, l);
        }

        private static void Play(int arena, int level)
        {
            GameSession.SelectedArenaIndex = arena;
            GameSession.SelectedLevelIndex = level;
            ServiceLocator.GetService<ISceneService>()?.LoadScene(Constants.SceneNames.GAME);
        }
    }
}
#endif
