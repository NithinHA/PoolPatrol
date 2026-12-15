using System.Collections;
using System.Collections.Generic;
using Enemy;
using UnityEngine;

namespace Ftue
{
    // Drill 1 - First Splash: movement, HUD, tap / hold shooting, range, Pistol streaks, drifters.
    public static partial class FtueLessons
    {
        private static IEnumerator L1_Basics(FtueDirector f)
        {
            yield return f.Banner("DRILL 1", f.Config != null ? f.Config.Training.Title : "First Splash");

            yield return f.Say($"Welcome to the {K("Pool Patrol")}, rookie! I'm Captain Splash.");
            yield return f.Say("Trash, rubber ducks and grumpy critters are flooding our pools, and you're our newest lifeguard. " +
                               "Before you patrol the Shallow End, let's run a few drills.");

            FtueTarget you = FtueTarget.World(f.Player.transform, 1.3f);
            yield return f.Say("This is you, on your trusty floatie.", you);
            yield return f.Say($"There's no paddle out here. Every shot {K("pushes you the opposite way")} - " +
                               "that's how you get around!", you);
            f.Progress(0.2f);

            // Feel the recoil once, with no target to worry about.
            Vector2 tapSpot = f.PlayerPosition + Vector2.right * 2.6f;
            f.Hint($"Tap to your {K("right")} - and watch yourself drift left.");
            f.ShowTap(FtueTarget.Point(tapSpot, 0.6f));
            yield return f.WaitForShot();
            f.HideGesture();
            yield return f.Wait(0.8f);
            f.Progress(0.4f);

            // Then steer somewhere on purpose.
            Vector2 goal = f.AwayFromPlayer(new Vector2(1f, 0.6f), 4.5f);
            yield return SwimTo(f, goal, 1.2f, $"Now steer into the {K("ring")}. Tap on the far side of you to push toward it.");
            f.Progress(0.65f);

            yield return f.Say($"Nice paddling! Remember: {K("shoot away")} from where you want to go.");

            // HUD tour.
            if (f.HudLives != null)
                yield return f.Say($"These are your {K("lives")}. Bump into anything out there or get hit and you lose one. " +
                                   "Lose them all and you're out of the pool!", FtueTarget.Ui(f.HudLives));
            if (f.HudProgress != null)
                yield return f.Say($"This bar shows how far through the level you are. {K("Fill it")} to finish.",
                    FtueTarget.Ui(f.HudProgress));
            if (f.HudScore != null)
                yield return f.Say($"Everything you clear out adds to your {K("score")}.", FtueTarget.Ui(f.HudScore));
            if (f.HudWeapon != null)
                yield return f.Say($"And this is your {K("Pistol")}. Each dot is a shot - you have {MagazineSize(f)}. " +
                                   $"Empty it and the whole clip {K("reloads at once")}, so watch the dots refill.",
                    FtueTarget.Ui(f.HudWeapon, 10f, circle: true));

            yield return f.Say($"The ring around you is your {K("range")}. Shots fizzle out past it.",
                FtueTarget.World(f.Player.transform, WeaponRange(f)));
            f.Progress(1f);
        }

        private static IEnumerator L1_Shooting(FtueDirector f)
        {
            // One easy piece of trash: tap to shoot.
            var first = new List<EnemyController>();
            yield return f.Spawn(f.IdleEnemy, f.AwayFromPlayer(Vector2.right, 4f), first);
            if (first.Count > 0)
            {
                yield return f.Say($"{K("Trash")}! Litterbugs keep tossing it in, and it just floats there waiting to be bumped into.",
                    FtueTarget.World(first[0].transform, 1.1f));
                f.Hint($"{K("Tap")} on the trash to blast it out of the pool.", FtueTarget.World(first[0].transform, 1.1f));
                yield return PopAll(f, first, null);
            }
            yield return f.Say("Splash! Right on target.");
            f.Progress(0.3f);

            // Two more, anywhere.
            var pair = new List<EnemyController>();
            yield return f.SpawnGroup(f.IdleEnemy, new[]
            {
                f.AwayFromPlayer(new Vector2(-1f, 0.7f), 4.5f),
                f.AwayFromPlayer(new Vector2(0.4f, -1f), 4f),
            }, pair);
            f.Hint("Clear these two. Just tap near one - no need to be precise.");
            yield return PopAll(f, pair, "Clear the trash");
            f.Progress(0.55f);

            // Hold to aim.
            yield return f.Say($"Want precision? {K("Press and hold")} to aim. A guide shows exactly where your shot will go.");
            yield return f.Say($"Line it up, then {K("let go")} to fire.");

            var aimed = new List<EnemyController>();
            yield return f.Spawn(f.IdleEnemy, f.AwayFromPlayer(new Vector2(0.3f, 1f), 5f), aimed);
            f.Hint("Hold, aim at the trash, then release.", aimed.Count > 0 ? FtueTarget.World(aimed[0].transform, 1.1f) : default);

            int holdShotsBefore = 0;
            bool usedHold = false;
            while (!f.Skipping && !(usedHold && FtueDirector.AllPopped(aimed)))
            {
                EnemyController duck = FtueDirector.FirstAlive(aimed);
                if (duck == null)
                {
                    // Popped with a quick tap - fair, but this one's about holding. Send another.
                    f.Hint($"Close! This time keep your finger {K("down")} for a moment before releasing.");
                    yield return f.Spawn(f.IdleEnemy, f.AwayFromPlayer(new Vector2(-0.5f, 1f), 5f), aimed);
                    continue;
                }

                f.ShowHold(FtueTarget.World(duck.transform));
                holdShotsBefore = f.ShotCount;
                yield return f.WaitFor(() => f.ShotCount > holdShotsBefore || FtueDirector.AllPopped(aimed));
                if (f.ShotCount > holdShotsBefore && f.LastShotWasHold)
                    usedHold = true;
                yield return f.Wait(0.35f);
            }
            f.ClearHint();
            yield return f.Say("Perfect aim! Tap for speed, hold for precision.");
            f.Progress(1f);
        }

        private static IEnumerator L1_Streaks(FtueDirector f)
        {
            yield return f.Say($"Hit shot after shot without missing to build a {K("streak")}. Miss once and it resets.");
            yield return f.Say($"With the Pistol, a streak of 4 or more makes every hit {K("explode")} - " +
                               "clearing out anything caught in the blast!");

            yield return BuildStreak(f, "Build a streak");
            f.Progress(0.4f);

            var flock = new List<EnemyController>();
            Vector2 centre = f.AwayFromPlayer(new Vector2(1f, 0.3f), 4.5f);
            yield return f.SpawnGroup(f.IdleEnemy, FtueDirector.Cluster(centre, 4, 0.85f), flock);
            yield return f.Say($"You're on fire! Now hit this huddle - {K("one explosive shot")} can clear them all.",
                FtueTarget.Point(centre, 1.9f));
            f.Hint("Tap the middle of the huddle!");
            yield return PopAll(f, flock, null);
            yield return f.Say($"BOOM! That's the Pistol's {K("streak bonus")}. Keep your streak alive and the pool will be spotless in no time.");
            f.Progress(0.7f);

            // Drifters: ducks that don't sit still.
            var drifters = new List<EnemyController>();
            yield return f.SpawnGroup(f.DrifterEnemy, new[]
            {
                f.AwayFromPlayer(new Vector2(-1f, -0.4f), 4.5f),
                f.AwayFromPlayer(new Vector2(0.6f, 1f), 4.5f),
            }, drifters);
            if (drifters.Count > 0)
                yield return f.Say($"Not everything sits still. {K("Drifter")} ducks wander around the pool - aim where they're heading.",
                    FtueTarget.World(drifters[0].transform, 1.1f));
            f.Hint("Pop the drifters!");
            yield return PopAll(f, drifters, "Pop the drifters");
            f.Progress(1f);
        }

        private static IEnumerator L1_WaveIntro(FtueDirector f)
        {
            yield return f.Say($"Here comes a {K("wave")}! The bar stops at each marker until everything in the pool is cleared.",
                f.HudProgress != null ? FtueTarget.Ui(f.HudProgress) : default);
            yield return f.Say("Show me what you've learned!");
        }

        private static IEnumerator L1_Outro(FtueDirector f)
        {
            yield return f.Say("Not bad for your first splash, rookie!");
            yield return f.Say($"Next drill, I'm handing you something with a bit more... {K("spread")}.");
        }
    }
}
