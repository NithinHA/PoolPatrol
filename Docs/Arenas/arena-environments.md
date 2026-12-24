# Arena environments

Each arena can have its own pool surroundings and water look. An arena without one keeps the default pool.

## How it fits together

- `ArenaDefinitionSO.Environment` points at an environment prefab.
- `ArenaEnvironmentLoader` (on `Bg/PoolEnvironment` in Game.unity) spawns that prefab in `Awake` and swaps in
  its materials.
- `ArenaEnvironment` (prefab root) holds the pool size, corner radius, and floor, surface and deck materials.
- The prefab can carry its own camera bounds (a trigger box on Ignore Raycast). Default and Luxury use one that
  reaches higher, so the wall and skyline come into view near the top of the pool.
- `BackdropParallax` lets a backdrop follow the camera: 0 stays with the pool, 1 stays fixed on screen.
- `HeightParallax` shifts tall props slightly as the camera moves. `GentleSway` rocks plants and umbrellas.

## Editing an arena

Use **PoolPatrol > Arena Editor** and pick an arena. It opens in the Scene view with its real pool around it,
like Prefab Mode. Move, add or delete props as usual, then press **Save**, which writes to the arena's prefab.
Nothing done there can end up in Game.unity.

- Move a prop's parent object, not its `Visual` or `Shadow`. In Luxury, a lamp's glows are inside the lamp.
- The window also shows the pool's size, corners and materials. Changes appear straight away.
- Material edits (tile colours and so on) are made to the material itself, so Discard doesn't undo them.
- Guides: yellow is where swimmers can go, green is where enemies appear, white is how far the camera sees.

## Pool shape

Each arena sets its **Pool Size** and **Corner Radius**. A side set to zero uses the default pool's, 26.86 x 16.92.
Luxury is 34 x 15. Keep it under 38 wide, since ripples aren't simulated further out.

`PoolArea` holds the active size and corner radius, and player and enemy movement, spawning and the goddess all ask
it. Don't write pool limits into other scripts. `PoolEnvironment` fits the walls: it moves the four straight ones
and, in play mode, adds `cube_corners`, a collider that fills the gap behind the rounded corners. Swimmers and
ricocheting bullets bounce off the curve itself. Swimmers stop about 0.45 from the water's edge, so below that
radius their limit is still square.

Pools are rounded rectangles centred on the origin. Another kind of outline would need new versions of the
`PoolArea` methods, matching walls in `PoolEnvironment`, bullet bounces off them (`Bullet.InwardNormal`), and the
shader change in section 8 of `pool-visuals-guide.md`.

## Adding an arena

1. Duplicate an existing environment prefab in `Assets/Prefabs/Environment/` and its materials folder in
   `Assets/Materials/Water/`.
2. Put the new sprites in `Assets/Imports/Sprites/Environment/<Arena>/` with their own Sprite Atlas.
3. Set the prefab on the arena's `ArenaDefinitionSO`, then arrange it in the Arena Editor.

Leave about 4 units of deck at the sides for furniture, and set the prefab's Camera Bounds to match. Keep props
off the water, since enemies swim right up to the walls.

Sorting, on the `Water` layer: things under water 1-9, water surface 10, pool lights 12, skyline 26-27, deck 30,
wall and railing 32-36, light on the deck 36-39, flat props 40 and up. Plants and umbrellas use `Foreground`.

## Special pieces

- **Half in the water (ladder):** two copies of one sprite. `PoolSprite_Submerged` at order 5 draws only the part
  inside the pool, tinted and rippling. `PoolSprite_Above` at order 41 draws only the part outside it.
- **Lights:** `Shared/glow_soft` with `Glow` or `Glow_Flicker`. The renderer colour is the light, its alpha the strength.
- **Painted pool floor:** set Floor Texture on the floor material. "Fit" stretches one copy over the pool;
  otherwise Scale is the height of one repeat in world units. "Replace" hides the drawn tiles. Tiling and
  Offset apply on top, whatever the texture's Wrap Mode.
- **Deck options:** drain grating (Gutter Width), wooden sides (Plank Offset), and Deck Top, which cuts the
  deck off at a height so a backdrop shows behind it.
- **Skyline:** `skyline_near` and `skyline_far` were cut from `Luxury/Source/skyline.png`, with the gaps behind
  the near buildings filled in by blurring. They stay out of the atlas because of their size.

## Art sheets

Sheets need real transparency, clear gaps, no painted shadows, and light from the top left. On a 1080p
phone 1 world unit is about 77 pixels, so draw a prop at least 100 pixels wide per unit of width.

`Training/Source/props_sheet_1.png` is the full painted sheet. Not used yet: unicorn and flamingo floats,
three towels, two pairs of sandals, red and yellow umbrellas, deck chair, two wicker tables, hanging plant.

Luxury has a second sheet, `props_sheet_2.png`, with angled lamps and planters, sofas and pool steps. Some
sprites from the first sheet are no longer placed but are kept for hand editing.

Default and Luxury keep their full sheets in their own `Source` folders. Pool floats and balls shown in the
mockups are left out on purpose.

Every prop has a `_shadow` sprite: its alpha at quarter size, blurred, imported at 25 pixels per unit with
the same pivot. Regenerate it if the prop's art changes.
