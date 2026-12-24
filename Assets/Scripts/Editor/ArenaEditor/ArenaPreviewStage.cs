using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace PoolPatrol.Editor
{
    /// <summary>
    /// An isolated editing stage for one arena, like Prefab Mode but with the real pool around it. It loads
    /// a throwaway copy of the Game scene's pool, so nothing done here can end up in Game.unity. Only
    /// <see cref="Save"/> writes anything, and only to the arena's prefab and materials.
    /// Opened from <see cref="ArenaEditorWindow"/>.
    /// </summary>
    public class ArenaPreviewStage : PreviewSceneStage
    {
        private const string GameScenePath = "Assets/Scenes/Game.unity";
        private const string PoolRootName = "Bg";

        [SerializeField] private ArenaEnvironment m_Prefab;
        [SerializeField] private string m_ArenaName;
        [SerializeField] private ArenaEnvironment m_Instance;
        [SerializeField] private ArenaEnvironmentLoader m_Loader;
        [SerializeField] private PoolEnvironment m_Pool;

        private int _appliedLook;

        /// <summary>The arena stage being edited, or null.</summary>
        public static ArenaPreviewStage Current => StageUtility.GetCurrentStage() as ArenaPreviewStage;

        public ArenaEnvironment Prefab => m_Prefab;
        public ArenaEnvironment Instance => m_Instance;
        public string ArenaName => m_ArenaName;

        public bool HasChanges =>
            m_Instance != null && PrefabUtility.HasPrefabInstanceAnyOverrides(m_Instance.gameObject, false);

        public static void Open(string arenaName, ArenaEnvironment prefab)
        {
            var stage = CreateInstance<ArenaPreviewStage>();
            stage.m_ArenaName = arenaName;
            stage.m_Prefab = prefab;
            StageUtility.GoToStage(stage, true);
        }

        /// <summary>Writes the layout to the arena's prefab, and any edits made to its materials.</summary>
        public void Save()
        {
            if (m_Instance == null) return;
            PrefabUtility.ApplyPrefabInstance(m_Instance.gameObject, InteractionMode.AutomatedAction);
            foreach (Material material in new[] { m_Instance.FloorMaterial, m_Instance.SurfaceMaterial, m_Instance.DeckMaterial })
                if (material != null) AssetDatabase.SaveAssetIfDirty(material);
        }

        /// <summary>Puts the layout back to what the prefab holds. Material edits are not undone.</summary>
        public void Discard()
        {
            if (m_Instance != null)
                PrefabUtility.RevertPrefabInstance(m_Instance.gameObject, InteractionMode.AutomatedAction);
        }

#region Stage callbacks

        protected override GUIContent CreateHeaderContent() =>
            new GUIContent($"Arena: {m_ArenaName}", EditorGUIUtility.IconContent("Prefab Icon").image);

        protected override bool OnOpenStage()
        {
            if (m_Prefab == null) return false;

            scene = EditorSceneManager.OpenPreviewScene(GameScenePath);
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.name == PoolRootName) SetUpPool(root);
                else DestroyImmediate(root);
            }
            if (m_Loader == null || m_Pool == null)
            {
                Debug.LogError($"[ArenaPreviewStage] '{PoolRootName}' in {GameScenePath} has no arena loader or pool.");
                EditorSceneManager.ClosePreviewScene(scene);
                return false;
            }

            var instance = (GameObject)PrefabUtility.InstantiatePrefab(m_Prefab.gameObject, scene);
            m_Instance = instance.GetComponent<ArenaEnvironment>();
            return true;
        }

        protected override void OnCloseStage()
        {
            if (HasChanges && EditorUtility.DisplayDialog($"Save {m_ArenaName}?",
                    "This arena's layout has unsaved changes.", "Save", "Discard"))
                Save();
            base.OnCloseStage();
        }

        protected override void OnFirstTimeOpenStageInSceneView(SceneView sceneView)
        {
            sceneView.in2DMode = true;
            Vector2 size = m_Instance != null ? m_Instance.PoolSize : PoolArea.DefaultSize;
            sceneView.Frame(new Bounds(Vector3.up * 1.5f, new Vector3(size.x + 9f, size.y + 9f, 1f)), true);
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            RenderPipelineManager.beginCameraRendering += OnBeginCamera;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        protected override void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            base.OnDisable();
        }

#endregion

        // The copy of the pool is scenery here: visible, but not selectable or listed.
        private void SetUpPool(GameObject root)
        {
            m_Loader = root.GetComponentInChildren<ArenaEnvironmentLoader>(true);
            m_Pool = root.GetComponentInChildren<PoolEnvironment>(true);
            foreach (Camera camera in root.GetComponentsInChildren<Camera>(true))
                DestroyImmediate(camera.gameObject);
            root.hideFlags = HideFlags.HideInHierarchy;
            SceneVisibilityManager.instance.DisablePicking(root, true);
        }

        // The pool shaders read globals, which an open Game scene sets too. Give each camera its own pool.
        private void OnBeginCamera(ScriptableRenderContext context, Camera camera)
        {
            if (Current != this || m_Instance == null || m_Pool == null) return;

            if (camera.cameraType == CameraType.SceneView)
            {
                ApplyLook();
                m_Pool.Refresh();
                return;
            }
            foreach (PoolEnvironment other in FindObjectsByType<PoolEnvironment>(FindObjectsSortMode.None))
                if (other != m_Pool) other.Refresh();
        }

        // Follows edits to the pool's size, corners and materials as they are made.
        private void ApplyLook()
        {
            int look = HashCode.Combine(m_Instance.PoolSize, m_Instance.CornerRadius, m_Instance.FloorMaterial,
                m_Instance.SurfaceMaterial, m_Instance.DeckMaterial);
            if (look == _appliedLook) return;
            _appliedLook = look;
            m_Loader.Apply(m_Instance);
        }

        private void OnPlayModeChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.ExitingEditMode && Current == this)
                StageUtility.GoToMainStage();
        }
    }
}
