---
name: play-testing
description: Play-test or verify PoolPatrol in a live Unity Editor through the unity CLI without corrupting the save or trusting stale results. Use when entering play mode, running eval scripts, checking compile status, simulating shots or menu taps, taking screenshots or capturing UI animation, or testing anything that writes PlayerPrefs (progress, coins, shop, FTUE).
---

# Play-testing PoolPatrol in the live Editor

Observed with Unity CLI `1.0.0-beta.8` and `com.unity.pipeline`, on Windows. Re-check CLI flags after upgrading either.

## Before anything: protect the save

Play mode writes **real PlayerPrefs** (`Economy_Coins`, `Arena_{a}_Level_{l}`, `_BestScore`, `_BestStreak`, `Loadout_*`, `Shop_Txn_*`, training flags). Snapshot them before testing and restore them after.

Editor prefs live in `HKCU\Software\Unity\UnityEditor\PullTheLeverGames\Pool Patrol`.

- **Snapshot from inside the Editor, never with `reg export`.** In the Claude desktop app, `reg.exe` reads the app's own private, outdated copy of HKCU, so restoring from it overwrites the real save with old values. In an eval, list the names with `Microsoft.Win32.Registry.CurrentUser.OpenSubKey(...).GetValueNames()` (strip the `_h<hash>` suffix), read each value with `PlayerPrefs.Get*`, and write them to a file outside the repo.
- Restore through an eval too, and only the game's own keys that changed. **List the differences before writing**: a change your test can't explain means the snapshot is wrong, so stop.
- Re-check values with `PlayerPrefs.Get*` after **every** play session, not just the registry. In-memory values can drift without being saved.
- List the registry value names to find and clean up `Shop_Txn_*` keys after shop tests.

## Running code in the Editor

```bash
unity command eval_file --file <script.cs> --timeout 60   # seconds
```

- The file is a **method body**: no `using` lines, qualify types (`UnityEngine.Object`), call extension methods in static form.
- Write results to a file; the CLI output is hard to read.
- Use `eval_file`, not `eval --code` (it times out on the main thread).
- An eval that fails to compile still returns `success: true` with diagnostics. Check output before running a dependent step.
- Keep temporary scripts outside `Assets/`.

**Check compile status** with `EditorUtility.scriptCompilationFailed` via eval. A failed compile leaves old assemblies live: menu items run stale code, and `editor_play` reports success without entering play mode.

## Entering play mode

- **Start from `Bootstrap.unity`.** Playing `Game.unity` directly leaves `ServiceLocator` empty.
- After `editor_play`, wait about 15s for boot to finish. Loading a scene earlier gets overridden by Bootstrap's own load.
- To reach a level: set `GameSession.SelectedArenaIndex` / `SelectedLevelIndex`, then `ISceneService.LoadScene(Constants.SceneNames.GAME)`.
- A wiped or training-pending save boots **straight into the Game scene** (Training), not the Menu.
- Right after `editor_play`, eval `Application.runInBackground = true;`. An unfocused Editor stops ticking play mode (`Time.frameCount` freezes), which looks like a bug. `editor_focus` is unreliable.
- Before `EditorSceneManager.OpenScene`, poll `editor_status` until it reports `playMode: stopped`.

## Driving gameplay

- Set `Time.timeScale = 0` before simulated actions, or enemies can kill the player between calls.
- With the Editor unfocused, `simulate_pointer`, `InputSystem.QueueStateEvent` and `InputState.Change` never reach the pointer. Fire by invoking `PlayerController`'s events in order:
  1. `OnPointerDownEvent`
  2. `OnPointerUpdateEvent` (rotates the gun; skip it and shots miss)
  3. `OnFireReleaseEvent`, then `ImpulseMover.ApplyImpulse(-dir)`
- To pin the player, set `Rigidbody2D.position` as well as the transform (the body interpolates).
- Waits keyed on `Time.time` stall while the game is paused; poll per frame for anything that must notice a pause.
- In test coroutines, a zero-length wait must still `yield return null` once, or the loop spins in one frame and the eval times out.

## Driving menus

- Inactive screens need `FindObjectsInactive.Include`.
- Loadout screen: invoke `MenuNavigator`'s private `GoTo(ScreenId.Loadout)` by reflection, then `LoadoutScreen.Show(arenaIndex, levelIndex)`.
- Tap cards through the `Page/Card_N` Button: `onClick.Invoke()`.
- Unity IAP's fake store shows an IMGUI Buy/Cancel dialog that blocks: invoke the private `OnOkClicked` / `OnCancelClicked` on the `UIFakeStoreWindow` object by reflection.

## Screenshots

- Without touching the project: point the canvas camera at a `RenderTexture`, `cam.Render()`, `ReadPixels`, write a PNG outside the repo. Screen Space - Camera UI is included, and the RT size tests other aspect ratios.
- Screen Space **Overlay** canvases (FTUE overlay) need `ScreenCapture.CaptureScreenshot("<absolute path>")` in play mode, plus one elapsed frame. `screenshot --view game` omits them.
- `capture_game_view` saves only inside the project: use `Temp/x.png` (lands in `Assets/Temp`), then delete it and `Assets/Temp.meta`. `--source screen` can be stale; `--source camera` re-renders.

## Capturing UI animation

- **DOTween, frozen:** trigger the tweens, then for each sample time call `DG.Tweening.TweenExtensions.Goto(tween, t, true)` on every `DOTween.PlayingTweens()` entry and render. Pass `andPlay: true` or they stay paused.
- **Animator / fast motion:** pre-allocate one `RenderTexture` per shot, take one warm-up render, render one per frame, and encode PNGs only after the sequence ends. Encoding per frame causes hitches, and `Time.captureDeltaTime` does not fix unscaled time.

## Finishing

Stop play mode, restore PlayerPrefs, verify them with `PlayerPrefs.Get*`, delete temporary assets, and confirm `git status` shows no unintended changes.
