// REZONANCE VN ENGINE - choice menu (UI module).
// Modal option list on ChoiceLayer. It polls the keyboard itself (arrows + Enter + 1..9) because the
// engine input map is owned by another module; uGUI navigation events are switched off while open so
// the focus cannot move twice per frame.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.UI;
using TMPro;
using Rezonance.VN.Core;

namespace Rezonance.VN.UI
{
    /// <summary>Numbered option list for a VNMenu node.</summary>
    [DisallowMultipleComponent]
    public sealed class ChoiceScreen : MonoBehaviour
    {
        private const string Area = "choices";

        /// <summary>Tone badge: width of its slot and the gap after the number.</summary>
        private const float ToneWidth = 34f;
        private const float ToneInset = 44f;

        /// <summary>Where the caption starts - the badge sits inside this band, its right edge is the caption's left.</summary>
        private const float ToneRightEdge = ToneInset + ToneWidth;

        /// <summary>Flow mark: width of its slot and the gap before the tile edge.</summary>
        private const float CornerWidth = 30f;
        private const float CornerInset = 10f;

        /// <summary>What the caption gives up on the right so the flow mark never sits on a word.</summary>
        private const float CornerReserve = CornerWidth + CornerInset + 4f;

        /// <summary>Router/screen id.</summary>
        public const string Id = "choices";

        /// <summary>
        /// Distance from the screen bottom to the lowest choice tile. It has to clear the reading panel
        /// (<see cref="DialogueScreen.PanelBottom"/> + <see cref="DialogueScreen.PanelHeight"/>) and the
        /// choices hint that lives in the gap above it. The live value follows the panel, which shrinks while a
        /// menu is open - see <see cref="SetBandBottom"/>.
        /// </summary>
        public const float ListBottom = DialogueScreen.PanelBottom + DialogueScreen.PanelHeight +
                                      DialogueScreen.HintGap + 56f;

        /// <summary>
        /// The band a menu may never enter: the HUD chips hang <see cref="DialogueScreen.HudTopInset"/> below the
        /// top edge, and the key-hint strip lives under them. Eight options used to grow straight through both and
        /// off the screen, because the list had no ceiling at all.
        /// </summary>
        public const float HudReserved = DialogueScreen.HudReservedHeight;

        private readonly List<Button> cells = new List<Button>();
        private readonly List<Image> cellImages = new List<Image>();
        private readonly List<TMP_Text> cellLabels = new List<TMP_Text>();
        private readonly List<TextMeshProUGUI> cellNumbers = new List<TextMeshProUGUI>();
        /// <summary>Tone badge of each row - what the choice feels like, drawn between the number and the words.</summary>
        private readonly List<Image> cellTones = new List<Image>();
        /// <summary>Corner mark of each row - what the choice does to the flow, drawn at the right edge.</summary>
        private readonly List<Image> cellCorners = new List<Image>();
        private readonly List<bool> enabledFlags = new List<bool>();

        private RectTransform root;
        private RectTransform list;
        private RectTransform band;
        private ScrollRect scroll;
        private TextMeshProUGUI promptLabel;
        private Action<int> chooser;
        private VNNode menu;
        private int focusIndex = -1;
        private bool sendNavigation = true;

        /// <summary>Live bottom edge of the options band; <see cref="ListBottom"/> until a panel says otherwise.</summary>
        private float bandBottom = ListBottom;

        /// <summary>Live ceiling of the options band: the top edge of the canvas minus the HUD strip.</summary>
        private float bandTop = UiStyle.ReferenceHeight - HudReserved;

        /// <summary>Height and gap the current list was laid out with.</summary>
        private float rowHeight = UiStyle.ButtonHeight;
        private float rowSpacing = 12f;

        /// <summary>
        /// Fires true when the list opens and false when it closes, so the reading box can give its spare height
        /// to the options and take it back. Bound by the bootstrap; null means the list stands alone (self-tests).
        /// </summary>
        public Action<bool> ModalHook;

        /// <summary>True while the list is on screen.</summary>
        public bool IsOpen { get; private set; }

        /// <summary>Number of visible options.</summary>
        public int Count => enabledFlags.Count;

        /// <summary>Currently highlighted option, -1 when nothing is focused.</summary>
        public int FocusIndex => focusIndex;

        /// <summary>Menu node the list was built for.</summary>
        public VNNode Menu => menu;

        // ---------------------------------------------------------------- construction

        /// <summary>Mounts the choice list on ChoiceLayer (or a custom parent).</summary>
        public static ChoiceScreen Mount(Transform parent = null)
        {
            var layer = parent != null ? parent : UIBuilder.GetLayer("ChoiceLayer");
            var go = new GameObject("ChoiceScreen", typeof(RectTransform));
            var screen = go.AddComponent<ChoiceScreen>();
            UIBuilder.Safe("ChoiceScreen.Build", () => screen.Build(layer));
            return screen;
        }

        private void Build(Transform layer)
        {
            root = transform as RectTransform;
            root.SetParent(layer, false);
            UIBuilder.Stretch(root);

            promptLabel = UIBuilder.CreateText(root, "MenuPrompt", UiStyle.HeadingFontSize, UiStyle.Text, true);
            // Stretched across the canvas instead of a fixed 1400: on a portrait screen the reference width is
            // wider than the screen itself and the prompt hangs off both edges.
            UIBuilder.SetRect(promptLabel.rectTransform, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f),
                              new Vector2(0.5f, 1f), new Vector2(0f, 60f), new Vector2(-80f, 120f));
            promptLabel.alignment = TextAlignmentOptions.Bottom;
            promptLabel.raycastTarget = false;

            RectTransform content;
            // A bounded viewport instead of a free-growing box: the old list had no ceiling, so a menu of eight
            // answers grew upward past the top of the screen and painted its first rows through the HUD chips.
            // The band is measured live in Show - the ceiling is the canvas height minus the HUD strip, the floor
            // is where the reading box leaves off.
            scroll = UIBuilder.CreateScrollList("OptionsBand", root, out content);
            band = scroll.transform as RectTransform;
            list = content;
            UIBuilder.SetLayoutVertical(list, 12f, 0f, true);
            // A layout group re-anchors every child to the centre, which throws away the stretch a created
            // rect relies on: an axis the group does not control is then left at sizeDelta 0, and the option
            // caption - although correctly filled - is painted inside a zero width cell.
            var vlg = list.GetComponent<VerticalLayoutGroup>();
            if (vlg != null) vlg.childControlWidth = true;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;

            root.gameObject.SetActive(false);
        }

        private Button EnsureCell(int index)
        {
            if (index < cells.Count) return cells[index];

            var buttonRt = UIBuilder.CreateNineSlicePanel("Option_" + (index + 1), list, UiStyle.PanelRaised);
            var le = buttonRt.gameObject.AddComponent<LayoutElement>();
            le.minHeight = rowHeight;
            le.preferredHeight = rowHeight;
            le.flexibleHeight = 0f;
            // Flexible instead of a fixed 1240: the row fills whatever the options list is, so a narrow canvas
            // keeps its choices inside the screen instead of cutting the caption off.
            le.minWidth = 240f;
            le.flexibleWidth = 1f;

            var number = UIBuilder.CreateText(buttonRt.transform, "Number", UiStyle.LabelFontSize, UiStyle.AccentWarm, false);
            UIBuilder.SetRect(number.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f),
                              Vector2.zero, new Vector2(64f, 0f));
            number.alignment = TextAlignmentOptions.Midline;
            number.raycastTarget = false;

            // The badge belongs between the number and the words, never after them: the eye reads "one, arrow,
            // what it means" left to right, and a mark on the right edge is already taken by the flow.
            var tone = CreateGlyph(buttonRt.transform, "Tone", ToneWidth, ToneInset, false);
            var corner = CreateGlyph(buttonRt.transform, "Corner", CornerWidth, CornerInset, true);

            var label = UIBuilder.CreateText(buttonRt.transform, "Label", UiStyle.LabelFontSize, UiStyle.Text, true);
            // Pivot on the left edge: between stretch anchors a centred pivot moves the middle of the box, so the
            // inset below would have pushed the caption half a glyph-slot too far right and let it run past the
            // corner mark. With pivot.x = 0 the offset is the gap after the badge and nothing else.
            UIBuilder.SetRect(label.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0f, 0.5f),
                              new Vector2(ToneRightEdge, 0f), new Vector2(-(ToneRightEdge + CornerReserve), 0f));
            label.alignment = TextAlignmentOptions.MidlineLeft;
            UIBuilder.ShrinkToFit(label);
            label.margin = new Vector4(8f, 6f, 16f, 6f);
            label.raycastTarget = false;

            var button = buttonRt.gameObject.AddComponent<Button>();
            button.targetGraphic = buttonRt;
            button.colors = UiStyle.ButtonColors(UiStyle.PanelRaised);
            var captured = index;
            button.onClick.AddListener(() => UIBuilder.Safe("choice." + captured, () => Choose(captured)));
            // The click cue lives in Choose so all three input paths share it; pointing at a row is enough of a
            // reason to blip.
            UiSounds.EnsureHover(buttonRt.gameObject);

            cells.Add(button);
            cellImages.Add(buttonRt);
            cellLabels.Add(label);
            cellNumbers.Add(number);
            cellTones.Add(tone);
            cellCorners.Add(corner);
            return button;
        }

        /// <summary>
        /// Glyph slot: fixed width, full tile height, the picture kept square inside it. An Image with no sprite
        /// paints a plain white quad, so a slot without a glyph stays disabled rather than blank.
        /// </summary>
        private static Image CreateGlyph(Transform parent, string name, float width, float inset, bool fromRight)
        {
            var rt = UIBuilder.CreateRect(name, parent);
            UIBuilder.SetRect(rt,
                              fromRight ? new Vector2(1f, 0f) : new Vector2(0f, 0f),
                              fromRight ? new Vector2(1f, 1f) : new Vector2(0f, 1f),
                              fromRight ? new Vector2(1f, 0.5f) : new Vector2(0f, 0.5f),
                              new Vector2(fromRight ? -inset : inset, 0f),
                              new Vector2(width, 0f));
            var img = rt.gameObject.AddComponent<Image>();
            img.preserveAspect = true;
            img.raycastTarget = false;
            img.enabled = false;
            return img;
        }

        // ---------------------------------------------------------------- public api

        /// <summary>Callback the orchestrator supplies: it must call IVNRuntime.Choose(index).</summary>
        public void SetChooser(Action<int> onChoose)
        {
            chooser = onChoose;
        }

        /// <summary>Builds the list. Null labels fall back to the node options, null flags mean "all enabled".</summary>
        public void Show(VNNode menuNode, IReadOnlyList<string> localizedLabels, IReadOnlyList<bool> enabled)
        {
            if (root == null) Build(UIBuilder.GetLayer("ChoiceLayer"));
            menu = menuNode;

            // The reading box hands its spare height to the list only while the question is on screen, so the band
            // has to be measured after the hook has shrunk it - not before.
            var hook = ModalHook;
            if (hook != null) hook(true);

            var labels = localizedLabels;
            if ((labels == null || labels.Count == 0) && menuNode != null && menuNode.options != null)
            {
                var fallback = new List<string>(menuNode.options.Count);
                for (var i = 0; i < menuNode.options.Count; i++)
                    fallback.Add(menuNode.options[i] != null ? menuNode.options[i].label : string.Empty);
                labels = fallback;
            }
            var count = labels != null ? labels.Count : 0;
            FitBand(count);

            enabledFlags.Clear();
            for (var i = 0; i < count; i++)
            {
                var cell = EnsureCell(i);
                cell.gameObject.SetActive(true);
                cellLabels[i].text = labels[i] ?? string.Empty;
                cellNumbers[i].text = (i + 1).ToString();
                ApplyGlyphs(i, menuNode != null && menuNode.options != null && i < menuNode.options.Count
                    ? menuNode.options[i] : null);
                cell.interactable = enabled == null || i >= enabled.Count || enabled[i];
                enabledFlags.Add(cell.interactable);
            }
            for (var i = count; i < cells.Count; i++) cells[i].gameObject.SetActive(false);

            // The engine already paints the menu node into the dialogue box, so the list must not print the
            // same prompt a second time above the options.
            var prompt = menuNode != null && !string.IsNullOrEmpty(menuNode.menuPrompt) ? menuNode.menuPrompt : string.Empty;
            promptLabel.text = prompt;
            promptLabel.gameObject.SetActive(false);

            // A menu always opens at its first option, so the scroll offset a previous one left behind is cleared
            // before anything is measured. The rows then have to be laid out before the focus decides which of them
            // to drag into sight, and a forced rebuild on a deactivated root does nothing - so the screen is
            // switched on first and the focus is set last.
            root.gameObject.SetActive(true);
            if (list != null) list.anchoredPosition = Vector2.zero;
            UIBuilder.Rebuild(list);
            SetFocus(FirstEnabled());
            IsOpen = true;
            if (EventSystem.current != null)
            {
                sendNavigation = EventSystem.current.sendNavigationEvents;
                EventSystem.current.sendNavigationEvents = false;
            }
        }

        /// <summary>
        /// Measures the band the options own and picks the row height that fits it. A tile shrinks from a
        /// comfortable 64 px down to the touch floor of 44; below that the list stops shrinking and scrolls
        /// instead, because a row nobody can read is worse than a row the player has to nudge.
        /// </summary>
        private void FitBand(int count)
        {
            var canvasHeight = UIBuilder.CanvasHeightInUnits(root);
            bandTop = canvasHeight - HudReserved;
            if (bandTop <= bandBottom) bandTop = bandBottom + 80f;
            var available = bandTop - bandBottom;

            var fit = RowFit(count, available);
            rowSpacing = fit.y;
            rowHeight = fit.x;

            if (band != null)
                UIBuilder.SetRect(band, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f),
                                  new Vector2(0f, bandBottom), new Vector2(-48f, available));
            var vlg = list != null ? list.GetComponent<VerticalLayoutGroup>() : null;
            if (vlg != null) vlg.spacing = rowSpacing;
            for (var i = 0; i < cells.Count; i++)
            {
                if (cells[i] == null) continue;
                var le = cells[i].GetComponent<LayoutElement>();
                if (le == null) continue;
                le.minHeight = rowHeight;
                le.preferredHeight = rowHeight;
            }
        }

        /// <summary>
        /// The row geometry a band <paramref name="available"/> units tall gives <paramref name="count"/> options:
        /// height and gap. Rows shrink from the comfortable 64 down to the touch floor of 44; a band that cannot
        /// hold even that stops shrinking and the list scrolls instead, because a row nobody can read is worse than
        /// a row the player has to nudge. Pure arithmetic, so a self-test can prove what a real screen holds
        /// without hanging a canvas off a Game view whose size is not known yet.
        /// </summary>
        public static Vector2 RowFit(int count, float available)
        {
            if (count <= 0) return new Vector2(UiStyle.ButtonHeight, 12f);
            var spacing = count > 6 ? 6f : 12f;
            var fit = (available - (count - 1) * spacing) / count;
            return new Vector2(Mathf.Clamp(fit, UIBuilder.MinTouchSize, UiStyle.ButtonHeight), spacing);
        }

        /// <summary>
        /// Brings the highlighted row back into the band. Without this the arrow keys walk the focus out of sight
        /// and the player is choosing an option they cannot see.
        /// </summary>
        private void ScrollIntoView(int index)
        {
            if (scroll == null || list == null || scroll.viewport == null) return;
            if (index < 0 || index >= cells.Count || cells[index] == null) return;
            var view = scroll.viewport;
            if (list.rect.height <= view.rect.height + 0.5f) return;
            var row = cells[index].transform as RectTransform;
            if (row == null) return;
            var local = view.InverseTransformPoint(row.position);
            var half = row.rect.height * 0.5f;
            var shift = 0f;
            if (local.y + half > view.rect.yMax) shift = view.rect.yMax - (local.y + half);
            else if (local.y - half < view.rect.yMin) shift = view.rect.yMin - (local.y - half);
            if (Mathf.Abs(shift) < 0.5f) return;
            var p = list.anchoredPosition;
            list.anchoredPosition = new Vector2(p.x, p.y + shift);
        }

        /// <summary>Bottom edge of the options band, pushed by the reading box while a menu is open.</summary>
        public void SetBandBottom(float y)
        {
            if (y > 0f) bandBottom = y;
        }

        /// <summary>Live geometry of the band, for the self-tests that have to prove the list stays on screen.</summary>
        public float BandBottom { get { return bandBottom; } }
        public float BandTop { get { return bandTop; } }
        public float RowHeight { get { return rowHeight; } }
        public RectTransform Content { get { return list; } }
        public RectTransform Band { get { return band; } }
        public ScrollRect Scroll { get { return scroll; } }

        /// <summary>
        /// Puts the two marks of one option on its row: the tone the importer read out of the words, and the
        /// corner mark of the flow the four-tier law decided. An option with nothing authored behind it - an act
        /// imported before any of this, or a row the caller built by hand - simply carries no marks.
        /// </summary>
        private void ApplyGlyphs(int index, VNMenuOption option)
        {
            SetGlyph(cellTones, index, option == null ? null : UiIcons.Tone(option.badge));
            // CornerOf reads the flow key and falls back to the legacy bool, so an act imported before the
            // marks existed still gets the loop arrow its options promise.
            SetGlyph(cellCorners, index, option == null ? null
                     : UiIcons.CornerOf(option.flow, option.returnsToMenu));
        }

        private static void SetGlyph(List<Image> slots, int index, Sprite sprite)
        {
            if (slots == null || index < 0 || index >= slots.Count) return;
            var img = slots[index];
            if (img == null) return;
            img.sprite = sprite;
            img.enabled = sprite != null;
        }

        /// <summary>Hides the list and returns navigation control to the rest of the UI.</summary>
        public void Hide()
        {
            IsOpen = false;
            menu = null;
            focusIndex = -1;
            if (root != null) root.gameObject.SetActive(false);
            if (EventSystem.current != null) EventSystem.current.sendNavigationEvents = sendNavigation;
            // The reading box takes back the height it lent: this is the only exit a click takes, because Choose
            // hides the list itself long before the engine reaches the next line.
            var hook = ModalHook;
            if (hook != null) hook(false);
        }

        /// <summary>Picks an option: hides the list and forwards to the runtime callback.</summary>
        public void Choose(int index)
        {
            if (index < 0 || index >= enabledFlags.Count)
            {
                VNLog.Warn(Area, "Choice index out of range: " + index);
                return;
            }
            if (!enabledFlags[index])
            {
                // A row that cannot be answered stays silent: a sound here would promise an outcome.
                VNLog.Info(Area, "Option " + index + " is disabled");
                return;
            }
            // One funnel for mouse, keyboard and the orchestrator's own number keys, so a choice always sounds
            // the same whichever way the player reached it.
            UiSounds.Choose();
            Hide();
            var handler = chooser;
            if (handler == null)
            {
                VNLog.Warn(Area, "No chooser callback bound - the menu cannot be resolved");
                return;
            }
            handler(index);
        }

        /// <summary>Moves the highlight by delta, skipping disabled rows.</summary>
        public void MoveFocus(int delta)
        {
            if (enabledFlags.Count == 0) return;
            var next = focusIndex < 0 ? (delta >= 0 ? 0 : enabledFlags.Count - 1) : focusIndex;
            for (var step = 0; step < enabledFlags.Count; step++)
            {
                next = (next + delta + enabledFlags.Count) % enabledFlags.Count;
                if (next >= 0 && next < enabledFlags.Count && enabledFlags[next]) break;
            }
            SetFocus(next);
        }

        /// <summary>Highlights one row.</summary>
        public void SetFocus(int index)
        {
            focusIndex = index;
            for (var i = 0; i < cellImages.Count; i++)
            {
                if (cellImages[i] == null) continue;
                var on = i == index;
                // A row nobody can answer keeps its marks, but paints them dead: an icon that promises a heart
                // in the accent colour would ask to be clicked from a tile the engine has already refused.
                var live = i >= enabledFlags.Count || enabledFlags[i];
                cellImages[i].color = on ? UiStyle.PanelActive : UiStyle.PanelRaised;
                if (cellLabels[i] != null) cellLabels[i].color = !live ? UiStyle.TextDim : (on ? UiStyle.AccentWarm : UiStyle.Text);
                if (cellNumbers[i] != null) cellNumbers[i].color = !live ? UiStyle.Disabled : (on ? UiStyle.AccentWarm : UiStyle.TextDim);
                Tint(cellTones, i, !live ? UiStyle.Disabled : (on ? UiStyle.AccentWarm : UiStyle.TextDim));
                Tint(cellCorners, i, !live ? UiStyle.Disabled : (on ? UiStyle.Accent : UiStyle.TextDim));
            }
            if (index >= 0 && index < cells.Count && cells[index] != null && EventSystem.current != null)
            {
                try { EventSystem.current.SetSelectedGameObject(cells[index].gameObject); }
                catch (Exception e) { VNLog.Warn(Area, "Focus set failed: " + e.Message); }
            }
            ScrollIntoView(index);
        }

        private static void Tint(List<Image> slots, int index, Color color)
        {
            if (slots == null || index < 0 || index >= slots.Count) return;
            var img = slots[index];
            if (img != null) img.color = color;
        }

        /// <summary>Activates the highlighted row (Enter/Space).</summary>
        public void ActivateFocused()
        {
            if (focusIndex >= 0) Choose(focusIndex);
        }

        private int FirstEnabled()
        {
            for (var i = 0; i < enabledFlags.Count; i++) if (enabledFlags[i]) return i;
            return enabledFlags.Count > 0 ? 0 : -1;
        }

        // ---------------------------------------------------------------- keyboard

        private void Update()
        {
            if (!IsOpen || !gameObject.activeInHierarchy) return;
            // A modal owns the screen and the escape key: without this gate the arrow keys and the digits keep
            // answering the question underneath the pause or settings panel, and the story moves while the
            // player is busy somewhere else.
            var router = UiRouter.Instance;
            if (router != null && router.IsModalOpen) return;
            var keyboard = Keyboard.current;
            if (keyboard == null) return;

            if (keyboard.downArrowKey.wasPressedThisFrame || keyboard.rightArrowKey.wasPressedThisFrame)
                UIBuilder.Safe("choices.down", () => MoveFocus(1));
            else if (keyboard.upArrowKey.wasPressedThisFrame || keyboard.leftArrowKey.wasPressedThisFrame)
                UIBuilder.Safe("choices.up", () => MoveFocus(-1));
            else if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame
                     || keyboard.spaceKey.wasPressedThisFrame)
                UIBuilder.Safe("choices.enter", ActivateFocused);

            if (keyboard.escapeKey.wasPressedThisFrame)
            {
                // Escape belongs to the router (pause menu); do nothing here.
                return;
            }

            // Ten rows, ten keys: the tenth option answers to 0, the same convention the orchestrator's number
            // keys and the hint captions use.
            for (var d = 0; d < 10; d++)
            {
                var control = DigitalKeyFor(d);
                if (control == null || !control.wasPressedThisFrame) continue;
                var index = d;
                UIBuilder.Safe("choices.digit", () => Choose(index));
                break;
            }
        }

        private KeyControl DigitalKeyFor(int digitIndex)
        {
            var keyboard = Keyboard.current;
            if (keyboard == null) return null;
            switch (digitIndex)
            {
                case 0: return keyboard.digit1Key;
                case 1: return keyboard.digit2Key;
                case 2: return keyboard.digit3Key;
                case 3: return keyboard.digit4Key;
                case 4: return keyboard.digit5Key;
                case 5: return keyboard.digit6Key;
                case 6: return keyboard.digit7Key;
                case 7: return keyboard.digit8Key;
                case 8: return keyboard.digit9Key;
                case 9: return keyboard.digit0Key;
                default: return null;
            }
        }

        private void OnDestroy()
        {
            chooser = null;
            cells.Clear();
            cellImages.Clear();
            cellLabels.Clear();
            cellNumbers.Clear();
            cellTones.Clear();
            cellCorners.Clear();
            enabledFlags.Clear();
            if (EventSystem.current != null) EventSystem.current.sendNavigationEvents = sendNavigation;
        }
    }
}
