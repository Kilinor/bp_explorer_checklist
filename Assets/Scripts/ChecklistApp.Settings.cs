using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace BPChecklist
{
    // The settings panel: save slot / folder, timer start+stop watchers, reset, exit.
    public partial class ChecklistApp
    {
        class WatcherUi
        {
            public RegionWatcher w;
            public RawImage img;
            public Text info;
            public Text toggleLabel;
        }

        GameObject settingsGo;
        Text settingsInfo, defaultResetLabel, igtInfo, igtToggleLabel;
        bool defaultResetArmed;
        float defaultResetArmedUntil;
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
            igtToggleLabel = null;
            defaultResetLabel = null;
            defaultResetArmed = false;
            watcherUis.Clear();
            if (startWatcher != null) startWatcher.PreviewActive = false;
            if (stopWatcher != null) stopWatcher.PreviewActive = false;
        }

        void OpenSettings()
        {
            if (canvasGo == null || monitor == null) return;

            var overlay = NewRect("Settings", canvasGo.transform);
            settingsGo = overlay.gameObject;
            Stretch(overlay, 0, 0, 0, 0);
            overlay.gameObject.AddComponent<Image>().color = new Color(0, 0, 0, 0.8f); // dims and blocks clicks behind it

            // scrollable panel so it fits the small stream window too
            var scrollRt = NewRect("SettingsScroll", overlay);
            scrollRt.anchorMin = Vector2.zero;
            scrollRt.anchorMax = Vector2.one;
            scrollRt.offsetMin = new Vector2(10, 10);
            scrollRt.offsetMax = new Vector2(-10, -10);
            var settingsScroll = scrollRt.gameObject.AddComponent<ScrollRect>();
            var vp = NewRect("Viewport", scrollRt);
            Stretch(vp, 0, 0, 0, 0);
            vp.gameObject.AddComponent<RectMask2D>();
            vp.gameObject.AddComponent<Image>().color = PanelColor;
            var panel = NewRect("Panel", vp);
            panel.anchorMin = new Vector2(0, 1);
            panel.anchorMax = new Vector2(1, 1);
            panel.pivot = new Vector2(0.5f, 1);
            panel.anchoredPosition = Vector2.zero;
            panel.sizeDelta = Vector2.zero;
            settingsScroll.viewport = vp;
            settingsScroll.content = panel;
            settingsScroll.horizontal = false;
            settingsScroll.vertical = true;
            settingsScroll.movementType = ScrollRect.MovementType.Clamped;
            settingsScroll.scrollSensitivity = 40f;

            var vlg = panel.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(16, 16, 14, 16);
            vlg.spacing = 8;
            vlg.childControlWidth = vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            panel.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var title = NewText("Title", panel, "Settings", 26, TextAnchor.MiddleLeft, AccentColor);
            title.fontStyle = FontStyle.Bold;

            // --- save slot
            NewText("SlotLabel", panel, "Save slot", 20, TextAnchor.MiddleLeft, MutedColor);
            var slotRow = NewRect("SlotRow", panel);
            var slotLe = slotRow.gameObject.AddComponent<LayoutElement>();
            slotLe.minHeight = slotLe.preferredHeight = 44;
            var slotHlg = slotRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            slotHlg.spacing = 6;
            slotHlg.childControlWidth = slotHlg.childControlHeight = true;
            slotHlg.childForceExpandWidth = slotHlg.childForceExpandHeight = true;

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
                Text slotLabel;
                Color c = slot == monitor.Slot ? new Color(0.22f, 0.45f, 0.80f) : new Color(0.25f, 0.27f, 0.34f);
                NewButton(slotRow, "Slot " + slot, c, () => ChooseSlot(slot), out slotLabel, 20);
            }

            settingsInfo = NewText("Info", panel, "", 17, TextAnchor.UpperLeft, MutedColor);
            settingsInfo.text = SettingsInfoText();

            // --- save folder
            NewText("FolderLabel", panel, "Save folder (empty = auto-detect)", 20, TextAnchor.MiddleLeft, MutedColor);
            var fieldRt = NewRect("FolderField", panel);
            var fieldBg = fieldRt.gameObject.AddComponent<Image>();
            fieldBg.color = BoxColor;
            fieldRt.gameObject.AddComponent<LayoutElement>().minHeight = 40;
            var input = fieldRt.gameObject.AddComponent<InputField>();

            var inputText = NewText("Text", fieldRt, "", 18, TextAnchor.MiddleLeft, TextColor);
            Stretch(inputText.rectTransform, 8, 4, 8, 4);
            inputText.horizontalOverflow = HorizontalWrapMode.Overflow;
            inputText.supportRichText = false;

            var placeholder = NewText("Placeholder", fieldRt, BPSaveReader.FindSaveDirectory() ?? "(auto-detect)", 18, TextAnchor.MiddleLeft, MutedColor);
            Stretch(placeholder.rectTransform, 8, 4, 8, 4);
            placeholder.horizontalOverflow = HorizontalWrapMode.Overflow;
            placeholder.fontStyle = FontStyle.Italic;

            input.targetGraphic = fieldBg;
            input.textComponent = inputText;
            input.placeholder = placeholder;
            input.lineType = InputField.LineType.SingleLine;
            input.text = monitor.SaveDirectoryOverride;

            Text lbl;
            Color blue = new Color(0.22f, 0.34f, 0.58f);
            AddPanelButton(panel, "Apply folder", blue, () => monitor.SetSaveDirectory(input.text), out lbl);
            AddPanelButton(panel, "Re-read save now", blue, () => monitor.ForceReload(), out lbl);

            // --- true in-game timer (IGT), read from the game's memory
            NewText("TimerSection", panel, "TIMER", 15, TextAnchor.MiddleLeft, AccentColor).fontStyle = FontStyle.Bold;
            NewText("IgtLabel", panel, "In-game timer (IGT): starts the timer and keeps it on game time", 20, TextAnchor.MiddleLeft, MutedColor);
            igtInfo = NewText("IgtInfo", panel, igt.Status, 17, TextAnchor.UpperLeft, MutedColor);
            AddPanelButton(panel, IgtLabelText(), new Color(0.18f, 0.45f, 0.30f), ToggleIgt, out igtToggleLabel);
            AddPanelButton(panel, "Search game memory again", blue, () => igt.Rescan(), out lbl);

            // --- timer start / stop (screen watchers)
            NewText("WatcherSection", panel, "SCREEN WATCHERS", 15, TextAnchor.MiddleLeft, AccentColor).fontStyle = FontStyle.Bold;
            BuildWatcherSection(panel, "Start the timer when the step counter appears (Day 1)", startWatcher);
            BuildWatcherSection(panel, "Stop the timer when the Explorer Trophy disappears after the click", stopWatcher);

            // --- housekeeping
            AddPanelButton(panel, "Reset checklist to default", new Color(0.50f, 0.22f, 0.24f), OnResetDefaultClicked, out defaultResetLabel);
            AddPanelButton(panel, "Close", new Color(0.25f, 0.27f, 0.34f), CloseSettings, out lbl);
            AddPanelButton(panel, "Exit app (Ctrl+Q)", new Color(0.50f, 0.22f, 0.24f), QuitApp, out lbl);
        }

        void BuildWatcherSection(Transform panel, string title, RegionWatcher w)
        {
            NewText("WatchLabel", panel, title, 20, TextAnchor.MiddleLeft, MutedColor);

            var row = NewRect("PreviewRow", panel);
            var le = row.gameObject.AddComponent<LayoutElement>();
            le.minHeight = le.preferredHeight = 56;
            var rt = NewRect("Preview", row);
            Place(rt, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), Vector2.zero, new Vector2(56, 56));
            var img = rt.gameObject.AddComponent<RawImage>();
            img.enabled = false; // until the first capture arrives

            var ui = new WatcherUi { w = w };
            ui.img = img;
            ui.info = NewText("WatchInfo", panel, w.Status, 17, TextAnchor.UpperLeft, MutedColor);

            AddPanelButton(panel, WatcherLabelText(w), new Color(0.18f, 0.45f, 0.30f), () => ToggleWatcher(ui), out ui.toggleLabel);
            Text calLabel;
            AddPanelButton(panel, "Calibrate (5s countdown)", new Color(0.22f, 0.34f, 0.58f), () => w.CalibrateIn(5f), out calLabel);

            w.PreviewActive = true;
            watcherUis.Add(ui);
        }

        string IgtLabelText()
        {
            return igt.Enabled ? "IGT: ON (tap to turn off)" : "IGT: OFF (tap to turn on)";
        }

        void ToggleIgt()
        {
            igt.SetEnabled(!igt.Enabled);
            if (igt.Enabled && !running && progress.elapsed < 0.01f) igt.Arm();
            if (igtToggleLabel != null) igtToggleLabel.text = IgtLabelText();
        }

        string WatcherLabelText(RegionWatcher w)
        {
            return w.Enabled ? "Auto: ON (tap to turn off)" : "Auto: OFF (tap to turn on)";
        }

        void ToggleWatcher(WatcherUi ui)
        {
            ui.w.SetEnabled(!ui.w.Enabled);
            if (ui.w.Enabled)
            {
                // re-arm only when it makes sense for the current run state
                if (ui.w == startWatcher) { if (!running && progress.elapsed < 0.01f) ui.w.Arm(); }
                else if (running) ui.w.Arm();
            }
            ui.toggleLabel.text = WatcherLabelText(ui.w);
        }

        Button AddPanelButton(Transform parent, string label, Color color, UnityAction onClick, out Text labelText)
        {
            var btn = NewButton(parent, label, color, onClick, out labelText, 19);
            btn.gameObject.AddComponent<LayoutElement>().minHeight = 40;
            return btn;
        }

        void ChooseSlot(int slot)
        {
            if (slot == monitor.Slot) return;
            monitor.SetSlot(slot);
            CloseSettings();
            OpenSettings(); // redraw so the highlighted slot updates
        }

        string SettingsInfoText()
        {
            string found = "(not read yet)";
            if (monitor.Latest != null)
                found = monitor.Latest.slotsInFile.Count > 0 ? string.Join(", ", monitor.Latest.slotsInFile.ToArray()) : "none";
            return "Slots found in save: " + found + "\n" + monitor.Status;
        }

        // live updates while the panel is open (called every frame from Update)
        void RefreshSettingsLive()
        {
            if (settingsGo == null) return;

            if (settingsInfo != null && monitor != null) settingsInfo.text = SettingsInfoText();
            if (igtInfo != null && igt != null) igtInfo.text = igt.Status;

            foreach (var ui in watcherUis)
            {
                if (ui.info != null) ui.info.text = ui.w.Status;
                if (ui.img != null && ui.w.Preview != null)
                {
                    if (ui.img.texture != ui.w.Preview) ui.img.texture = ui.w.Preview;
                    ui.img.enabled = true;
                    float s = 56f / Mathf.Max(1, ui.w.RegionHeight);
                    ui.img.rectTransform.sizeDelta = new Vector2(ui.w.RegionWidth * s, 56f);
                }
            }

            if (defaultResetArmed && defaultResetLabel != null && Time.unscaledTime > defaultResetArmedUntil)
            {
                defaultResetArmed = false;
                defaultResetLabel.text = "Reset checklist to default";
            }
        }

        void OnResetDefaultClicked()
        {
            if (!defaultResetArmed)
            {
                defaultResetArmed = true;
                defaultResetArmedUntil = Time.unscaledTime + 3f;
                defaultResetLabel.text = "Tap again: clears progress + timer";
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
                if (progressPath != null) File.Delete(progressPath);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[BPChecklist] Could not delete old checklist files: " + e.Message);
            }

            running = false;
            order.Clear();
            states.Clear();
            triggers.Clear();
            autoSuppressed.Clear();

            LoadData();
            startWatcher.Arm();
            stopWatcher.Disarm();
            igtDriven = false;
            igt.ResetRun();
            RebuildUI();
            if (monitor != null && monitor.Latest != null) OnSnapshot(monitor.Latest); // re-apply what the save already shows
        }
    }
}
