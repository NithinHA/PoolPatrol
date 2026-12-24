---
name: add-enemy-type
description: Add a new enemy to PoolPatrol, or add/modify enemy movement, attack, or on-death behavior. Use when the task mentions a new enemy, enemy AI, how enemies move/chase/shoot, or drop effects (gems, hearts, poison) on death, spawn/death animations (rising from water, sinking, being flung away), or re-skinning an enemy for a themed arena. Explains the composable EnemyController component pattern.
---

# Adding / extending an enemy

Enemies live in `Assets/Scripts/Enemy`. An enemy is an `EnemyController` (namespace `Enemy`) plus a
set of **composable components**, each deriving from `EnemyComponentBase` (which grabs the shared
`EnemyController` in `Awake`). The controller wires them together and drives their ticks. Prefabs
live in `Assets/Prefabs/Enemies`.

## Current roster

| Role (`EnemyType`) | Prefab | Parts |
|---|---|---|
| Idle | `Trash_Floating` | `EnemyNoMovement` (no facing), `RandomSpriteVariant` (can / bottle / cup / bag / chips, 8 tumble frames each; cans+bottles switch on `OilFx`, the rest `StinkFx`), `RiseFromWaterSpawn`, `FlingOffscreenDeath` (tumbles through the frames); no death particles |
| RandomMove | `RubberDuck_randomMove` (yellow) | `RandomMovement` |
| Chase | `RubberDuck_chase` | `ChaseStepMovement` |
| GemDropper / HeartDropper | `Turtle_GemCarrier`, `Turtle_HeartCarrier` (prefab variant: heart-dome sprites) | `EvasiveDiveMovement` (8-way top-down sprites), `SwimStrokeAnimator` on `Visual/Bob/Swim` + `Wake` particles, `SurfaceCueBubbles`, `RiseFromWaterSpawn`, `SwapDirectionalSpritesOnDeath` (dome → bare shell), `SinkAwayDeath`, particles + drop effects |
| Shooting | `Frog_LilyPad` | `EnemyTongueAttack` (no movement; 8-way top-down facing, aim lock 0.4 s), `StrikeTelegraph` on `Telegraph`, `RandomSpriteVariant` on the pad (6 pads), `PlatformMountSpawn`, `SinkAwayDeath` (hides `Rider`, sinks `Pad`) |

Art: `Assets/Imports/Sprites/Enemies/*_sheet.png` (Multiple-mode sheets; sprites named `turtle_{gem,heart,bare}_{N,NE,E,SE,S}`, `frog_{N..S}`, `trash_{item}_{0..7}`, `lilypad_{0..5}`), effect textures and particle materials in `.../Enemies/FX/`. The sheets draw five headings facing right (N, NE, E, SE, S); the other three are mirrored.

The old `RubberDuck_idle / _shooter / _gemDropper / _heartDropper` prefabs still exist and still work
but are not referenced by any arena or the FTUE.

## Controller lifecycle

`EnemyController` (`Assets/Scripts/Enemy/EnemyController.cs`):
- **Awake** caches `EnemyMovement`, `EnemyAttack`, `EnemyDeathEffectHandler`, the optional
  `EnemySpawnSequence` / `EnemyDeathSequence`, the `Rigidbody2D` and its **hit colliders**
  (`m_HitColliders`, default: every `Collider2D` on the root). It is *ready* immediately unless it has a
  spawn sequence.
- **Start** fires `OnAnyEnemySpawned`, then plays the spawn sequence. Partway through (`onSurfaced`)
  it can be shot; when it completes the enemy becomes ready and fires `OnReady`.
- **Update / FixedUpdate** tick movement and attack only while ready and alive.
- **`IsTargetable`** = surfaced && alive && hittable. Colliders are enabled exactly when targetable, so
  deep or submerged enemies can't be shot, bumped, or hit by a tongue. While spawning, the colliders'
  `excludeLayers` lets only bullets touch them; the player is let through until the enemy is ready and
  no longer overlaps them, so spawning on the player never hurts. Components call
  `Controller.SetHittable(false/true)` (e.g. a turtle diving). Aim assist and anything that picks
  targets must check `IsTargetable`, not just `IsDead`.
- **`Die(EnemyDeathParameters)`** marks dead, registers the kill, emits ripples, runs `IOnDeathEffect`s,
  shakes the camera, fires `OnDied` + static `OnAnyEnemyDied`, leaves the target group, then either
  `Destroy`s at once or (with an `EnemyDeathSequence`) freezes the body and destroys when the sequence
  finishes (with `MaxDuration` as a safety net). An enemy counts toward wave gates from spawn and stops
  counting the moment it dies, so animations never hold up a wave.

`EnemyDeathParameters.CreditPlayer`: set by kills that aren't the player's weapon (e.g. a frog's tongue)
when the player should still get the base `ScoreValue`. `ScoreKeeper` listens to `OnAnyEnemyDied` and
awards it flat, with no streak/combo multiplier. Ignored when `Attack` is set (weapon kills score through
`WeaponAttack`).

## Behaviour components

**Movement (`Enemy.Movement`)** — derive from `EnemyMovement`: implement `Tick()` and `FixedTick()`
(set `Controller.RigidBody.linearVelocity`); `PushBack` is used by Damage Revenge. Facing: turn off
`m_FaceMoveDirection` for things that shouldn't turn (trash); fill `m_DirectionalSprites`
(`DirectionalSpriteSet`: front / back / left45 / left90 / left135, flipped for the right side) to swap
sprites instead of rotating. Implementations: `RandomMovement`, `ChaseStepMovement`, `EnemyNoMovement`,
`EnemyImpulseMover`, `EvasiveDiveMovement` (wanders in curves at `m_TurnSpeed`; when the player is close
or closing fast it shivers with a '!' for `m_DiveCueTime` (still hittable), then dives; flees underwater,
and once `m_SafeRadius` away for `m_MinSubmergedTime` it slows while `SurfaceCueBubbles` mark the spot for
`m_SurfaceCueTime`, then surfaces; unhittable while under).
`DirectionalSpriteSet`: `m_SidesFaceRight` when the side art faces right; `m_TurnBetweenViews` = 1 for
top-down art turns the renderer by the leftover angle so eight views read as smooth turning.

**Attack (`Enemy.Attack`)** — `EnemyAttack` is just `abstract Tick()`. For "notice the player in a
radius, telegraph, strike, cool down" derive from **`EnemyTargetedAttack`** (`AlertZone` tint, charge /
cooldown timers, `m_ChargeEveryStrike`, facing via `DirectionalSpriteSet`, `OnStateChange`) and
implement `BeginStrike()` + `TickStrike(dt)`; optional hooks `OnChargeStarted`, `OnChargeCancelled`,
`TrackTarget`, `OnOwnerDied`. `EnemyShooterAttack` (fires through `EnemyWeaponController`) and
`EnemyTongueAttack` (circle-casts along the aim; the first player or targetable enemy it touches is hit
and the tongue stops) are the two implementations. `m_AimLockTime` freezes the aim for the end of the
charge (strike committed, `OnAimLocked`); `TickCharge(progress)` and `OnTick(dt)` drive per-frame wind-up
and idle animation. The frog's wind-up is all code: accelerating throat pulses + swell, lean back and a
light flash once locked, lunge on the strike, breathing when idle. `StrikeTelegraph` draws the dashed aim
line (Tiled sprite) and target ring (on the `Player` sorting layer so it shows over the player); keep its
GameObject inactive in the prefab.

To lock onto where a moving target will be, override `GetAimPoint()` (its last call has `IsAimLocked` set)
and use `ImpulseMover.PredictPosition(seconds)`; `EnemyTongueAttack` is the example.

**Spawn sequence (`Enemy.Spawn`)** — `EnemySpawnSequence.Play(Action onSurfaced, Action onComplete)`, runs
after the arena's spawn burst. Call `onSurfaced` once it is visible enough to shoot, assign the tween to
`Entrance`, and override `Cancel()` (killed mid-spawn) to leave the visuals at their surfaced pose. `RiseFromWaterSpawn` (fade/rise a `SubmergeVisual` from depth 1 to 0) and
`PlatformMountSpawn` (raise a platform, then a rider leaps onto it).

**Death sequence (`Enemy.Death`)** — `EnemyDeathSequence.Play(params, Action onComplete)`.
`FlingOffscreenDeath` (thrown along the hit direction, spinning) and `SinkAwayDeath` (hide some parts,
sink another with `SubmergeVisual`). Use alongside, not instead of, `IOnDeathEffect`s.

**On-death effects (`Enemy.Death`)** — `IOnDeathEffect.Execute(params)`, all collected by
`EnemyDeathEffectHandler`: `DropGemsOnDeath`, `DropHeartOnDeath`, `DropCoinPouchOnDeath`,
`DropPoisonCloudOnDeath`, `ThrowDeathParticlesOnDeath`, `ShootOnDeath`.

**Visual helpers (`Enemy`)** — `SubmergeVisual` (depth 0..1 + visibility: offset, shrink, blue tint,
fade, bubbles, water-contact presence; `DiveTo` / `FadeTo` tweens) and `RandomSpriteVariant` (random look
/ frame / flip / tilt in Awake; each look has `Frames` and an optional `Effect` object activated only for
it), `SwimStrokeAnimator` (stroke surge/squash, sway, lean into turns, wake emission, `Startle()` shiver;
put it on its own transform, since `WaterContactFX` bobs `Bob`). `WaterContactFX.SetPresence` fades the shadow and ring.

DOTween note: sequences start `SubmergeVisual` tweens from `InsertCallback` rather than nesting them,
because a nested tween can't be killed on its own (diving mid-surface needs that).

## Re-skinning for a themed arena (coconuts, crabs…)

Copy the prefab (or make a prefab variant), swap sprites — `RandomSpriteVariant.m_Variants`,
`DirectionalSpriteSet` slots, particle colour — and tune serialized numbers. Swap one component for
behaviour changes (e.g. a crab: `EnemyTongueAttack` → another `EnemyTargetedAttack` subclass, or add a
movement). Then reference the new prefab from that arena's `SpawnSectionSO` buckets and
`ArenaSpawnConfigSO.GemDropperPrefab / HeartDropperPrefab`. No controller or spawner change is needed.

## Steps to add a new enemy

1. Add a value to `EnemyType` in `Assets/Scripts/Enemy/EnemyData.cs` only if it's a new role.
2. Pick or write components (above). Keep them in the matching sub-namespace.
3. Build the prefab: `EnemyController` (type, `ScoreValue`, `ThreatCost`, ripple emitter), the parts,
   a `Rigidbody2D`, a collider covering only the body that should be hittable (list it in
   `m_HitColliders` if there are several), layer/tag `Enemy` (`Constants.GameConstants.TAG_Enemy`).
   Keep visuals under a child (`Visual/Bob/Sprite`) so spawn/death sequences can move them without
   touching the physics root.
4. Reference it from the arena data (see **enemy-spawning**) and, for the Training arena, the
   `FtueDirector` role slots (`m_IdleEnemy`, `m_DrifterEnemy`, `m_ChaserEnemy`, `m_ShooterEnemy`,
   `m_GemDropper`, `m_HeartDropper`).
5. Prefabs are built with targeted one-off edits; don't write a re-runnable tool that rebuilds them.

## Conventions reminder

`m_PascalCase` for `[SerializeField] private`, `_camelCase` for other privates. See
**poolpatrol-architecture** for the full convention list.

### Swimming ducks
- `RubberDuck_chase` uses `SwimChaseMovement`: it steers toward the player at a limited turn rate and
  moves at cruise speed + a burst that fades. `m_Styles` lists weighted looks/tunings picked per spawn:
  "White lunger" (cruise 0, stop-start lunges) and "Pink cruiser" (steady swim + surges), 1:1. Each
  style carries its sprites and splash colour. Rigidbody drag is 0 (the burst fade replaces it).
- `RubberDuck_randomMove` uses `SwimWanderMovement`: Perlin-noise drift, looks ahead for walls and
  pool bounds and arcs away; bumps snap half-way and curve the rest. `RandomMovement` and
  `ChaseStepMovement` remain for the old gem/heart duck prefabs and VFX Labs.
- Both ducks: root (scale 0.2) / `Swim` (scale 5, `SwimStrokeAnimator`, which `Kick()`s on each burst) /
  `Body` (8-way `duck_{white,yellow,pink}_*` from `duck_sheet.png`), plus a `Wake` copied from the turtle.
- `EnemyMovement` now owns `Heading`, `SteerHeading`, `SnapHeading` and `FaceHeading` for curved swimmers.
- The frog's tongue strip is sorted one below the frog sprite (inside the mouth) and the tip one above.
