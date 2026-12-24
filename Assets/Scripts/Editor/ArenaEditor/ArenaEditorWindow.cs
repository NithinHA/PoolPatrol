using System.Collections.Generic;
using System.Linq;
using SpawningLogic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PoolPatrol.Editor
{
    /// <summary>
    /// Opens any arena with its real pool, for editing the layout by hand. Edits go to the arena's prefab when
    /// saved, never to Game.unity. See Docs/Arenas/arena-environments.md.
    /// </summary>
    public class ArenaEditorWindow : EditorWindow
    {
        private const float CameraHalfHeight = 7f;      // the gameplay camera's orthographic size
        private const float WidePhoneAspect = 20f / 9f;

        [SerializeField] private bool m_ShowLimits = true;
        [SerializeField] private bool m_ShowPhoneView;

        private List<ArenaDefinitionSO> _arenas;
        private Vector2 _scroll;

        [MenuItem("PoolPatrol/Arena Editor", priority = -100)]
        private static void Open() => GetWindow<ArenaEditorWindow>("Arena Editor");

        private void OnEnable()
        {
            FindArenas();
            SceneView.duringSceneGui += DrawGuides;
            EditorApplication.projectChanged += FindArenas;
        }

        private void OnDisable()
        {
            SceneView.duringSceneGui -= DrawGuides;
            EditorApplication.projectChanged -= FindArenas;
        }

        private void OnInspectorUpdate() => Repaint();

        private void FindArenas() => _arenas = AssetDatabase.FindAssets("t:" + nameof(ArenaDefinitionSO))
            .Select(AssetDatabase.GUIDToAssetPath)
            .OrderBy(path => path)
            .Select(AssetDatabase.LoadAssetAtPath<ArenaDefinitionSO>)
            .Where(arena => arena != null)
            .ToList();

        private void OnGUI()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorGUILayout.HelpBox("Stop play mode to edit arenas.", MessageType.Info);
                return;
            }

            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            ArenaPreviewStage stage = ArenaPreviewStage.Current;
            DrawArenaList(stage);
            if (stage != null && stage.Instance != null) DrawArena(stage);
            EditorGUILayout.EndScrollView();
        }

        private void DrawArenaList(ArenaPreviewStage stage)
        {
            EditorGUILayout.LabelField("Arenas", EditorStyles.boldLabel);
            foreach (ArenaDefinitionSO arena in _arenas)
            {
                if (arena == null) continue;
                bool hasOwnPool = arena.Environment != null;
                bool isOpen = stage != null && hasOwnPool && stage.Prefab == arena.Environment;
                using (new EditorGUI.DisabledScope(!hasOwnPool))
                {
                    string label = hasOwnPool ? arena.ArenaName : $"{arena.ArenaName} (default pool)";
                    bool pressed = GUILayout.Toggle(isOpen, label, "Button", GUILayout.Height(24f));
                    if (pressed && !isOpen) ArenaPreviewStage.Open(arena.ArenaName, arena.Environment);
                }
            }
        }

        private void DrawArena(ArenaPreviewStage stage)
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField(stage.ArenaName + (stage.HasChanges ? " *" : ""), EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(!stage.HasChanges))
                {
                    if (GUILayout.Button("Save")) stage.Save();
                    if (GUILayout.Button("Discard") && EditorUtility.DisplayDialog("Discard changes?",
                            $"{stage.ArenaName} goes back to its last saved layout.", "Discard", "Cancel"))
                        stage.Discard();
                }
                if (GUILayout.Button("Close"))
                {
                    StageUtility.GoToMainStage();
                    GUIUtility.ExitGUI();
                }
            }

            EditorGUILayout.Space();
            var settings = new SerializedObject(stage.Instance);
            SerializedProperty property = settings.GetIterator();
            property.NextVisible(true); // skip the script field
            while (property.NextVisible(false))
            {
                if (property.name == "m_PoolSize") DrawPoolSize(property);
                else EditorGUILayout.PropertyField(property, true);
            }
            settings.ApplyModifiedProperties();

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Guides", EditorStyles.boldLabel);
            EditorGUI.BeginChangeCheck();
            m_ShowLimits = EditorGUILayout.ToggleLeft("Limits: swimming (yellow), spawning (green), camera (white)", m_ShowLimits);
            m_ShowPhoneView = EditorGUILayout.ToggleLeft("What a 20:9 phone shows, at the middle of the view", m_ShowPhoneView);
            if (EditorGUI.EndChangeCheck()) SceneView.RepaintAll();
        }

        // Shows the size the pool really has. The stored value is zero for arenas on the default size.
        private static void DrawPoolSize(SerializedProperty property)
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Pool Shape", EditorStyles.boldLabel);
            EditorGUI.BeginChangeCheck();
            Vector2 size = EditorGUILayout.Vector2Field(new GUIContent(property.displayName, property.tooltip),
                PoolArea.Resolve(property.vector2Value));
            if (EditorGUI.EndChangeCheck()) property.vector2Value = size;
        }

        private void DrawGuides(SceneView view)
        {
            ArenaPreviewStage stage = ArenaPreviewStage.Current;
            if (stage == null || stage.Instance == null || Event.current.type != EventType.Repaint) return;

            var cameraBox = stage.Instance.CameraBounds as BoxCollider2D;
            var cameraArea = new Rect(-17f, -11f, 34f, 22f); // the Game scene's default
            if (cameraBox != null)
            {
                Vector2 centre = cameraBox.transform.TransformPoint(cameraBox.offset);
                cameraArea = new Rect(centre - cameraBox.size * 0.5f, cameraBox.size);
            }

            if (m_ShowLimits)
            {
                Outline(PoolArea.MovementExtents, PoolArea.MovementCornerRadius, Color.yellow);
                Outline(PoolArea.SpawnExtents, PoolArea.SpawnCornerRadius, Color.green);
                Outline(cameraArea, Color.white);
            }

            if (m_ShowPhoneView)
            {
                var half = new Vector2(CameraHalfHeight * WidePhoneAspect, CameraHalfHeight);
                Vector2 slack = Vector2.Max(cameraArea.size * 0.5f - half, Vector2.zero);
                Vector2 offset = (Vector2)view.pivot - cameraArea.center;
                Vector2 centre = cameraArea.center + new Vector2(
                    Mathf.Clamp(offset.x, -slack.x, slack.x), Mathf.Clamp(offset.y, -slack.y, slack.y));
                Outline(new Rect(centre - half, half * 2f), Color.magenta);
            }
        }

        // A rounded rectangle around the middle of the pool.
        private static void Outline(Vector2 extents, float radius, Color color)
        {
            const int steps = 16;
            var points = new Vector3[4 * (steps + 1) + 1];
            for (int i = 0; i < points.Length - 1; i++)
            {
                int corner = i / (steps + 1);
                float angle = (corner + (float)(i % (steps + 1)) / steps) * Mathf.PI * 0.5f;
                var centre = new Vector2(corner == 0 || corner == 3 ? 1f : -1f, corner < 2 ? 1f : -1f);
                points[i] = Vector2.Scale(extents - Vector2.one * radius, centre)
                            + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
            }
            points[points.Length - 1] = points[0];
            Handles.color = color;
            Handles.DrawAAPolyLine(4f, points);
        }

        private static void Outline(Rect rect, Color color)
        {
            Handles.color = color;
            Handles.DrawAAPolyLine(4f, new Vector3(rect.xMin, rect.yMin), new Vector3(rect.xMin, rect.yMax),
                new Vector3(rect.xMax, rect.yMax), new Vector3(rect.xMax, rect.yMin), new Vector3(rect.xMin, rect.yMin));
        }
    }
}
