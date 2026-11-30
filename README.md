# bp_explorer_checklist

A small Unity checklist/timer for Blue Prince Explorer% runs. Designed to be a small windowed area during recording.

## Setup
1. Copy `Assets/` into a Unity project (2021.3+, uGUI package). The Editor script applies windowed / resizable / 380x640 / run-in-background once; re-apply from the menu *BP Checklist > Apply window settings*.
2. Open `Assets/Scenes/Checklist.unity` and press Play. (Any scene works: if it has no `ChecklistApp`, `ChecklistBootstrap` creates one.)

## Upgrading from an older copy
Copy the new `Assets/` over your project, then run `sh cleanup_stale_files.sh` from the repo root. Some scripts moved into `Assets/Scripts/Core/` (and two were removed); the old copies must be deleted or Unity reports duplicate types (CS0436) and missing members (CS1061).

## Using it
- **Stream** / **Full** switches between the condensed black-background layout and the full layout. Stream is the default.
- Click a heading to collapse/expand it. "Before the run" collapses itself when the run starts.
- Consecutive items with the same `"group"` share a line (`Chess: [ ] Knight [ ] King`). Items with `"count": N` inside a group are counters (`Outer 3/8`).
- **Ctrl+Q** or Settings > Exit quits (Esc closes Settings).

## Timing
- **In-game timer (IGT), no LiveSplit.** The app reads the game's own timer (`StatsLogger._recordTimer`, the value the community autosplitter uses) straight from the running game. When it starts counting from 0 the checklist timer starts, then follows the game's time (days are accumulated). Windows (native) and Linux/Proton (needs ptrace access, see below).
- **Fallback: screen watchers.** The step counter appearing (start) and the Explorer Trophy disappearing after the click (stop) can be watched on screen (Settings > Calibrate). The trophy watcher is how the timer stops. Windows + Linux/X11, game windowed or borderless.
- **Real-time clock (RTA).** A second clock under the main timer counts wall time from the same start as IGT (back-dated by the detection lag) and stops with the trophy. Loading screens and the gaps between days count toward RTA, not IGT. The Pause button pauses both, and RTA is saved in `progress.json`.
- You can always start/pause by hand with the Start button.

### Testing IGT
1. Start the game and this app. Open Settings: the IGT line shows what it is doing (`waiting for the game` > `searching the game's memory` > `reading`).
2. The first search takes a few seconds. `igt_log.txt` (in the data folder printed on launch) records every step: how many matches each scan found, the object it picked, and the timer values. **Send that file if IGT doesn't attach.**
3. Linux/Proton: reading another process needs `sudo sysctl kernel.yama.ptrace_scope=0` (or run both as the same user with that allowed).
4. If the log shows candidates but the number is wrong, adjust `timerOffset` in `igt.json`.

## Input
Keyboard shortcuts work with either input backend. To move off the legacy Input Manager: install the *Input System* package, then Edit > Project Settings > Player > Other Settings > Active Input Handling = *Input System Package (New)*.

## Tests
Edit-mode tests live in `Assets/Tests/EditMode` (Window > General > Test Runner > EditMode). The pure logic (`BPTrigger`, `BPSaveReader`, models) is in the `BPChecklist.Core` assembly so it can be tested.

## Save-file autotracking
Reads the game's save (`MtHollyBlueprint.es3`) and auto-checks items that have a `"trigger"` (`event:Name`, `field:Key>=N`, `room:NAME`). The game writes its save at the end of each in-game day.

## Troubleshooting compile errors
- **CS0436 / CS1061 about `ItemState`, `ProgressData`, `BPTrigger`**: old copies of scripts that moved into `Assets/Scripts/Core/` are still in `Assets/Scripts/`. Run `sh cleanup_stale_files.sh`.
- **`Text` / `UnityEngine.UI` not found**: the Unity UI package is missing from the project. Run `python3 tools/unity_doctor.py` (editor closed) for a diagnosis, `--fix` to add the package, or install *Unity UI* in the Package Manager.
- **`NUnit` not found in `Assets/Tests`**: the tests now compile only when the Test Framework package is installed (`tools/unity_doctor.py --fix --tests` adds it); without it they are skipped.

## Config files
Created in Unity's `Application.persistentDataPath` on first run (printed to the console): `checklist.json`, `progress.json`, `autotrack.json`, `event_aliases.json`, `watch_start.json`, `watch_stop.json`, `igt.json`, plus diagnostics `save_fields.txt`, `event_map.txt`, `events_log.txt`, `igt_log.txt`.

Save-reading approach based on AudioPixie's BPExplorerTracker and BAC0WL's explorer-tracker-addon.
