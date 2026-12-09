# bp_explorer_checklist

A small Unity checklist/timer for Blue Prince Explorer% runs. Designed to be a small windowed area during recording.

## Setup
1. Copy `Assets/` into a Unity project (2021.3+, uGUI package). The Editor script applies windowed / resizable / 340x580 / run-in-background and the app icon once; re-apply from the menu *BP Checklist > Apply window settings* (or *Apply app icon* for just the icon). The icon is `Assets/Icons/AppIcon.png` (1024 px), drawn from `tools/icon/AppIcon.svg`; to change it, edit the SVG and re-render it, e.g. `rsvg-convert -w 1024 -h 1024 tools/icon/AppIcon.svg -o Assets/Icons/AppIcon.png`.
2. Open `Assets/Scenes/Checklist.unity` and press Play. (Any scene works: if it has no `ChecklistApp`, `ChecklistBootstrap` creates one.)

## Upgrading from an older copy
Copy the new `Assets/` over your project, then run `sh cleanup_stale_files.sh` from the repo root. Some scripts moved into `Assets/Scripts/Core/` (and two were removed); the old copies must be deleted or Unity reports duplicate types (CS0436) and missing members (CS1061).

## Using it
The window is small (340 x 580 by default, resizable). Everything scales with its width; in a window wider than that shape it scales with the height instead and the rows stretch.

- **Header:** the run time (RTA, the official time) in large type, a status dot, the in-game time (IGT) for reference, steps done with a percentage, a progress bar, and the last split: which step, how long it took (`+3:12`) and when it finished.
- **Personal best:** under the status, `PB 1:45:12`: your speedrun.com PB for the category, or the best run finished in this app (RTA at the Explorer Trophy, kept in `pb.json` across resets) if that one is faster. It turns red with how far over (`PB +0:12`) once the current run is already slower, and after the trophy shows `NEW PB`, `+0:42 vs PB` or, if the run was paused, `Unofficial (paused)`. Settings > Danger zone can clear the app's own best run.
- **World record:** on its own line below the PB, `WR 1:33:19 Undeleven`, with the holder's name in full, from speedrun.com.
- **List:** every step finished during a run shows its split time, including the boxes on grouped lines. A step ticked before the run, or by the save file while the clock is stopped, shows none. The current step is highlighted and counts its own time live (`+2:42`). A section heading shows `done/total`, then its finishing time in green once complete; if that time is not known (its last step has no split), the count stays and turns green. Click a heading to collapse it; "Before the run" collapses itself when the run starts. The current step and **Next** pass over collapsed sections.
- **Controls:** one wide **Start / Pause / Resume** button (green / amber / green; after the trophy it reads **Finished** and does nothing until Reset), then icon buttons for **Next** (tick the current step), **Reset** (tap twice: it turns red and asks), the **view** toggle and **Settings**.
- **Stream view** (view toggle) hides finished steps behind an "N completed" line (except the one you ticked last, so a mis-tick can be undone) and uses a pure black background for keying in OBS. The controls sit in a strip at the bottom you can crop out.
- **Settings:** cards for the save file (slot picker, folder), the in-game timer, the stop screen watcher (switch, live preview, calibrate) and a danger zone (reset checklist, exit). The X or Esc closes it. The title bar shows the version and, in a built app, the commit it was built from (`v1.1.0 (b5b2704)`): quote it when reporting a problem.
- Consecutive items with the same `"group"` share a line (`Chess: [ ] Knight [ ] King`). Items with `"count": N` inside a group are counters (`Outer 3/8`): click to add one, right-click to take one off. Clicking a finished counter also steps it back.
- **Ctrl+Q** quits.

## Timing
Follows the speedrun.com rules for Blue Prince / Explorer%:
- **Timed in real time (RTA).** The big timer and every split are RTA. The game's in-game time (IGT) is shown underneath for reference only. It reads `IGT --` for a run whose start IGT did not see (started by hand or resumed after a relaunch), because that run is timed by the app's own clock.
- **Start: the step counter appears on Day 1** of a New Game. The clock starts by itself when the in-game timer starts counting (read from the game's memory, no LiveSplit), back-dated by what that timer already reads. If the memory can't be read, press **Start** yourself (nothing is back-dated). After Reset, the in-game timer that was already running does not start the clock again; the app waits for a new one (or one back near 0).
- **End: the frame the Explorer Trophy disappears from the table after being clicked** (before the award screen). Seen through the award title card, then back-dated; accurate to about a frame or two.
- The submitted time should still come from your video; this app is a guide.
- The app only reads the game's memory and the screen and never changes the game, the same as an auto-splitter (which the rules allow).
- You can always start/pause by hand with the Start button.
- **A paused run is unofficial** (pausing invalidates it on speedrun.com). Once you press Pause, or Resume (also after restarting the app mid-run), or the trophy is seen while the clock is stopped, the run stays unofficial until Reset or the next start: its finish time is still recorded and shown, marked `Unofficial (paused)`, but it never updates or replaces the PB in `pb.json`.

### Testing IGT
1. Start the game and this app. Open Settings: the IGT line shows what it is doing (`waiting for the game` > `searching the game's memory` > `reading`).
2. The first search takes a few seconds. `igt_log.txt` (in the data folder printed on launch) records every step: how many matches each scan found, the object it picked, and the timer values. **Send that file if IGT doesn't attach.**
3. Linux/Proton: reading another process needs `sudo sysctl kernel.yama.ptrace_scope=0` (or run both as the same user with that allowed).
4. If the log shows candidates but the number is wrong, send that file too. Changing `timerOffset` in `igt.json` won't help: the timer's position comes from the game's own field list, and that setting is only a fallback for a class that lists no fields.

The header shows `IGT error` when the game's memory can't be read (permissions), when `StatsLogger` no longer has `_recordTimer` (the log then lists its fields) or has it as something other than a float (the log gives its type code), or when a run has been timed for a minute without `StatsLogger` being found.

### After a game update
The app looks the timer up by name on every launch (no fixed addresses or byte signatures), so fields that only move need nothing. A renamed class or timer field, or a timer that is no longer a float, shows as `IGT error` (a renamed class only once a run has been timed for a minute). Other changes may show no error: a renamed process just shows `Waiting for game`, and if `Active` is renamed and no similar name is left, the first static field is taken instead (check the name on the `static ... at +0x` line in `igt_log.txt`). Start the run by hand meanwhile. What it depends on:

| What the app expects | Where to change it |
| --- | --- |
| Process `BLUE PRINCE` | `processName` in `igt.json` |
| Class `StatsLogger` | `className` in `igt.json` |
| Timer field `_recordTimer` | `TimerField` in `Assets/Scripts/IgtReader.cs`, then rebuild |
| Static field `Active`, the running instance (else a static with a similar name, else the first static) | `StaticStorage("Active")` in `Assets/Scripts/IgtReader.cs` |
| The timer is a float, in seconds, that restarts each day | `IsFloat` in `Assets/Scripts/Core/MonoClassReader.cs` (the type check, which runs first), `TryReadFloat` and `SaneTimer` in `Assets/Scripts/Core/IgtDiscovery.cs`, and `Process` in `IgtReader.cs` |
| IL2CPP class and field record layout (only an engine upgrade should change it) | `Assets/Scripts/Core/MonoClassReader.cs` |

To see the class's current field names without starting the game:

```
python3 -I tools/list_fields.py "<game folder>/BLUE PRINCE_Data/il2cpp_data/Metadata/global-metadata.dat" StatsLogger
```

`StatsLogger` in Steam build 25386781, to compare with (28 fields): `Active`, `DrawTestGUI`, `UseCompression`, `RoomNameMapper`, `RoomMapper`, `ItemMapper`, `HUD_RoomText`, `CurrentData`, `TestGameobject`, `TestRoom`, `CurrentEncoder`, `testSaveString`, `testIntArray`, `_lastRoom`, `_lastRoomID`, `_experimentHistory`, `Rank_MostDrafted`, `Rank_BestDraftRate`, `Rank_WorstDraftRate`, `Rank_MostGemsSpent`, `Rank_MostTimeSpent`, `RankItems_CoatChecks`, `_recordTimer`, `_roomTimer`, `_currentRecordingDay`, `_findText`, `_currentEvent`, `lineRect`.

If the class itself was renamed, the lister says so; a full dump with Il2CppDumper or Cpp2IL (not tried) is the next step.

### Stop watcher
**Stop: screen watcher** on the "THE EXPLORER'S TROPHY" title of the award screen. The moment that ends the run, the trophy vanishing from the table, can't be watched directly: the trophy sits in whichever room was drafted last. The award screen that follows always plays out the same way, so the watcher waits for its title to settle and the stop is back-dated by the gap between the two, **2.42 s** (`backdateSeconds` in `watch_stop.json`). Measured frame by frame on three run videos at 30 fps: 71 frames in the Morning Room, 74 in the Throne Room and 73 in the Vestibule (the differences come from how long the shrinking trophy stays visible). 2.42 s is the average, and all three runs stop within about 0.05 s of the real frame.

The title only needs to be on screen for about 0.15 s before you click it away; in the faster of the two runs it was up for 0.3 s.

It compares only the letters (a mask of the reference's bright pixels), never the room behind, which changes every run; the score is the share of letter pixels that are bright (about 1.0 with the title in place, near 0 otherwise; threshold 0.85). The letters must also be clearly brighter than a thin ring around them (`minContrast` 50), so a bright wall or a white flash can't pass for the title. It needs 3 samples in a row (about 0.1 s) because the title bounces in and crosses its resting place for a single frame before it settles. The box is set in fractions of the game window, so it works at any resolution with the same aspect ratio. A reference ships with the app; to make your own, save a screenshot of the whole game window showing the title as `stop_screenshot.png` in the data folder and press **Use screenshot** in Settings, or Calibrate live.

## Input
Keyboard shortcuts work with either input backend. To move off the legacy Input Manager: install the *Input System* package, then Edit > Project Settings > Player > Other Settings > Active Input Handling = *Input System Package (New)*.

## Tests
Edit-mode tests live in `Assets/Tests/EditMode` (Window > General > Test Runner > EditMode). The pure logic (`BPTrigger`, `BPSaveReader`, models) is in the `BPChecklist.Core` assembly so it can be tested.

## Save-file autotracking
Reads the game's save (`MtHollyBlueprint.es3`) and auto-checks items that have a `"trigger"` (`event:Name`, `field:Key>=N`, `field:Key>N`, `room:NAME`). The game writes its save at the end of each in-game day. If the save can't be read (locked by a sync or antivirus program, say), the app tries again after 2 s, doubling the wait up to a minute. An auto-checked item you untick by hand stays unticked until Reset, also after a relaunch.

Each colour under *All drafted* ticks once the save has a draft of every room of that colour, studio additions, found floorplans and outer rooms included. The Aquarium counts for Blue only, Maid's Chamber for Red only and The Armory for Gold. Black is the Treasure Trove and the Throne Room (the Tomb is part of Outer). A `checklist.json` from an earlier version gets these rules, and the Black box after Red, when it is loaded, without being rewritten; a `"trigger"` you wrote on one of these boxes is kept.

The *Classroom* box under *Studio additions* ticks once the save has `Classroom Added` true or a draft of the Classroom. In a `"trigger"`, `||` means one part is enough (`&&` binds tighter). A `checklist.json` from an earlier version gets this rule in place of its old one.

Under *Microchips Found*, the *Bridge* box ticks once the save has `Microchip 1 Location` above 0, and the *Vase* box once it has `Vase2Break` true (Vase 2 holds the microchip). A `checklist.json` from an earlier version gets these rules the same way.

The *Cart pulled* box under *Tomb* ticks once the save has `MineCart` above 0. It is a decimal number, which only `field:Key>N` reads. A `checklist.json` from an earlier version gets this rule the same way.

## Troubleshooting compile errors
- **CS0436 / CS1061 about `ItemState`, `ProgressData`, `BPTrigger`**: old copies of scripts that moved into `Assets/Scripts/Core/` are still in `Assets/Scripts/`. Run `sh cleanup_stale_files.sh`.
- **`Text` / `UnityEngine.UI` not found**: the Unity UI package is missing from the project. Run `python3 tools/unity_doctor.py` (editor closed) for a diagnosis, `--fix` to add the package, or install *Unity UI* in the Package Manager.
- **`NUnit` not found in `Assets/Tests`**: the tests now compile only when the Test Framework package is installed (`tools/unity_doctor.py --fix --tests` adds it); without it they are skipped.

## speedrun.com
On start-up and every 30 minutes the app looks up the category's leaderboard on speedrun.com (API v1, read-only, no key needed): the world record, and your PB if you enter your speedrun.com name in Settings > speedrun.com. The last result is cached in `speedrun_com_cache.json`, so the header still has the numbers offline.

`speedrun_com.json` holds the settings: `user`, `game` ("Blue Prince"), `category` ("Explorer%"), `refreshMinutes`, `enabled`, and `subcategories`. If the category has subcategories, the leaderboard's default is used, as on the site; to pick another, add `"Variable=Value"` entries, e.g. `["Version=1.0"]`. `user` must be your speedrun.com name (case doesn't matter) and `game` the game's name or abbreviation: a near match is not used.

## Config files
If `checklist.json` can't be read or has no items, the header shows "Bad checklist" and nothing is written to `progress.json` until the file is fixed and the app restarted. Saved ticks whose id is not in `checklist.json` (a misspelt key, say) stay in `progress.json` and come back when the item does; Reset clears them.

Created in Unity's `Application.persistentDataPath` on first run (printed to the console): `checklist.json`, `progress.json`, `autotrack.json`, `event_aliases.json`, `watch_stop.json`, `igt.json`, `speedrun_com.json`, `speedrun_com_cache.json`, plus diagnostics `save_fields.txt`, `event_map.txt`, `events_log.txt`, `igt_log.txt`. In `igt.json`, an empty `processName` or `className`, or a `timerOffset` of 0, means the value built into the app (so does a default saved there by an earlier version).

`progress.json` and `pb.json` are written to a temporary file first, and the previous version is kept as `.bak`. If one is damaged or missing, the `.bak` is loaded and the damaged file is kept as `.corrupt`.

Save-reading approach based on AudioPixie's BPExplorerTracker and BAC0WL's explorer-tracker-addon.
