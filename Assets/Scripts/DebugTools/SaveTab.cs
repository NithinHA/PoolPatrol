#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using System.Text;
using Loadout;
using PTL.Framework;
using PTL.Framework.Services;
using UnityEngine;

namespace DebugTools
{
    /// <summary>Loadout ownership / equip, Training (FTUE) state and whole-save tools.</summary>
    public class SaveTab : DebugTab
    {
        public override string Title => "Save";

        private bool _showCharacters, _showFloaties, _showWeapons;

        public override void Draw(DebugPanel ui)
        {
            ILoadoutService loadout = ServiceLocator.GetLoadoutService();
            if (loadout != null)
                DrawLoadout(ui, loadout);

            IProgression progression = ServiceLocator.GetProgressionService();
            if (progression != null && progression.TrainingArenaIndex >= 0)
                DrawTraining(ui, progression);

            DrawSaveData(ui, loadout, progression);
        }

#region Loadout

        private void DrawLoadout(DebugPanel ui, ILoadoutService loadout)
        {
            ui.Header("Loadout");
            ui.KeyValue("Equipped", $"{Name(loadout.SelectedCharacter)} · {Name(loadout.SelectedFloatie)} · {Name(loadout.SelectedWeapon)}");
            ui.Hint("Equip changes apply from the next run.");

            ui.BeginRow();
            if (ui.Button("Unlock all items"))
            {
                int granted = ForEachItem(loadout, item =>
                {
                    if (loadout.IsUnlocked(item)) return false;
                    loadout.GrantOwnership(item);
                    return true;
                });
                ui.Notify($"Granted {granted} item(s).");
            }
            if (ui.ConfirmButton("Revoke owned", "loadout_revoke_all"))
            {
                int revoked = ForEachItem(loadout, item =>
                {
                    loadout.RevokeOwnership(item);
                    return true;
                });
                ui.Notify($"Ownership cleared on {revoked} item(s).");
            }
            ui.EndRow();

            _showCharacters = ui.Foldout(_showCharacters, $"Characters ({loadout.Characters.Count})");
            if (_showCharacters)
                DrawItems(ui, loadout, loadout.Characters, loadout.SelectedCharacterIndex, loadout.SelectCharacter);

            _showFloaties = ui.Foldout(_showFloaties, $"Floaties ({loadout.Floaties.Count})");
            if (_showFloaties)
                DrawItems(ui, loadout, loadout.Floaties, loadout.SelectedFloatieIndex, loadout.SelectFloatie);

            _showWeapons = ui.Foldout(_showWeapons, $"Weapons ({loadout.Weapons.Count})");
            if (_showWeapons)
                DrawItems(ui, loadout, loadout.Weapons, loadout.SelectedWeaponIndex, loadout.SelectWeapon);
        }

        private static void DrawItems<T>(DebugPanel ui, ILoadoutService loadout, IReadOnlyList<T> items,
            int selectedIndex, Action<int> select) where T : LoadoutItemSO
        {
            for (int i = 0; i < items.Count; i++)
            {
                T item = items[i];
                if (item == null)
                    continue;

                bool unlocked = loadout.IsUnlocked(item);
                string state = i == selectedIndex ? "<color=#7CFC7C>equipped</color>"
                             : unlocked ? "unlocked" : "<color=#888888>locked</color>";

                ui.BeginRow();
                ui.Label($"{Name(item)}  <i>{item.Unlock} · {state}</i>");
                if (unlocked)
                {
                    if (ui.Button("Revoke", item.Unlock != UnlockType.Free, 78f))
                        loadout.RevokeOwnership(item);
                }
                else if (ui.Button("Grant", true, 78f))
                {
                    loadout.GrantOwnership(item);
                }
                if (ui.Button("Equip", unlocked && i != selectedIndex, 70f))
                    select(i);
                ui.EndRow();
            }
        }

        private static int ForEachItem(ILoadoutService loadout, Func<LoadoutItemSO, bool> action)
        {
            int count = 0;
            foreach (LoadoutItemSO item in AllItems(loadout))
                if (item != null && action(item))
                    count++;
            return count;
        }

        private static IEnumerable<LoadoutItemSO> AllItems(ILoadoutService loadout)
        {
            foreach (var item in loadout.Characters) yield return item;
            foreach (var item in loadout.Floaties) yield return item;
            foreach (var item in loadout.Weapons) yield return item;
        }

        private static string Name(LoadoutItemSO item)
            => item == null ? "-" : string.IsNullOrEmpty(item.DisplayName) ? item.name : item.DisplayName;

#endregion

#region Training

        private static void DrawTraining(DebugPanel ui, IProgression progression)
        {
            int arena = progression.TrainingArenaIndex;
            bool done = progression.IsArenaCompleted(arena);
            string next = progression.TryGetPendingTraining(out int level) ? $"next drill L{level + 1}" : "";

            ui.Header("Training (FTUE)");
            ui.KeyValue("State", done ? "Finished" : $"Pending · {next}");
            ui.Hint("A pending Training Ground auto-launches on the next app start.");

            int levelCount = progression.GetArenaDefinition(arena)?.LevelCount ?? 0;
            ui.BeginRow();
            if (ui.Button("Mark finished", !done))
            {
                for (int l = 0; l < levelCount; l++)
                    progression.SetLevelCompleted(arena, l, true);
                ui.Notify("Training marked finished.");
            }
            if (ui.ConfirmButton("Reset Training", "ftue_reset"))
            {
                for (int l = 0; l < levelCount; l++)
                    progression.ResetLevelProgress(arena, l);
                ui.Notify("Training reset: it will launch on the next app start.");
            }
            ui.EndRow();
        }

#endregion

#region Save data

        private static void DrawSaveData(DebugPanel ui, ILoadoutService loadout, IProgression progression)
        {
            ui.Header("Save data");
            if (ui.Button("Log save summary"))
            {
                Debug.Log(BuildSummary(loadout, progression));
                ui.Notify("Save summary written to the log.");
            }

            ui.Hint("Wipe deletes every PlayerPrefs key, then quits (services cache values until restart).");
            if (ui.ConfirmButton("Wipe ALL save data & quit", "wipe_all"))
            {
                PlayerPrefs.DeleteAll();
                PlayerPrefs.Save();
                Debug.LogWarning("[DebugPanel] All PlayerPrefs deleted. Quitting.");
#if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
#else
                Application.Quit();
#endif
            }
        }

        private static string BuildSummary(ILoadoutService loadout, IProgression progression)
        {
            var sb = new StringBuilder("[DebugPanel] Save summary\n");

            IEconomyService economy = ServiceLocator.GetEconomyService();
            if (economy != null)
                foreach (CurrencyType currency in Enum.GetValues(typeof(CurrencyType)))
                    sb.AppendLine($"  {currency}: {economy.GetBalance(currency)}");

            if (progression != null)
            {
                for (int a = 0; a < progression.ArenaCount; a++)
                {
                    var definition = progression.GetArenaDefinition(a);
                    if (definition == null) continue;
                    sb.Append($"  Arena {a} {definition.ArenaName}:");
                    for (int l = 0; l < definition.LevelCount; l++)
                    {
                        LevelProgress p = progression.GetLevelProgress(a, l);
                        sb.Append($"  L{l + 1}={(p.Completed ? "done" : "-")}({p.BestScore}/x{p.BestStreak})");
                    }
                    sb.AppendLine();
                }
            }

            if (loadout != null)
            {
                sb.AppendLine($"  Equipped: {Name(loadout.SelectedCharacter)}, {Name(loadout.SelectedFloatie)}, {Name(loadout.SelectedWeapon)}");
                sb.Append("  Unlocked:");
                foreach (LoadoutItemSO item in AllItems(loadout))
                    if (item != null && loadout.IsUnlocked(item))
                        sb.Append(' ').Append(Name(item)).Append(',');
                sb.AppendLine();
            }

            return sb.ToString();
        }

#endregion
    }
}
#endif
