using System.Collections.Generic;
using System.IO;
using Loadout;
using UnityEditor;
using UnityEngine;

namespace PoolPatrol.Editor
{
    /// <summary>
    /// Bakes a character's head + idle eyes into one sprite and assigns it as the item's Icon, so cards,
    /// the shop and the HUD show a face with a single image. Re-bake after changing a head or its eyes.
    /// </summary>
    public static class CharacterPortraitBaker
    {
        private const string Folder = "Assets/Imports/Sprites/Player/Portraits";
        private const int Size = 256;
        private const int Padding = 4;
        private const int Samples = 2;    // per axis, for smooth edges

        private class Pixels
        {
            public Color32[] Data;
            public int Width;
        }

        [MenuItem("PoolPatrol/Loadout/Bake Character Portraits")]
        public static void BakeAll()
        {
            var characters = new List<CharacterDefinitionSO>();
            foreach (string guid in AssetDatabase.FindAssets("t:CharacterDefinitionSO"))
                characters.Add(AssetDatabase.LoadAssetAtPath<CharacterDefinitionSO>(AssetDatabase.GUIDToAssetPath(guid)));
            Bake(characters);
        }

        public static void Bake(IReadOnlyList<CharacterDefinitionSO> characters)
        {
            // Source PNGs are decoded once each; the imported textures are compressed and unreadable.
            var sources = new Dictionary<Texture2D, Pixels>();
            var baked = new List<(CharacterDefinitionSO character, string path)>();
            Directory.CreateDirectory(Folder);

            foreach (CharacterDefinitionSO character in characters)
            {
                if (character == null || character.HeadSprite == null) continue;
                string path = $"{Folder}/{character.name}.png";
                Texture2D portrait = Draw(character, sources);
                File.WriteAllBytes(path, portrait.EncodeToPNG());
                Object.DestroyImmediate(portrait);
                baked.Add((character, path));
            }

            AssetDatabase.Refresh();
            foreach ((CharacterDefinitionSO character, string path) in baked)
            {
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                if (importer.textureType != TextureImporterType.Sprite || importer.spriteImportMode != SpriteImportMode.Single)
                {
                    importer.textureType = TextureImporterType.Sprite;
                    importer.spriteImportMode = SpriteImportMode.Single;
                    importer.mipmapEnabled = false;
                    importer.maxTextureSize = Size;
                    importer.SaveAndReimport();
                }

                character.Icon = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                EditorUtility.SetDirty(character);
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[CharacterPortraitBaker] Baked {baked.Count} portrait(s) to {Folder}.");
        }

        public static EyeSetSO FindEyes(CharacterDefinitionSO character)
        {
            if (character.EyeSetOverride != null) return character.EyeSetOverride;
            string[] guids = AssetDatabase.FindAssets("EyeSet_Default t:EyeSetSO");
            return guids.Length > 0 ? AssetDatabase.LoadAssetAtPath<EyeSetSO>(AssetDatabase.GUIDToAssetPath(guids[0])) : null;
        }

        private static Texture2D Draw(CharacterDefinitionSO character, Dictionary<Texture2D, Pixels> sources)
        {
            Sprite head = character.HeadSprite;
            EyeSetSO set = FindEyes(character);
            Sprite eyes = character.ShowEyes && set != null ? set.Idle : null;
            Pixels headPixels = Decode(head.texture, sources);
            Pixels eyePixels = eyes != null ? Decode(eyes.texture, sources) : null;

            float headPpu = head.pixelsPerUnit;
            float perPixel = Mathf.Max(head.rect.width, head.rect.height) / (Size - Padding * 2);
            Quaternion untilt = Quaternion.Euler(0f, 0f, -character.EyesTilt);
            var pixels = new Color[Size * Size];

            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                Color sum = Color.clear;    // premultiplied
                for (int s = 0; s < Samples * Samples; s++)
                {
                    float px = x + (s % Samples + 0.5f) / Samples - Size * 0.5f;
                    float py = y + (s / Samples + 0.5f) / Samples - Size * 0.5f;
                    Vector2 inHead = new Vector2(px, py) * perPixel + head.rect.size * 0.5f;
                    Color c = Sample(headPixels, head, inHead);

                    if (eyePixels != null)
                    {
                        Vector2 local = (inHead - head.pivot) / headPpu - character.EyesOffset;
                        local = untilt * local / character.EyesScale;
                        Color e = Sample(eyePixels, eyes, local * eyes.pixelsPerUnit + eyes.pivot);
                        c = e + c * (1f - e.a);
                    }
                    sum += c;
                }
                sum /= Samples * Samples;
                if (sum.a > 0.001f) { sum.r /= sum.a; sum.g /= sum.a; sum.b /= sum.a; }
                pixels[y * Size + x] = sum;
            }

            var portrait = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            portrait.SetPixels(pixels);
            portrait.Apply();
            return portrait;
        }

        /// <summary>Premultiplied colour at a point in the sprite's rect; clear outside it.</summary>
        private static Color Sample(Pixels source, Sprite sprite, Vector2 point)
        {
            Rect rect = sprite.rect;
            if (point.x < 0f || point.y < 0f || point.x >= rect.width || point.y >= rect.height) return Color.clear;
            Color c = source.Data[(int)(rect.y + point.y) * source.Width + (int)(rect.x + point.x)];
            return new Color(c.r * c.a, c.g * c.a, c.b * c.a, c.a);
        }

        private static Pixels Decode(Texture2D imported, Dictionary<Texture2D, Pixels> sources)
        {
            if (sources.TryGetValue(imported, out Pixels pixels)) return pixels;
            var source = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            source.LoadImage(File.ReadAllBytes(AssetDatabase.GetAssetPath(imported)));
            if (source.width != imported.width)
                Debug.LogWarning($"[CharacterPortraitBaker] {imported.name} is downscaled on import; raise its Max Size or the portrait will be cut wrong.");
            pixels = new Pixels { Data = source.GetPixels32(), Width = source.width };
            Object.DestroyImmediate(source);
            sources[imported] = pixels;
            return pixels;
        }
    }
}
