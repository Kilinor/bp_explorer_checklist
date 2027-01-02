using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace BPChecklist
{
    // Building the UI at runtime. Designed for a small window (about 340 x 600): one layout for both views.
    //
    //   ┌────────────────────────────────┐
    //   │ 1:23:45.67            IGT live ●│  header: RTA (official time), status
    //   │ IGT 1:20:11.02      12/58 · 21% │          IGT, progress
    //   │ ▬▬▬▬▬▬▬▬▬▬▬▬░░░░░░░░░░░░░░░░░░░ │          progress bar
    //   │ LAST  West Gate    +0:42 1:23:04│          last split: step, its duration, split time
    //   ├────────────────────────────────┤
    //   │ ▾ TASKS                    7/20 │  list: sections, rows, inline groups
    //   │ ┃☐ Current step           +1:12 │        the current step counts its own time live
    //   ├────────────────────────────────┤
    //   │ [ ▶ Start      ] [⏭] [↺] [≡] [⚙]│  controls: primary + icon buttons
    //   └────────────────────────────────┘
    //
    // Stream view (the ≡ button) hides finished steps and uses a pure black background for keying in OBS.
    public partial class ChecklistApp
    {
        /// <summary>A button built by NewButton: background, optional icon and label.</summary>
        class ButtonUi
        {
            public Button button;
            public Image icon;
            public Text label;
            public LayoutElement layout;
        }

        const float RefWidth = 360f;                     // canvas units
        const float RefHeight = RefWidth * 580f / 340f;  // the default window's shape

        void BuildUI()
        {
            if (font == null) font = LoadFont();

            canvasGo = new GameObject("ChecklistCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);
            canvasGo.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(RefWidth, RefHeight);
            // scale by whichever side is tighter, so a wide window stretches the rows instead of pushing the list out
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            Transform root = canvasGo.transform;

            // background (pure black in stream view so OBS can luma-key it)
            var bg = NewRect("Background", root);
            Stretch(bg, 0, 0, 0, 0);
            bg.gameObject.AddComponent<Image>().color = compact ? Color.black : BgColor;

            BuildHeader(root);
            BuildControls(root);
            BuildList(root);
        }

        // ------------------------------------------------------------------ header: times and progress

        void BuildHeader(Transform root)
        {
            var header = NewRect("Header", root);
            Place(header, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1), Vector2.zero, new Vector2(0, HeaderH));

            // the official time (RTA), as large as the space allows
            timerText = NewText("Timer", header, "0:00.00", 40, TextAnchor.MiddleLeft, TextColor);
            timerText.fontStyle = FontStyle.Bold;
            timerText.horizontalOverflow = HorizontalWrapMode.Overflow;
            Place(timerText.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(12, -2), new Vector2(240, 50));
            // the clocks change every frame: on canvases of their own, so the rest of the UI is not rebuilt with them
            timerText.gameObject.AddComponent<Canvas>();

            // status: dot at the right edge, short label to its left
            statusDot = NewImage("StatusDot", header, UiSprites.Get(UiSprites.Icon.Dot), MutedColor);
            Place(statusDot.rectTransform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(1, 1), new Vector2(-12, -9), new Vector2(8, 8));
            statusText = NewText("Status", header, "", 11, TextAnchor.MiddleRight, MutedColor);
            Place(statusText.rectTransform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(1, 1), new Vector2(-24, -5), new Vector2(120, 16));

            // personal best (speedrun.com, or a faster run finished here), RTA at the Explorer Trophy
            pbText = NewText("PersonalBest", header, "", 12, TextAnchor.MiddleRight, MutedColor);
            pbText.fontStyle = FontStyle.Bold;
            pbText.horizontalOverflow = HorizontalWrapMode.Overflow; // "Unofficial (paused)" must not wrap
            Place(pbText.rectTransform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(1, 1), new Vector2(-12, -20), new Vector2(130, 16));

            // under a finished run's result: "Segmented (1 break)" (#180)
            breaksText = NewText("Breaks", header, "", 11, TextAnchor.MiddleRight, MutedColor);
            Place(breaksText.rectTransform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(1, 1), new Vector2(-12, -36), new Vector2(130, 16));

            // world record from speedrun.com, on a full-width line below the timer so the holder's name is never cut
            wrText = NewText("WorldRecord", header, "", 11, TextAnchor.MiddleRight, MutedColor);
            wrText.horizontalOverflow = HorizontalWrapMode.Overflow;
            Place(wrText.rectTransform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(1, 1), new Vector2(-12, -52), new Vector2(336, 15));

            // next line: IGT on the left, progress on the right
            igtText = NewText("Igt", header, "", 12, TextAnchor.MiddleLeft, MutedColor);
            Place(igtText.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(14, -67), new Vector2(190, 18));
            igtText.gameObject.AddComponent<Canvas>();
            progressText = NewText("Progress", header, "", 12, TextAnchor.MiddleRight, MutedColor);
            Place(progressText.rectTransform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(1, 1), new Vector2(-12, -67), new Vector2(150, 18));

            // progress bar
            var barBg = NewRect("BarBg", header);
            Place(barBg, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1), new Vector2(0, -90), new Vector2(-24, 4));
            Fill(barBg, TrackColor, 2f);
            barFill = NewRect("BarFill", barBg);
            barFill.anchorMin = Vector2.zero;
            barFill.anchorMax = new Vector2(0, 1);
            barFill.offsetMin = barFill.offsetMax = Vector2.zero;
            Fill(barFill, AccentColor, 2f);

            // last split: which step, how long it took, and the split time
            lastSplitName = NewText("LastSplit", header, "", 11, TextAnchor.MiddleLeft, MutedColor);
            lastSplitName.verticalOverflow = VerticalWrapMode.Truncate;
            lastSplitName.supportRichText = true;
            Place(lastSplitName.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, 1), new Vector2(12, -100), new Vector2(-160, 18));
            lastSplitTime = NewText("LastSplitTime", header, "", 11, TextAnchor.MiddleRight, TextColor);
            lastSplitTime.supportRichText = true;
            Place(lastSplitTime.rectTransform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(1, 1), new Vector2(-12, -100), new Vector2(140, 18));
        }

        // ------------------------------------------------------------------ controls: one primary action, icon buttons for the rest

        void BuildControls(Transform root)
        {
            var bar = NewRect("Controls", root);
            Place(bar, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0.5f, 0), Vector2.zero, new Vector2(0, FooterH));
            bar.gameObject.AddComponent<Image>().color = PanelColor;

            var hlg = bar.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(8, 8, 7, 7);
            hlg.spacing = 6;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = true;

            startBtn = NewButton(bar, "Start", GoColor, OnStartPauseClicked, 14, UiSprites.Icon.Play);
            startBtn.layout.flexibleWidth = 1f;
            startBtn.layout.minWidth = 92f;

            IconButton(bar, UiSprites.Icon.Next, ButtonColor, OnNextClicked);
            resetBtn = IconButton(bar, UiSprites.Icon.Reset, ButtonColor, OnResetClicked);
            resetBtn.icon.color = BadColor;

            var gap = NewRect("Gap", bar);
            var gapLe = gap.gameObject.AddComponent<LayoutElement>();
            gapLe.minWidth = gapLe.preferredWidth = 4f;

            viewBtn = IconButton(bar, compact ? UiSprites.Icon.Compact : UiSprites.Icon.List, ButtonColor, ToggleCompact);
            IconButton(bar, UiSprites.Icon.Gear, ButtonColor, ToggleSettings);

            SetResetArmed(resetArmed);

            // just above the buttons, no height until there is something to say (#180)
            pauseHintText = NewText("PauseHint", root, "", 11, TextAnchor.MiddleCenter, WarnColor);
            Place(pauseHintText.rectTransform, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0.5f, 0), new Vector2(0, FooterH), new Vector2(-16, 0));
        }

        ButtonUi IconButton(Transform parent, UiSprites.Icon icon, Color fill, UnityAction onClick)
        {
            var b = NewButton(parent, "", fill, onClick, 11, icon);
            b.layout.minWidth = b.layout.preferredWidth = 36f;
            b.layout.flexibleWidth = 0f;
            return b;
        }

        // Start (green) / Pause (amber) / Resume (green)
        void UpdateStartLabel()
        {
            if (startBtn == null) return;
            startBtn.label.text = pauseArmed ? "Sure?" : StartButton.Label(progress, running); // like Reset (#180)
            startBtn.icon.sprite = UiSprites.Get(running ? UiSprites.Icon.Pause : UiSprites.Icon.Play);
            SetFill(startBtn, pauseArmed ? DangerColor : running ? PauseColor : GoColor);
            Color ink = running && !pauseArmed ? InkOnLight : TextColor;
            startBtn.label.color = ink;
            startBtn.icon.color = ink;
            UpdatePauseHint();
        }

        // Reset needs a second tap within 3 s: the button turns red and asks.
        void SetResetArmed(bool armed)
        {
            if (resetBtn == null) return;
            SetFill(resetBtn, armed ? DangerColor : ButtonColor);
            resetBtn.icon.gameObject.SetActive(!armed);
            resetBtn.label.gameObject.SetActive(armed);
            resetBtn.label.text = "Sure?";
        }

        // ------------------------------------------------------------------ the scrolling list

        void BuildList(Transform root)
        {
            var scrollRt = NewRect("Scroll", root);
            scrollRt.anchorMin = Vector2.zero;
            scrollRt.anchorMax = Vector2.one;
            scrollRt.offsetMin = new Vector2(0, FooterH);
            scrollRt.offsetMax = new Vector2(0, -HeaderH);
            scroll = scrollRt.gameObject.AddComponent<ScrollRect>();

            viewport = NewRect("Viewport", scrollRt);
            Stretch(viewport, 0, 0, 0, 0);
            viewport.gameObject.AddComponent<RectMask2D>();
            viewport.gameObject.AddComponent<Image>().color = new Color(0, 0, 0, 0); // catches drags

            content = NewRect("Content", viewport);
            content.anchorMin = new Vector2(0, 1);
            content.anchorMax = new Vector2(1, 1);
            content.pivot = new Vector2(0.5f, 1);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = Vector2.zero;
            var vlg = content.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 3;
            vlg.padding = new RectOffset(8, 8, 4, 10);
            vlg.childControlWidth = vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            scroll.viewport = viewport;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 30f;

            foreach (var sec in def.sections)
            {
                if (sec == null) continue;
                var sv = new SectionView
                {
                    title = sec.title,
                    collapseOnStart = sec.collapseOnStart,
                    collapsed = progress.collapsed.Contains(sec.title)
                };
                BuildSectionHeader(sv);

                // stream view: finished rows collapse into this line instead of vanishing mid-stream
                var sum = NewText("CompletedSummary", content, "", 10, TextAnchor.MiddleLeft, MutedColor);
                sum.gameObject.AddComponent<LayoutElement>().minHeight = 14;
                sum.gameObject.SetActive(false);
                sv.summary = sum;

                if (sec.items != null)
                {
                    int i = 0;
                    while (i < sec.items.Count)
                    {
                        var item = sec.items[i];
                        if (item == null) { i++; continue; }

                        if (!string.IsNullOrEmpty(item.group))
                        {
                            // consecutive items with the same group share one line
                            var members = new List<ChecklistItem>();
                            while (i < sec.items.Count && sec.items[i] != null && sec.items[i].group == item.group)
                            {
                                members.Add(sec.items[i]);
                                i++;
                            }
                            sv.blocks.Add(BuildGroup(item.group, members).gameObject);
                            foreach (var m in members) sv.ids.Add(m.id);
                        }
                        else
                        {
                            sv.blocks.Add(BuildRow(item).gameObject);
                            sv.ids.Add(item.id);
                            i++;
                        }
                    }
                }

                sections.Add(sv);
            }
        }

        // ▾ TITLE ............ 7/20   (click to collapse; shows the section's finishing time once complete)
        void BuildSectionHeader(SectionView sv)
        {
            var row = NewRect("Section_" + sv.title, content);
            var hit = row.gameObject.AddComponent<Image>();
            hit.color = new Color(0, 0, 0, 0);                 // invisible, but catches clicks
            row.gameObject.AddComponent<LayoutElement>().minHeight = 24;

            var hlg = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(2, 4, 6, 2);
            hlg.spacing = 5;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = hlg.childControlHeight = true;
            hlg.childForceExpandWidth = hlg.childForceExpandHeight = false;

            sv.chevron = NewImage("Chevron", row, UiSprites.Get(UiSprites.Icon.ChevronDown), MutedColor);
            FixedSize(sv.chevron.rectTransform, 10, 10);

            sv.headerTitle = NewText("Title", row, (sv.title ?? "").ToUpperInvariant(), 11, TextAnchor.MiddleLeft, AccentColor);
            sv.headerTitle.fontStyle = FontStyle.Bold;
            sv.headerTitle.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;

            sv.headerRight = NewText("Count", row, "", 11, TextAnchor.MiddleRight, MutedColor);
            sv.headerRight.gameObject.AddComponent<LayoutElement>().minWidth = 70;

            var btn = row.gameObject.AddComponent<Button>();
            btn.transition = Selectable.Transition.None;
            btn.navigation = new Navigation { mode = Navigation.Mode.None };
            btn.targetGraphic = hit;
            var svRef = sv;
            btn.onClick.AddListener(() => ToggleSection(svRef));
            sv.headerGo = row.gameObject;
        }

        // One line (wrapping when needed) holding a label and several inline checkboxes,
        // e.g. "Chess: [ ] Knight  [ ] King". Items with "count" become counters ("Outer 3/8").
        RectTransform BuildGroup(string groupName, List<ChecklistItem> members)
        {
            var groupRt = NewRect("Group_" + groupName, content);
            Fill(groupRt, RowColor, 6f);
            var wrap = groupRt.gameObject.AddComponent<WrapLayout>();
            wrap.padding = new RectOffset(10, 8, 4, 4);
            wrap.spacingX = 4;
            wrap.spacingY = 2;
            groupRt.gameObject.AddComponent<LayoutElement>().minHeight = 28;

            var groupLabel = NewText("GroupLabel", groupRt, groupName, 12, TextAnchor.MiddleLeft, AccentColor);
            groupLabel.fontStyle = FontStyle.Bold;
            groupLabel.horizontalOverflow = HorizontalWrapMode.Overflow;

            // a group with a note: name and note each on a line of their own, the boxes below them
            string groupNote = null;
            foreach (var item in members)
                if (!string.IsNullOrEmpty(item.groupNote)) { groupNote = item.groupNote; break; }
            if (groupNote != null)
            {
                groupLabel.gameObject.AddComponent<WrapFullLine>();
                var noteLabel = NewText("GroupNote", groupRt, groupNote, 11, TextAnchor.MiddleLeft, MutedColor);
                noteLabel.horizontalOverflow = HorizontalWrapMode.Wrap;
                noteLabel.gameObject.AddComponent<WrapFullLine>();
            }

            var gv = new GroupView { rect = groupRt };
            foreach (var item in members)
            {
                var cell = NewRect(item.id, groupRt);
                var cellImg = Fill(cell, Color.white, 4f);       // tinted by the toggle's colour states

                var hlg = cell.gameObject.AddComponent<HorizontalLayoutGroup>();
                hlg.padding = new RectOffset(4, 6, 3, 3);
                hlg.spacing = 4;
                hlg.childAlignment = TextAnchor.MiddleLeft;
                hlg.childControlWidth = hlg.childControlHeight = true;
                hlg.childForceExpandWidth = hlg.childForceExpandHeight = false;

                Image checkImg = NewCheckbox(cell, 15);

                string text = item.text ?? item.id;
                var label = NewText("Label", cell, text, 12, TextAnchor.MiddleLeft, TextColor);
                label.horizontalOverflow = HorizontalWrapMode.Overflow;
                label.supportRichText = true; // RefreshAll adds the split time in tags

                var toggle = cell.gameObject.AddComponent<Toggle>();
                toggle.targetGraphic = cellImg;
                toggle.graphic = checkImg;
                toggle.navigation = new Navigation { mode = Navigation.Mode.None };
                toggle.SetIsOnWithoutNotify(states[item.id].done);
                string id = item.id;
                toggle.onValueChanged.AddListener(v => OnToggled(id, v));
                if (item.count > 0) cell.gameObject.AddComponent<RightClick>().clicked = () => OnCounterRightClicked(id);

                rows[item.id] = new RowView
                {
                    toggle = toggle, label = label, split = null, rect = cell,
                    baseText = text, name = groupName + ": " + text,
                    grouped = true, counterMax = Mathf.Max(0, item.count)
                };
                gv.ids.Add(item.id);
            }
            groups.Add(gv);
            return groupRt;
        }

        // ┃☐ Step text                    12:34
        RectTransform BuildRow(ChecklistItem item)
        {
            var rowRt = NewRect(item.id, content);
            var rowImg = Fill(rowRt, Color.white, 6f);           // tinted by the toggle's colour states

            var hlg = rowRt.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(10, 10, 5, 5);
            hlg.spacing = 8;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = hlg.childControlHeight = true;
            hlg.childForceExpandWidth = hlg.childForceExpandHeight = false;
            rowRt.gameObject.AddComponent<LayoutElement>().minHeight = 30;

            // accent edge on the current step
            var edge = NewRect("CurrentEdge", rowRt);
            edge.anchorMin = new Vector2(0, 0);
            edge.anchorMax = new Vector2(0, 1);
            edge.pivot = new Vector2(0, 0.5f);
            edge.anchoredPosition = new Vector2(2, 0);
            edge.sizeDelta = new Vector2(3, -10);
            var edgeImg = Fill(edge, AccentColor, 1.5f);
            edgeImg.raycastTarget = false;
            edge.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            edge.gameObject.SetActive(false);

            Image checkImg = NewCheckbox(rowRt, 18);

            // label (+ optional note and "auto" tag; both left out in stream view)
            string baseText = item.text ?? item.id;
            if (!compact)
            {
                if (triggers.ContainsKey(item.id)) baseText += "  <size=9><color=#6FA8FF>AUTO</color></size>";
                if (!string.IsNullOrEmpty(item.note))
                    baseText += "\n<size=10><color=#8A93A6>" + item.note + "</color></size>";
            }
            var label = NewText("Label", rowRt, baseText, 13, TextAnchor.MiddleLeft, TextColor);
            label.supportRichText = true;
            label.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;

            var split = NewText("Split", rowRt, "", 12, TextAnchor.MiddleRight, MutedColor);
            var splitLe = split.gameObject.AddComponent<LayoutElement>();
            splitLe.minWidth = splitLe.preferredWidth = 58;

            var toggle = rowRt.gameObject.AddComponent<Toggle>();
            toggle.targetGraphic = rowImg;
            toggle.graphic = checkImg;
            toggle.navigation = new Navigation { mode = Navigation.Mode.None };
            toggle.SetIsOnWithoutNotify(states[item.id].done);
            string id = item.id;
            toggle.onValueChanged.AddListener(v => OnToggled(id, v));
            if (id == MonkStudio.RowId)
            {
                // a note, not a step: nothing to tick (RefreshAll writes its text)
                checkImg.transform.parent.gameObject.SetActive(false);
                split.gameObject.SetActive(false);      // never has a split time; its width goes to the text, so name and detail fit on one line
                toggle.interactable = false;
            }

            rows[item.id] = new RowView
            {
                toggle = toggle, label = label, split = split, rect = rowRt, edge = edgeImg,
                baseText = baseText, name = item.text ?? item.id
            };
            return rowRt;
        }

        // rounded box with a tick that the Toggle shows and hides; returns the tick
        Image NewCheckbox(Transform parent, float size)
        {
            var box = NewRect("Box", parent);
            Fill(box, BoxColor, size * 0.25f);
            FixedSize(box, size, size);

            var check = NewRect("Check", box);
            Stretch(check, 2, 2, 2, 2);
            var checkImg = check.gameObject.AddComponent<Image>();
            checkImg.sprite = UiSprites.Get(UiSprites.Icon.Check);
            checkImg.color = DoneColor;
            checkImg.raycastTarget = false;
            return checkImg;
        }

        // Switch between the full list and the stream view (finished steps hidden, black background).
        void ToggleCompact()
        {
            compact = !compact;
            PlayerPrefs.SetInt(CompactPref, compact ? 1 : 0);
            PlayerPrefs.Save();
            RebuildUI();
        }

        void RebuildUI()
        {
            CloseSettings();
            if (canvasGo != null)
            {
                canvasGo.SetActive(false);
                Destroy(canvasGo);
            }
            rows.Clear();
            sections.Clear();
            groups.Clear();
            startBtn = resetBtn = viewBtn = null;
            resetArmed = false;

            BuildUI();
            RefreshAll();
            UpdateTimerText();
            UpdateStartLabel();
        }

        // ------------------------------------------------------------------ small UI helpers

        // The built-in font exists on every platform; an OS font can be missing (notably on Linux).
        static Font LoadFont()
        {
            Font f = null;
            try { f = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); } catch (System.Exception) { } // Unity 2022.2+
            if (f == null)
            {
                try { f = Resources.GetBuiltinResource<Font>("Arial.ttf"); } catch (System.Exception) { }   // older Unity
            }
            if (f == null)
                f = Font.CreateDynamicFontFromOSFont(new[] { "Arial", "Helvetica", "Liberation Sans", "DejaVu Sans" }, 16);
            return f;
        }

        RectTransform NewRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go.GetComponent<RectTransform>();
        }

        static void Stretch(RectTransform rt, float l, float b, float r, float t)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(l, b);
            rt.offsetMax = new Vector2(-r, -t);
        }

        static void Place(RectTransform rt, Vector2 aMin, Vector2 aMax, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = aMin;
            rt.anchorMax = aMax;
            rt.pivot = pivot;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
        }

        static void FixedSize(RectTransform rt, float w, float h)
        {
            var le = rt.gameObject.GetComponent<LayoutElement>();
            if (le == null) le = rt.gameObject.AddComponent<LayoutElement>();
            le.minWidth = le.preferredWidth = w;
            le.minHeight = le.preferredHeight = h;
            le.flexibleWidth = le.flexibleHeight = 0f;
            rt.sizeDelta = new Vector2(w, h);
        }

        /// <summary>Solid or rounded background. radius is in canvas units (0 = square corners).</summary>
        static Image Fill(RectTransform rt, Color color, float radius)
        {
            var img = rt.gameObject.AddComponent<Image>();
            img.color = color;
            if (radius > 0f)
            {
                img.sprite = UiSprites.Rounded;
                img.type = Image.Type.Sliced;
                img.pixelsPerUnitMultiplier = UiSprites.RoundRadius / radius;
            }
            return img;
        }

        Image NewImage(string name, Transform parent, Sprite sprite, Color color)
        {
            var rt = NewRect(name, parent);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.raycastTarget = false;
            img.preserveAspect = true;
            return img;
        }

        Text NewText(string name, Transform parent, string value, int size, TextAnchor anchor, Color color)
        {
            var rt = NewRect(name, parent);
            var t = rt.gameObject.AddComponent<Text>();
            t.font = font;
            t.text = value;
            t.fontSize = Mathf.Max(8, Mathf.RoundToInt(size * FontScale));
            t.alignment = anchor;
            t.color = color;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            t.supportRichText = false; // names from speedrun.com are shown as they are; a label with tags of its own turns it on
            return t;
        }

        /// <summary>Rounded button with an optional icon and/or label, centred. Colour states follow the fill.</summary>
        ButtonUi NewButton(Transform parent, string label, Color fill, UnityAction onClick, int fontSize = 13,
                           UiSprites.Icon? icon = null)
        {
            var rt = NewRect((string.IsNullOrEmpty(label) ? (icon.HasValue ? icon.Value.ToString() : "") : label) + "Button", parent);
            var bg = Fill(rt, Color.white, 7f);                   // white: the Button's colour tint does the colouring

            var b = new ButtonUi();
            b.button = rt.gameObject.AddComponent<Button>();
            b.button.targetGraphic = bg;
            b.button.navigation = new Navigation { mode = Navigation.Mode.None };
            b.button.onClick.AddListener(onClick);
            b.layout = rt.gameObject.AddComponent<LayoutElement>();
            b.layout.minHeight = 32f;

            var hlg = rt.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(8, 8, 4, 4);
            hlg.spacing = 6;
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childControlWidth = hlg.childControlHeight = true;
            hlg.childForceExpandWidth = hlg.childForceExpandHeight = false;

            float iconSize = fontSize + 4;
            b.icon = NewImage("Icon", rt, icon.HasValue ? UiSprites.Get(icon.Value) : null, TextColor);
            FixedSize(b.icon.rectTransform, iconSize, iconSize);
            b.icon.gameObject.SetActive(icon.HasValue);

            b.label = NewText("Label", rt, label ?? "", fontSize, TextAnchor.MiddleCenter, TextColor);
            b.label.fontStyle = FontStyle.Bold;
            b.label.horizontalOverflow = HorizontalWrapMode.Overflow;
            b.label.gameObject.SetActive(!string.IsNullOrEmpty(label));

            SetFill(b, fill);
            return b;
        }

        static void SetFill(ButtonUi b, Color fill)
        {
            var cb = b.button.colors;
            cb.normalColor = fill;
            cb.highlightedColor = Color.Lerp(fill, Color.white, 0.12f);
            cb.pressedColor = Color.Lerp(fill, Color.black, 0.22f);
            cb.selectedColor = fill;
            cb.disabledColor = Color.Lerp(fill, BgColor, 0.5f);
            cb.colorMultiplier = 1f;
            cb.fadeDuration = 0.06f;
            b.button.colors = cb;
        }
    }
}
