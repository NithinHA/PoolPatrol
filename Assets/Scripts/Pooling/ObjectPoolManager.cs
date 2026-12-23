using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Pool;

namespace Pooling
{
    /// <summary>
    /// Central singleton that owns one ObjectPool per PoolableItemType.
    /// Any system can call SpawnItem / ReleaseItem without knowing pool internals.
    /// Drop this MonoBehaviour into the scene once (e.g. on a PoolManager GameObject).
    /// </summary>
    public class ObjectPoolManager : MonoBehaviour
    {
        public static ObjectPoolManager Instance { get; private set; }

        [Serializable]
        public class PoolConfig
        {
            public PoolableItemType Type;
            public GameObject Prefab;
            [Tooltip("Objects created over the first frames after the scene loads, so the first uses in a fight don't instantiate.")]
            public int DefaultCapacity = 10;
            [Tooltip("Most inactive objects kept. Extras returned beyond this are destroyed.")]
            public int MaxSize = 50;
        }

        [SerializeField] private List<PoolConfig> m_PoolConfigs = new();

        // Main-thread time spent creating pooled objects per frame while prewarming.
        private const float PrewarmBudgetSeconds = 0.006f;

        private readonly Dictionary<PoolableItemType, ObjectPool<IPoolableObject>> m_Pools = new();

        /// <summary>
        /// True while the pools are still being filled. Spawning already works (missing objects are
        /// created on demand); the scene transition waits for this so the filling stays hidden.
        /// </summary>
        public bool IsPrewarming { get; private set; }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            InitializePools();
            StartCoroutine(PrewarmRoutine());
        }

        private void InitializePools()
        {
            foreach (PoolConfig config in m_PoolConfigs)
            {
                PoolConfig capturedConfig = config; // capture for lambda
                GameObject poolContainer = new GameObject($"Pool_{config.Type}");
                poolContainer.transform.SetParent(transform);

                var pool = new ObjectPool<IPoolableObject>(
                    createFunc: () => CreatePooledObject(capturedConfig, poolContainer.transform),
                    actionOnGet: OnGetObject,
                    actionOnRelease: OnReleaseObject,
                    actionOnDestroy: OnDestroyObject,
                    collectionCheck: true,
                    defaultCapacity: capturedConfig.DefaultCapacity,
                    maxSize: capturedConfig.MaxSize
                );

                m_Pools[config.Type] = pool;
            }
        }

        /// <summary>
        /// Unity's ObjectPool treats defaultCapacity as a size hint only and creates objects lazily.
        /// Fill the pools right after the scene loads, so a fight never pays for the first
        /// instantiations, but a few objects per frame: doing it all in Awake made the load spike worse.
        /// </summary>
        private IEnumerator PrewarmRoutine()
        {
            IsPrewarming = true;
            // The activation frame is already the heaviest one.
            yield return null;

            float frameStart = Time.realtimeSinceStartup;
            foreach (PoolConfig config in m_PoolConfigs)
            {
                ObjectPool<IPoolableObject> pool = m_Pools[config.Type];
                Transform parent = transform.Find($"Pool_{config.Type}");
                int target = Mathf.Min(config.DefaultCapacity, config.MaxSize);

                // Gameplay may already be spawning, so count what exists rather than what we made.
                for (int made = pool.CountAll; made < target; made++)
                {
                    IPoolableObject item = CreatePooledObject(config, parent);
                    if (item == null)
                        break;
                    pool.Release(item);

                    if (Time.realtimeSinceStartup - frameStart < PrewarmBudgetSeconds)
                        continue;
                    yield return null;
                    frameStart = Time.realtimeSinceStartup;
                }
            }

            IsPrewarming = false;
        }

        public bool HasPool(PoolableItemType type) => m_Pools.ContainsKey(type);

        private IPoolableObject CreatePooledObject(PoolConfig config, Transform parent)
        {
            GameObject go = Instantiate(config.Prefab, parent);
            go.SetActive(false);

            if (!go.TryGetComponent(out IPoolableObject poolable))
            {
                Debug.LogError($"[PoolManager] Prefab '{config.Prefab.name}' is missing an IPoolableObject component.");
                return null;
            }

            poolable.Initialize(config.Type);
            return poolable;
        }

        private void OnGetObject(IPoolableObject poolable)
        {
            ((MonoBehaviour)poolable).gameObject.SetActive(true);
            poolable.Reset();
        }

        private void OnReleaseObject(IPoolableObject poolable)
        {
            ((MonoBehaviour)poolable).gameObject.SetActive(false);
        }

        private void OnDestroyObject(IPoolableObject poolable)
        {
            if (poolable != null)
                Destroy(((MonoBehaviour)poolable).gameObject);
        }

        /// <summary>
        /// Retrieves a pooled object of the given type, positioned and rotated as specified.
        /// </summary>
        public IPoolableObject SpawnItem(PoolableItemType type, Vector3 position, Quaternion rotation)
        {
            if (!m_Pools.TryGetValue(type, out var pool))
            {
                Debug.LogError($"[PoolManager] No pool configured for type: {type}");
                return null;
            }

            IPoolableObject item = pool.Get();
            ((MonoBehaviour)item).transform.SetPositionAndRotation(position, rotation);
            return item;
        }

        /// <summary>
        /// Returns a pooled object. Called by the object itself via IPoolableObject.ReturnToPool().
        /// </summary>
        public void ReleaseItem(PoolableItemType type, IPoolableObject item)
        {
            if (!m_Pools.TryGetValue(type, out var pool))
            {
                Debug.LogError($"[PoolManager] No pool configured for type: {type}");
                return;
            }

            pool.Release(item);
        }
    }
}
