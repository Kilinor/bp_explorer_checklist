using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace BPChecklist
{
    // The settings panel: a sticky title bar with a close button, then cards for the save file, the in-game timer,
    // the stop screen watcher, and a danger zone (reset checklist, exit).
    public partial class ChecklistApp
    {
        class SwitchUi
        {
            public Button button;
            public Image track;
            public RectTransform knob;
            public bool on;
        }

        class WatcherUi
        {
            public RegionWatcher w;
            public RawImage img;
            public Text info;
            public SwitchUi toggle;
            public string note;   // outcome of "Use screenshot", shown above the live status
        }

        const float PreviewHeight = 60f;

        GameObject settingsGo;
        Text settingsInfo, igtInfo, srcInfo, debugInfo;
        SwitchUi igtSwitch, srcSwitch, debugSwitch;
        ButtonUi defaultResetBtn, clearPbBtn;
        bool defaultResetArmed, clearPbArmed;
        readonly RefreshThrottle infoThrottle = new RefreshThrottle();
        const double InfoRefreshSeconds = 0.25;
        float defaultResetArmedUntil, clearPbArmedUntil;
        readonly List<WatcherUi> watcherUis = new List<WatcherUi>();

        void ToggleSettings()
        {
            if (settingsGo != null) CloseSettings(); else OpenSettings();
        }

        void CloseSettings()
        {
            if (settingsGo != null) Destroy(settingsGo);
            settingsGo = null;
            settingsInfo = null;
            igtInfo = null;
            igtSwitch = null;
            srcInfo = null;
            srcSwitch = null;
            debugInfo = null;
            debugSwitch = null;
            defaultResetBtn = null;
            defaultResetArmed = false;
            clearPbBtn = null;
            clearPbArmed = false;
            watcherUis.Clear();
            infoThrottle.Reset();
            if (stopWatcher != null) stopWatcher.PreviewActive = false;
        }

        void OpenSettings()
        {
            if (canvasGo == null || monitor == null) return;

            var overlay = NewRect("Settings", canvasGo.transform);
            settingsGo = overlay.gameObject;
            Stretch(overlay, 0, 0, 0, 0);
            overlay.gameObject.AddComponent<Image>().color = BgColor;          // opaque: blocks clicks behind it

            // ---- title bar
            const float barH = 44f;
            var bar = NewRect("TitleBar", overlay);
            Place(bar, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1), Vector2.zero, new Vector2(0, barH));
            bar.gameObject.AddComponent<Image>().color = PanelColor;
            var title = NewText("Title", bar, "Settings", 16, TextAnchor.MiddleLeft, TextColor);
            title.fontStyle = FontStyle.Bold;
            Place(title.rectTransform, new Vector2(0, 0), new Vector2(1, 1), new Vector2(0, 0.5f), new Vector2(14, 0), new Vector2(-70, 0));
            var version = NewText("Version", bar, VersionText(), 11, TextAnchor.MiddleRight, MutedColor);
            Place(version.rectTransform, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-48, 0), new Vector2(160, 16));
            var close = NewButton(bar, "", ButtonColor, CloseSettings, 12, UiSprites.Icon.Close);
            Place(close.button.GetComponent<RectTransform>(), new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-8, 0), new Vector2(32, 32));

            // ---- scrolling body
            var scrollRt = NewRect("SettingsScroll", overlay);
            scrollRt.anchorMin = Vector2.zero;
            scrollRt.anchorMax = Vector2.one;
            scrollRt.offsetMin = Vector2.zero;
            scrollRt.offsetMax = new Vector2(0, -barH);
            var settingsScroll = scrollRt.gameObject.AddComponent<ScrollRect>();
            var vp = NewRect("Viewport", scrollRt);
            Stretch(vp, 0, 0, 0, 0);
            vp.gameObject.AddComponent<RectMask2D>();
            vp.gameObject.AddComponent<Image>().color = new Color(0, 0, 0, 0);
            var body = NewRect("Body", vp);
            body.anchorMin = new Vector2(0, 1);
            body.anchorMax = new Vector2(1, 1);
            body.pivot = new Vector2(0.5f, 1);
            body.anchoredPosition = Vector2.zero;
            body.sizeDelta = Vector2.zero;
            settingsScroll.viewport = vp;
            settingsScroll.content = body;
            settingsScroll.horizontal = false;
            settingsScroll.vertical = true;
            settingsScroll.movementType = ScrollRect.MovementType.Clamped;
            settingsScroll.scrollSensitivity = 30f;

            var vlg = body.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(10, 10, 10, 14);
            vlg.spacing = 10;
            vlg.childControlWidth = vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            body.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            BuildSaveCard(body);
            BuildTimerCard(body);
            BuildCategoryCard(body);
            BuildSpeedrunComCard(body);
            if (AutoStop) BuildWatcherCard(body, "Stop watcher", "Stop when the trophy vanishes from the table (seen via the award title, back-dated)", "Auto stop", stopWatcher);
            else BuildStopWatcherOffCard(body);
            BuildDebugCard(body);
            BuildDangerCard(body);
        }

        // a built app carries the commit it was built from (BuildCommitStamp); in the editor there is none
        static string VersionText()
        {
            string commit = "";
            try
            {
                string path = Path.Combine(Application.streamingAssetsPath, VersionLabel.CommitFile);
                if (File.Exists(path)) commit = File.ReadAllText(path);
            }
            catch (System.Exception e) { Debug.LogWarning("[BPChecklist] Could not read the build commit: " + e.Message); }
            return VersionLabel.Format(Application.version, commit);
        }

        // ------------------------------------------------------------------ cards

        void BuildSaveCard(Transform body)
        {
            var card = NewCard(body, "Save file");

            // segmented slot picker
            var seg = NewRect("Slots", card);
            Fill(seg, BoxColor, 7f);
            var segLe = seg.gameObject.AddComponent<LayoutElement>();
            segLe.minHeight = segLe.preferredHeight = 32;
            var segHlg = seg.gameObject.AddComponent<HorizontalLayoutGroup>();
            segHlg.padding = new RectOffset(3, 3, 3, 3);
            segHlg.spacing = 3;
            segHlg.childControlWidth = segHlg.childControlHeight = true;
            segHlg.childForceExpandWidth = segHlg.childForceExpandHeight = true;

            var slots = new SortedSet<int> { 1, 2, 3, 4, monitor.Slot };
            if (monitor.Latest != null)
                foreach (var key in monitor.Latest.slotsInFile)
                {
                    int n = BPSaveReader.SlotNumber(key);
                    if (n > 0) slots.Add(n);
                }
            foreach (int s in slots)
            {
                int slot = s;
                bool selected = slot == monitor.Slot;
                var b = NewButton(seg, "Slot " + slot, selected ? AccentFillColor : BoxColor, () => ChooseSlot(slot), 12);
                b.layout.minHeight = 26f;
                b.label.color = selected ? TextColor : MutedColor;
            }

            settingsInfo = NewText("Info", card, SettingsInfoText(), 11, TextAnchor.UpperLeft, MutedColor);

            // folder: input + Apply on one line
            NewText("FolderLabel", card, "Save folder (empty = auto-detect)", 11, TextAnchor.MiddleLeft, MutedColor);
            var folderRow = NewRect("FolderRow", card);
            var frHlg = folderRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            frHlg.spacing = 6;
            frHlg.childControlWidth = frHlg.childControlHeight = true;
            frHlg.childForceExpandWidth = false;
            frHlg.childForceExpandHeight = true;
            var frLe = folderRow.gameObject.AddComponent<LayoutElement>();
            frLe.minHeight = frLe.preferredHeight = 32;

            var fieldRt = NewRect("FolderField", folderRow);
            var fieldBg = Fill(fieldRt, BoxColor, 6f);
            fieldRt.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
            var input = fieldRt.gameObject.AddComponent<InputField>();

            var inputText = NewText("Text", fieldRt, "", 11, TextAnchor.MiddleLeft, TextColor);
            Stretch(inputText.rectTransform, 8, 2, 8, 2);
            inputText.horizontalOverflow = HorizontalWrapMode.Overflow;
            inputText.supportRichText = false;

            var placeholder = NewText("Placeholder", fieldRt, BPSaveReader.FindSaveDirectory() ?? "(auto-detect)", 11, TextAnchor.MiddleLeft, MutedColor);
            Stretch(placeholder.rectTransform, 8, 2, 8, 2);
            placeholder.horizontalOverflow = HorizontalWrapMode.Overflow;
            placeholder.fontStyle = FontStyle.Italic;

            input.targetGraphic = fieldBg;
            input.textComponent = inputText;
            input.placeholder = placeholder;
            input.lineType = InputField.LineType.SingleLine;
            input.text = monitor.SaveDirectoryOverride;

            var apply = NewButton(folderRow, "Apply", AccentFillColor, () => monitor.SetSaveDirectory(input.text), 12);
            apply.layout.minWidth = 64f;

            NewButton(card, "Re-read save now", ButtonColor, () => monitor.ForceReload(), 12);
        }

        void BuildTimerCard(Transform body)
        {
            var card = NewCard(body, "Timer");
            NewText("TimingNote", card, "Runs are timed in real time (RTA). The in-game timer (IGT) starts the clock on Day 1 and is shown for reference.",
                    11, TextAnchor.UpperLeft, MutedColor);
            igtSwitch = NewSwitch(card, "Read the in-game timer", igt.Enabled, ToggleIgt);
            igtInfo = NewText("IgtInfo", card, IgtInfoText(), 11, TextAnchor.UpperLeft, MutedColor);
            NewButton(card, "Search game memory again", ButtonColor, () => igt.Rescan(), 12);
        }

        // the category (Explorer% or Jr Explorer) and, for Explorer%, its sub-category: which speedrun.com board is
        // looked up, which best run is kept and which sections the checklist shows
        void BuildCategoryCard(Transform body)
        {
            var card = NewCard(body, "Category");
            NewText("CategoryName", card, CategoryText(), 13, TextAnchor.MiddleLeft, TextColor);

            BuildChoiceRow(card, "Categories", RunCategory.Categories, src.Settings.runCategory, ChooseCategory);
            if (RunCategory.HasSubCategory(src.Settings.runCategory))
                BuildChoiceRow(card, "SubCategories", RunCategory.SubCategories, src.Settings.subCategory, ChooseSubCategory);

            NewText("CategoryNote", card, !CategoryCanChange
                    ? "A run has started: Reset to change the category."
                    : RunCategory.IsJrExplorer(src.Settings.runCategory)
                        ? "Jr Explorer has its own best run. Unlocks, Blackbridge, Red Box, microchips, Black rooms and the Explorer's Trophy are hidden; you stop the timer yourself."
                        : "NMG and Glitchless keep separate best runs.", 11, TextAnchor.UpperLeft, MutedColor);
        }

        // a segmented selector: one button per choice, the chosen one highlighted
        void BuildChoiceRow(Transform card, string name, string[] choices, string chosen, System.Action<string> choose)
        {
            var seg = NewRect(name, card);
            Fill(seg, BoxColor, 7f);
            var segLe = seg.gameObject.AddComponent<LayoutElement>();
            segLe.minHeight = segLe.preferredHeight = 32;
            var segHlg = seg.gameObject.AddComponent<HorizontalLayoutGroup>();
            segHlg.padding = new RectOffset(3, 3, 3, 3);
            segHlg.spacing = 3;
            segHlg.childControlWidth = segHlg.childControlHeight = true;
            segHlg.childForceExpandWidth = segHlg.childForceExpandHeight = true;
            foreach (string name2 in choices)
            {
                string choice = name2;
                bool selected = choice == chosen;
                var b = NewButton(seg, choice, selected ? AccentFillColor : BoxColor, () => choose(choice), 12);
                b.layout.minHeight = 26f;
                b.label.color = selected ? TextColor : MutedColor;
            }
        }

        // Jr Explorer: the watcher never arms, so there is nothing to switch or calibrate
        void BuildStopWatcherOffCard(Transform body)
        {
            var card = NewCard(body, "Stop watcher");
            NewText("Desc", card, "Off in Jr Explorer: finish by hand (tick Stop timer). Your Explorer% setting is kept.", 11, TextAnchor.UpperLeft, MutedColor);
        }

        string CategoryText() { return RunCategory.Describe(src.Settings.runCategory, src.Settings.subCategory); }

        bool CategoryCanChange
        {
            get { return RunCategory.CanChange(running, progress.finished, Mathf.Max(progress.elapsed, (float)progress.rta)); }
        }

        void ChooseCategory(string category)
        {
            category = RunCategory.NormalizeCategory(category);
            if (category == src.Settings.runCategory || !CategoryCanChange) return;
            src.SetCategory(category);
            stopWatcher.Disarm();
            LoadPb(); // the best run of that category

            // the checklist shows that category's sections: load it again, as Reset checklist to default does (progress is kept)
            Save();
            order.Clear();
            states.Clear();
            triggers.Clear();
            LoadData();
            RebuildUI();
            if (monitor != null && monitor.Latest != null) ApplySnapshot(monitor.Latest, false, false); // re-apply what the save already shows
            OpenSettings(); // redraw so the selection and the cards update
        }

        void ChooseSubCategory(string sub)
        {
            sub = RunCategory.NormalizeSub(sub);
            if (sub == src.Settings.subCategory || !CategoryCanChange) return;
            src.SetSubCategory(sub);
            LoadPb(); // the best run of that sub-category
            UpdateTimerText();
            CloseSettings();
            OpenSettings(); // redraw so the selection updates
        }

        void BuildSpeedrunComCard(Transform body)
        {
            var card = NewCard(body, "speedrun.com");
            NewText("SrcNote", card, "World record and your PB for " + CategoryText() + ". The header shows your "
                    + "speedrun.com PB, or a faster run finished in this app.", 11, TextAnchor.UpperLeft, MutedColor);
            srcSwitch = NewSwitch(card, "Look up WR and PB", src.Settings.enabled, () =>
            {
                src.SetEnabled(!src.Settings.enabled);
                SetSwitch(srcSwitch, src.Settings.enabled);
                UpdateTimerText();
            });

            NewText("UserLabel", card, "Your speedrun.com name", 11, TextAnchor.MiddleLeft, MutedColor);
            var row = NewRect("UserRow", card);
            var hlg = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 6;
            hlg.childControlWidth = hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = true;
            var rowLe = row.gameObject.AddComponent<LayoutElement>();
            rowLe.minHeight = rowLe.preferredHeight = 32;
            var input = NewInputField(row, src.Settings.user, "(WR only)");
            var save = NewButton(row, "Save", AccentFillColor, () => src.SetUser(input.text), 12);
            save.layout.minWidth = 64f;

            srcInfo = NewText("SrcInfo", card, SpeedrunComInfoText(), 11, TextAnchor.UpperLeft, MutedColor);
            NewButton(card, "Look up now", ButtonColor, () => src.Refresh(), 12);
        }

        string SpeedrunComInfoText()
        {
            var r = src.Result;
            var lines = new List<string>();
            string board = string.IsNullOrEmpty(r.categoryName) ? src.Settings.EffectiveCategory() : r.categoryName;
            if (!string.IsNullOrEmpty(r.subcategoryText)) board += " (" + r.subcategoryText + ")";
            lines.Add(board);
            lines.Add(r.wr > 0 ? "WR " + FormatTime((float)r.wr, true) + (string.IsNullOrEmpty(r.wrPlayer) ? "" : " by " + r.wrPlayer) : "WR --");
            if (!string.IsNullOrEmpty(src.Settings.user))
                lines.Add(r.pb > 0 ? "Your PB " + FormatTime((float)r.pb, true) + (r.pbPlace > 0 ? "  (#" + r.pbPlace + ")" : "") : "Your PB --");
            if (pb != null)
            {
                bool isLocal;
                CurrentPb(out isLocal);
                lines.Add("Best run in this app " + FormatTime((float)pb.rta, true) + (isLocal ? "  (shown, it's faster)" : ""));
            }
            lines.Add(src.Status);
            if (src.SettingsProblem != null) lines.Add(src.SettingsProblem);
            return string.Join("\n", lines.ToArray());
        }

        // single-line text box with a placeholder
        InputField NewInputField(Transform parent, string text, string placeholderText)
        {
            var fieldRt = NewRect("Field", parent);
            var fieldBg = Fill(fieldRt, BoxColor, 6f);
            fieldRt.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
            var input = fieldRt.gameObject.AddComponent<InputField>();

            var inputText = NewText("Text", fieldRt, "", 12, TextAnchor.MiddleLeft, TextColor);
            Stretch(inputText.rectTransform, 8, 2, 8, 2);
            inputText.horizontalOverflow = HorizontalWrapMode.Overflow;
            inputText.supportRichText = false;

            var placeholder = NewText("Placeholder", fieldRt, placeholderText, 12, TextAnchor.MiddleLeft, MutedColor);
            Stretch(placeholder.rectTransform, 8, 2, 8, 2);
            placeholder.fontStyle = FontStyle.Italic;

            input.targetGraphic = fieldBg;
            input.textComponent = inputText;
            input.placeholder = placeholder;
            input.lineType = InputField.LineType.SingleLine;
            input.text = text ?? "";
            return input;
        }

        void BuildWatcherCard(Transform body, string cardTitle, string description, string switchLabel, RegionWatcher w)
        {
            var card = NewCard(body, cardTitle);
            NewText("Desc", card, description, 11, TextAnchor.UpperLeft, MutedColor);

            var ui = new WatcherUi { w = w };
            ui.toggle = NewSwitch(card, switchLabel, w.Enabled, () => ToggleWatcher(ui));

            // live preview of the watched region, framed
            var frame = NewRect("PreviewFrame", card);
            Fill(frame, BoxColor, 6f);
            var fLe = frame.gameObject.AddComponent<LayoutElement>();
            fLe.minHeight = fLe.preferredHeight = PreviewHeight + 8;
            var rt = NewRect("Preview", frame);
            Place(rt, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(4, 0), new Vector2(PreviewHeight, PreviewHeight));
            ui.img = rt.gameObject.AddComponent<RawImage>();
            ui.img.enabled = false; // until the first capture arrives

            ui.info = NewText("WatchInfo", card, WatcherInfoText(w), 11, TextAnchor.UpperLeft, MutedColor);
            NewButton(card, "Calibrate (5 s countdown)", ButtonColor, () => Calibrate(ui), 12);
            if (w == stopWatcher)
            {
                // the trophy is only on screen at the end of a run, so a screenshot of it can stand in
                NewText("ShotHint", card, "Or save a screenshot of the whole game window showing the trophy title as "
                        + "stop_screenshot.png in the data folder, then:", 11, TextAnchor.UpperLeft, MutedColor);
                NewButton(card, "Use screenshot", ButtonColor,
                          () => UseScreenshot(ui, Path.Combine(Application.persistentDataPath, "stop_screenshot.png")), 12);
                NewButton(card, "Use built-in", ButtonColor, () => UseBuiltIn(ui), 12);
            }

            w.PreviewActive = true;
            watcherUis.Add(ui);
        }

        void Calibrate(WatcherUi ui)
        {
            ui.note = null;
            ui.w.CalibrateIn(5f);
        }

        void UseBuiltIn(WatcherUi ui)
        {
            ui.note = null; // it was about the calibration that is now gone
            ui.w.UseBuiltIn();
        }

        // the watcher rewrites its Status with every sample while the panel is open, so the outcome is kept beside it
        void UseScreenshot(WatcherUi ui, string path)
        {
            ui.w.CalibrateFromScreenshot(path, out ui.note);
            if (ui.info != null) ui.info.text = WatchText(ui);
        }

        static string WatchText(WatcherUi ui)
        {
            string live = WatcherInfoText(ui.w);
            return ui.note == null ? live : ui.note + "\n" + live;
        }

        // debug mode: a decrypted text copy of the save for each in-game day, in the working folder (#143)
        void BuildDebugCard(Transform body)
        {
            var card = NewCard(body, "Debug");
            NewText("DebugNote", card, "Keeps a decrypted text copy of the save file for each in-game day, for finding save "
                    + "fields or reporting a problem. Files are named date_slot_day.", 11, TextAnchor.UpperLeft, MutedColor);
            debugSwitch = NewSwitch(card, "Debug mode", monitor.DebugMode, () =>
            {
                monitor.SetDebugMode(!monitor.DebugMode);
                SetSwitch(debugSwitch, monitor.DebugMode);
            });

            NewText("WorkDirLabel", card, "Working folder (empty = save_backups in the data folder)", 11, TextAnchor.MiddleLeft, MutedColor);
            var row = NewRect("WorkDirRow", card);
            var hlg = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 6;
            hlg.childControlWidth = hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = true;
            var rowLe = row.gameObject.AddComponent<LayoutElement>();
            rowLe.minHeight = rowLe.preferredHeight = 32;
            var input = NewInputField(row, monitor.WorkingDirectory, "(default)");
            var apply = NewButton(row, "Apply", AccentFillColor, () => monitor.SetWorkingDirectory(input.text), 12);
            apply.layout.minWidth = 64f;

            debugInfo = NewText("DebugInfo", card, DebugInfoText(), 11, TextAnchor.UpperLeft, MutedColor);
        }

        string DebugInfoText()
        {
            if (!monitor.DebugMode) return "Off";
            return (string.IsNullOrEmpty(monitor.DebugStatus) ? "On: the next save read is copied" : monitor.DebugStatus)
                   + "\nFolder: " + monitor.BackupFolder;
        }

        void BuildDangerCard(Transform body)
        {
            var card = NewCard(body, "Danger zone");
            defaultResetBtn = NewButton(card, "Reset checklist to default", ButtonColor, OnResetDefaultClicked, 12);
            defaultResetBtn.label.color = BadColor;
            clearPbBtn = NewButton(card, ClearPbLabel(), ButtonColor, OnClearPbClicked, 12);
            clearPbBtn.label.color = BadColor;
            var exit = NewButton(card, "Exit app  (Ctrl+Q)", ButtonColor, QuitApp, 12);
            exit.label.color = BadColor;
        }

        // ------------------------------------------------------------------ building blocks

        RectTransform NewCard(Transform parent, string title)
        {
            var card = NewRect("Card_" + title, parent);
            Fill(card, PanelColor, 8f);
            var vlg = card.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(12, 12, 10, 12);
            vlg.spacing = 7;
            vlg.childControlWidth = vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            var t = NewText("CardTitle", card, title.ToUpperInvariant(), 10, TextAnchor.MiddleLeft, AccentColor);
            t.fontStyle = FontStyle.Bold;
            return card;
        }

        // "Label ............ (●○)"   the whole row is the click target
        SwitchUi NewSwitch(Transform parent, string label, bool on, UnityAction onClick)
        {
            var row = NewRect("Switch_" + label, parent);
            var hit = row.gameObject.AddComponent<Image>();
            hit.color = new Color(0, 0, 0, 0);
            var rowLe = row.gameObject.AddComponent<LayoutElement>();
            rowLe.minHeight = rowLe.preferredHeight = 28;

            var text = NewText("Label", row, label, 13, TextAnchor.MiddleLeft, TextColor);
            Place(text.rectTransform, new Vector2(0, 0), new Vector2(1, 1), new Vector2(0, 0.5f), Vector2.zero, new Vector2(-50, 0));

            var track = NewRect("Track", row);
            Place(track, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(1, 0.5f), Vector2.zero, new Vector2(36, 20));
            var trackImg = Fill(track, TrackColor, 10f);
            trackImg.raycastTarget = false;

            var knob = NewRect("Knob", track);
            Place(knob, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(3, 0), new Vector2(14, 14));
            Fill(knob, TextColor, 7f).raycastTarget = false;

            var sw = new SwitchUi { track = trackImg, knob = knob };
            sw.button = row.gameObject.AddComponent<Button>();
            sw.button.transition = Selectable.Transition.None;
            sw.button.navigation = new Navigation { mode = Navigation.Mode.None };
            sw.button.targetGraphic = hit;
            sw.button.onClick.AddListener(onClick);
            SetSwitch(sw, on);
            return sw;
        }

        static void SetSwitch(SwitchUi sw, bool on)
        {
            if (sw == null) return;
            sw.on = on;
            sw.track.color = on ? DoneColor : TrackColor;
            sw.knob.anchoredPosition = new Vector2(on ? 19f : 3f, 0f);
        }

        // ------------------------------------------------------------------ actions

        void ToggleIgt()
        {
            igt.SetEnabled(!igt.Enabled);
            if (igt.Enabled && !running && progress.elapsed < 0.01f) igt.Arm();
            SetSwitch(igtSwitch, igt.Enabled);
        }

        void ToggleWatcher(WatcherUi ui)
        {
            ui.w.SetEnabled(!ui.w.Enabled);
            if (ui.w.Enabled && running && (ui.w != stopWatcher || AutoStop)) ui.w.Arm(); // there is only something to stop while a run is going
            SetSwitch(ui.toggle, ui.w.Enabled);
        }

        void ChooseSlot(int slot)
        {
            if (slot == monitor.Slot) return;
            monitor.SetSlot(slot);
            CloseSettings();
            OpenSettings(); // redraw so the selected slot updates
        }

        string SettingsInfoText()
        {
            string found = "(not read yet)";
            if (monitor.Latest != null)
                found = monitor.Latest.slotsInFile.Count > 0 ? string.Join(", ", monitor.Latest.slotsInFile.ToArray()) : "none";
            return WithProblem("Slots found in save: " + found + "\n" + monitor.Status, monitor.SettingsProblem);
        }

        string IgtInfoText() { return WithProblem(igt.Status, igt.SettingsProblem); }

        static string WatcherInfoText(RegionWatcher w) { return WithProblem(w.Status, w.SettingsProblem); }

        static string WithProblem(string text, string problem) { return problem == null ? text : text + "\n" + problem; }

        // live updates while the panel is open (called every frame from Update)
        void RefreshSettingsLive()
        {
            if (settingsGo == null) return;

            // the info texts are strings built from several sources: a few times a second is plenty
            bool texts = infoThrottle.Due(Time.unscaledTime, InfoRefreshSeconds);
            if (texts)
            {
                if (settingsInfo != null && monitor != null) settingsInfo.text = SettingsInfoText();
                if (igtInfo != null && igt != null) igtInfo.text = IgtInfoText();
                if (srcInfo != null && src != null) srcInfo.text = SpeedrunComInfoText();
                if (debugInfo != null && monitor != null) debugInfo.text = DebugInfoText();
            }

            foreach (var ui in watcherUis)
            {
                if (texts && ui.info != null) ui.info.text = WatchText(ui);
                if (ui.img != null && ui.w.Preview != null)
                {
                    if (ui.img.texture != ui.w.Preview) ui.img.texture = ui.w.Preview;
                    ui.img.enabled = true;
                    float s = PreviewHeight / Mathf.Max(1, ui.w.RegionHeight);
                    ui.img.rectTransform.sizeDelta = new Vector2(ui.w.RegionWidth * s, PreviewHeight);
                }
            }

            if (clearPbArmed && clearPbBtn != null && Time.unscaledTime > clearPbArmedUntil)
            {
                clearPbArmed = false;
                clearPbBtn.label.text = ClearPbLabel();
                clearPbBtn.label.color = BadColor;
                SetFill(clearPbBtn, ButtonColor);
            }

            if (defaultResetArmed && defaultResetBtn != null && Time.unscaledTime > defaultResetArmedUntil)
            {
                defaultResetArmed = false;
                defaultResetBtn.label.text = "Reset checklist to default";
                defaultResetBtn.label.color = BadColor;
                SetFill(defaultResetBtn, ButtonColor);
            }
        }

        string ClearPbLabel()
        {
            string what = "this app's best " + (RunCategory.HasSubCategory(src.Settings.runCategory) ? src.Settings.subCategory : RunCategory.JrExplorer) + " run";
            return pb != null ? "Clear " + what + " (" + FormatTime((float)pb.rta, false) + ")" : "Clear " + what + " (none yet)";
        }

        void OnClearPbClicked()
        {
            if (pb == null) return;
            if (!clearPbArmed)
            {
                clearPbArmed = true;
                clearPbArmedUntil = Time.unscaledTime + 3f;
                clearPbBtn.label.text = "Tap again to clear it";
                clearPbBtn.label.color = TextColor;
                SetFill(clearPbBtn, DangerColor);
                return;
            }
            clearPbArmed = false;
            ClearPb();
            clearPbBtn.label.text = ClearPbLabel();
            clearPbBtn.label.color = BadColor;
            SetFill(clearPbBtn, ButtonColor);
        }

        void OnResetDefaultClicked()
        {
            if (!defaultResetArmed)
            {
                defaultResetArmed = true;
                defaultResetArmedUntil = Time.unscaledTime + 3f;
                defaultResetBtn.label.text = "Tap again: clears progress + timer";
                defaultResetBtn.label.color = TextColor;
                SetFill(defaultResetBtn, DangerColor);
                return;
            }
            CloseSettings();
            ResetChecklistToDefault();
        }

        // Re-copies default_checklist.json over checklist.json and starts the run state fresh.
        void ResetChecklistToDefault()
        {
            try
            {
                File.Delete(Path.Combine(Application.persistentDataPath, DefinitionFile));
                if (progressPath != null) SafeFile.Delete(progressPath);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[BPChecklist] Could not delete old checklist files: " + e.Message);
            }

            running = false;
            rtaClock = null;
            order.Clear();
            states.Clear();
            triggers.Clear();
            autoSuppressed.Clear();

            long resetUtcTicks = progress.resetUtcTicks; // the old run's save stays old
            LoadData();
            progress.resetUtcTicks = resetUtcTicks;
            Save();
            stopWatcher.Disarm();
            igtDriven = false;
            igt.ResetRun();
            RebuildUI();
            if (monitor != null && monitor.Latest != null) ApplySnapshot(monitor.Latest, false, false); // re-apply what the save already shows
        }
    }
}
