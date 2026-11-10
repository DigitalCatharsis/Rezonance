// REZONANCE VN ENGINE - controls reference screen (UI module).
// The written-down answer to "how do I open the menu?" and "where did my interface go?": every live binding,
// read from VNControlsTable so the screen can never drift away from the code that handles the keys.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Rezonance.VN.Core;

namespace Rezonance.VN.UI
{
    /// <summary>Scrollable key/action/note list with a close button.</summary>
    [DisallowMultipleComponent]
    public sealed class HelpScreen : MonoBehaviour, IVNScreen
    {
        /// <summary>Router id.</summary>
        public const string Id = "help";

        private const string Area = "help";

        private readonly List<GameObject> lines = new List<GameObject>();

        private RectTransform root;
        private RectTransform content;
        private TextMeshProUGUI titleLabel;
        private Button closeButton;

        /// <summary>Text source.</summary>
        public ILocalizer Localizer { get; set; }

        /// <summary>Optional override of the close action; the router pops the screen by default.</summary>
        public Action OnClose { get; set; }

        public string ScreenId => Id;

        public bool IsModal => true;

        // ---------------------------------------------------------------- construction

        /// <summary>Creates the screen on ModalLayer, hidden.</summary>
        public static HelpScreen Mount(Transform parent = null)
        {
            var layer = parent != null ? parent : UIBuilder.GetLayer("ModalLayer");
            var go = new GameObject("HelpScreen", typeof(RectTransform));
            var screen = go.AddComponent<HelpScreen>();
            UIBuilder.Safe("HelpScreen.Build", () => screen.Build(layer));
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

            // The strip of dim around the panel is a second way out, and the one the pointer is already on:
            // a player who reads "press Esc to close" and reaches for the mouse should still be dismissed by
            // the click they make. The panel and its buttons are children, so they stay above this handler.
            var dismiss = root.gameObject.AddComponent<Button>();
            dismiss.transition = Selectable.Transition.None;
            dismiss.onClick.AddListener(CloseRequested);

            var panel = UIBuilder.CreateNineSlicePanel("Panel", root, UiStyle.Panel);
            UIBuilder.Stretch(panel.rectTransform, 200f, 200f, 60f, 60f);

            titleLabel = UIBuilder.CreateLabel("ui.game.help", panel.transform, UiStyle.HeadingFontSize, UiStyle.Text, true);
            UIBuilder.SetRect(titleLabel.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                              new Vector2(0f, -8f), new Vector2(-380f, 72f));
            titleLabel.alignment = TextAlignmentOptions.MidlineLeft;
            titleLabel.fontStyle = FontStyles.Bold;
            titleLabel.raycastTarget = false;

            closeButton = UIBuilder.CreateButton("ui.common.close", panel.transform, CloseRequested);
            UIBuilder.SetRect(closeButton.GetComponent<RectTransform>(), new Vector2(1f, 1f), new Vector2(1f, 1f),
                              new Vector2(1f, 1f), new Vector2(-16f, -12f), new Vector2(300f, UiStyle.ButtonHeight));

            var area = UIBuilder.CreateRect("Area", panel.transform);
            // Stretched anchors measure the offset from the panel centre, not from its top: -10 with a -180
            // inset puts the viewport 100 px under the top edge, below the close button. The positive value
            // this used to carry lifted the scroll viewport over that button, and a transparent viewport with
            // a raycast target on top of a button swallows every click aimed at it - the button looked dead.
            UIBuilder.SetRect(area, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f),
                              new Vector2(0f, -10f), new Vector2(-48f, -180f));
            UIBuilder.CreateScrollList("Scroll", area, out content);

            // Hierarchy order is raycast order: last sibling wins. Keeping the button last means no later
            // panel child can ever cover it again, whatever the geometry does at another resolution.
            closeButton.transform.SetAsLastSibling();

            BuildRows();
            root.gameObject.SetActive(false);
        }

        private void BuildRows()
        {
            ClearRows();
            var sections = VNControlsTable.Sections;
            for (var s = 0; s < sections.Length; s++)
            {
                AddHeader(UIBuilder.T(sections[s].titleKey));
                var rows = sections[s].rows;
                for (var r = 0; r < rows.Length; r++) AddRow(rows[r]);
            }
            UIBuilder.Rebuild(content);
        }

        private void ClearRows()
        {
            for (var i = 0; i < lines.Count; i++)
                if (lines[i] != null) Destroy(lines[i]);
            lines.Clear();
        }

        private void AddHeader(string text)
        {
            var label = UIBuilder.CreateText(content, "Header", UiStyle.LabelFontSize, UiStyle.AccentWarm, false);
            label.fontStyle = FontStyles.Bold;
            label.alignment = TextAlignmentOptions.MidlineLeft;
            label.text = text;
            var le = label.gameObject.AddComponent<LayoutElement>();
            le.minHeight = 44f;
            le.preferredHeight = 48f;
            le.flexibleWidth = 1f;
            label.rectTransform.anchorMin = new Vector2(0f, 1f);
            label.rectTransform.anchorMax = new Vector2(1f, 1f);
            lines.Add(label.gameObject);
        }

        private void AddRow(VNControlRow row)
        {
            if (row == null) return;
            var surface = UIBuilder.CreateNineSlicePanel("Row", content, UiStyle.PanelRaised);
            var rt = surface.rectTransform;
            var le = rt.gameObject.AddComponent<LayoutElement>();
            le.minHeight = 60f;
            le.preferredHeight = 64f;

            // Key cell - fixed share of the row so the columns line up without a second layout group.
            var key = UIBuilder.CreateText(rt, "Key", UiStyle.CaptionFontSize + 2f, UiStyle.Accent, false);
            UIBuilder.SetRect(key.rectTransform, new Vector2(0f, 0f), new Vector2(0.26f, 1f), new Vector2(0f, 0.5f),
                              new Vector2(24f, 0f), new Vector2(0f, 0f));
            key.alignment = TextAlignmentOptions.MidlineLeft;
            key.raycastTarget = false;
            key.text = VNControlsTable.KeyText(row.key);

            var action = UIBuilder.CreateText(rt, "Action", UiStyle.LabelFontSize, UiStyle.Text, true);
            UIBuilder.SetRect(action.rectTransform, new Vector2(0.26f, 0f), new Vector2(0.62f, 1f), new Vector2(0f, 0.5f),
                              new Vector2(8f, 0f), new Vector2(-8f, 0f));
            action.alignment = TextAlignmentOptions.MidlineLeft;
            action.raycastTarget = false;
            UIBuilder.BindLocalized(action, row.labelKey);

            var note = UIBuilder.CreateText(rt, "Note", UiStyle.CaptionFontSize, UiStyle.TextDim, true);
            UIBuilder.SetRect(note.rectTransform, new Vector2(0.62f, 0f), new Vector2(1f, 1f), new Vector2(0f, 0.5f),
                              new Vector2(8f, 4f), new Vector2(-24f, -4f));
            note.alignment = TextAlignmentOptions.MidlineLeft;
            note.raycastTarget = false;
            note.text = string.IsNullOrEmpty(row.noteKey) ? string.Empty : UIBuilder.T(row.noteKey);

            lines.Add(rt.gameObject);
        }

        // ---------------------------------------------------------------- behaviour

        private void CloseRequested()
        {
            var handler = OnClose;
            if (handler != null) { handler(); return; }
            var router = UiRouter.Instance;
            if (router != null && router.IsOpen(Id)) router.Pop();
            else Hide();
        }

        /// <summary>Shows the reference; the list is rebuilt so a mid-session language switch is picked up.</summary>
        public void Show()
        {
            if (root == null) UIBuilder.Safe("HelpScreen.Build", () => Build(UIBuilder.GetLayer("ModalLayer")));
            root.gameObject.SetActive(true);
            UIBuilder.Safe("help.rebuild", BuildRows);
            if (closeButton != null) UIBuilder.Focus(closeButton);
        }

        /// <summary>Hides the reference.</summary>
        public void Hide()
        {
            if (root != null) root.gameObject.SetActive(false);
        }

        /// <summary>Rebuilds after a language switch (the table itself is language neutral).</summary>
        public void Refresh()
        {
            if (root == null) return;
            UIBuilder.Safe("help.refresh", BuildRows);
        }

        // ---------------------------------------------------------------- IVNScreen

        void IVNScreen.OnScreenShown(object payload)
        {
            UIBuilder.Safe("help.show", Show);
        }

        void IVNScreen.OnScreenHidden()
        {
            Hide();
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
            UIBuilder.Safe("help.relocalize", () =>
            {
                UIBuilder.Relocalize();
                Refresh();
            });
        }

        private void OnDestroy()
        {
            OnClose = null;
            lines.Clear();
        }
    }
}
