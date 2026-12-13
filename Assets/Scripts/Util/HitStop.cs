using PTL.Framework;
using PTL.Framework.Services;
using UnityEngine;

namespace Utils
{
    /// <summary>
    /// The one owner of the gameplay time-scale freeze. Player damage and big multi-kills both ask
    /// here, so overlapping requests merge (longest duration, strongest slow) instead of one
    /// restoring normal speed in the middle of the other.
    ///
    /// Goes through <see cref="IPauseService.GameplayTimeScale"/>, so a real pause still wins.
    /// Creates itself on first use; nothing needs placing in a scene.
    /// </summary>
    public class HitStop : MonoBehaviour
    {
        private static HitStop _instance;

        private IPauseService _pause;
        private float _delay;
        private float _remaining;
        private float _timeScale = 1f;
        private bool _frozen;

        /// <summary>True while a freeze is waiting to start or running.</summary>
        public static bool IsActive => _instance != null && _instance._remaining > 0f;

        /// <param name="duration">Real-time seconds to hold.</param>
        /// <param name="timeScale">Time scale while held. 0 = full freeze.</param>
        /// <param name="delay">Real-time seconds before it starts, so impact effects can bloom first.</param>
        public static void Request(float duration, float timeScale, float delay = 0f)
        {
            if (duration <= 0f)
                return;

            if (_instance == null)
                _instance = new GameObject(nameof(HitStop)).AddComponent<HitStop>();

            _instance.Merge(duration, timeScale, delay);
        }

        private void Awake() => _pause = ServiceLocator.GetPauseService();

        private void Merge(float duration, float timeScale, float delay)
        {
            if (_pause == null)
                return;

            if (_remaining <= 0f)
            {
                _remaining = duration;
                _timeScale = timeScale;
                _delay = delay;
            }
            else
            {
                _remaining = Mathf.Max(_remaining, duration);
                _timeScale = Mathf.Min(_timeScale, timeScale);
                _delay = _frozen ? 0f : Mathf.Min(_delay, delay);
            }

            if (_delay <= 0f)
                Apply();
        }

        private void Apply()
        {
            _frozen = true;
            _pause.GameplayTimeScale = _timeScale;
        }

        private void Update()
        {
            if (_remaining <= 0f)
                return;

            float dt = Time.unscaledDeltaTime;
            if (!_frozen)
            {
                _delay -= dt;
                if (_delay <= 0f)
                    Apply();
                return;
            }

            _remaining -= dt;
            if (_remaining <= 0f)
                Release();
        }

        private void Release()
        {
            _remaining = 0f;
            if (!_frozen)
                return;
            _frozen = false;
            _pause.GameplayTimeScale = 1f;
        }

        // Scene teardown mid-freeze must not leave the next run in slow motion.
        private void OnDisable()
        {
            if (_pause != null)
                Release();
        }
    }
}
