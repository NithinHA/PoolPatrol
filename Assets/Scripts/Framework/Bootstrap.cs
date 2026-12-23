using System;
using System.Collections;
using System.Collections.Generic;
using PTL.Framework.Services;
using SpawningLogic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PTL.Framework
{
    public class Bootstrap : Singleton<Bootstrap>
    {
        // Unity caps phones at 30 fps unless told otherwise.
        private const int TargetFrameRate = 60;

        [Header("Content")]
        [Tooltip("Every ability the Pool Goddess can offer. Assign the AbilityDatabase asset.")]
        [SerializeField] private Abilities.AbilityDatabase m_AbilityDatabase;

        [Header("Arenas")]
        [Tooltip("All arena definitions in order. Each contains up to 5 level configs.")]
        [SerializeField] private List<ArenaDefinitionSO> m_Arenas = new();

        [Header("Loadout")]
        [Tooltip("Every character / floatie / weapon / pool texture the player can equip.")]
        [SerializeField] private Loadout.LoadoutCatalogSO m_LoadoutCatalog;

        [Header("Shop")]
        [Tooltip("Coin packs and item bundles sold on the main-menu Shop's Bundles tab.")]
        [SerializeField] private Monetization.ShopCatalogSO m_ShopCatalog;

        [Header("UI")]
        [Tooltip("The reward screen (unlocks, purchases). Instantiated on first use and kept across scenes.")]
        [SerializeField] private UI.Reward.RewardPopup m_RewardPopupPrefab;

        protected override void Awake()
        {
            base.Awake();
            Application.targetFrameRate = TargetFrameRate;
            InitializeAllServices(m_Arenas, m_LoadoutCatalog, m_ShopCatalog, m_RewardPopupPrefab, () => StartCoroutine(OnInitialized()));
            ConfigureServices();
        }

        /// <summary>
        /// Feeds scene-authored content into the freshly registered services.
        /// </summary>
        private void ConfigureServices()
        {
            IAbilityService abilities = ServiceLocator.GetAbilityService();
            if (abilities == null)
                return;

            if (m_AbilityDatabase == null)
                Debug.LogError("[Bootstrap] No AbilityDatabase assigned — the Goddess will have nothing to offer.");
            else
                abilities.SetDatabase(m_AbilityDatabase);
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            ServiceLocator.UnregisterAllServices();
        }

        /// <summary>
        /// Initialize all the persistent core game services here-
        /// </summary>
        private static void InitializeAllServices(List<ArenaDefinitionSO> arenas, Loadout.LoadoutCatalogSO loadoutCatalog,
            Monetization.ShopCatalogSO shopCatalog, UI.Reward.RewardPopup rewardPopupPrefab, Action onComplete = null)
        {
            Dictionary<Type, IService> map = new Dictionary<Type, IService>()
            {
                { typeof(IGameService), new GameManager() },
                { typeof(IHighscore), new HighscoreService() },
                { typeof(ISceneService), new SceneService() },
                { typeof(IEconomyService), new EconomyService() },
                { typeof(IPauseService), new PauseService() },
                { typeof(IRunModifierService), new RunModifierService() },
                { typeof(IAbilityService), new AbilityService() },
                { typeof(IProgression), new ProgressionService(arenas) },
                { typeof(ISettingsService), new SettingsService() },
                { typeof(IRunStatsService), new RunStatsService() },
                { typeof(ILoadoutService), new LoadoutService(loadoutCatalog) },
                { typeof(IShopService), new ShopService(shopCatalog, loadoutCatalog, StoreGatewayFactory.Create(), new AcceptAllReceiptValidator()) },
                { typeof(IRewardService), new RewardService(rewardPopupPrefab) },
            };

            foreach (KeyValuePair<Type, IService> item in map)
            {
                ServiceLocator.RegisterService(item.Key, item.Value);
            }
            
            onComplete?.Invoke();
        }

        private IEnumerator OnInitialized()
        {
            yield return new WaitForSeconds(1);

            string activeScene = SceneManager.GetActiveScene().name;
            if (activeScene == Constants.SceneNames.MENU || activeScene == Constants.SceneNames.GAME)
            {
                yield break;
            }

            void GoToMainMenu() => ServiceLocator.GetGameManager().SwitchState(GameState.MainMenu);

            // FTUE: until the Training Ground is finished, launch straight into its first unfinished
            // drill instead of the menu. Covers a brand-new player and one who quit mid-training.
            // The Game scene's LevelManager switches the state machine to InGame itself.
            string target = Constants.SceneNames.MENU;
            Action onLoaded = GoToMainMenu;
            IProgression progression = ServiceLocator.GetProgressionService();
            if (progression != null && progression.TryGetPendingTraining(out int trainingLevel))
            {
                GameSession.SelectedArenaIndex = progression.TrainingArenaIndex;
                GameSession.SelectedLevelIndex = trainingLevel;
                target = Constants.SceneNames.GAME;
                onLoaded = null;
            }

            // Route the first load through the persistent transition canvas (loading bar + splash) if
            // one exists in the Bootstrap scene; otherwise load directly.
            UI.Transition.SceneTransitionController transition = UI.Transition.SceneTransitionController.Instance;
            if (transition != null)
                transition.LoadWithLoadingScreen(target, onLoaded);
            else
                ServiceLocator.GetService<ISceneService>().LoadScene(target, onLoaded);
        }

    }
}