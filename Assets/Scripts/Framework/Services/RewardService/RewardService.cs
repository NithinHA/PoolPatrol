using System;
using System.Collections.Generic;
using UI.Reward;
using UnityEngine;
using Object = UnityEngine.Object;

namespace PTL.Framework.Services
{
    /// <summary>
    /// Default <see cref="IRewardService"/>. Instantiates the <see cref="RewardPopup"/> prefab the first
    /// time a reward is shown and keeps that single instance (DontDestroyOnLoad) for the rest of the
    /// session, so neither the Menu nor the Game scene carries a copy, and the popup's own overlay
    /// canvas never dirties their canvases.
    /// </summary>
    public class RewardService : IRewardService
    {
        private readonly RewardPopup _prefab;
        private readonly Queue<RewardRequest> _queue = new();
        private RewardPopup _popup;
        private bool _playing;

        public event Action OnQueueEmptied;

        public bool IsBusy => _playing || _queue.Count > 0;

        public RewardService(RewardPopup prefab)
        {
            _prefab = prefab;
        }

        public void Start() { }

        public void OnDestroy()
        {
            _queue.Clear();
            _playing = false;
            if (_popup != null)
                Object.Destroy(_popup.gameObject);
            _popup = null;
        }

        public void Show(RewardRequest request)
        {
            if (request == null || request.Entries.Count == 0)
                return;

            _queue.Enqueue(request);
            if (!_playing)
                PlayNext();
        }

        public void Clear()
        {
            _queue.Clear();
            _playing = false;
            if (_popup != null)
                _popup.HideImmediate();
        }

        private void PlayNext()
        {
            if (_queue.Count == 0)
            {
                _playing = false;
                OnQueueEmptied?.Invoke();
                return;
            }

            if (!EnsurePopup())
            {
                _queue.Clear();
                _playing = false;
                return;
            }

            _playing = true;
            _popup.Play(_queue.Dequeue(), PlayNext);
        }

        private bool EnsurePopup()
        {
            if (_popup != null)
                return true;
            if (_prefab == null)
            {
                Debug.LogError("[RewardService] No RewardPopup prefab assigned on Bootstrap — rewards can't be shown.");
                return false;
            }

            _popup = Object.Instantiate(_prefab);
            _popup.name = _prefab.name;
            Object.DontDestroyOnLoad(_popup.gameObject);
            return true;
        }
    }
}
