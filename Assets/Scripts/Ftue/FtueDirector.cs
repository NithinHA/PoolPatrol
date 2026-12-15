using System;
using System.Collections;
using System.Collections.Generic;
using Abilities.Goddess;
using Economy;
using Economy.UI;
using Enemy;
using Loadout;
using Player;
using PTL.Framework;
using PTL.Framework.Services;
using SpawningLogic;
using UI.HUD;
using UI.Shop;
using UI.Reward;
using UI.Transition;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;
using Weapon;

namespace Ftue
{
    /// <summary>
    /// Runs the Training Ground's scripted lessons. Registered as the <see cref="ArenaDirector"/>'s
    /// <see cref="ITutorialRunner"/>: whenever the arena timeline reaches a
    /// <see cref="TutorialSectionSO"/>, the matching lesson from <see cref="FtueLessons"/> plays here
    /// and the arena waits for it to finish.
    ///
    /// Lessons are written against the small API below, in two modes:
    /// <list type="bullet">
    /// <item><b>Talk</b> - <see cref="Say"/> freezes the game, dims the screen, spotlights a target and
    ///   waits for a tap. Consecutive lines stay frozen.</item>
    /// <item><b>Do</b> - <see cref="Hint"/>, gesture hints and every <c>WaitFor…</c> helper resume play
    ///   first, so the player acts while a light dim and the hint guide them.</item>
    /// </list>
    /// On a replay of an already-cleared drill a Skip button ends the guidance; the drill's real
    /// waves still play.
    /// </summary>
    public class FtueDirector : MonoBehaviour, ITutorialRunner
    {
        [Header("Scene (auto-found when empty)")]
        [SerializeField] private ArenaDirector m_ArenaDirector;
        [SerializeField] private PlayerController m_Player;
        [SerializeField] private GoddessEncounterDirector m_Goddess;
        [SerializeField] private AbilityShopUI m_ShopUI;
        [SerializeField] private FtueOverlay m_Overlay;

        [Header("Enemies the lessons spawn (by role)")]
        [FormerlySerializedAs("m_IdleDuck")] [SerializeField] private EnemyController m_IdleEnemy;
        [FormerlySerializedAs("m_DrifterDuck")] [SerializeField] private EnemyController m_DrifterEnemy;
        [FormerlySerializedAs("m_ChaserDuck")] [SerializeField] private EnemyController m_ChaserEnemy;
        [FormerlySerializedAs("m_ShooterDuck")] [SerializeField] private EnemyController m_ShooterEnemy;
        [SerializeField] private EnemyController m_GemDropper;
        [SerializeField] private EnemyController m_HeartDropper;

        [Header("Weapons handed out")]
        [SerializeField] private WeaponDefinitionSO m_Pistol;
        [SerializeField] private WeaponDefinitionSO m_Shotgun;

        [Header("Pacing")]
        [Tooltip("A line can't be dismissed sooner than this, so a stray double-tap doesn't skip it.")]
        [SerializeField] private float m_MinLineSeconds = 0.35f;
        [Tooltip("Dim level (0..1 of full) behind a non-blocking hint.")]
        [Range(0f, 1f)] [SerializeField] private float m_HintDim = 0.3f;

        // ── Public lesson API: scene access ───────────────────────────────────

        public PlayerController Player => m_Player;
        public PlayerWeaponController Weapons => m_Player != null ? m_Player.PlayerWeaponController : null;
        public WeaponBase ActiveWeapon => Weapons != null ? Weapons.ActiveWeapon : null;
        public ArenaDirector Arena => m_ArenaDirector;
        public GoddessEncounterDirector Goddess => m_Goddess;
        public AbilityShopUI ShopUI => m_ShopUI;
        public FtueOverlay Overlay => m_Overlay;

        public EnemyController IdleEnemy => m_IdleEnemy;
        public EnemyController DrifterEnemy => m_DrifterEnemy;
        public EnemyController ChaserEnemy => m_ChaserEnemy;
        public EnemyController ShooterEnemy => m_ShooterEnemy;
        public EnemyController GemDropper => m_GemDropper;
        public EnemyController HeartDropper => m_HeartDropper;
        public WeaponDefinitionSO PistolItem => m_Pistol;
        public WeaponDefinitionSO ShotgunItem => m_Shotgun;

        /// <summary>HUD pieces the lessons point at. Null entries are simply not highlighted.</summary>
        public RectTransform HudLives { get; private set; }
        public RectTransform HudProgress { get; private set; }
        public RectTransform HudScore { get; private set; }
        public RectTransform HudGems { get; private set; }
        public RectTransform HudCoins { get; private set; }
        public RectTransform HudWeapon { get; private set; }
        public RectTransform HudPause { get; private set; }

        public Vector2 PlayerPosition => m_Player != null ? (Vector2)m_Player.transform.position : Vector2.zero;

        /// <summary>Display name of the arena this one unlocks ("Shallow End").</summary>
        public string NextArenaName
        {
            get
            {
                IProgression progression = ServiceLocator.GetProgressionService();
                int next = GameSession.SelectedArenaIndex + 1;
                if (progression == null || next >= progression.ArenaCount) return "pool";
                var arena = progression.GetArenaDefinition(next);
                return !string.IsNullOrEmpty(arena.Description) ? arena.Description : arena.ArenaName;
            }
        }

        /// <summary>The level being played and its training overrides.</summary>
        public ArenaSpawnConfigSO Config { get; private set; }

        /// <summary>Number of shots released this drill, and whether the latest was a hold.</summary>
        public int ShotCount { get; private set; }
        public bool LastShotWasHold { get; private set; }

        /// <summary>True once the player has pressed Skip on a replayed drill.</summary>
        public bool Skipping => _skipping;

        // ── State ─────────────────────────────────────────────────────────────

        private IPauseService _pause;
        private bool _paused;
        private bool _continuePressed;
        private bool _skipping;
        private bool _canSkip;
        private bool _lessonDone;
        private Action<float> _report;

        #region Unity callbacks

        private void Awake()
        {
            if (m_ArenaDirector == null) m_ArenaDirector = FindAnyObjectByType<ArenaDirector>();
            if (m_Player == null) m_Player = FindAnyObjectByType<PlayerController>();
            if (m_Goddess == null) m_Goddess = FindAnyObjectByType<GoddessEncounterDirector>();
            if (m_ShopUI == null) m_ShopUI = FindAnyObjectByType<AbilityShopUI>(FindObjectsInactive.Include);
            if (m_Overlay == null) m_Overlay = GetComponentInChildren<FtueOverlay>(true);

            if (m_ArenaDirector != null)
                m_ArenaDirector.TutorialRunner = this;

            IProgression progression = ServiceLocator.GetProgressionService();
            int arena = GameSession.SelectedArenaIndex, level = GameSession.SelectedLevelIndex;
            Config = progression?.GetLevelConfig(arena, level);

            // Guidance is skippable only on a replay: a first-timer always gets the full drill.
            _canSkip = progression != null && progression.IsTrainingArena(arena) && progression.IsLevelCompleted(arena, level);
        }

        private void Start()
        {
            _pause = ServiceLocator.GetPauseService();
            FindHud();

            if (m_Overlay == null)
                Debug.LogError("[FtueDirector] No FtueOverlay assigned — lessons will run without any guidance UI.");
            else
            {
                m_Overlay.OnContinue += HandleContinue;
                m_Overlay.AvoidTarget = m_Player != null ? m_Player.transform : null;
                m_Overlay.OnSkip += HandleSkip;
            }

            if (m_Player != null)
            {
                m_Player.OnFireReleaseEvent += HandleShot;
                m_Player.PlayerHealth.OnHealthChanged += HandleHealthChanged;
                if (Config != null && Config.Training.AimAssist)
                    m_Player.AimAssist = new TrainingAimAssist(m_Player.PlayerWeaponController, Config.Training.AimAssistRadius);
            }
        }

        private void Update()
        {
            // Someone else froze the game (Goddess shop, pause menu, post-game): step aside.
            bool othersPaused = _pause != null && _pause.IsPaused && !_paused;
            if (othersPaused != _suppressed && m_Overlay != null)
            {
                _suppressed = othersPaused;
                m_Overlay.SetSuppressed(othersPaused);
            }
        }

        private bool _suppressed;
        private bool _showingReward;

        private void OnDestroy()
        {
            if (m_Overlay != null)
            {
                m_Overlay.OnContinue -= HandleContinue;
                m_Overlay.OnSkip -= HandleSkip;
            }
            if (m_Player != null)
            {
                m_Player.OnFireReleaseEvent -= HandleShot;
                m_Player.PlayerHealth.OnHealthChanged -= HandleHealthChanged;
                m_Player.AimAssist = null;
            }
            if (m_ArenaDirector != null && ReferenceEquals(m_ArenaDirector.TutorialRunner, this))
                m_ArenaDirector.TutorialRunner = null;

            ReleasePause();
        }

        #endregion

        #region ITutorialRunner

        public IEnumerator RunLesson(TutorialSectionSO section, Action<float> reportProgress)
        {
            if (_skipping || (m_Player != null && !m_Player.PlayerHealth.IsPlayerAlive))
                yield break;

            // The opening lines must not play behind the loading screen / water wipe.
            while (SceneTransitionController.Instance != null && SceneTransitionController.Instance.IsTransitioning)
                yield return null;

            if (!FtueLessons.TryGet(section.LessonId, out Func<FtueDirector, IEnumerator> lesson))
            {
                Debug.LogError($"[FtueDirector] Unknown lesson id '{section.LessonId}' on {section.name}.");
                yield break;
            }

            _report = reportProgress;
            _lessonDone = false;
            m_Overlay?.SetSkipVisible(_canSkip);

            // The player never stops drifting, so a scripted duck can end up in their path while
            // they read. Lessons are about learning, not surviving: no lives are lost until the wave.
            if (m_Player != null)
                m_Player.PlayerHealth.HealthFloor = int.MaxValue;

            StartCoroutine(RunWrapped(lesson(this)));

            while (!_lessonDone && !_skipping)
                yield return null;

            if (m_Player != null)
                m_Player.PlayerHealth.HealthFloor = Config != null ? Config.Training.HealthFloor : 0;
            _report = null;
            m_Overlay?.SetSkipVisible(false);
            reportProgress?.Invoke(1f);
        }

        private IEnumerator RunWrapped(IEnumerator lesson)
        {
            yield return lesson;
            EndTalkAndPlay();
            ClearHint();
            _lessonDone = true;
        }

        #endregion

        #region Lesson API: talk

        /// <summary>
        /// Freezes the game, spotlights <paramref name="focus"/> (if set) and has the coach say
        /// <paramref name="text"/>; returns after the player taps to continue. The first tap while
        /// the line is still typing just reveals it.
        /// </summary>
        public IEnumerator Say(string text, FtueTarget focus = default, float dim = 1f)
        {
            if (_skipping || m_Overlay == null)
                yield break;

            HoldPause();
            m_Overlay.HideGesture();
            m_Overlay.HideObjective();
            if (focus.IsSet) m_Overlay.Focus(focus); else m_Overlay.ClearFocus();
            m_Overlay.Dim(dim);
            m_Overlay.SetBlocking(true);
            m_Overlay.ShowCoach(text, blocking: true);

            float shownAt = Time.unscaledTime;
            _continuePressed = false;
            while (!_skipping)
            {
                yield return null;
                if (!_continuePressed)
                    continue;

                _continuePressed = false;
                if (m_Overlay.IsTyping)
                    m_Overlay.FinishTyping();
                else if (Time.unscaledTime - shownAt >= m_MinLineSeconds)
                    break;
            }
        }

        /// <summary>A big centre title card. Plays over live (but empty) water; waits for it to finish.</summary>
        public IEnumerator Banner(string title, string subtitle = null, Sprite icon = null, float hold = 1.6f)
        {
            if (_skipping || m_Overlay == null)
                yield break;
            float duration = m_Overlay.PlayBanner(title, subtitle, icon, hold);
            yield return new WaitForSecondsRealtime(duration);
        }

        /// <summary>
        /// Celebrates a grant on the game-wide reward screen (the same one arena clears and Shop
        /// purchases use) and returns once the player taps it away. The game stays frozen meanwhile
        /// and the coach steps aside, since the reward screen brings its own dim. Falls back to the
        /// overlay's timed banner if the reward service is missing.
        /// </summary>
        public IEnumerator ShowReward(RewardRequest request)
        {
            if (_skipping || request == null || request.Entries.Count == 0)
                yield break;

            IRewardService rewards = ServiceLocator.GetRewardService();
            if (rewards == null)
            {
                RewardEntry entry = request.Entries[0];
                yield return Banner(request.Title, request.Subtitle, entry.Icon, hold: 1.4f);
                yield break;
            }

            bool wasPaused = _paused;
            HoldPause();
            if (m_Overlay != null)
            {
                m_Overlay.HideCoach();
                m_Overlay.HideGesture();
                m_Overlay.HideObjective();
                m_Overlay.ClearFocus();
                m_Overlay.Dim(0f);
                m_Overlay.SetBlocking(false);
            }

            _showingReward = true;
            rewards.Show(request);
            while (rewards.IsBusy && !_skipping)
                yield return null;
            _showingReward = false;

            if (!wasPaused)
                ReleasePause();
        }

        /// <summary>
        /// Shows a choice (paused) and returns once the player picks. The picked index lands in
        /// <paramref name="result"/>[0].
        /// </summary>
        public IEnumerator Choose(string title, IReadOnlyList<(string label, Sprite icon)> options, int[] result)
        {
            result[0] = 0;
            if (_skipping || m_Overlay == null)
                yield break;

            HoldPause();
            m_Overlay.HideCoach();
            m_Overlay.ClearFocus();
            m_Overlay.Dim(1f);
            m_Overlay.SetBlocking(false);

            int picked = -1;
            m_Overlay.ShowChoice(title, options, i => picked = i);
            while (picked < 0 && !_skipping)
                yield return null;

            result[0] = Mathf.Max(0, picked);
            yield return new WaitForSecondsRealtime(0.45f);
        }

        #endregion

        #region Lesson API: do

        /// <summary>
        /// Back to the action: resumes the game, lifts the dim to hint level and drops the
        /// blocking catcher. Every Do helper calls this itself.
        /// </summary>
        public void EndTalkAndPlay()
        {
            if (m_Overlay != null)
            {
                m_Overlay.SetBlocking(false);
                if (_paused)
                {
                    m_Overlay.HideCoach();
                    m_Overlay.ClearFocus();
                    m_Overlay.Dim(0f);
                }
            }
            ReleasePause();
        }

        /// <summary>Non-blocking coach line while the player plays, with an optional light spotlight.</summary>
        public void Hint(string text, FtueTarget focus = default)
        {
            if (_skipping || m_Overlay == null)
                return;
            EndTalkAndPlay();
            if (focus.IsSet)
            {
                m_Overlay.Focus(focus);
                m_Overlay.Dim(m_HintDim);
            }
            else
            {
                m_Overlay.ClearFocus();
                m_Overlay.Dim(0f);
            }
            m_Overlay.ShowCoach(text, blocking: false);
        }

        public void ClearHint()
        {
            if (m_Overlay == null) return;
            m_Overlay.HideCoach();
            m_Overlay.HideGesture();
            m_Overlay.HideMarker();
            m_Overlay.ClearFocus();
            m_Overlay.Dim(0f);
        }

        public void ShowTap(FtueTarget target, string label = null)
        {
            if (!_skipping) m_Overlay?.ShowGesture(target, FtueOverlay.Gesture.Tap, label);
        }

        public void ShowHold(FtueTarget target, string label = null)
        {
            if (!_skipping) m_Overlay?.ShowGesture(target, FtueOverlay.Gesture.Hold, label);
        }

        public void HideGesture() => m_Overlay?.HideGesture();

        public void ShowMarker(Vector3 world, float radius)
        {
            if (!_skipping) m_Overlay?.ShowMarker(world, radius);
        }

        public void HideMarker() => m_Overlay?.HideMarker();

        public void Objective(string text)
        {
            if (!_skipping) m_Overlay?.ShowObjective(text);
        }

        public void ObjectiveText(string text) => m_Overlay?.SetObjectiveText(text);

        /// <summary>Ticks the objective off and waits for the little celebration.</summary>
        public IEnumerator ObjectiveDone()
        {
            if (_skipping || m_Overlay == null) yield break;
            yield return new WaitForSecondsRealtime(m_Overlay.CompleteObjective() * 0.6f);
        }

        /// <summary>Fills this lesson's slice of the progress bar (0..1). Never moves backwards.</summary>
        public void Progress(float t) => _report?.Invoke(t);

        #endregion

        #region Lesson API: waiting

        /// <summary>Resumes play and waits until <paramref name="condition"/> holds.</summary>
        public IEnumerator WaitFor(Func<bool> condition)
        {
            EndTalkAndPlay();
            while (!_skipping && !condition())
                yield return null;
        }

        /// <summary>Resumes play and waits <paramref name="seconds"/> of game time.</summary>
        public IEnumerator Wait(float seconds)
        {
            EndTalkAndPlay();
            float end = Time.time + seconds;
            while (!_skipping && Time.time < end)
                yield return null;
        }

        /// <summary>Waits for the next released shot; with <paramref name="holdOnly"/>, a hold-and-release one.</summary>
        public IEnumerator WaitForShot(bool holdOnly = false)
        {
            int start = ShotCount;
            yield return WaitFor(() => ShotCount > start && (!holdOnly || LastShotWasHold));
        }

        /// <summary>Spawns one enemy at <paramref name="position"/> and waits until it can be hit.</summary>
        public IEnumerator Spawn(EnemyController prefab, Vector2 position, List<EnemyController> into = null)
        {
            yield return SpawnGroup(prefab, new[] { position }, into);
        }

        /// <summary>
        /// Spawns enemies at every position together and waits until all have landed and finished
        /// emerging (e.g. a frog leaping onto its lily pad), so a "tap it" hint never points at
        /// something that can't be hit yet.
        /// </summary>
        public IEnumerator SpawnGroup(EnemyController prefab, IList<Vector2> positions, List<EnemyController> into = null)
        {
            if (_skipping || m_ArenaDirector == null || prefab == null)
                yield break;

            EndTalkAndPlay();
            var spawned = new List<EnemyController>(positions.Count);
            foreach (Vector2 p in positions)
            {
                m_ArenaDirector.SpawnScripted(prefab, ClampToPool(p), enemy =>
                {
                    spawned.Add(enemy);
                    into?.Add(enemy);
                });
            }

            while (!_skipping && spawned.Count < positions.Count)
                yield return null;
            while (!_skipping && spawned.Exists(e => e != null && !e.IsDead && !e.IsReady))
                yield return null;
        }

        /// <summary>True when every duck in <paramref name="ducks"/> has been popped.</summary>
        public static bool AllPopped(List<EnemyController> ducks)
        {
            foreach (EnemyController duck in ducks)
                if (duck != null && !duck.IsDead)
                    return false;
            return true;
        }

        public static int PoppedCount(List<EnemyController> ducks)
        {
            int n = 0;
            foreach (EnemyController duck in ducks)
                if (duck == null || duck.IsDead)
                    n++;
            return n;
        }

        /// <summary>The first duck still swimming, or null.</summary>
        public static EnemyController FirstAlive(List<EnemyController> ducks)
        {
            foreach (EnemyController duck in ducks)
                if (duck != null && !duck.IsDead)
                    return duck;
            return null;
        }

        #endregion

        #region Lesson API: placement

        /// <summary>Keeps a point inside the area ducks may spawn in.</summary>
        public static Vector2 ClampToPool(Vector2 p, float margin = 0.6f)
        {
            float w = Constants.EnvironmentConstants.SpawnWidth - margin;
            float h = Constants.EnvironmentConstants.SpawnHeight - margin;
            return new Vector2(Mathf.Clamp(p.x, -w, w), Mathf.Clamp(p.y, -h, h));
        }

        /// <summary>
        /// A spot <paramref name="distance"/> from the player, preferring <paramref name="direction"/>
        /// but turning away from walls when that would put it too close.
        /// </summary>
        public Vector2 AwayFromPlayer(Vector2 direction, float distance)
        {
            Vector2 origin = PlayerPosition;
            direction = direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector2.right;

            // The floatie never stops drifting: keep scripted ducks out of where it is heading, so
            // the player isn't bumped into one while reading the coach's line.
            Vector2 drift = PlayerVelocity * k_DriftLookAhead;
            const float clearance = 1.8f;

            Vector2 best = origin;
            float bestScore = float.MinValue;
            for (int step = 0; step < 12; step++)
            {
                float angle = (step % 2 == 0 ? 1 : -1) * ((step + 1) / 2) * 30f;
                Vector2 candidate = ClampToPool(origin + (Vector2)(Quaternion.Euler(0f, 0f, angle) * direction) * distance);
                bool farEnough = Vector2.Distance(candidate, origin) >= distance * 0.85f;
                bool offPath = DistanceToSegment(candidate, origin, origin + drift) >= clearance;
                if (farEnough && offPath)
                    return candidate;   // Steps are ordered by closeness to the asked-for direction.

                float score = Mathf.Min(Vector2.Distance(candidate, origin), distance)
                              + Mathf.Min(DistanceToSegment(candidate, origin, origin + drift), clearance) * 2f;
                if (score > bestScore)
                {
                    best = candidate;
                    bestScore = score;
                }
            }
            return best;
        }

        private const float k_DriftLookAhead = 2.5f;

        public Vector2 PlayerVelocity =>
            m_Player != null && m_Player.TryGetComponent(out Rigidbody2D body) ? body.linearVelocity : Vector2.zero;

        private static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float t = ab.sqrMagnitude < 0.0001f ? 0f : Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return Vector2.Distance(p, a + ab * t);
        }

        /// <summary>Points on a short arc facing the player, <paramref name="distance"/> away.</summary>
        public List<Vector2> ArcFacingPlayer(Vector2 direction, float distance, int count, float arcDegrees)
        {
            Vector2 centre = AwayFromPlayer(direction, distance);
            Vector2 toCentre = centre - PlayerPosition;
            float d = toCentre.magnitude;
            var points = new List<Vector2>();
            for (int i = 0; i < count; i++)
            {
                float t = count == 1 ? 0f : i / (count - 1f) - 0.5f;
                Vector2 dir = Quaternion.Euler(0f, 0f, t * arcDegrees) * toCentre.normalized;
                points.Add(ClampToPool(PlayerPosition + dir * d));
            }
            return points;
        }

        /// <summary>A tight cluster of <paramref name="count"/> points around <paramref name="centre"/>.</summary>
        public static List<Vector2> Cluster(Vector2 centre, int count, float radius)
        {
            var points = new List<Vector2> { ClampToPool(centre) };
            for (int i = 1; i < count; i++)
            {
                float angle = (i - 1) * Mathf.PI * 2f / Mathf.Max(1, count - 1);
                points.Add(ClampToPool(centre + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius));
            }
            return points;
        }

        /// <summary>Where to tap to be pushed toward <paramref name="goal"/> (recoil goes the other way).</summary>
        public Vector2 TapToMoveToward(Vector2 goal, float reach = 2.5f)
        {
            Vector2 dir = goal - PlayerPosition;
            if (dir.sqrMagnitude < 0.0001f) dir = Vector2.right;
            return PlayerPosition - dir.normalized * reach;
        }

        #endregion

        #region Lesson API: game state

        public IEconomyService Wallet => ServiceLocator.GetEconomyService();
        public int Gems => Wallet?.GetBalance(CurrencyType.Gems) ?? 0;
        public int Coins => Wallet?.GetBalance(CurrencyType.Coins) ?? 0;

        /// <summary>Records ownership of a loadout item (the Shotgun hand-over).</summary>
        public void GrantItem(LoadoutItemSO item)
        {
            ILoadoutService loadout = ServiceLocator.GetLoadoutService();
            if (loadout != null && item != null && !loadout.IsUnlocked(item))
                loadout.GrantOwnership(item);
        }

        /// <summary>Equips <paramref name="item"/> now and makes it the saved loadout pick.</summary>
        public void EquipWeapon(WeaponDefinitionSO item)
        {
            if (item == null) return;
            Weapons?.SelectWeaponByKind(item.Kind);

            ILoadoutService loadout = ServiceLocator.GetLoadoutService();
            if (loadout == null) return;
            for (int i = 0; i < loadout.Weapons.Count; i++)
                if (loadout.Weapons[i] == item)
                    loadout.SelectWeapon(i);
        }

        #endregion

        #region Internals

        private void HandleContinue() => _continuePressed = true;

        private void HandleShot(Vector2 direction, Vector2 world)
        {
            ShotCount++;
            LastShotWasHold = m_Player != null && m_Player.LastReleaseWasHold;
        }

        /// <summary>
        /// The run is over (Game Over screen up): the wave gate opens once the pool empties, so the
        /// timeline would otherwise roll on into the next lesson over the results.
        /// </summary>
        private void HandleHealthChanged(int health, int max)
        {
            if (health <= 0)
                HandleSkip();
        }

        private void HandleSkip()
        {
            if (_skipping) return;
            _skipping = true;

            // Lessons run as coroutines on this component; this ends them wherever they are.
            StopAllCoroutines();
            if (_showingReward)
            {
                // Skip or death mid-celebration: the item is already granted, just clear the screen.
                _showingReward = false;
                ServiceLocator.GetRewardService()?.Clear();
            }
            m_Overlay?.HideAll();
            m_Overlay?.SetSkipVisible(false);
            ReleasePause();
            _lessonDone = true;
        }

        private void HoldPause()
        {
            if (_paused) return;
            _paused = true;
            _pause?.Pause(this);
        }

        private void ReleasePause()
        {
            if (!_paused) return;
            _paused = false;
            _pause?.Resume(this);
        }

        private void FindHud()
        {
            HudLives = ParentRect(FindAnyObjectByType<LivesPanel>(FindObjectsInactive.Include));
            HudProgress = RectOf(FindAnyObjectByType<ArenaProgressBar>(FindObjectsInactive.Include));
            HudScore = RectOf(FindAnyObjectByType<ScoreCounterUI>(FindObjectsInactive.Include));
            HudGems = RectOf(FindAnyObjectByType<GemWalletUI>(FindObjectsInactive.Include));
            HudCoins = RectOf(FindAnyObjectByType<CoinWalletUI>(FindObjectsInactive.Include));
            HudWeapon = RectOf(FindAnyObjectByType<WeaponPanel>(FindObjectsInactive.Include));

            foreach (Button button in FindObjectsByType<Button>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (button.name == "Btn_Pause")
                {
                    HudPause = (RectTransform)button.transform;
                    break;
                }
            }
        }

        private static RectTransform RectOf(Component c) => c != null ? c.transform as RectTransform : null;

        /// <summary>The lives panel sits inside the avatar card; highlight the whole card.</summary>
        private static RectTransform ParentRect(Component c)
        {
            if (c == null) return null;
            return c.transform.parent as RectTransform ?? c.transform as RectTransform;
        }

        #endregion
    }
}
