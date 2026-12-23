using Loadout;
using UnityEditor;
using UnityEngine;

namespace PoolPatrol.Editor
{
    /// <summary>
    /// Character inspector with a live head preview: drag on it to place the eyes, scroll through the
    /// expressions, and bake the portrait icon when it looks right.
    /// </summary>
    [CustomEditor(typeof(CharacterDefinitionSO))]
    public class CharacterDefinitionEditor : UnityEditor.Editor
    {
        private const float PreviewSize = 280f;

        private int _expression;

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();

            var character = (CharacterDefinitionSO)target;
            if (character.HeadSprite == null) return;

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Preview (drag to move the eyes)", EditorStyles.boldLabel);
            _expression = GUILayout.Toolbar(_expression, new[] { "Idle", "Blink", "Hurt", "Focus" });

            Rect area = GUILayoutUtility.GetRect(PreviewSize, PreviewSize, GUILayout.ExpandWidth(true));
            EditorGUI.DrawRect(area, new Color(0.24f, 0.66f, 0.86f));
            float unit = (PreviewSize - 20f) / Mathf.Max(character.HeadSprite.bounds.size.x, character.HeadSprite.bounds.size.y);
            Vector2 pivot = area.center + new Vector2(-character.HeadSprite.bounds.center.x, character.HeadSprite.bounds.center.y) * unit;

            if (Event.current.type == EventType.Repaint)
                DrawSprite(character.HeadSprite, pivot, unit);

            if (character.ShowEyes)
            {
                HandleDrag(area, character, unit);
                Sprite eyes = Expression(CharacterPortraitBaker.FindEyes(character));
                if (eyes != null && Event.current.type == EventType.Repaint)
                {
                    Vector2 at = pivot + new Vector2(character.EyesOffset.x, -character.EyesOffset.y) * unit;
                    Matrix4x4 matrix = GUI.matrix;
                    GUIUtility.RotateAroundPivot(-character.EyesTilt, at);
                    DrawSprite(eyes, at, unit * character.EyesScale);
                    GUI.matrix = matrix;
                }
            }

            EditorGUILayout.Space();
            if (GUILayout.Button("Bake Portrait Icon"))
                CharacterPortraitBaker.Bake(new[] { character });
        }

        private Sprite Expression(EyeSetSO set)
        {
            if (set == null) return null;
            return _expression switch
            {
                1 => Held(set.Blink, set.Blink.HoldFrame),
                2 => Held(set.Hurt, set.Hurt.HoldFrame),
                3 => Held(set.Focus, set.Focus.Frames.Length - 1),
                _ => set.Idle,
            };
        }

        private static Sprite Held(EyeClip clip, int frame)
            => frame >= 0 && frame < clip.Frames.Length ? clip.Frames[frame] : null;

        private static void HandleDrag(Rect area, CharacterDefinitionSO character, float unit)
        {
            Event e = Event.current;
            int id = GUIUtility.GetControlID(FocusType.Passive);
            if (e.type == EventType.MouseDown && e.button == 0 && area.Contains(e.mousePosition))
            {
                GUIUtility.hotControl = id;
                e.Use();
            }
            else if (e.type == EventType.MouseDrag && GUIUtility.hotControl == id)
            {
                Undo.RecordObject(character, "Move Eyes");
                character.EyesOffset += new Vector2(e.delta.x, -e.delta.y) / unit;
                EditorUtility.SetDirty(character);
                e.Use();
            }
            else if (e.type == EventType.MouseUp && GUIUtility.hotControl == id)
            {
                GUIUtility.hotControl = 0;
                e.Use();
            }
        }

        private static void DrawSprite(Sprite sprite, Vector2 pivot, float unit)
        {
            Vector2 size = sprite.rect.size / sprite.pixelsPerUnit * unit;
            Vector2 offset = sprite.pivot / sprite.pixelsPerUnit * unit;
            var at = new Rect(pivot.x - offset.x, pivot.y - (size.y - offset.y), size.x, size.y);
            Texture2D texture = sprite.texture;
            Rect r = sprite.rect;
            var uv = new Rect(r.x / texture.width, r.y / texture.height, r.width / texture.width, r.height / texture.height);
            GUI.DrawTextureWithTexCoords(at, texture, uv, true);
        }
    }
}
