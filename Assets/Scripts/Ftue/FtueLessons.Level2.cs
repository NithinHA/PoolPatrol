using System.Collections;
using System.Collections.Generic;
using Enemy;
using UI.Reward;
using UnityEngine;

namespace Ftue
{
    // Drill 2 - Scatter Shot: the Shotgun hand-over, its cone and shell-by-shell reload, its short
    // reach, streaks widening the cone, then the enemies that fight back (chasers, frogs).
    public static partial class FtueLessons
    {
        private static IEnumerator L2_Shotgun(FtueDirector f)
        {
            yield return f.Banner("DRILL 2", f.Config != null ? f.Config.Training.Title : "Scatter Shot");

            yield return f.Say("Welcome back, rookie! Trash loves to pile up together. Time to clear the heap.");

            f.GrantItem(f.ShotgunItem);
            if (f.ShotgunItem != null)
                yield return f.ShowReward(RewardRequest.ForItem(f.ShotgunItem, RewardKind.Unlocked));

            FtueTarget weaponHud = f.HudWeapon != null ? FtueTarget.Ui(f.HudWeapon, 10f, circle: true) : default;
            yield return f.Say($"The {K("Shotgun")} blasts a wide {K("cone")} of water. Everything inside it gets hit - " +
                               "no pinpoint aim needed.", weaponHud);
            yield return f.Say($"It holds {MagazineSize(f)} shells and reloads them {K("one at a time")}. " +
                               "Each dot refills on its own, so you can fire again as soon as one is back.", weaponHud);
            f.Progress(0.4f);

            var group = new List<EnemyController>();
            Vector2 centre = f.AwayFromPlayer(Vector2.right, Mathf.Min(4.5f, WeaponRange(f) * 0.55f));
            yield return f.SpawnGroup(f.IdleEnemy, FtueDirector.Cluster(centre, 3, 0.7f), group);
            yield return f.Say("Let's try it. One blast should do it.", FtueTarget.Point(centre, 1.6f));
            f.Hint($"{K("Tap")} toward the group!");
            f.ShowTap(FtueTarget.Point(centre, 0.6f));
            yield return f.WaitFor(() => FtueDirector.AllPopped(group));
            f.ClearHint();
            yield return f.Say("Three in one shot! Now you're thinking like a lifeguard.");
            f.Progress(1f);
        }

        private static IEnumerator L2_Cone(FtueDirector f)
        {
            yield return f.Say($"{K("Hold")} to aim and you'll see exactly how wide the cone is. " +
                               "Fit all the trash inside it, then release.");

            var arc = new List<EnemyController>();
            yield return f.SpawnGroup(f.IdleEnemy,
                f.ArcFacingPlayer(new Vector2(0.2f, 1f), Mathf.Min(4.5f, WeaponRange(f) * 0.55f), 4, 14f), arc);
            f.Hint("Hold, fit the trash in the cone, release!");

            bool usedHold = false;
            while (!f.Skipping && !(usedHold && FtueDirector.AllPopped(arc)))
            {
                EnemyController duck = FtueDirector.FirstAlive(arc);
                if (duck == null)
                {
                    f.Hint($"Got them! Now try it with a {K("hold")} - keep your finger down to see the cone.");
                    yield return f.SpawnGroup(f.IdleEnemy,
                        f.ArcFacingPlayer(new Vector2(-1f, 0.3f), Mathf.Min(4.5f, WeaponRange(f) * 0.55f), 3, 12f), arc);
                    continue;
                }

                f.ShowHold(FtueTarget.World(duck.transform));
                int before = f.ShotCount;
                yield return f.WaitFor(() => f.ShotCount > before || FtueDirector.AllPopped(arc));
                if (f.ShotCount > before && f.LastShotWasHold)
                    usedHold = true;
                yield return f.Wait(0.35f);
            }
            f.ClearHint();
            f.Progress(0.3f);

            // Streaks widen the cone.
            yield return f.Say($"Here's the Shotgun's trick: the longer your {K("streak")}, the {K("wider")} the cone gets!");
            yield return BuildStreak(f, "Build a streak");
            f.Progress(0.55f);

            var wide = new List<EnemyController>();
            yield return f.SpawnGroup(f.IdleEnemy,
                f.ArcFacingPlayer(new Vector2(1f, -0.2f), Mathf.Min(4f, WeaponRange(f) * 0.5f), 5, 28f), wide);
            yield return f.Say("Your cone is wider now. Hold to see it - catch the whole line in one blast!");
            yield return PopAll(f, wide, null, hold: true);
            f.Progress(0.75f);

            // Reach: the Shotgun is short-ranged next to the Pistol.
            yield return f.Say($"One catch: the Shotgun has a {K("shorter reach")}. The ring around you shows it.",
                FtueTarget.World(f.Player.transform, WeaponRange(f)));
            Vector2 corner = FarthestCorner(f);
            Vector2 startSpot = FtueDirector.ClampToPool(-corner * 0.9f, 1.2f);
            yield return SwimTo(f, startSpot, 1.4f, "Paddle into the ring first.");
            yield return RangeDrill(f);
            f.Progress(1f);
        }

        private static IEnumerator L2_Threats(FtueDirector f)
        {
            var chaser = new List<EnemyController>();
            yield return f.Spawn(f.ChaserEnemy, f.AwayFromPlayer(new Vector2(-1f, 0.4f), 7f), chaser);
            if (chaser.Count > 0)
                yield return f.Say($"Uh-oh, a {K("Chaser")}! It swims straight for you, and every bump costs a life. " +
                                   "Blast it before it gets close!", FtueTarget.World(chaser[0].transform, 1.1f));
            f.Hint("Pop the chaser!");
            yield return PopAll(f, chaser, null);
            f.Progress(0.4f);

            var frog = new List<EnemyController>();
            yield return f.Spawn(f.ShooterEnemy, f.AwayFromPlayer(new Vector2(1f, 0.5f), 6f), frog);
            if (frog.Count > 0)
                yield return f.Say($"A {K("Frog")}! Get within its reach and it lashes out with its tongue. Keep your distance, dodge, and take it out fast.",
                    FtueTarget.World(frog[0].transform, 1.1f));
            f.Hint("Dodge the tongue and pop the frog!");
            yield return PopAll(f, frog, null);
            f.Progress(0.8f);

            yield return f.Say($"Don't worry, in training you can't run out of lives. Out on patrol, you {K("can")}!",
                f.HudLives != null ? FtueTarget.Ui(f.HudLives) : default);
            f.Progress(1f);
        }

        private static IEnumerator L2_WaveIntro(FtueDirector f)
        {
            yield return f.Say($"Last {K("wave")} of this drill - and it's a mixed bunch. Clear the pool!",
                f.HudProgress != null ? FtueTarget.Ui(f.HudProgress) : default);
        }

        private static IEnumerator L2_Outro(FtueDirector f)
        {
            yield return f.Say("That bunch didn't stand a chance!");
            yield return f.Say($"But a real lifeguard also knows where the {K("treasure")} is. " +
                               "Next drill: gems, coins... and a very special guest.");
        }
    }
}
