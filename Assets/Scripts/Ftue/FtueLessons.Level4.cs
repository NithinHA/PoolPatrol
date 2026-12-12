using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Ftue
{
    // Drill 4 - Final Drill: pick a weapon, then a normal, unguided level. Lives are real again.
    public static partial class FtueLessons
    {
        private static IEnumerator L4_Briefing(FtueDirector f)
        {
            yield return f.Banner("FINAL DRILL", f.Config != null ? f.Config.Training.Title : "No Hand-Holding");

            yield return f.Say("This is it, rookie. Pass this drill and you're a real member of the Pool Patrol.");

            var options = new List<(string, Sprite)>();
            var items = new List<Loadout.WeaponDefinitionSO>();
            if (f.PistolItem != null) { options.Add(("Pistol", f.PistolItem.Icon)); items.Add(f.PistolItem); }
            if (f.ShotgunItem != null) { options.Add(("Shotgun", f.ShotgunItem.Icon)); items.Add(f.ShotgunItem); }

            if (items.Count > 1)
            {
                yield return f.Say("First, pick your weapon.");
                var picked = new int[1];
                yield return f.Choose("CHOOSE YOUR WEAPON", options, picked);
                f.EquipWeapon(items[picked[0]]);
                yield return f.Say($"Good choice! You can swap gear any time from the {K("Loadout")} screen.",
                    f.HudWeapon != null ? FtueTarget.Ui(f.HudWeapon, 10f, circle: true) : default);
            }

            yield return f.Say($"No hints, no safety net: lose every life and you {K("restart")} this drill. " +
                               "The Goddess may show up too - use your gems!",
                f.HudLives != null ? FtueTarget.Ui(f.HudLives) : default);
            yield return f.Say($"Clear the pool to earn your {K("Pool Patrol badge")}. Good luck!");
        }

        private static IEnumerator L4_Outro(FtueDirector f)
        {
            yield return f.Say("That's how it's done! Welcome to the Pool Patrol, lifeguard.");
            yield return f.Say($"The {K(f.NextArenaName)} needs you. Go show those ducks who's in charge!");
        }
    }
}
