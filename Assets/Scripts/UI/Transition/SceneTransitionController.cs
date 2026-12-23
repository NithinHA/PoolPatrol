using System;
using System.Collections;
using Pooling;
using PTL.Framework;
using PTL.Framework.Services;
using UnityEngine;
#if UNITY_EDITOR
using DG.Tweening;
using UnityEngine.InputSystem;
#endif

namespace UI.Transition
{
    /// <summary>
    /// Persistent (DontDestroyOnLoad) owner of the loading screen and the water-splash wipe. Lives on a
    /// screen-space overlay canvas in the Bootstrap scene so it sits above every scene's camera. Other
    /// code drives scene changes through here to get the loading bar and transitions for free.
    /// </summary>
    public class SceneTransitionController : Singleton<SceneTransitionController>
    {
        [Tooltip("The transition visual used around a scene load (wave overlay, shader wipe, …).")]
        [SerializeField] private ScreenTransitionEffect m_Water;
        [SerializeField] private LoadingScreenUI m_Loading;

        // Frames slower than this still count as "loading" when deciding whether to reveal.
        private const float SettledFrameTime = 0.05f;
        // Never hold the cover longer than this after a load, however slow the device.
        private const float MaxSettleTime = 1f;

        /// <summary>
        /// True while a transition hides the screen (cover, load, reveal). Gameplay that must be
        /// seen - e.g. the Training Ground's opening lines - waits for this to clear.
        /// </summary>
        public bool IsTransitioning { get; private set; }

        protected override void Awake()
        {
            DontDestroyOnLoad = true;
            base.Awake();

            // Show the loading splash from the very first frame so the Bootstrap scene's camera-less
            // init window reads as "Loading…" instead of a black screen. Hidden once the first load ends.
            if (m_Loading != null) m_Loading.Show();
        }

        protected override void Start()
        {
            base.Start();
            StartCoroutine(PrewarmRoutine());
        }

        /// <summary>Readies the transition once the splash is on screen, so the first use is smooth.</summary>
        private IEnumerator PrewarmRoutine()
        {
            yield return null;
            if (m_Water != null) m_Water.Prewarm();
        }

        /// <summary>Water-splash cover (from <paramref name="origin"/>) → load with bar → recede.</summary>
        public void TransitionToScene(string sceneName, Vector2 origin, Action onLoaded = null)
        {
            IsTransitioning = true;
            if (m_Water != null)
                m_Water.Cover(origin, () => LoadRoutine(sceneName, revealAfter: true, onLoaded));
            else
                LoadRoutine(sceneName, revealAfter: false, onLoaded);
        }

        /// <summary>Plain loading screen (no water wipe) — used for the initial Bootstrap → Menu load.</summary>
        public void LoadWithLoadingScreen(string sceneName, Action onLoaded = null)
        {
            IsTransitioning = true;
            LoadRoutine(sceneName, revealAfter: false, onLoaded);
        }

#if UNITY_EDITOR
        private Tween _previewHoldTween;

        private void Update()
        {
            Keyboard kb = Keyboard.current;
            if (kb == null || m_Water == null) return;

            if (kb.uKey.wasPressedThisFrame)
            {
                _previewHoldTween?.Kill();
                m_Water.Cover(new Vector2(Screen.width * 0.5f, Screen.height * 0.5f), () =>
                {
                    _previewHoldTween = DOVirtual.DelayedCall(0.3f, () => m_Water.Reveal(), ignoreTimeScale: true);
                });
            }
        }
#endif

        private void LoadRoutine(string sceneName, bool revealAfter, Action onLoaded)
        {
            if (revealAfter)
                HideOutgoingScene();                          // the water is opaque and hides the bar too
            else if (m_Loading != null)
                m_Loading.Show();

            ISceneService scenes = ServiceLocator.GetService<ISceneService>();
            scenes.LoadScene(
                sceneName,
                p => { if (!revealAfter && m_Loading != null) m_Loading.SetProgress(p); },
                () =>
                {
                    onLoaded?.Invoke();
                    StartCoroutine(FinishRoutine(revealAfter));
                });
        }

        /// <summary>
        /// Uncovers the new scene once its load spike has passed. Activation, asset clean-up and the
        /// first render land on the frames right after a load; revealing during them made the wipe
        /// skip most of its animation.
        /// </summary>
        private IEnumerator FinishRoutine(bool reveal)
        {
            float deadline = Time.realtimeSinceStartup + MaxSettleTime;
            // unscaledDeltaTime describes the previous frame, so the first two only report the spike.
            yield return null;
            yield return null;
            while (Time.realtimeSinceStartup < deadline
                   && (Time.unscaledDeltaTime > SettledFrameTime || IsPoolPrewarming()))
                yield return null;

            if (m_Loading != null) m_Loading.Hide();
            if (reveal && m_Water != null) m_Water.Reveal(() => IsTransitioning = false);
            else IsTransitioning = false;
        }

        private static bool IsPoolPrewarming() =>
            ObjectPoolManager.Instance != null && ObjectPoolManager.Instance.IsPrewarming;

        /// <summary>
        /// Stops the covered scene's cameras drawing a scene nobody can see, leaving that time for the
        /// load. The cameras stay enabled so Camera.main keeps working until the scene unloads.
        /// </summary>
        private static void HideOutgoingScene()
        {
            foreach (Camera cam in Camera.allCameras)
                cam.cullingMask = 0;
        }
    }
}
