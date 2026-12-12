using System;
using UI.Reward;

namespace PTL.Framework.Services
{
    /// <summary>
    /// Shows the reward screen ("SHOTGUN UNLOCKED!", "ITEMS PURCHASED!") from any scene. Requests queue
    /// up and play one after another, each waiting for the player's tap. Registered in
    /// <see cref="Bootstrap"/>; the screen itself is created on first use and kept across scenes.
    /// </summary>
    public interface IRewardService : IService
    {
        /// <summary>True while a reward is on screen or waiting in the queue.</summary>
        bool IsBusy { get; }

        /// <summary>Fired when the last queued reward has been dismissed.</summary>
        event Action OnQueueEmptied;

        void Show(RewardRequest request);

        /// <summary>Drops everything queued and hides the screen without callbacks.</summary>
        void Clear();
    }
}
