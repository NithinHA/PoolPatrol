#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections.Generic;
using Abilities.Goddess;
using Enemy;
using PTL.Framework;
using PTL.Framework.Services;
using SpawningLogic;

namespace DebugTools
{
    /// <summary>The run in progress: progress bar, milestones, win/lose, lives and enemies.</summary>
    public class GameplayTab : DebugTab
    {
        public override string Title => "Gameplay";

        // Used only when the level has no goddess config to read the real window from.
        private const float FALLBACK_GODDESS_WINDOW_SECONDS = 15f;

        private readonly List<EnemyController> _spawnables = new();
        private ArenaSpawnConfigSO _spawnablesFor;

        public override void Draw(DebugPanel ui)
        {
            ArenaDirector director = DebugContext.Director;
            if (director == null)
            {
                ui.Label("Not in a run (no ArenaDirector in this scene).");
                ui.Hint("Start a level from the menu, or use Arena → Play.");
                return;
            }

            DrawRun(ui, director);
            DrawGoddess(ui, director);
            DrawLives(ui);
            DrawEnemies(ui, director);
        }

        private static void DrawRun(DebugPanel ui, ArenaDirector director)
        {
            ui.Header("Run");

            IProgression progression = ServiceLocator.GetProgressionService();
            int arena = GameSession.SelectedArenaIndex;
            int level = GameSession.SelectedLevelIndex;
            string arenaName = arena < (progression?.ArenaCount ?? 0)
                ? progression.GetArenaDefinition(arena)?.ArenaName
                : null;
            ui.KeyValue("Level", $"{arenaName ?? "Arena " + arena} · L{level + 1}");

            ArenaSpawnConfigSO config = director.Config;
            int sectionCount = config != null && config.Sections != null ? config.Sections.Count : 0;
            int sectionIndex = director.CurrentSectionIndex;
            string sectionLabel = "-";
            if (config != null && sectionIndex >= 0 && sectionIndex < sectionCount)
            {
                SpawnSectionSO section = config.Sections[sectionIndex];
                string kind = section switch
                {
                    WaveSectionSO => "Wave",
                    CooldownSectionSO => "Cooldown",
                    TutorialSectionSO => "Lesson",
                    _ => section != null ? section.GetType().Name : "?",
                };
                sectionLabel = $"{sectionIndex + 1}/{sectionCount}  {kind}  <i>{(section != null ? section.name : "")}</i>";
            }

            ui.KeyValue("Section", sectionLabel);
            ui.KeyValue("Progress", $"{director.ArenaProgress * 100f:0.0}%");
            ui.KeyValue("Wave", $"{director.CurrentWave} / {director.TotalWaves}");
            ui.KeyValue("Enemies alive", director.ActiveEnemyCount.ToString());
            ui.KeyValue("State", !director.IsRunning ? "Finished" : director.IsInLesson ? "Lesson" : director.IsInWave ? "Wave (bar holds)" : "Cooldown");

            ui.Header("Progress bar");
            bool canNudge = director.IsRunning && director.IsInCooldown;
            ui.BeginRow();
            foreach (float step in new[] { 0.05f, 0.10f, 0.25f })
            {
                if (ui.Button($"+{step * 100f:0}%", canNudge) && !director.DebugAdvanceProgress(step))
                    ui.Notify("Progress can only be nudged during a cooldown.");
            }
            ui.EndRow();
            if (!canNudge && director.IsRunning)
                ui.Hint("The bar only moves during cooldowns. Use Next milestone to end a wave.");

            bool canSkip = director.IsRunning && !director.IsInLesson;
            ui.BeginRow();
            if (ui.Button("Next milestone ▶", canSkip) && director.DebugSkipSection())
                ui.Notify($"Skipped section {sectionIndex + 1}.");
            if (ui.Button("Complete arena (win)"))
                Win(ui, director);
            ui.EndRow();
            if (director.IsInLesson)
                ui.Hint("Lessons can't be skipped. Complete arena ends the level directly.");

            ui.BeginRow();
            if (ui.ConfirmButton("Lose run", "lose"))
            {
                if (DebugContext.LevelManager != null) DebugContext.LevelManager.ForceGameOver();
                else ui.Notify("No LevelManager in scene.");
            }
            if (ui.Button("Restart level"))
                ServiceLocator.GetService<ISceneService>()?.LoadScene(Constants.SceneNames.GAME);
            if (ui.Button("Menu"))
                ServiceLocator.GetService<ISceneService>()?.LoadScene(Constants.SceneNames.MENU);
            ui.EndRow();
        }

        private static void Win(DebugPanel ui, ArenaDirector director)
        {
            if (director.DebugCompleteArena())
            {
                ui.Notify("Completing arena…");
                return;
            }

            // Mid-lesson (or already finished): end the level directly.
            LevelManager levelManager = DebugContext.LevelManager;
            if (levelManager != null)
            {
                levelManager.OnLevelComplete();
                ui.Notify("Level completed.");
            }
            else
            {
                ui.Notify("No LevelManager in scene.");
            }
        }

        private static void DrawGoddess(DebugPanel ui, ArenaDirector director)
        {
            GoddessEncounterDirector encounters = DebugContext.Goddess;
            if (encounters == null)
                return;

            ui.Header("Pool Goddess");
            bool present = encounters.ActiveGoddess != null;
            if (ui.Button(present ? "Goddess is already in the pool" : "Spawn Pool Goddess",
                    !present && director.IsRunning))
                SpawnGoddess(ui, director, encounters);
            ui.Hint("The panel closes so she can surface. Swim into her to open the ability screen, or " +
                    "let her window run out to watch her leave.");
        }

        private static void SpawnGoddess(DebugPanel ui, ArenaDirector director, GoddessEncounterDirector encounters)
        {
            // The level's real availability window, so she leaves exactly as she would in a run.
            float window = director.Config != null && director.Config.Goddess != null
                ? director.Config.Goddess.AvailabilityWindow
                : FALLBACK_GODDESS_WINDOW_SECONDS;

            if (encounters.ForceEncounter(window) == null)
            {
                ui.Notify("Couldn't spawn the Goddess (already present, or no prefab assigned).");
                return;
            }

            // Her emerge animation is frozen while the panel holds the pause.
            ui.Notify("Pool Goddess spawned.");
            ui.SetOpen(false);
        }

        private static void DrawLives(DebugPanel ui)
        {
            Player.PlayerController player = DebugContext.Player;
            if (player == null || player.PlayerHealth == null)
                return;

            Player.PlayerHealth health = player.PlayerHealth;
            ui.Header("Lives");
            ui.KeyValue("Lives", $"{health.CurrentHealth} / {health.MaxHealth}" +
                                 (health.HealthFloor > 0 ? $"  (floor {health.HealthFloor})" : ""));

            ui.BeginRow();
            if (ui.Button("-1 life"))
            {
                // SetHealth never drops below 1; the last life goes through a real hit so death runs.
                if (health.CurrentHealth > 1) health.SetHealth(health.CurrentHealth - 1);
                else health.TakeDamage();
            }
            if (ui.Button("+1 life", health.CurrentHealth < health.MaxHealth))
                health.Heal(1);
            if (ui.Button("Refill", health.CurrentHealth < health.MaxHealth))
                health.Heal(health.MaxHealth);
            ui.EndRow();

            ui.BeginRow();
            if (ui.Button("Max -1", health.MaxHealth > 1))
                health.SetMaxHealth(health.MaxHealth - 1);
            if (ui.Button("Max +1"))
                health.SetMaxHealth(health.MaxHealth + 1);
            ui.EndRow();

            bool god = ui.Toggle(health.GodMode, "God mode (ignore all hits)");
            if (god != health.GodMode)
                health.GodMode = god;
        }

        private void DrawEnemies(DebugPanel ui, ArenaDirector director)
        {
            ui.Header("Enemies");

            bool spawning = ui.Toggle(director.SpawningEnabled, "Enemy spawning");
            if (spawning != director.SpawningEnabled)
                director.SpawningEnabled = spawning;
            bool rewards = ui.Toggle(director.RewardSpawningEnabled, "Gem / heart droppers");
            if (rewards != director.RewardSpawningEnabled)
                director.RewardSpawningEnabled = rewards;

            if (!director.SpawningEnabled && director.IsInWave)
                ui.Hint("A wave can't finish while spawning is off. Use Next milestone.");

            if (ui.Button($"Kill all enemies ({director.ActiveEnemyCount})"))
                director.DebugKillAllEnemies();

            CollectSpawnables(director.Config);
            if (_spawnables.Count == 0)
                return;

            ui.Label("Spawn (random clear spot):");
            foreach (EnemyController prefab in _spawnables)
            {
                ui.BeginRow();
                ui.Label(prefab.name);
                if (ui.Button("×1", true, 56f))
                    director.DebugSpawn(prefab);
                if (ui.Button("×5", true, 56f))
                    for (int i = 0; i < 5; i++)
                        director.DebugSpawn(prefab);
                ui.EndRow();
            }
        }

        /// <summary>Every distinct enemy (and reward dropper) this level's config can spawn.</summary>
        private void CollectSpawnables(ArenaSpawnConfigSO config)
        {
            if (config == _spawnablesFor)
                return;

            _spawnablesFor = config;
            _spawnables.Clear();
            if (config == null)
                return;

            if (config.Sections != null)
                foreach (SpawnSectionSO section in config.Sections)
                    if (section != null && section.EnemyBucket != null)
                        foreach (WeightedEnemy entry in section.EnemyBucket)
                            Add(entry.Prefab);

            if (config.Rewards != null)
            {
                Add(config.Rewards.GemDropperPrefab);
                Add(config.Rewards.HeartDropperPrefab);
            }
        }

        private void Add(EnemyController prefab)
        {
            if (prefab != null && !_spawnables.Contains(prefab))
                _spawnables.Add(prefab);
        }
    }
}
#endif
