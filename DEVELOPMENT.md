# Developing bp_explorer_checklist

For using the app, see [README.md](README.md).

## Setup
Open the repository folder in Unity 6000.3.29f1 (the version in `ProjectSettings/ProjectVersion.txt`), open `Assets/Scenes/Checklist.unity` and press Play. (Any scene works: if it has no `ChecklistApp`, `ChecklistBootstrap` creates one.)

To use the scripts in a project of your own instead, copy `Assets/` into it (2021.3+, uGUI package). The Editor script applies windowed / resizable / 340x580 / run-in-background and the app icon once; re-apply from the menu *BP Checklist > Apply window settings* (or *Apply app icon* for just the icon). The icon is `Assets/Icons/AppIcon.png` (1024 px), drawn from `tools/icon/AppIcon.svg`; to change it, edit the SVG and re-render it, e.g. `rsvg-convert -w 1024 -h 1024 tools/icon/AppIcon.svg -o Assets/Icons/AppIcon.png`.

### Upgrading from an older copy
Copy the new `Assets/` over your project, then run `sh cleanup_stale_files.sh` from the repo root. Some scripts moved into `Assets/Scripts/Core/` (and two were removed); the old copies must be deleted or Unity reports duplicate types (CS0436) and missing members (CS1061).

## Making a release
1. Set the version in *Edit > Project Settings > Player > Version* (`bundleVersion`), and in `README.md` (heading and file names).
2. Build from a clean checkout of the commit being released, with the editor closed, so the Settings title bar shows that commit. The editor needs Windows and Linux build support:

```
Unity -batchmode -quit -projectPath . -buildWindows64Player <out>/windows/bp_explorer_checklist.exe -logFile windows.log
Unity -batchmode -quit -projectPath . -buildLinux64Player <out>/linux/bp_explorer_checklist.x86_64 -logFile linux.log
```

3. Copy the shortcut scripts in beside each build, from the same checkout. `packaging/linux/icons` is `Assets/Icons/AppIcon.png` scaled down, so redo those if the icon changes.

```
cp "packaging/windows/Create shortcut.cmd" <out>/windows/
cp -r packaging/linux/. <out>/linux/
```

4. Zip the Windows folder and `tar.gz` the Linux folder (the tar keeps the executable bit), leaving out any `*_DoNotShip` folder, and attach both to a GitHub release tagged `v<version>` and set as the latest release. Move the `latest` tag to the same commit.

## Input
Keyboard shortcuts work with either input backend. To move off the legacy Input Manager: install the *Input System* package, then Edit > Project Settings > Player > Other Settings > Active Input Handling = *Input System Package (New)*.

## Tests
Edit-mode tests live in `Assets/Tests/EditMode` (Window > General > Test Runner > EditMode). The pure logic (`BPTrigger`, `BPSaveReader`, models) is in the `BPChecklist.Core` assembly so it can be tested.

## After a game update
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

## Troubleshooting compile errors
- **CS0436 / CS1061 about `ItemState`, `ProgressData`, `BPTrigger`**: old copies of scripts that moved into `Assets/Scripts/Core/` are still in `Assets/Scripts/`. Run `sh cleanup_stale_files.sh`.
- **`Text` / `UnityEngine.UI` not found**: the Unity UI package is missing from the project. Run `python3 tools/unity_doctor.py` (editor closed) for a diagnosis, `--fix` to add the package, or install *Unity UI* in the Package Manager.
- **`NUnit` not found in `Assets/Tests`**: the tests now compile only when the Test Framework package is installed (`tools/unity_doctor.py --fix --tests` adds it); without it they are skipped.
