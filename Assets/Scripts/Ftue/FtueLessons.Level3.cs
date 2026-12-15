using System.Collections;
using System.Collections.Generic;
using Abilities.Goddess;
using Economy;
using Enemy;
using Pooling;
using PTL.Framework;
using PTL.Framework.Services;
using UnityEngine;

namespace Ftue
{
    // Drill 3 - Treasure & the Goddess: gem turtles and gems (run currency), coin pouches and
    // coins (kept forever), heart turtles, and trading gems with the Pool Goddess for abilities.
    public static partial class FtueLessons
    {
        /// <summary>Gems the Goddess lesson guarantees, so at least one offer is affordable.</summary>
        private const int GODDESS_GEM_FLOOR = 40;

        private static IEnumerator L3_Gems(FtueDirector f)
        {
            yield return f.Banner("DRILL 3", f.Config != null ? f.Config.Training.Title : "Treasure & the Goddess");
            yield return f.Say($"Clearing the pool is only half the job. Let's talk {K("treasure")}!");

            // First dropper, fully guided.
            bool collected = false;
            for (int attempt = 0; attempt < 3 && !collected && !f.Skipping; attempt++)
            {
                var dropper = new List<EnemyController>();
                yield return f.Spawn(f.GemDropper, f.AwayFromPlayer(new Vector2(1f, 0.3f), 4.5f), dropper);
                if (dropper.Count == 0) break;

                if (attempt == 0)
                {
                    yield return f.Say($"See that turtle with the glass shell? It's a {K("Gem Turtle")}. Crack its shell to spill its gems!",
                        FtueTarget.World(dropper[0].transform, 1.1f));
                    yield return f.Say($"Turtles are shy: get {K("too close")} and they dive out of reach. Shoot them from a distance!");
                }
                else
                    f.Hint("The gems sank! Here's another turtle - grab the gems quickly this time.");

                f.Hint($"{K("Tap")} the Gem Turtle!");
                yield return PopAll(f, dropper, null);
                Vector3 at = DropPoint(f, dropper);

                f.Hint($"Swim over the {K("gems")} to scoop them up!");
                yield return CollectDrops<GemCollectable>(f, at, ok => collected = ok);
            }
            f.ClearHint();
            f.Progress(0.4f);

            if (f.HudGems != null)
                yield return f.Say($"{K("Gems")} are this run's currency. They're gone when the run ends - so spend them while you can!",
                    FtueTarget.Ui(f.HudGems));

            // Two more, lightly guided.
            var droppers = new List<EnemyController>();
            yield return f.SpawnGroup(f.GemDropper, new[]
            {
                f.AwayFromPlayer(new Vector2(-1f, 0.5f), 4.5f),
                f.AwayFromPlayer(new Vector2(0.3f, -1f), 4f),
            }, droppers);
            f.Hint("Crack both turtles and collect every gem!");
            yield return PopAll(f, droppers, "Crack the Gem Turtles");
            yield return f.Wait(2.5f);   // time to sweep up what spilled
            f.Progress(1f);
        }

        private static IEnumerator L3_Coins(FtueDirector f)
        {
            // A turtle that is guaranteed to leave a coin pouch behind.
            var dropper = new List<EnemyController>();
            yield return f.Spawn(f.GemDropper, f.AwayFromPlayer(new Vector2(0.6f, 1f), 4.5f), dropper);
            f.Hint("Here's another Gem Turtle. Crack it!", dropper.Count > 0 ? FtueTarget.World(dropper[0].transform, 1.1f) : default);
            yield return PopAll(f, dropper, null);
            Vector3 at = DropPoint(f, dropper);

            if (!f.Skipping)
            {
                ServiceLocator.GetRunStatsService()?.RecordCoinPouchDrop();
                var pouch = ObjectPoolManager.Instance.SpawnItem(PoolableItemType.DroppedCoinPouch,
                    at + new Vector3(0.6f, 0.4f, 0f), Quaternion.identity) as Component;
                if (pouch != null)
                    yield return f.Say($"Lucky you - a {K("Coin Pouch")}! Turtles sometimes leave one behind. Grab it!",
                        FtueTarget.World(pouch.transform, 0.9f));
            }

            bool gotCoins = false;
            f.Hint($"Swim over the {K("coin pouch")}!");
            yield return CollectDrops<CoinCollectable>(f, at, ok => gotCoins = ok);
            f.ClearHint();

            if (f.HudCoins != null && f.HudCoins.gameObject.activeInHierarchy)
                yield return f.Say($"{K("Coins")} are yours to keep - forever! Spend them in the {K("Shop")} on new weapons, floaties and looks.",
                    FtueTarget.Ui(f.HudCoins));
            else
                yield return f.Say($"{K("Coins")} are yours to keep - forever! Spend them in the {K("Shop")} on new weapons, floaties and looks.");
            yield return f.Say($"You also earn coins from your {K("score")} at the end of every level. The better you play, the more you bank.",
                f.HudScore != null ? FtueTarget.Ui(f.HudScore) : default);
            f.Progress(1f);
        }

        private static IEnumerator L3_Hearts(FtueDirector f)
        {
            Player.PlayerHealth health = f.Player.PlayerHealth;
            FtueTarget lives = f.HudLives != null ? FtueTarget.Ui(f.HudLives) : default;
            if (health.CurrentHealth > health.MaxHealth - 2)
            {
                yield return f.Say("Now, hold still a second...");
                health.SetHealth(health.MaxHealth - 2);
                yield return f.Say($"SPLASH! Sorry, rookie - had to soak you to make a point. You're down {K("two lives")}.", lives);
            }
            else
            {
                // Already bruised from the drills: no need to soak them any further.
                yield return f.Say($"Looks like those drills already cost you {K("a few lives")}.", lives);
            }
            f.Progress(0.3f);

            bool gotHeart = false;
            for (int attempt = 0; attempt < 3 && !gotHeart && !f.Skipping; attempt++)
            {
                var heart = new List<EnemyController>();
                yield return f.Spawn(f.HeartDropper, f.AwayFromPlayer(new Vector2(-1f, -0.3f), 4.5f), heart);
                if (heart.Count == 0) break;

                if (attempt == 0)
                    yield return f.Say($"When you're hurt, {K("Heart Turtles")} show up. Crack one's shell and grab the heart to win a life back!",
                        FtueTarget.World(heart[0].transform, 1.1f));
                else
                    f.Hint("The heart sank! Try again - grab it quickly.");

                f.Hint($"{K("Tap")} the Heart Turtle!");
                yield return PopAll(f, heart, null);
                Vector3 at = DropPoint(f, heart);
                f.Hint($"Grab the {K("heart")}!");
                yield return CollectDrops<HeartCollectable>(f, at, ok => gotHeart = ok);
            }
            f.ClearHint();
            yield return f.Say(gotHeart ? "That's better! Hearts never hurt." : "No luck this time - grab hearts whenever you see them.", lives);
            f.Progress(1f);
        }

        private static IEnumerator L3_Goddess(FtueDirector f)
        {
            if (f.Goddess == null)
            {
                Debug.LogError("[FtueLessons] No GoddessEncounterDirector in the scene - skipping the Goddess lesson.");
                yield break;
            }

            yield return f.Say($"And now, the best part. Keep your gems handy...");

            if (f.Gems < GODDESS_GEM_FLOOR && f.Wallet != null)
            {
                f.Wallet.Grant(CurrencyType.Gems, GODDESS_GEM_FLOOR - f.Gems);
                yield return f.Say("Here's a little gem bonus from the Patrol - you'll want it for this.",
                    f.HudGems != null ? FtueTarget.Ui(f.HudGems) : default);
            }

            PoolGoddess goddess = f.Goddess.ForceEncounter(600f);
            if (goddess == null) yield break;
            yield return f.WaitFor(() => goddess == null || goddess.State == PoolGoddess.GoddessState.Available);
            if (goddess == null) yield break;

            FtueTarget her = FtueTarget.World(goddess.transform, 1.5f);
            yield return f.Say($"The {K("Pool Goddess")}! She rises from the water now and then during a run.", her);
            yield return f.Say($"Swim {K("into")} her and she'll trade your gems for {K("abilities")} - powers that last until the run ends.", her);
            yield return f.Say("In her shop, tap an ability you can afford to buy it. Close the shop when you're done.");
            f.Progress(0.3f);

            bool bought = false;
            void OnBought(Abilities.AbilityDefinition _, int __) => bought = true;
            if (f.ShopUI != null) f.ShopUI.OnPurchased += OnBought;

            f.Hint($"Paddle into the {K("Goddess")}!", her);
            // Polled every frame on unscaled time: the shop freezes Time.time the instant it opens,
            // and the hint has to be gone by then rather than frozen on top of it.
            while (!f.Skipping && goddess != null && (f.ShopUI == null || !f.ShopUI.IsOpen))
            {
                f.ShowTap(FtueTarget.Point(f.TapToMoveToward(goddess.transform.position), 0.6f), "TAP TO MOVE");
                yield return null;
            }
            f.ClearHint();
            f.Progress(0.6f);

            // The shop pauses the game itself; wait for the player to close it.
            while (!f.Skipping && f.ShopUI != null && f.ShopUI.IsOpen)
                yield return null;
            if (f.ShopUI != null) f.ShopUI.OnPurchased -= OnBought;

            if (bought)
                yield return f.Say($"Excellent pick! You can check your active abilities any time from the {K("Pause")} menu.",
                    f.HudPause != null ? FtueTarget.Ui(f.HudPause, 10f, circle: true) : default);
            else
                yield return f.Say("Saving your gems? Fair enough - she'll visit again during real patrols.");
            f.Progress(1f);
        }

        private static IEnumerator L3_WaveIntro(FtueDirector f)
        {
            yield return f.Say($"One more {K("wave")}. Crack the turtles and grab every gem you see!",
                f.HudProgress != null ? FtueTarget.Ui(f.HudProgress) : default);
        }

        private static IEnumerator L3_Outro(FtueDirector f)
        {
            yield return f.Say("That's everything I can teach you, rookie.");
            yield return f.Say($"One {K("final drill")} - and this time, there's no hand-holding.");
        }

        /// <summary>
        /// Waits until the player picks up a drop of type <typeparamref name="T"/>, or every such
        /// drop has sunk. Shows a marker where they fell. Reports whether anything was collected.
        /// </summary>
        /// <summary>
        /// Where a dropper's loot landed: where it was when it died (it may have swum far from its
        /// spawn point, and lingers for its death animation), or the player if it is already gone.
        /// </summary>
        private static Vector3 DropPoint(FtueDirector f, List<EnemyController> dropper)
        {
            EnemyController enemy = dropper.Count > 0 ? dropper[0] : null;
            return enemy != null ? enemy.transform.position : (Vector3)f.PlayerPosition;
        }

        private static IEnumerator CollectDrops<T>(FtueDirector f, Vector3 at, System.Action<bool> result) where T : CollectableBase
        {
            bool collected = false;
            void OnCollected(CollectableBase item) { if (item is T) collected = true; }
            CollectableBase.OnAnyCollected += OnCollected;

            f.ShowMarker(at, 1.3f);
            yield return f.Wait(0.6f);   // let the drops spill out
            while (!f.Skipping && !collected && Object.FindAnyObjectByType<T>() != null)
                yield return f.Wait(0.15f);

            CollectableBase.OnAnyCollected -= OnCollected;
            f.HideMarker();
            if (collected) yield return f.Wait(0.6f);   // the pickup's fly-to-HUD
            result(collected);
        }
    }
}
