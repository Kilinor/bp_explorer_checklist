using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace BPChecklist
{
    // Building the UI at runtime.
    public partial class ChecklistApp
    {
        void BuildUI()
        {
            if (font == null) font = LoadFont();

            canvasGo = new GameObject("ChecklistCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);
            canvasGo.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = compact ? new Vector2(420, 760) : new Vector2(720, 1280);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0f; // scale with window width
            Transform root = canvasGo.transform;

            // background (pure black in stream view so OBS can luma-key it)
            var bg = NewRect("Background", root);
            Stretch(bg, 0, 0, 0, 0);
            bg.gameObject.AddComponent<Image>().color = compact ? Color.black : BgColor;

            if (compact)
            {
                BuildHeaderCompact(root);
                BuildFooterCompact(root);
            }
            else
            {
                BuildHeaderFull(root);
            }
            BuildList(root);
        }

        // ---- full layout header

        void BuildHeaderFull(Transform root)
        {
            var header = NewRect("Header", root);
            header.anchorMin = new Vector2(0, 1);
            header.anchorMax = new Vector2(1, 1);
            header.pivot = new Vector2(0.5f, 1);
            header.anchoredPosition = Vector2.zero;
            header.sizeDelta = new Vector2(0, HeaderH);
            header.gameObject.AddComponent<Image>().color = PanelColor;

            var title = NewText("Title", header, string.IsNullOrEmpty(def.title) ? "Checklist" : def.title, 26, TextAnchor.MiddleLeft, AccentColor);
            title.fontStyle = FontStyle.Bold;
            Place(title.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1), new Vector2(-145, -10), new Vector2(-330, 34));

            Text streamLabel;
            var streamBtn = NewButton(header, "Stream", new Color(0.25f, 0.27f, 0.34f), ToggleCompact, out streamLabel, 16);
            Place(streamBtn.GetComponent<RectTransform>(), new Vector2(1, 1), new Vector2(1, 1), new Vector2(1, 1), new Vector2(-20, -8), new Vector2(130, 34));

            Text settingsLabel;
            var settingsBtn = NewButton(header, "Settings", new Color(0.25f, 0.27f, 0.34f), ToggleSettings, out settingsLabel, 16);
            Place(settingsBtn.GetComponent<RectTransform>(), new Vector2(1, 1), new Vector2(1, 1), new Vector2(1, 1), new Vector2(-160, -8), new Vector2(130, 34));

            timerText = NewText("Timer", header, "0:00.00", 52, TextAnchor.MiddleLeft, TextColor);
            timerText.fontStyle = FontStyle.Bold;
            Place(timerText.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(20, -46), new Vector2(300, 66));

            var btnRow = NewRect("Buttons", header);
            Place(btnRow, new Vector2(1, 1), new Vector2(1, 1), new Vector2(1, 1), new Vector2(-20, -54), new Vector2(390, 54));
            var hlg = btnRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 10;
            hlg.childControlWidth = hlg.childControlHeight = true;
            hlg.childForceExpandWidth = hlg.childForceExpandHeight = true;

            NewButton(btnRow, "Start", new Color(0.18f, 0.45f, 0.30f), OnStartPauseClicked, out startLabel);
            Text nextLabel;
            NewButton(btnRow, "Next", new Color(0.22f, 0.34f, 0.58f), OnNextClicked, out nextLabel);
            NewButton(btnRow, "Reset", new Color(0.50f, 0.22f, 0.24f), OnResetClicked, out resetLabel);

            progressText = NewText("Progress", header, "", 20, TextAnchor.MiddleLeft, MutedColor);
            Place(progressText.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(20, -112), new Vector2(240, 28));

            percentText = NewText("Percent", header, "", 18, TextAnchor.MiddleRight, MutedColor);
            Place(percentText.rectTransform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(1, 1), new Vector2(-20, -112), new Vector2(120, 28));

            rtaText = NewText("Rta", header, "RTA 0:00.00", 20, TextAnchor.MiddleCenter, MutedColor);
            Place(rtaText.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -112), new Vector2(220, 28));

            autoText = NewText("AutoStatus", header, "", 18, TextAnchor.MiddleLeft, MutedColor);
            Place(autoText.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1), new Vector2(0, -146), new Vector2(-40, 24));

            BuildBar(header, 8);
        }

        // ---- stream layout: timer + count + bar on top, controls in a footer strip you can crop out in OBS

        void BuildHeaderCompact(Transform root)
        {
            var header = NewRect("Header", root);
            header.anchorMin = new Vector2(0, 1);
            header.anchorMax = new Vector2(1, 1);
            header.pivot = new Vector2(0.5f, 1);
            header.anchoredPosition = Vector2.zero;
            header.sizeDelta = new Vector2(0, HeaderH);
            header.gameObject.AddComponent<Image>().color = Color.black;

            timerText = NewText("Timer", header, "0:00.00", 52, TextAnchor.MiddleLeft, TextColor);
            timerText.fontStyle = FontStyle.Bold;
            Place(timerText.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(12, -6), new Vector2(250, 52));

            progressText = NewText("Progress", header, "", 15, TextAnchor.MiddleRight, TextColor);
            Place(progressText.rectTransform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(1, 1), new Vector2(-12, -7), new Vector2(120, 24));

            percentText = NewText("Percent", header, "", 12, TextAnchor.MiddleRight, MutedColor);
            Place(percentText.rectTransform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(1, 1), new Vector2(-12, -30), new Vector2(120, 20));

            statusDot = NewText("StatusDot", header, "●", 11, TextAnchor.MiddleLeft, MutedColor);
            Place(statusDot.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(12, -58), new Vector2(14, 18));

            statusText = NewText("Status", header, "", 11, TextAnchor.MiddleLeft, MutedColor);
            Place(statusText.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(28, -58), new Vector2(220, 18));

            rtaText = NewText("Rta", header, "RTA 0:00.00", 15, TextAnchor.MiddleRight, MutedColor);
            Place(rtaText.rectTransform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(1, 1), new Vector2(-12, -56), new Vector2(170, 22));

            BuildBar(header, 8);
        }

        void BuildFooterCompact(Transform root)
        {
            var footer = NewRect("Footer", root);
            Place(footer, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0.5f, 0), Vector2.zero, new Vector2(0, FooterH));
            footer.gameObject.AddComponent<Image>().color = PanelColor;
            var hlg = footer.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(6, 6, 4, 4);
            hlg.spacing = 5;
            hlg.childControlWidth = hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = true;

            Color grey = new Color(0.25f, 0.27f, 0.34f);
            Text nextLabel, fullLabel, optsLabel;
            NewButton(footer, "Start", new Color(0.18f, 0.45f, 0.30f), OnStartPauseClicked, out startLabel, 20)
                .gameObject.AddComponent<LayoutElement>().flexibleWidth = 1.6f;
            NewButton(footer, "Next", new Color(0.22f, 0.34f, 0.58f), OnNextClicked, out nextLabel, 20)
                .gameObject.AddComponent<LayoutElement>().flexibleWidth = 1.6f;
            NewButton(footer, "Reset", new Color(0.50f, 0.22f, 0.24f), OnResetClicked, out resetLabel, 16)
                .gameObject.AddComponent<LayoutElement>().flexibleWidth = 0.8f;
            NewButton(footer, "Full", grey, ToggleCompact, out fullLabel, 16)
                .gameObject.AddComponent<LayoutElement>().flexibleWidth = 0.8f;
            NewButton(footer, "Opts", grey, ToggleSettings, out optsLabel, 16)
                .gameObject.AddComponent<LayoutElement>().flexibleWidth = 0.8f;
        }

        void BuildBar(RectTransform header, float height)
        {
            var barBg = NewRect("BarBg", header);
            Place(barBg, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0.5f, 0), Vector2.zero, new Vector2(0, height));
            barBg.gameObject.AddComponent<Image>().color = TrackColor;
            barFill = NewRect("BarFill", barBg);
            barFill.anchorMin = Vector2.zero;
            barFill.anchorMax = new Vector2(0, 1);
            barFill.offsetMin = barFill.offsetMax = Vector2.zero;
            barFill.gameObject.AddComponent<Image>().color = AccentColor;
        }

        // ---- the scrolling list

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
            vlg.spacing = compact ? 3 : 5;
            vlg.padding = compact ? new RectOffset(6, 6, 4, 12) : new RectOffset(14, 14, 10, 30);
            vlg.childControlWidth = vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            scroll.viewport = viewport;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 40f;

            foreach (var sec in def.sections)
            {
                if (sec == null) continue;
                var sv = new SectionView
                {
                    title = sec.title,
                    collapseOnStart = sec.collapseOnStart,
                    collapsed = progress.collapsed.Contains(sec.title)
                };

                // clickable heading: click to collapse / expand
                var hdr = NewText("SectionHeader", content, sec.title, compact ? 13 : 22, TextAnchor.LowerLeft, AccentColor);
                hdr.fontStyle = FontStyle.Bold;
                hdr.raycastTarget = true;
                hdr.gameObject.AddComponent<LayoutElement>().minHeight = compact ? 20 : 44;
                var headerBtn = hdr.gameObject.AddComponent<Button>();
                headerBtn.transition = Selectable.Transition.None;
                headerBtn.targetGraphic = hdr;
                var svRef = sv;
                headerBtn.onClick.AddListener(() => ToggleSection(svRef));
                sv.header = hdr;

                if (compact)
                {
                    // Stable summary line: completed rows collapse here instead of vanishing mid-stream.
                    var sum = NewText("CompletedSummary", content, "", 9, TextAnchor.MiddleLeft, MutedColor);
                    sum.gameObject.AddComponent<LayoutElement>().minHeight = 16;
                    sum.gameObject.SetActive(false);
                    sv.summary = sum;
                }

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

        // One line (wrapping when needed) holding a label and several inline checkboxes,
        // e.g. "Chess: [ ] Knight  [ ] King". Items with "count" become counters ("Outer 3/8").
        RectTransform BuildGroup(string groupName, List<ChecklistItem> members)
        {
            int fontSize = compact ? 13 : 24;
            int boxSize = compact ? 16 : 28;
            int inset = compact ? 3 : 6;

            var groupRt = NewRect("Group_" + groupName, content);
            groupRt.gameObject.AddComponent<Image>().color = RowColor;
            var wrap = groupRt.gameObject.AddComponent<WrapLayout>();
            int padX = compact ? 6 : 10, padY = compact ? 1 : 5;
            wrap.padding = new RectOffset(padX, padX, padY, padY);
            wrap.spacingX = compact ? 3 : 8;
            wrap.spacingY = compact ? 1 : 3;
            groupRt.gameObject.AddComponent<LayoutElement>().minHeight = compact ? 26 : 48;

            var groupLabel = NewText("GroupLabel", groupRt, groupName + ":", fontSize, TextAnchor.MiddleLeft, AccentColor);
            groupLabel.fontStyle = FontStyle.Bold;
            groupLabel.horizontalOverflow = HorizontalWrapMode.Overflow;

            var gv = new GroupView { rect = groupRt };
            foreach (var item in members)
            {
                var cell = NewRect(item.id, groupRt);
                var cellImg = cell.gameObject.AddComponent<Image>();
                cellImg.color = Color.white;

                var hlg = cell.gameObject.AddComponent<HorizontalLayoutGroup>();
                hlg.padding = new RectOffset(5, 8, 2, 2);
                hlg.spacing = 5;
                hlg.childAlignment = TextAnchor.MiddleLeft;
                hlg.childControlWidth = hlg.childControlHeight = true;
                hlg.childForceExpandWidth = hlg.childForceExpandHeight = false;

                var box = NewRect("Box", cell);
                box.gameObject.AddComponent<Image>().color = BoxColor;
                var boxLe = box.gameObject.AddComponent<LayoutElement>();
                boxLe.minWidth = boxLe.preferredWidth = boxSize;
                boxLe.minHeight = boxLe.preferredHeight = boxSize;
                var check = NewRect("Check", box);
                Stretch(check, inset, inset, inset, inset);
                var checkImg = check.gameObject.AddComponent<Image>();
                checkImg.color = DoneColor;
                checkImg.raycastTarget = false;

                string text = item.text ?? item.id;
                var label = NewText("Label", cell, text, fontSize, TextAnchor.MiddleLeft, TextColor);
                label.horizontalOverflow = HorizontalWrapMode.Overflow;

                var toggle = cell.gameObject.AddComponent<Toggle>();
                toggle.targetGraphic = cellImg;
                toggle.graphic = checkImg;
                toggle.SetIsOnWithoutNotify(states[item.id].done);
                string id = item.id;
                toggle.onValueChanged.AddListener(v => OnToggled(id, v));

                rows[item.id] = new RowView
                {
                    toggle = toggle, label = label, split = null, rect = cell,
                    baseText = text, grouped = true, counterMax = Mathf.Max(0, item.count)
                };
                gv.ids.Add(item.id);
            }
            groups.Add(gv);
            return groupRt;
        }

        RectTransform BuildRow(ChecklistItem item)
        {
            var rowRt = NewRect(item.id, content);
            var rowImg = rowRt.gameObject.AddComponent<Image>();
            rowImg.color = Color.white;

            var hlg = rowRt.gameObject.AddComponent<HorizontalLayoutGroup>();
            int padX = compact ? 6 : 12, padY = compact ? 2 : 8;
            hlg.padding = new RectOffset(padX, padX, padY, padY);
            hlg.spacing = compact ? 5 : 12;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = hlg.childControlHeight = true;
            hlg.childForceExpandWidth = hlg.childForceExpandHeight = false;
            rowRt.gameObject.AddComponent<LayoutElement>().minHeight = compact ? 26 : 54;

            var edge = NewRect("CurrentEdge", rowRt);
            edge.anchorMin = new Vector2(0, 0);
            edge.anchorMax = new Vector2(0, 1);
            edge.pivot = new Vector2(0, 0.5f);
            edge.anchoredPosition = Vector2.zero;
            edge.sizeDelta = new Vector2(3, 0);
            var edgeImg = edge.gameObject.AddComponent<Image>();
            edgeImg.color = AccentColor;
            edgeImg.raycastTarget = false;
            edge.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            edge.gameObject.SetActive(false);

            int boxSize = compact ? 16 : 34, inset = compact ? 3 : 7;
            var box = NewRect("Box", rowRt);
            box.gameObject.AddComponent<Image>().color = BoxColor;
            var boxLe = box.gameObject.AddComponent<LayoutElement>();
            boxLe.minWidth = boxLe.preferredWidth = boxSize;
            boxLe.minHeight = boxLe.preferredHeight = boxSize;
            var check = NewRect("Check", box);
            Stretch(check, inset, inset, inset, inset);
            var checkImg = check.gameObject.AddComponent<Image>();
            checkImg.color = DoneColor;
            checkImg.raycastTarget = false;

            // label (+ optional note; notes and the "auto" tag are left out in stream view)
            string baseText = item.text ?? item.id;
            if (!compact)
            {
                if (triggers.ContainsKey(item.id)) baseText += "  <size=15><color=#6FA8FF>auto</color></size>";
                if (!string.IsNullOrEmpty(item.note))
                    baseText += "\n<size=16><color=#8A93A6>" + item.note + "</color></size>";
            }
            var label = NewText("Label", rowRt, baseText, compact ? 12 : 24, TextAnchor.MiddleLeft, TextColor);
            label.supportRichText = true;
            label.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;

            var split = NewText("Split", rowRt, "", compact ? 10 : 20, TextAnchor.MiddleRight, MutedColor);
            var splitLe = split.gameObject.AddComponent<LayoutElement>();
            splitLe.minWidth = splitLe.preferredWidth = compact ? 44 : 96;

            var toggle = rowRt.gameObject.AddComponent<Toggle>();
            toggle.targetGraphic = rowImg;
            toggle.graphic = checkImg;
            toggle.SetIsOnWithoutNotify(states[item.id].done);
            string id = item.id;
            toggle.onValueChanged.AddListener(v => OnToggled(id, v));

            rows[item.id] = new RowView { toggle = toggle, label = label, split = split, rect = rowRt, edge = edgeImg, baseText = baseText };
            return rowRt;
        }

        // Switch between the full layout and the condensed stream layout.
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
            autoText = null;
            percentText = null;
            rtaText = null;
            statusText = null;
            statusDot = null;
            lastAutoStatus = null;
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
            return t;
        }

        Button NewButton(Transform parent, string label, Color color, UnityAction onClick, out Text labelText, int fontSize = 22)
        {
            var rt = NewRect(label + "Button", parent);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = Color.white;
            var btn = rt.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            var cb = btn.colors;
            cb.normalColor = color;
            cb.highlightedColor = Color.Lerp(color, Color.white, 0.15f);
            cb.pressedColor = Color.Lerp(color, Color.black, 0.25f);
            cb.selectedColor = color;
            btn.colors = cb;
            btn.onClick.AddListener(onClick);

            labelText = NewText("Label", rt, label, fontSize, TextAnchor.MiddleCenter, TextColor);
            labelText.fontStyle = FontStyle.Bold;
            Stretch(labelText.rectTransform, 0, 0, 0, 0);
            return btn;
        }
    }
}
