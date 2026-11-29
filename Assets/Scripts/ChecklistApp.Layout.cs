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

            progressText = NewText("Progress", header, "", 22, TextAnchor.MiddleLeft, MutedColor);
            Place(progressText.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1), new Vector2(0, -118), new Vector2(-40, 28));

            autoText = NewText("AutoStatus", header, "", 18, TextAnchor.MiddleLeft, MutedColor);
            Place(autoText.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1), new Vector2(0, -146), new Vector2(-40, 24));

            BuildBar(header, 10);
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

            timerText = NewText("Timer", header, "0:00.00", 38, TextAnchor.MiddleLeft, TextColor);
            timerText.fontStyle = FontStyle.Bold;
            Place(timerText.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(10, -3), new Vector2(250, 46));

            progressText = NewText("Progress", header, "", 22, TextAnchor.MiddleRight, MutedColor);
            Place(progressText.rectTransform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(1, 1), new Vector2(-10, -3), new Vector2(140, 46));

            BuildBar(header, 5);
        }

        void BuildFooterCompact(Transform root)
        {
            var footer = NewRect("Footer", root);
            Place(footer, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0.5f, 0), Vector2.zero, new Vector2(0, FooterH));
            footer.gameObject.AddComponent<Image>().color = PanelColor;
            var hlg = footer.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(6, 6, 4, 4);
            hlg.spacing = 4;
            hlg.childControlWidth = hlg.childControlHeight = true;
            hlg.childForceExpandWidth = hlg.childForceExpandHeight = true;

            Color grey = new Color(0.25f, 0.27f, 0.34f);
            NewButton(footer, "Start", new Color(0.18f, 0.45f, 0.30f), OnStartPauseClicked, out startLabel, 18);
            Text nextLabel, fullLabel, optsLabel;
            NewButton(footer, "Next", new Color(0.22f, 0.34f, 0.58f), OnNextClicked, out nextLabel, 18);
            NewButton(footer, "Reset", new Color(0.50f, 0.22f, 0.24f), OnResetClicked, out resetLabel, 18);
            NewButton(footer, "Full", grey, ToggleCompact, out fullLabel, 18);
            NewButton(footer, "Opts", grey, ToggleSettings, out optsLabel, 18);
        }

        void BuildBar(RectTransform header, float height)
        {
            var barBg = NewRect("BarBg", header);
            Place(barBg, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0.5f, 0), Vector2.zero, new Vector2(0, height));
            barBg.gameObject.AddComponent<Image>().color = BoxColor;
            barFill = NewRect("BarFill", barBg);
            barFill.anchorMin = Vector2.zero;
            barFill.anchorMax = new Vector2(0, 1);
            barFill.offsetMin = barFill.offsetMax = Vector2.zero;
            barFill.gameObject.AddComponent<Image>().color = DoneColor;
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
            vlg.spacing = compact ? 2 : 5;
            vlg.padding = compact ? new RectOffset(6, 6, 4, 10) : new RectOffset(14, 14, 10, 30);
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
                var hdr = NewText("SectionHeader", content, sec.title, 22, TextAnchor.LowerLeft, AccentColor);
                hdr.fontStyle = FontStyle.Bold;
                hdr.raycastTarget = true;
                hdr.gameObject.AddComponent<LayoutElement>().minHeight = compact ? 26 : 44;
                var headerBtn = hdr.gameObject.AddComponent<Button>();
                headerBtn.transition = Selectable.Transition.None;
                headerBtn.targetGraphic = hdr;
                var svRef = sv;
                headerBtn.onClick.AddListener(() => ToggleSection(svRef));
                sv.header = hdr;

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
            int fontSize = compact ? 21 : 24;
            int boxSize = compact ? 20 : 28;
            int inset = compact ? 4 : 6;

            var groupRt = NewRect("Group_" + groupName, content);
            groupRt.gameObject.AddComponent<Image>().color = RowColor;
            var wrap = groupRt.gameObject.AddComponent<WrapLayout>();
            int padX = compact ? 6 : 10, padY = compact ? 2 : 5;
            wrap.padding = new RectOffset(padX, padX, padY, padY);
            wrap.spacingX = compact ? 4 : 8;
            wrap.spacingY = compact ? 1 : 3;
            groupRt.gameObject.AddComponent<LayoutElement>().minHeight = compact ? 30 : 48;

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
            int padX = compact ? 8 : 12, padY = compact ? 3 : 8;
            hlg.padding = new RectOffset(padX, padX, padY, padY);
            hlg.spacing = compact ? 8 : 12;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = hlg.childControlHeight = true;
            hlg.childForceExpandWidth = hlg.childForceExpandHeight = false;
            rowRt.gameObject.AddComponent<LayoutElement>().minHeight = compact ? 30 : 54;

            int boxSize = compact ? 20 : 34, inset = compact ? 4 : 7;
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
            var label = NewText("Label", rowRt, baseText, compact ? 21 : 24, TextAnchor.MiddleLeft, TextColor);
            label.supportRichText = true;
            label.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;

            var split = NewText("Split", rowRt, "", compact ? 17 : 20, TextAnchor.MiddleRight, MutedColor);
            var splitLe = split.gameObject.AddComponent<LayoutElement>();
            splitLe.minWidth = splitLe.preferredWidth = compact ? 60 : 96;

            var toggle = rowRt.gameObject.AddComponent<Toggle>();
            toggle.targetGraphic = rowImg;
            toggle.graphic = checkImg;
            toggle.SetIsOnWithoutNotify(states[item.id].done);
            string id = item.id;
            toggle.onValueChanged.AddListener(v => OnToggled(id, v));

            rows[item.id] = new RowView { toggle = toggle, label = label, split = split, rect = rowRt, baseText = baseText };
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
