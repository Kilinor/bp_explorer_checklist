# bp_explorer_checklist

**Version 1.3.1**

A small checklist and timer for Blue Prince Explorer% runs, for Windows and Linux. It sits in a small window beside the game while you record: it times the run, ticks steps off from the game's save, and shows your PB and the world record.

## Download
Get the build for your system from the [Releases page](https://github.com/Kilinor/bp_explorer_checklist-claude_ai/releases):

| System | File |
| --- | --- |
| Windows 64-bit | `bp_explorer_checklist-1.3.1-windows-x64.zip` |
| Linux 64-bit | `bp_explorer_checklist-1.3.1-linux-x64.tar.gz` |

There is no installer. Unpack it into a folder of its own and keep the files together.

- **Windows:** run `bp_explorer_checklist.exe`, or double-click `Create shortcut.cmd` once to get Desktop and Start Menu shortcuts with the app's icon. The build is not code-signed, so Windows may warn about an unknown publisher the first time (*More info > Run anyway*).
- **Linux:** run `./bp_explorer_checklist.x86_64`, or run `./install.sh` once to add the app and its icon to your applications menu (`./install.sh --uninstall` removes it). Reading the in-game timer and watching the screen need a little more, see below.

If you move the folder, run the shortcut script again.

## First run
1. Run Blue Prince windowed or borderless: the app can't see an exclusive fullscreen game.
2. Open **Settings** and check the save slot. The save folder is found by itself; if it isn't, set it there.
3. For your own PB from speedrun.com, enter your speedrun.com name under *speedrun.com*.
4. Check the in-game timer line in Settings reads `reading` once the game is running.

### On Linux with the game under Proton
- **In-game timer:** reading another process needs `sudo sysctl kernel.yama.ptrace_scope=0` (this lasts until you restart the computer), or run the Windows build inside the game's Proton prefix instead.
- **Stop watcher:** reads the game window through X11 (XWayland included), so it works with the game running under XWayland while this app runs natively on Wayland. A game window that is itself native Wayland captures as black.

## Using it
The window is small (340 x 580 by default, resizable). Everything scales with its width; in a window wider than that shape it scales with the height instead and the rows stretch.

- **Header:** the run time (RTA, the official time) in large type, a status dot, the in-game time (IGT) for reference, steps done with a percentage, a progress bar, and the last split: which step, how long it took (`+3:12`) and when it finished.
- **Personal best:** under the status, `PB 1:45:12`: your speedrun.com PB for the category, or the best run finished in this app (RTA at the Explorer Trophy, kept in `pb.json` across resets) if that one is faster. It turns red with how far over (`PB +0:12`) once the current run is already slower, and after the trophy shows `NEW PB` or `+0:42 vs PB` (with `Segmented (1 break)` under it if the run took breaks), or `Unofficial (paused)`. Each Explorer% sub-category (Settings > Category: Glitchless, the default, or NMG) keeps its own best run: Glitchless in `pb.json`, NMG in `pb_nmg.json`. Settings > Danger zone clears the chosen sub-category's best run.
- **World record:** on its own line below the PB, `WR 1:33:19 Undeleven`, with the holder's name in full, from speedrun.com.
- **List:** every step finished during a run shows its split time, including the boxes on grouped lines. A step ticked before the run, or by the save file while the clock is stopped, shows none. The current step is highlighted and counts its own time live (`+2:42`). A section heading shows `done/total`, then its finishing time in green once complete; if that time is not known (its last step has no split), the count stays and turns green. Click a heading to collapse it; "Before the run" collapses itself when the run starts. The current step and **Next** pass over collapsed sections.
- **Controls:** one wide **Start / Pause / Resume** button (green / amber / green; after the trophy it reads **Finished** and does nothing until Reset), then icon buttons for **Next** (tick the current step), **Reset** (tap twice: it turns red and asks), the **view** toggle and **Settings**.
- **Stream view** (view toggle) hides finished steps behind an "N completed" line (a step the save ticks hides at once, a line of several boxes such as the Four Flames only when all its boxes are ticked; the one you ticked last stays until the next save read, so a mis-tick can be undone) and uses a pure black background for keying in OBS. The controls sit in a strip at the bottom you can crop out.
- **Settings:** cards for the save file (slot picker, folder), the in-game timer, the stop screen watcher (switch, live preview, calibrate) and a danger zone (reset checklist, exit). The X or Esc closes it. The title bar shows the version and, in a built app, the commit it was built from (`v1.1.0 (b5b2704)`): quote it when reporting a problem.
- Consecutive items with the same `"group"` share a line (`Chess: [ ] Knight [ ] King`). A `"groupNote"` on one of them puts the group's name and that note on lines of their own above the boxes (as under *Studio Additions*). Items with `"count": N` inside a group are counters (`Outer 3/8`): click to add one, right-click to take one off. Clicking a finished counter also steps it back.
- The **Red Box** row is hidden once the **Treasure Trove** floorplan is ticked: it is left out of the counts and is never the next step. Unticking the floorplan brings it back, with its tick.
- **Ctrl+Q** quits.
- **Minimised:** while the window is minimised it draws 5 frames a second instead of 60, so it takes next to no CPU or GPU beside the game. A window that is only behind the game keeps the full rate. It stays at 60 while the stop watcher is watching (a run in progress with Auto stop on), because the watcher takes one sample per frame and needs the frames to time the finish. The rate returns to 60 as soon as the window is restored.

## Timing
Follows the speedrun.com rules for Blue Prince / Explorer%:
- **Timed in real time (RTA).** The big timer and every split are RTA. The game's in-game time (IGT) is shown underneath for reference only. It reads `IGT --` for a run whose start IGT did not see (started by hand or resumed after a relaunch), because that run is timed by the app's own clock.
- **Start: the step counter appears on Day 1** of a New Game. The clock starts by itself when the in-game timer starts counting (read from the game's memory, no LiveSplit), back-dated by what that timer already reads. If the memory can't be read, press **Start** yourself (nothing is back-dated). After Reset, the in-game timer that was already running does not start the clock again; the app waits for a new one (or one back near 0).
- **End: the frame the Explorer Trophy disappears from the table after being clicked** (before the award screen). Seen through the award title card, then back-dated; accurate to about a frame or two.
- The submitted time should still come from your video; this app is a guide.
- The app only reads the game's memory and the screen and never changes the game, the same as an auto-splitter (which the rules allow).
- You can always start/pause by hand with the Start button.
- **Finishing by hand:** during a run, tap **Stop timer** (or **Next** on it) twice within 3 seconds to stop the clock and tick the row, in both categories, also when the stop watcher is on. The first tap only asks (`Confirm stop`).
- **Segmented runs:** speedrun.com lets a long run be split into sections of at least 2 hours. Save and Quit to the main title first, then press Pause. A pause after 2 hours (RTA) of the current section is a break: the run stays official and can become the PB, and the next section starts counting on Resume. Any number of breaks is allowed and the last section can be any length. The app can't tell whether a section was replayed: each segment may only be done once, and that is up to you.
- **Pausing earlier makes the run unofficial:** the first tap only warns, a second tap within 3 seconds pauses. The same 2-hour test applies to the last saved time when you resume a run after the app closed or crashed. A run finished while the clock is stopped is unofficial too. An unofficial run stays so until Reset or the next start: its finish time is still recorded and shown, marked `Unofficial (paused)`, but it never updates or replaces the PB in `pb.json`.

### Jr Explorer
Settings > Category has **Explorer%** (the default) and **Jr Explorer**, shown together with the Explorer% sub-category choice. Like the sub-category it can be changed only before a run starts (or after a Reset). While Jr Explorer is selected:
- the **Unlocks** section (Floorplans and Studio Additions) is hidden; choosing Explorer% again brings it back, with its ticks;
- so are **Blackbridge**, **Red Box**, both **Microchips Found** boxes, the **Black** box under All drafted, **Explorer's Trophy** and **Monk Drafting Studio**;
- the colours under **All drafted** do not wait for the 16 rooms a Jr Explorer run is not asked to draft (the found floorplans and the Studio additions: Conservatory, Planetarium, Lost & Found, Treasure Trove, Throne Room, Mechanarium, Tunnel, Closed Exhibit, Dovecote, The Kennel, Casino, Clock Tower, Classroom, Solarium, Vestibule, Dormitory); every other room still counts, the Outer rooms included;
- the **stop watcher never arms** (its Settings card says so; your Explorer% "Auto stop" setting is kept for when you switch back). The finish is manual: tap **Stop timer** twice to stop the clock;
- the speedrun.com lookup (WR and PB) uses the Jr Explorer category on the "Blue Prince Category Extensions" game, with no sub-category; `runCategory` in `speedrun_com.json` holds the choice;
- the best run is kept apart, in `pb_jr_explorer.json`.

### One copy at a time
Only one checklist runs against a data folder. It keeps an exclusive lock on `instance.lock` in its data folder while it runs. A second copy started against the same folder shows "already running" for three seconds and quits, instead of overwriting the first one's progress. The lock goes when the app ends, even after a crash; a leftover `instance.lock` file is harmless.

### Stop watcher
**Stop: screen watcher** on the "THE EXPLORER'S TROPHY" title of the award screen. The moment that ends the run, the trophy vanishing from the table, can't be watched directly: the trophy sits in whichever room was drafted last. The award screen that follows always plays out the same way, so the watcher waits for its title to settle and the stop is back-dated by the gap between the two, **2.42 s** (`backdateSeconds` in `watch_stop.json`). Measured frame by frame on three run videos at 30 fps: 71 frames in the Morning Room, 74 in the Throne Room and 73 in the Vestibule (the differences come from how long the shrinking trophy stays visible). 2.42 s is the average, and all three runs stop within about 0.05 s of the real frame.

The title only needs to be on screen for about 0.15 s before you click it away; in the faster of the two runs it was up for 0.3 s.

It compares only the letters (a mask of the reference's bright pixels), never the room behind, which changes every run; the score is the share of letter pixels that are bright (about 1.0 with the title in place, near 0 otherwise; threshold 0.85). The letters must also be clearly brighter than a thin ring around them (`minContrast` 50), so a bright wall or a white flash can't pass for the title. It needs 3 samples in a row (about 0.1 s) because the title bounces in and crosses its resting place for a single frame before it settles. The box is set in fractions of the game window, so it works at any resolution with the same aspect ratio. A reference ships with the app; to make your own, save a screenshot of the whole game window showing the title as `stop_screenshot.png` in the data folder and press **Use screenshot** in Settings, or Calibrate live.

## Save-file autotracking
Reads the game's save (`MtHollyBlueprint.es3`) and auto-checks items that have a `"trigger"` (`event:Name`, `field:Key>=N`, `field:Key>N`, `room:NAME`). The game writes its save at the end of each in-game day. If the save can't be read (locked by a sync or antivirus program, say), the app tries again after 2 s, doubling the wait up to a minute. An auto-checked item you untick by hand stays unticked while the save shows what it showed when you unticked it, also after a relaunch; a new fact in the save for that item (the Classroom added from the Drafting Studio, the last of the Four Flames lit) ticks it again, as if you had never unticked it. What the save showed is kept in `progress.json`, so a fact that came while the checklist was closed ticks the item on the first read after the launch; a `progress.json` from an earlier version has nothing kept, so its first read only notes what the save shows.

Each colour under *All drafted* ticks once the save has a draft of every room of that colour, studio additions, found floorplans and outer rooms included. The Aquarium counts for Blue only, Maid's Chamber for Red only and The Armory for Gold. Black is the Treasure Trove and the Throne Room (the Tomb is part of Outer). A `checklist.json` from an earlier version gets these rules, and the Black box after Red, when it is loaded, without being rewritten; a `"trigger"` you wrote on one of these boxes is kept.

The *Classroom* box under *Studio Additions* ticks once the save has `Classroom Added` true or a draft of the Classroom. In a `"trigger"`, `||` means one part is enough (`&&` binds tighter). A `checklist.json` from an earlier version gets this rule in place of its old one.

Under *Microchips Found*, the *Bridge* box ticks once the save has `Microchip 1 Location` above 0, and the *Vase* box once it has `Vase2Break` true (Vase 2 holds the microchip). A `checklist.json` from an earlier version gets these rules the same way.

The *Cart pulled* box under *Tomb* ticks once the save has `MineCart` at 0.45 or more (it is just over 0.5 once the doorway is clear; 0.33 means the cart has not been pulled yet). It is a decimal number: `field:Key>=N`, `field:Key<=N` and `field:Key>N` read decimals, and `N` may be one. A `checklist.json` from an earlier version gets this rule the same way, also when it still has an earlier one (`field:MineCart>0` or `field:MineCart>0.34`). The box changes only when the `MineCart` number changes: then it ticks or unticks to match the rule. While the number stays the same the box is left as it is, a tick or untick by hand included.

*Monk Drafting Studio* (last under *Tasks*) is a note, not a step, shown as a title like the group names (bold, in the accent colour) with the days and cost after it on the same line: it has no box, is not counted and is never the step to do next. It works out the days the Blessing of the Monk needs from the *Studio Additions* not yet ticked (ticked by the save or by hand): *Days Required* is the number left less one, and *Cost* follows the table (7 days 77, 6 days 61, 5 days 45, 4 days 29, 3, 2 and 1 days 13). With one left it says *No longer required*, and with all of them added the note is hidden. A `checklist.json` from an earlier version gets the note at the end of its *Tasks* section when it is loaded, without being rewritten.

## speedrun.com
On start-up and every 30 minutes the app looks up the category's leaderboard on speedrun.com (API v1, read-only, no key needed): the world record, and your PB if you enter your speedrun.com name in Settings > speedrun.com. The last result is cached in `speedrun_com_cache.json`, so the header still has the numbers offline.

`speedrun_com.json` holds the settings: `user`, `game` ("Blue Prince"), `category` ("Explorer%"), `refreshMinutes`, `enabled`, and `subcategories`. The Explorer% "Ruleset" subcategory (Glitchless or NMG) is the one chosen in Settings > Category and kept in `subCategory`; it decides both the WR and the PB that are looked up, and can be changed only before a run starts (or after a Reset). For any other subcategory the leaderboard's default is used, as on the site; to pick another, add `"Variable=Value"` entries, e.g. `["Version=1.0"]`. `user` must be your speedrun.com name (case doesn't matter) and `game` the game's name or abbreviation: a near match is not used.

## Your data
Settings, progress and your best run are kept apart from the app, in:

- **Windows:** `%USERPROFILE%\AppData\LocalLow\DefaultCompany\bp_explorer_checklist`
- **Linux:** `~/.config/unity3d/DefaultCompany/bp_explorer_checklist`
- **Windows build inside the game's Proton prefix:** the Windows path above, inside `steamapps/compatdata/1569580/pfx/drive_c/users/steamuser`

To update, replace the app's folder with the new version's: your data is kept.

If `checklist.json` is empty (a write that was cut off), the app writes the built-in one again; a file with contents is never overwritten. If it can't be read or has no items, the header shows "Bad checklist" and nothing is written to `progress.json` until the file is fixed and the app restarted. Saved ticks whose id is not in `checklist.json` (a misspelt key, say) stay in `progress.json` and come back when the item does; Reset clears them.

**Debug mode** (Settings > Debug): keeps a decrypted text copy of the save file for each in-game day (the game saves at the end of each day), named like `2026-12-15_BluePrint3_day007.txt`; a second read of the same day replaces that day's file. They go to the working folder set there, or `save_backups` in the data folder when it is empty. Both are kept in `autotrack.json` (`debugMode`, `workingDirectory`). The copies are never deleted by the app, so turn it off when you are done.

Created in the data folder (see *Your data*) on first run: `checklist.json`, `progress.json`, `autotrack.json`, `event_aliases.json`, `watch_stop.json`, `igt.json`, `speedrun_com.json`, `speedrun_com_cache.json`, plus diagnostics `save_fields.txt`, `event_map.txt`, `events_log.txt`, `igt_log.txt`. In `igt.json`, an empty `processName` or `className`, or a `timerOffset` of 0, means the value built into the app (so does a default saved there by an earlier version).

Every file the app writes (`progress.json`, the PB files, `checklist.json`, the settings, the debug copies of the save) is written to a temporary file first and then moved into place, so a crash or a power cut mid-write can't leave half a file. For `progress.json` and `pb.json` the previous version is kept as `.bak`. If one is damaged or missing, the `.bak` is loaded and the damaged file is kept as `.corrupt`. If `autotrack.json`, `igt.json`, `speedrun_com.json` or `watch_stop.json` can't be read (a typo made by hand, say), it is left as it is and Settings says so (for `watch_stop.json`, on the Stop watcher card); its `.bak` or the defaults are used, and a `.corrupt` copy is kept before a change made in the app replaces it.

## Troubleshooting
- **The in-game timer doesn't attach.** The IGT line in Settings shows what it is doing (`waiting for the game` > `searching the game's memory` > `reading`); the first search takes a few seconds. While it waits for a run the app does not re-read the game's memory in full on every try: a pass that found nothing is put off while the memory layout is unchanged (never more than 15 s), and once the timer's record is known the safety-net passes come every 15 s, then 30 s, then 60 s. `igt_log.txt` in the data folder records every step. Send that file with your report. On Linux, check *On Linux with the game under Proton* above.
- **The header shows `IGT error`.** The game's memory can't be read (permissions), `StatsLogger` no longer has `_recordTimer` as a float (the log says what it found), or a run has been timed for a minute without `StatsLogger` being found. After a game update, start the run by hand until the app is updated.
- **Reporting a problem:** [open an issue](https://github.com/Kilinor/bp_explorer_checklist-claude_ai/issues) and quote the version shown in the Settings title bar.

## Building from source
See [DEVELOPMENT.md](DEVELOPMENT.md).

## Credits
Save-reading approach based on AudioPixie's BPExplorerTracker and BAC0WL's explorer-tracker-addon.

Timer autostart method: thanks to LiveSplit, wRadion and Yascob99.
