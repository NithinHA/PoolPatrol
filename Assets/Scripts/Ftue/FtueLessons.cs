using System;
using System.Collections;
using System.Collections.Generic;
using Enemy;
using UnityEngine;

namespace Ftue
{
    /// <summary>
    /// Every scripted Training Ground lesson, by id. A <see cref="SpawningLogic.TutorialSectionSO"/>
    /// names one of these ids; <see cref="FtueDirector"/> runs it when the arena reaches that section.
    ///
    /// The story: Captain Splash, head of the Pool Patrol, trains a rookie lifeguard over four drills
    /// before the Shallow End -
    ///   1. First Splash - recoil movement, the HUD, tap / hold shooting, range, Pistol streaks.
    ///   2. Scatter Shot - the Shotgun is handed over: its cone, shell-by-shell reload, reach, streaks,
    ///      and the enemies that fight back.
    ///   3. Treasure &amp; the Goddess - gems, coins, hearts, and trading gems with the Pool Goddess.
    ///   4. Final Drill - no hand-holding; clearing it opens the Shallow End.
    /// Each level's lessons live in their own partial file.
    /// </summary>
    public static partial class FtueLessons
    {
        private static readonly Dictionary<string, Func<FtueDirector, IEnumerator>> Lessons = new()
        {
            // Drill 1 - First Splash
            { "L1_Basics",    L1_Basics },
            { "L1_Shooting",  L1_Shooting },
            { "L1_Streaks",   L1_Streaks },
            { "L1_WaveIntro", L1_WaveIntro },
            { "L1_Outro",     L1_Outro },

            // Drill 2 - Scatter Shot
            { "L2_Shotgun",   L2_Shotgun },
            { "L2_Cone",      L2_Cone },
            { "L2_Threats",   L2_Threats },
            { "L2_WaveIntro", L2_WaveIntro },
            { "L2_Outro",     L2_Outro },

            // Drill 3 - Treasure & the Goddess
            { "L3_Gems",      L3_Gems },
            { "L3_Coins",     L3_Coins },
            { "L3_Hearts",    L3_Hearts },
            { "L3_Goddess",   L3_Goddess },
            { "L3_WaveIntro", L3_WaveIntro },
            { "L3_Outro",     L3_Outro },

            // Drill 4 - Final Drill
            { "L4_Briefing",  L4_Briefing },
            { "L4_Outro",     L4_Outro },
        };

        public static bool TryGet(string id, out Func<FtueDirector, IEnumerator> lesson)
        {
            lesson = null;
            return !string.IsNullOrEmpty(id) && Lessons.TryGetValue(id, out lesson);
        }

        // ── Shared helpers ───────────────────────────────────────────────────

        /// <summary>Highlights a key word in coach lines.</summary>
        private static string K(string text) => $"<color=#FFD54A>{text}</color>";

        private static string WeaponName(FtueDirector f)
        {
            if (f.ActiveWeapon == null) return "weapon";
            return f.ActiveWeapon.Kind switch
            {
                Abilities.WeaponKind.Handgun => "Pistol",
                Abilities.WeaponKind.Shotgun => "Shotgun",
                Abilities.WeaponKind.GrenadeLauncher => "Grenade Launcher",
                _ => "weapon",
            };
        }

        private static float WeaponRange(FtueDirector f) => f.ActiveWeapon != null ? f.ActiveWeapon.BulletRange : 8f;

        private static int MagazineSize(FtueDirector f)
            => f.ActiveWeapon != null && f.ActiveWeapon.Magazine != null ? f.ActiveWeapon.Magazine.MagazineSize : 6;

        /// <summary>
        /// Guides the player until every duck in <paramref name="ducks"/> is popped: a tap (or hold)
        /// hint follows the next duck still swimming and the objective counts them off.
        /// </summary>
        private static IEnumerator PopAll(FtueDirector f, List<EnemyController> ducks, string objective,
            bool hold = false, string gestureLabel = null)
        {
            int total = ducks.Count;
            if (objective != null) f.Objective($"{objective}  0 / {total}");

            EnemyController shown = null;
            while (!f.Skipping && !FtueDirector.AllPopped(ducks))
            {
                EnemyController next = FtueDirector.FirstAlive(ducks);
                if (next != shown && next != null)
                {
                    shown = next;
                    if (hold) f.ShowHold(FtueTarget.World(next.transform), gestureLabel);
                    else f.ShowTap(FtueTarget.World(next.transform), gestureLabel);
                }
                if (objective != null) f.ObjectiveText($"{objective}  {FtueDirector.PoppedCount(ducks)} / {total}");
                yield return f.Wait(0.1f);
            }

            f.HideGesture();
            if (objective != null)
            {
                f.ObjectiveText($"{objective}  {total} / {total}");
                yield return f.ObjectiveDone();
            }
        }

        /// <summary>
        /// Recoil-steering practice: the player must reach <paramref name="goal"/>. After a few
        /// seconds without progress, a tap hint shows where to shoot to be pushed toward it.
        /// </summary>
        private static IEnumerator SwimTo(FtueDirector f, Vector2 goal, float radius, string hint)
        {
            f.ShowMarker(goal, radius);
            f.Hint(hint);

            float stuckFor = 0f;
            float bestDistance = float.MaxValue;
            bool helping = false;
            while (!f.Skipping && Vector2.Distance(f.PlayerPosition, goal) > radius)
            {
                float d = Vector2.Distance(f.PlayerPosition, goal);
                if (d < bestDistance - 0.3f) { bestDistance = d; stuckFor = 0f; }
                else stuckFor += Time.deltaTime;

                if (stuckFor > 4f || helping)
                {
                    helping = true;
                    f.ShowTap(FtueTarget.Point(f.TapToMoveToward(goal), 0.6f), "TAP HERE");
                }
                yield return f.Wait(0.25f);
            }

            f.HideGesture();
            f.HideMarker();
        }

        /// <summary>
        /// Out-of-range practice: spawns a duck beyond the weapon's reach (when the pool is big
        /// enough for that) and has the player close the distance before popping it.
        /// </summary>
        private static IEnumerator RangeDrill(FtueDirector f)
        {
            float range = WeaponRange(f);
            Vector2 far = FarthestCorner(f);
            if (Vector2.Distance(far, f.PlayerPosition) < range + 1f)
                yield break;       // the pool is too small for this weapon to be out of range

            var duck = new List<EnemyController>();
            yield return f.Spawn(f.IdleEnemy, far, duck);
            if (duck.Count == 0) yield break;

            yield return f.Say($"That one's out of range. Shoot {K("away")} from it to paddle closer, then clear it!",
                FtueTarget.World(duck[0].transform, 1.1f));

            f.Hint("Get it inside your range ring, then tap it.", FtueTarget.World(duck[0].transform, 1.1f));
            while (!f.Skipping && !FtueDirector.AllPopped(duck))
            {
                bool inRange = duck[0] != null && Vector2.Distance(duck[0].transform.position, f.PlayerPosition) <= range;
                if (inRange) f.ShowTap(FtueTarget.World(duck[0].transform));
                else if (duck[0] != null) f.ShowTap(FtueTarget.Point(f.TapToMoveToward(duck[0].transform.position), 0.6f), "TAP TO MOVE");
                yield return f.Wait(0.2f);
            }
            f.ClearHint();
        }

        private static Vector2 FarthestCorner(FtueDirector f)
        {
            float w = PoolArea.SpawnExtents.x;
            float h = PoolArea.SpawnExtents.y;
            Vector2 best = Vector2.zero;
            float bestD = -1f;
            foreach (Vector2 corner in new[] { new Vector2(w, h), new Vector2(-w, h), new Vector2(w, -h), new Vector2(-w, -h) })
            {
                Vector2 c = FtueDirector.ClampToPool(corner);
                float d = Vector2.Distance(c, f.PlayerPosition);
                if (d > bestD) { bestD = d; best = c; }
            }
            return best;
        }

        /// <summary>
        /// Streak practice: keeps a couple of ducks around until the player's streak reaches the
        /// first combo tier. A miss resets the counter, as it does in a real run.
        /// </summary>
        private static IEnumerator BuildStreak(FtueDirector f, string label)
        {
            const int target = 4;   // first combo tier at default thresholds (more than 3 hits)
            var combo = f.Player.PlayerCombo;
            var ducks = new List<EnemyController>();
            int dirIndex = 0;
            Vector2[] directions = { Vector2.right, Vector2.up, Vector2.left, Vector2.down, new(1, 1), new(-1, 1), new(-1, -1), new(1, -1) };

            if (combo.CurrentComboLevel != Player.PlayerCombo.ComboLevel.Low)
            {
                // A sharp-shooter got here without missing: credit it instead of a drill they've done.
                yield return f.Say($"Look at that - you're already on a {K($"{combo.CurrentCombo}-hit streak")}! Don't break it now.");
                yield break;
            }

            f.Objective($"{label}  {Mathf.Min(combo.CurrentCombo, target)} / {target}");
            while (!f.Skipping && combo.CurrentComboLevel == Player.PlayerCombo.ComboLevel.Low)
            {
                ducks.RemoveAll(d => d == null || d.IsDead);
                if (ducks.Count < 2)
                {
                    Vector2 spot = f.AwayFromPlayer(directions[dirIndex++ % directions.Length], 3.5f);
                    yield return f.Spawn(f.IdleEnemy, spot, ducks);
                }

                EnemyController next = FtueDirector.FirstAlive(ducks);
                if (next != null) f.ShowTap(FtueTarget.World(next.transform));
                f.ObjectiveText($"{label}  {Mathf.Min(combo.CurrentCombo, target)} / {target}");
                yield return f.Wait(0.1f);
            }

            f.ObjectiveText($"{label}  {target} / {target}");
            f.HideGesture();
            yield return f.ObjectiveDone();

            // Leftovers would otherwise linger into the next exercise.
            yield return PopAll(f, ducks, null);
        }
    }
}
