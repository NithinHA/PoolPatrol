using System.Collections.Generic;
using Loadout;
using UnityEngine;

namespace UI.Reward
{
    /// <summary>Why the player is getting something; picks the title's verb.</summary>
    public enum RewardKind
    {
        /// <summary>Earned through play (arena clear, level reached, training hand-over).</summary>
        Unlocked,
        /// <summary>Bought in the Shop, with coins or real money.</summary>
        Purchased,
        /// <summary>Given for free (gifts, compensation, restores the player should hear about).</summary>
        Granted,
    }

    /// <summary>One highlighted thing on the reward screen: its art and its name.</summary>
    public readonly struct RewardEntry
    {
        public readonly Sprite Icon;
        public readonly string Name;

        public RewardEntry(Sprite icon, string name)
        {
            Icon = icon;
            Name = name ?? string.Empty;
        }
    }

    /// <summary>
    /// Everything the reward screen shows for one grant. One entry uses the big single layout
    /// ("SHOTGUN UNLOCKED!"); two or more use the row layout, each item with its own name pill.
    /// Build one with the factories below rather than by hand so the wording stays consistent.
    /// </summary>
    public class RewardRequest
    {
        public string Title;
        public string Subtitle;
        public readonly List<RewardEntry> Entries = new();

        /// <summary>Unscaled seconds to wait before playing in, e.g. to let a panel underneath land first.</summary>
        public float Delay;

        public const string DefaultSubtitle = "Now in your loadout";

        /// <summary>
        /// Loadout items (one or many). <paramref name="groupName"/> names a bundle; without one, several
        /// items read "ITEMS UNLOCKED!".
        /// </summary>
        public static RewardRequest ForItems(IReadOnlyList<LoadoutItemSO> items, RewardKind kind,
            string subtitle = null, string groupName = null)
        {
            var request = new RewardRequest { Subtitle = subtitle ?? DefaultSubtitle };
            if (items != null)
                foreach (LoadoutItemSO item in items)
                    if (item != null)
                        request.Entries.Add(new RewardEntry(item.Icon, item.DisplayName));

            string verb = Verb(kind);
            if (request.Entries.Count == 1)
                request.Title = $"{request.Entries[0].Name} {verb}";
            else if (!string.IsNullOrEmpty(groupName))
                request.Title = $"{groupName} {verb}";
            else
                request.Title = $"Items {verb}";
            request.Title = request.Title.ToUpperInvariant();
            return request;
        }

        public static RewardRequest ForItem(LoadoutItemSO item, RewardKind kind, string subtitle = null)
            => ForItems(new[] { item }, kind, subtitle);

        /// <summary>A coin grant, e.g. a coin pack: "COINS PURCHASED!" over the pack art.</summary>
        public static RewardRequest ForCoins(int coins, Sprite icon, RewardKind kind)
        {
            var request = new RewardRequest
            {
                Title = $"Coins {Verb(kind)}".ToUpperInvariant(),
                Subtitle = $"+{coins:N0} coins added to your wallet",
            };
            request.Entries.Add(new RewardEntry(icon, $"{coins:N0} Coins"));
            return request;
        }

        private static string Verb(RewardKind kind) => kind switch
        {
            RewardKind.Purchased => "Purchased!",
            RewardKind.Granted   => "Granted!",
            _                    => "Unlocked!",
        };
    }
}
