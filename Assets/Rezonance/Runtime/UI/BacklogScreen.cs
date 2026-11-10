// REZONANCE VN ENGINE - reading history (UI module).
// Rows are pooled and only one page (the newest PageSize entries) is materialised, so a 40k line act
// costs nothing to open. "Earlier" grows the window from the top.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Rezonance.VN.Core;

namespace Rezonance.VN.UI
{
    /// <summary>Scrollable list of VNBacklogEntry with cell reuse and pagination.</summary>
    [DisallowMultipleComponent]
    public sealed class BacklogScreen : MonoBehaviour, IVNScreen
    {
        /// <summary>Router id.</summary>
        public const string Id = "backlog";

        /// <summary>How many entries are materialised per page.</summary>
        public const int PageSize = 50;

        private const string Area = "backlog";

        /// <summary>Empty state with no query running: the story has not been read yet.</summary>
        private const string EmptyKey = "ui.backlog.empty";

        /// <summary>Empty state under a query: the word is not in what the player has read.</summary>
        private const string NotFoundKey = "ui.glossary.empty";

        /// <summary>Announced after the copy button puts the lines on the clipboard.</summary>
        private const string CopiedKey = "ui.toast.copied";

        private readonly List<Row> rows = new List<Row>();

        /// <summary>Entries the current query leaves standing, in the order the player met them.</summary>
        private readonly List<VNBacklogEntry> filtered = new List<VNBacklogEntry>();

        private RectTransform root;
        private RectTransform content;
        private ScrollRect scroll;
        private TextMeshProUGUI titleLabel;
        private TextMeshProUGUI emptyLabel;
        private Button earlierButton;
        private Button closeButton;
        private Button copyButton;
        private TMP_InputField searchField;
        private string query = string.Empty;
        private int windowStart;
        private int windowCount;

        /// <summary>Text source.</summary>
        public ILocalizer Localizer { get; set; }

        /// <summary>Runtime whose Backlog is listed; ignored when Source is set.</summary>
        public IVNRuntime Runtime { get; set; }

        /// <summary>Optional explicit history provider (used by the orchestrator or tests).</summary>
        public Func<IReadOnlyList<VNBacklogEntry>> Source { get; set; }

        /// <summary>Optional click handler for a row (jump to node).</summary>
        public Action<VNBacklogEntry> OnEntryClicked { get; set; }

        public string ScreenId => Id;

        public bool IsModal => true;

        private sealed class Row
        {
            public GameObject gameObject;
            public TextMeshProUGUI speaker;
            public TextMeshProUGUI text;
            public Button button;
            public VNBacklogEntry entry;
        }

        /// <summary>
        /// Which empty state the list shows: a reader who searched for a word the script never says has to be
        /// told the search found nothing, not that the story has no lines yet.
        /// </summary>
        public static string EmptyStateKey(string query)
        {
            return string.IsNullOrEmpty(query) ? EmptyKey : NotFoundKey;
        }

        // ---------------------------------------------------------------- construction

        /// <summary>Creates the screen on ModalLayer, hidden.</summary>
        public static BacklogScreen Mount(Transform parent = null)
        {
            var layer = parent != null ? parent : UIBuilder.GetLayer("ModalLayer");
            var go = new GameObject("BacklogScreen", typeof(RectTransform));
            var screen = go.AddComponent<BacklogScreen>();
            UIBuilder.Safe("BacklogScreen.Build", () => screen.Build(layer));
            return screen;
        }

        private void Build(Transform parent)
        {
            root = transform as RectTransform;
            root.SetParent(parent, false);
            UIBuilder.Stretch(root);

            var dim = root.gameObject.AddComponent<Image>();
            dim.color = UiStyle.ModalDim;
            dim.raycastTarget = true;

            var panel = UIBuilder.CreateNineSlicePanel("Panel", root, UiStyle.Panel);
            UIBuilder.Stretch(panel.rectTransform, 200f, 200f, 60f, 60f);

            titleLabel = UIBuilder.CreateLabel("ui.backlog.title", panel.transform, UiStyle.HeadingFontSize, UiStyle.Text, true);
            UIBuilder.SetRect(titleLabel.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                              new Vector2(0f, -8f), new Vector2(-380f, 72f));
            titleLabel.alignment = TextAlignmentOptions.MidlineLeft;
            titleLabel.fontStyle = FontStyles.Bold;
            titleLabel.raycastTarget = false;

            closeButton = UIBuilder.CreateButton("ui.common.close", panel.transform, CloseRequested);
            UIBuilder.SetRect(closeButton.GetComponent<RectTransform>(), new Vector2(1f, 1f), new Vector2(1f, 1f),
                              new Vector2(1f, 1f), new Vector2(-16f, -12f), new Vector2(300f, UiStyle.ButtonHeight));

            // A reader of a five-thousand-node act comes back to the backlog looking for one line, and scrolling
            // for it is the one thing the screen could not do. The row is the glossary's: a field on the left,
            // the copy button on its right, the list underneath both.
            searchField = BuildSearch(panel.transform);

            copyButton = UIBuilder.CreateButton("ui.backlog.copy", panel.transform, CopyFiltered);
            // Same band as the search field: both hang from the panel top at -88 and are UiStyle.MinTouchSize
            // tall, so they read as one row instead of two stacked controls.
            UIBuilder.SetRect(copyButton.GetComponent<RectTransform>(), new Vector2(1f, 1f), new Vector2(1f, 1f),
                              new Vector2(1f, 1f), new Vector2(-16f, -88f), new Vector2(280f, UiStyle.MinTouchSize));

            var area = UIBuilder.CreateRect("Area", panel.transform);
            UIBuilder.SetRect(area, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f),
                              new Vector2(0f, -40f), new Vector2(-48f, -260f));
            scroll = UIBuilder.CreateScrollList("Scroll", area, out content);
            scroll.scrollSensitivity = 60f;

            // Hierarchy order is raycast order: last sibling wins. Keeping the close button last stops the
            // transparent scroll viewport from ever covering it, which is what made the button feel dead.
            closeButton.transform.SetAsLastSibling();

            emptyLabel = UIBuilder.CreateLabel("ui.backlog.empty", content, UiStyle.LabelFontSize, UiStyle.TextDim, true);
            emptyLabel.alignment = TextAlignmentOptions.Center;
            var emptyLe = emptyLabel.gameObject.AddComponent<LayoutElement>();
            emptyLe.minHeight = UiStyle.MinTouchSize;
            emptyLe.preferredHeight = 120f;

            earlierButton = UIBuilder.CreateButton("ui.backlog.load_more", content, LoadEarlier);
            var le = earlierButton.GetComponent<LayoutElement>();
            if (le != null) le.preferredHeight = UiStyle.ButtonHeight;

            root.gameObject.SetActive(false);
        }

        /// <summary>The filter row under the title: a field, no caption, the placeholder says what it is for.</summary>
        private TMP_InputField BuildSearch(Transform parent)
        {
            var rt = UIBuilder.CreateNineSlicePanel("Search", parent, UiStyle.PanelRaised);
            // Stops short of the right edge by the copy button's 280 plus a gap, so the two never overlap.
            UIBuilder.SetRect(rt.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                              new Vector2(-150f, -88f), new Vector2(-328f, UiStyle.MinTouchSize));

            var textArea = UIBuilder.CreateRect("Text Area", rt.transform);
            UIBuilder.SetRect(textArea, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f),
                              Vector2.zero, new Vector2(-24f, -12f));
            textArea.gameObject.AddComponent<RectMask2D>();

            var text = UIBuilder.CreateText(textArea.transform, "Text", UiStyle.LabelFontSize, UiStyle.Text, false);
            UIBuilder.Stretch(text.rectTransform, 8f, 8f, 4f, 4f);
            text.alignment = TextAlignmentOptions.MidlineLeft;

            var placeholder = UIBuilder.CreateLabel("ui.backlog.search", textArea.transform,
                                                    UiStyle.LabelFontSize, UiStyle.Disabled, false);
            UIBuilder.Stretch(placeholder.rectTransform, 8f, 8f, 4f, 4f);
            placeholder.alignment = TextAlignmentOptions.MidlineLeft;
            placeholder.raycastTarget = false;

            var field = rt.gameObject.AddComponent<TMP_InputField>();
            field.targetGraphic = rt;
            // The viewport is not decoration: TMP_InputField.OnDrag reads textViewport unguarded, and with it
            // null a drag that leaves the box throws NullReferenceException inside a coroutine instead of
            // scrolling the caret. The stock prefab wires this child; a hand-built field has to do the same.
            field.textViewport = textArea;
            field.textComponent = text;
            field.placeholder = placeholder;
            field.caretColor = UiStyle.Accent;
            field.customCaretColor = true;
            field.characterLimit = 64;
            field.onValueChanged.AddListener(value => UIBuilder.Safe("backlog.search", () => ApplyFilter(value)));
            return field;
        }

        private Row EnsureRow(int index)
        {
            if (index < rows.Count) return rows[index];

            var surface = UIBuilder.CreateNineSlicePanel("Entry_" + index, content, UiStyle.PanelRaised);
            var row = new Row { gameObject = surface.gameObject };

            var rt = surface.rectTransform;
            var rowLayout = UIBuilder.SetLayoutVertical(rt, 4f, 20f, true);
            rowLayout.childAlignment = TextAnchor.UpperLeft;
            rowLayout.childControlWidth = true;
            rowLayout.childControlHeight = true;
            rowLayout.childForceExpandHeight = false;

            row.speaker = UIBuilder.CreateText(rt, "Speaker", UiStyle.CaptionFontSize, UiStyle.AccentWarm, false);
            UIBuilder.ShrinkToFit(row.speaker);
            var speakerLe = row.speaker.gameObject.AddComponent<LayoutElement>();
            speakerLe.minHeight = 32f;
            speakerLe.preferredHeight = 34f;
            speakerLe.flexibleHeight = 0f;

            row.text = UIBuilder.CreateText(rt, "Text", UiStyle.LabelFontSize, UiStyle.Text, true);
            row.text.alignment = TextAlignmentOptions.TopLeft;
            var textLe = row.text.gameObject.AddComponent<LayoutElement>();
            textLe.flexibleHeight = 1f;
            textLe.minHeight = 40f;

            row.button = rt.gameObject.AddComponent<Button>();
            row.button.targetGraphic = surface;
            row.button.colors = UiStyle.ButtonColors(UiStyle.PanelRaised);
            // Rows are assembled here rather than by UIBuilder.BuildButton, so the press sound is attached by hand.
            UiSounds.EnsureClick(surface.gameObject);
            var captured = index;
            row.button.onClick.AddListener(() => UIBuilder.Safe("backlog." + captured, () => Activate(captured)));

            rows.Add(row);
            return row;
        }

        // ---------------------------------------------------------------- population

        /// <summary>Rebuilds the visible window from the history source.</summary>
        public void Refresh()
        {
            if (root == null) return;
            BuildFiltered(History());
            var total = filtered.Count;

            if (total == 0)
            {
                UIBuilder.BindLocalized(emptyLabel, EmptyStateKey(query));
                emptyLabel.gameObject.SetActive(true);
                earlierButton.gameObject.SetActive(false);
                for (var i = 0; i < rows.Count; i++) rows[i].gameObject.SetActive(false);
                windowStart = 0;
                windowCount = 0;
                UIBuilder.Rebuild(content);
                return;
            }

            UIBuilder.BindLocalized(emptyLabel, EmptyKey);
            emptyLabel.gameObject.SetActive(false);
            if (windowCount <= 0)
            {
                windowCount = Mathf.Min(PageSize, total);
                windowStart = total - windowCount;
            }
            windowStart = Mathf.Clamp(windowStart, 0, Mathf.Max(0, total - 1));
            windowCount = Mathf.Clamp(windowCount, 1, total - windowStart);
            earlierButton.gameObject.SetActive(windowStart > 0);

            for (var i = 0; i < windowCount; i++)
            {
                var entry = filtered[windowStart + i];
                var row = EnsureRow(i);
                row.gameObject.SetActive(true);
                row.entry = entry;
                row.speaker.text = entry == null ? string.Empty : (entry.speakerName ?? string.Empty);
                row.text.text = entry == null ? string.Empty : (entry.text ?? string.Empty);
                row.speaker.gameObject.SetActive(!string.IsNullOrEmpty(row.speaker.text));
            }
            for (var i = windowCount; i < rows.Count; i++) rows[i].gameObject.SetActive(false);

            UIBuilder.Rebuild(content);
            ScrollToBottom();
        }

        // ---------------------------------------------------------------- filtering

        /// <summary>Keeps the entries the query matches; an empty query keeps every line the player has read.</summary>
        private void BuildFiltered(IReadOnlyList<VNBacklogEntry> history)
        {
            Filter(history, query, filtered);
        }

        /// <summary>
        /// Fills <paramref name="into"/> with the history lines whose speaker or text holds the query, in reading
        /// order. Static and case-insensitive because a reader looking for a name has only ever seen it
        /// capitalised; returns how many lines matched.
        /// </summary>
        public static int Filter(IReadOnlyList<VNBacklogEntry> history, string query, List<VNBacklogEntry> into)
        {
            if (into == null) return 0;
            into.Clear();
            if (history == null) return 0;
            for (var i = 0; i < history.Count; i++)
            {
                var e = history[i];
                if (e == null) continue;
                if (MatchesQuery(e, query)) into.Add(e);
            }
            return into.Count;
        }

        /// <summary>Whether one line answers to the query: the speaker name or the text, anywhere inside it.</summary>
        public static bool MatchesQuery(VNBacklogEntry entry, string query)
        {
            if (entry == null) return false;
            if (string.IsNullOrEmpty(query)) return true;
            return Contains(entry.speakerName, query) || Contains(entry.text, query);
        }

        private static bool Contains(string haystack, string needle)
        {
            if (string.IsNullOrEmpty(haystack) || string.IsNullOrEmpty(needle)) return false;
            return haystack.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>Applies a new query. The window indexes the filtered list, so it starts over with it.</summary>
        private void ApplyFilter(string value)
        {
            query = value ?? string.Empty;
            windowStart = 0;
            windowCount = 0;
            Refresh();
        }

        /// <summary>
        /// Copies the lines the list is holding - every match, not only the page on screen - as plain text.
        /// A reader quotes a passage and an editor proofreads one; retyping fifty lines off a screen is not
        /// reading, and the alternative (a screenshot of a scroll list) cannot be searched afterwards.
        /// </summary>
        private void CopyFiltered()
        {
            var text = PlainText(filtered, 0, filtered.Count);
            if (string.IsNullOrEmpty(text))
            {
                ToastService.Notify(EmptyKey);
                return;
            }
            GUIUtility.systemCopyBuffer = text;
            ToastService.Notify(CopiedKey);
        }

        /// <summary>Plain text of a slice of the history: "Speaker: line", one entry per line, in reading order.</summary>
        public static string PlainText(IReadOnlyList<VNBacklogEntry> entries, int from, int count)
        {
            if (entries == null || entries.Count == 0) return string.Empty;
            var start = Mathf.Clamp(from, 0, entries.Count);
            var end = Mathf.Clamp(start + count, start, entries.Count);
            var sb = new System.Text.StringBuilder(Mathf.Max(64, (end - start) * 48));
            for (var i = start; i < end; i++)
            {
                var e = entries[i];
                if (e == null || string.IsNullOrEmpty(e.text)) continue;
                if (sb.Length > 0) sb.Append('\n');
                if (!string.IsNullOrEmpty(e.speakerName)) sb.Append(e.speakerName).Append(": ");
                sb.Append(e.text);
            }
            return sb.ToString();
        }

        private IReadOnlyList<VNBacklogEntry> History()
        {
            try
            {
                if (Source != null) return Source();
                return Runtime != null ? Runtime.Backlog : null;
            }
            catch (Exception e)
            {
                VNLog.Error(Area, "Backlog source failed: " + e.Message);
                return null;
            }
        }

        /// <summary>Extends the window by one page towards the beginning of the history.</summary>
        public void LoadEarlier()
        {
            if (windowStart <= 0) return;
            var take = Mathf.Min(PageSize, windowStart);
            windowStart -= take;
            windowCount += take;
            var keepBottom = normalizedPosition();
            Refresh();
            RestoreBottom(keepBottom);
        }

        private float normalizedPosition()
        {
            return scroll != null ? scroll.verticalNormalizedPosition : 0f;
        }

        private void RestoreBottom(float previous)
        {
            if (scroll == null) return;
            Canvas.ForceUpdateCanvases();
            scroll.verticalNormalizedPosition = Mathf.Clamp01(previous);
        }

        private void ScrollToBottom()
        {
            if (scroll == null) return;
            Canvas.ForceUpdateCanvases();
            scroll.verticalNormalizedPosition = 0f;
        }

        private void Activate(int index)
        {
            if (index < 0 || index >= rows.Count) return;
            var entry = rows[index] != null ? rows[index].entry : null;
            var handler = OnEntryClicked;
            if (handler == null || entry == null) return;
            UIBuilder.Safe("backlog.activate", () => handler(entry));
        }

        private void CloseRequested()
        {
            var router = UiRouter.Instance;
            if (router != null && router.IsOpen(Id)) router.Pop();
            else Hide();
        }

        // ---------------------------------------------------------------- IVNScreen

        void IVNScreen.OnScreenShown(object payload)
        {
            UIBuilder.Safe("backlog.show", Show);
        }

        void IVNScreen.OnScreenHidden()
        {
            Hide();
        }

        /// <summary>Shows the history and scrolls to the newest line.</summary>
        public void Show()
        {
            if (root == null) UIBuilder.Safe("BacklogScreen.Build", () => Build(UIBuilder.GetLayer("ModalLayer")));
            root.gameObject.SetActive(true);
            // Opening the backlog always shows the whole history. A word left over from last visit would filter
            // the list under a field nobody remembers typing, and that reads as the story losing its lines.
            if (searchField != null && !string.IsNullOrEmpty(searchField.text)) searchField.text = string.Empty;
            query = string.Empty;
            windowCount = 0;
            Refresh();
            if (closeButton != null) UIBuilder.Focus(closeButton);
        }

        /// <summary>Hides the history.</summary>
        public void Hide()
        {
            if (root != null) root.gameObject.SetActive(false);
        }

        private void OnEnable()
        {
            var loc = Localizer != null ? Localizer : UIBuilder.Localizer;
            if (loc != null)
            {
                try { loc.LanguageChanged += OnLanguageChanged; } catch (Exception e) { VNLog.Warn(Area, e.Message); }
            }
        }

        private void OnDisable()
        {
            var loc = Localizer != null ? Localizer : UIBuilder.Localizer;
            if (loc != null)
            {
                try { loc.LanguageChanged -= OnLanguageChanged; } catch (Exception e) { VNLog.Warn(Area, e.Message); }
            }
        }

        private void OnLanguageChanged(VNLanguage language)
        {
            UIBuilder.Safe("backlog.relocalize", () =>
            {
                UIBuilder.Relocalize();
                Refresh();
            });
        }

        private void OnDestroy()
        {
            Source = null;
            OnEntryClicked = null;
            rows.Clear();
        }
    }
}
