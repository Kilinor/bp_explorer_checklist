# Changelog

## Unreleased

### New feature
- **Segmented runs** (#180): a pause after a section of at least 2 hours (RTA) is a break, so the run stays official, can become the PB and shows `Segmented (N breaks)`. An earlier pause makes it unofficial and now takes a second tap. The same test applies when a run is resumed after the app closed or crashed; finishing with the clock stopped is still unofficial. Resuming no longer makes a run unofficial by itself.

### Fixes
- **Stop timer by hand takes two taps** (#182): during a run the first tap (or **Next**) only asks, a second within 3 seconds stops the clock and ticks the row. It now stops the clock in Explorer% too, not only in Jr Explorer.

## 1.3.1

### Fixes
- **A row unticked by hand stays unticked until the save shows something new** (#169): the untick holds against what the save showed when it was made. The same facts in a later read, or after a relaunch, do not tick it again. A new fact for that row ticks it again and forgets the untick (Classroom Added from the Drafting Studio, the last of the Four Flames). `progress.json` now keeps those facts for each unticked row (`untickedFacts`); an older `progress.json` without them loads and holds the untick on its first read.
- **Stream view hides a row only when every box on it is ticked** (#169): a row the save ticks hides at once; a row ticked by hand stays until the next save read. The Four Flames line stays while a flame is still unlit.
- **Reset forgets the old run's save** (#169): a save older than the Reset is not applied again, also when it is only shown again. A hand tick and untick before the new run's first read records nothing from the old run, so a fact in that first read ticks the row.

## 1.3.0

### New feature
- **Monk Drafting Studio note under Tasks** (#154): shows the days the Blessing of the Monk needs and what it costs, worked out from the Studio Additions not yet ticked. It is a note, not a step: no box, not counted, never the step to do next. Hidden in Jr Explorer, and when all additions are done.
- **Monk Drafting Studio row shown as a title** (#166): the name is drawn like the group names (bold, accent colour) with the days and cost after it on the same line.

### Fixes
- **Files are written atomically** (#144): `progress.json`, the PB files, `checklist.json`, the settings and the debug copies of the save go to a temporary file first and are then moved into place. An empty `checklist.json` (a cut-off write) is made again from the built-in one.
- **In-game timer switch-off race** (#145): a scan that ends after the reader was switched off no longer overwrites its status.
- **Stop watcher scoring** (#146): the screen watcher greys only the mask and ring pixels when scoring the title, not the room behind.
- **Less memory scanning while waiting for a run** (#147): a full pass that found nothing is put off while the game's memory layout is unchanged (at most 15 s); the safety-net passes come every 15 s, then 30 s, then 60 s.
- **Lower frame rate while minimised** (#148): 5 fps instead of 60 with the window minimised. It stays at 60 while the stop watcher is watching.
- **One copy at a time** (#149): a second copy on the same data folder shows "already running" for three seconds and quits.
- **Jr Explorer All drafted boxes** (#150): they no longer wait for the 16 rooms a Jr Explorer run is not asked to draft. The Outer rooms still count.
- **Settings info texts refresh about four times a second** (#151), not every frame.
- **Live split text** (#152): rebuilt only when the whole second changes.

### Tooling
- `tools/e2e.sh` (#153): end-to-end compile, EditMode tests, Linux and Windows builds, and a run of each (Linux directly, Windows under Wine). See DEVELOPMENT.md.
