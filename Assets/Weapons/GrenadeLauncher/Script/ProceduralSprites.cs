using UnityEngine;

namespace Weapon
{
    /// <summary>
    /// Runtime-generated placeholder sprites (1 world unit across) for the grenade and its aim
    /// preview, used whenever no art is assigned in the inspector. Generated once and cached.
    /// </summary>
    public static class ProceduralSprites
    {
        private const int Size = 64;

        private static Sprite _disc;
        private static Sprite _softDisc;
        private static Sprite _ring;
        private static Sprite _grenade;
        private static Sprite _scorch;

        /// <summary>Solid anti-aliased disc.</summary>
        public static Sprite Disc => _disc ??= Build("Disc", (d, _, _) => Edge(d, 1f));

        /// <summary>Disc with a solid core and a soft rim, for ground shadows that still read over busy water.</summary>
        public static Sprite SoftDisc => _softDisc ??= Build("SoftDisc", (d, _, _) =>
        {
            float a = Mathf.Clamp01((1f - d) / 0.45f);
            return a * a * (3f - 2f * a);
        });

        /// <summary>
        /// Irregular blast blotch with splatter lobes and a darker core, for scorch marks. White;
        /// tint it dark with the renderer colour.
        /// </summary>
        public static Sprite Scorch => _scorch ??= Build("Scorch", (d, x, y) =>
        {
            float angle = Mathf.Atan2(y, x);
            // A few lobes with incommensurate frequencies make an uneven, splattered edge.
            float edge = 0.72f + 0.12f * Mathf.Sin(angle * 5f + 0.7f) + 0.07f * Mathf.Sin(angle * 9f + 2.1f)
                         + 0.05f * Mathf.Sin(angle * 14f + 4.3f);
            float body = Mathf.Clamp01((edge - d) / 0.18f);
            float core = Mathf.Clamp01(1f - d / 0.55f);
            return body * Mathf.Lerp(0.55f, 1f, core);
        });

        /// <summary>Thin ring, for the drop-point marker.</summary>
        public static Sprite Ring => _ring ??= Build("Ring", (d, _, _) => Edge(d, 1f) * (1f - Edge(d, 0.72f)));

        /// <summary>White shaded ball with a highlight and a fuse cap. Tint it with the renderer colour.</summary>
        public static Sprite Grenade => _grenade ??= Build("Grenade", (d, x, y) =>
        {
            // A light source at the top left gives the ball some volume; the colour comes from the
            // renderer tint, so this texture only carries brightness.
            float shade = Mathf.Lerp(0.55f, 1f, Mathf.Clamp01(0.5f - 0.5f * (x - y) * 0.9f + 0.25f * (1f - d)));
            bool highlight = new Vector2(x + 0.35f, y - 0.35f).magnitude < 0.2f;
            bool cap = Mathf.Abs(x) < 0.22f && y > 0.62f;
            float value = cap ? 0.35f : highlight ? 1f : shade;
            return Edge(d, 1f) * value;
        }, brightnessInRgb: true);

        private delegate float PixelFn(float distance, float x, float y);

        private static float Edge(float distance, float radius)
        {
            const float feather = 2f / Size;
            return Mathf.Clamp01((radius - distance) / feather);
        }

        private static Sprite Build(string name, PixelFn shader, bool brightnessInRgb = false)
        {
            var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false)
            {
                name = $"Procedural_{name}",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave,
            };

            var pixels = new Color32[Size * Size];
            for (int py = 0; py < Size; py++)
            {
                for (int px = 0; px < Size; px++)
                {
                    float x = (px + 0.5f) / Size * 2f - 1f;
                    float y = (py + 0.5f) / Size * 2f - 1f;
                    float d = Mathf.Sqrt(x * x + y * y);
                    float v = Mathf.Clamp01(shader(d, x, y));

                    Color c = brightnessInRgb
                        ? new Color(v, v, v, Edge(d, 1f))
                        : new Color(1f, 1f, 1f, v);
                    pixels[py * Size + px] = c;
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(false, true);

            Sprite sprite = Sprite.Create(texture, new Rect(0, 0, Size, Size), new Vector2(0.5f, 0.5f), Size);
            sprite.name = name;
            sprite.hideFlags = HideFlags.DontSave;
            return sprite;
        }
    }
}
