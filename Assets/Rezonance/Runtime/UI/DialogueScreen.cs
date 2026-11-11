// REZONANCE VN ENGINE - dialogue view (UI module).
// Implements IVNRuntimeView: name plate, wrapped body text, mode indicator, blinking advance chevron
// and the HUD row. Everything is code-built, no prefabs. Layers follow ARCHITECTURE.md 9.6.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Rezonance.VN.Core;

namespace Rezonance.VN.UI
{
    /// <summary>The reading surface of the VN: dialogue box plus HUD, driven by the runtime.</summary>
    [DisallowMultipleComponent]
    public sealed class DialogueScreen : MonoBehaviour, IVNRuntimeView
    {
        private const string Area = "view";

        /// <summary>Command names the HUD buttons raise for the orchestrator.</summary>
        public const string KeyAuto = "ui.game.auto";
        public const string KeySkip = "ui.game.skip";
        public const string KeyFast = "ui.game.fast";
        public const string KeyHop = "ui.game.skip_to_choice";
        public const string KeyLog = "ui.game.log";
        public const string KeySave = "ui.game.save";
        public const string KeyLoad = "ui.game.load";
        public const string KeyMenu = "ui.game.menu";
        public const string KeyHelp = "ui.game.help";
        public const string KeyHide = "ui.game.hide_ui";

        /// <summary>Width of one HUD chip and the gap between them; the strip is sized from both.</summary>
        public const float HudChipWidth = 112f;
        public const float HudChipSpacing = 8f;

        /// <summary>Floor for <see cref="BuildHud"/> - below this a chip is a dot with a caption nobody reads.</summary>
        public const float HudChipMinWidth = 64f;

        /// <summary>Number of tiles BuildHud creates - the strip width is derived from it, never guessed.</summary>
        public const int HudChipCount = 10;

        /// <summary>Distance from the bottom edge of the screen to the bottom edge of the reading box.</summary>
        public const float PanelBottom = 24f;

        /// <summary>Height of the reading box in reference pixels, measured from <see cref="PanelBottom"/>.</summary>
        public const float PanelHeight = 420f;

        /// <summary>
        /// Smallest reading box a choice menu may leave behind. The 420 px box is sized for a six-line paragraph,
        /// while a menu prompt is one line - and the space the prompt does not need belongs to the options.
        /// Without this the eight answers of «Сигнал» had nowhere to grow but upward, straight through the HUD
        /// strip and off the top of the screen.
        /// </summary>
        public const float ModalPanelMinHeight = 176f;

        /// <summary>
        /// What the box spends on itself around the text: the speaker plate band, its inset above and the two text
        /// margins below. A prompt of <c>need</c> pixels therefore wants <c>need + PanelTextChrome</c> of height.
        /// </summary>
        public const float PanelTextChrome = 92f;

        /// <summary>Top inset of the HUD chip row, its height, and the same for the key-hint strip under it.</summary>
        public const float HudTopInset = 24f;
        public const float HudRowHeight = 64f;
        public const float KeyHintTopOffset = 100f;
        public const float KeyHintHeight = 48f;

        /// <summary>
        /// How much of the top of the screen the HUD chips and the key-hint strip own together, plus the gap a
        /// player needs so the last option does not touch the tiles. The options list stops here.
        /// </summary>
        public const float HudReservedHeight = KeyHintTopOffset + KeyHintHeight + 8f;

        /// <summary>Height of the choices hint line and the gap between it and the lowest option tile.</summary>
        public const float ChoicesHintHeight = 40f;
        public const float ChoicesHintGap = 16f;

        /// <summary>Distance from the screen bottom to the first line of body text (the top of the text band).</summary>
        public const float TextBandTop = 372f;

        /// <summary>Distance from the screen bottom to the last pixel of the text band, inside the box.</summary>
        public const float TextBandBottom = 44f;

        /// <summary>Band the speaker plate and the mode chip share at the top of the box.</summary>
        public const float PlateBandHeight = 68f;

        /// <summary>
        /// Width of the speaker plate. The plate holds a face and a name now, so the width is the chip plus its
        /// two insets plus the room the longest name in the act needs; a plate sized for the text alone clips
        /// the picture.
        /// </summary>
        public const float PlateWidth = 480f;

        /// <summary>Side of the speaker face inside the plate; it is a square, so the height is the same number.</summary>
        public const float SpeakerChipSize = 56f;

        /// <summary>Gap between the plate edge and the face, top to bottom and on the left.</summary>
        public const float SpeakerChipInset = 6f;

        /// <summary>Where the name starts: past the face and both insets, so a long name never crosses a chin.</summary>
        public const float SpeakerNameLeftInset = SpeakerChipSize + SpeakerChipInset * 2f;

        /// <summary>Gap between the top of the reading panel and the choices hint.</summary>
        public const float HintGap = 6f;

        /// <summary>Live chip width for this canvas; BuildHud shrinks it on a narrow screen.</summary>
        private float hudChipWidth = HudChipWidth;

        /// <summary>Canvas width, in reference pixels, that <see cref="FitHudToCanvas"/> last fitted against.</summary>
        private float hudCanvasUnits = -1f;

        /// <summary>Every HUD tile's layout element, kept so a resize can re-fit the whole strip.</summary>
        private readonly List<LayoutElement> hudChips = new List<LayoutElement>();

        private Transform dialogueLayer;
        private Transform hudLayer;

        private CanvasGroup rootGroup;
        private Image panel;
        private GameObject speakerPlate;
        private Image speakerPlateImage;
        private Image speakerFace;
        private GameObject speakerFaceObject;
        private TextMeshProUGUI speakerLabel;
        private TextMeshProUGUI bodyLabel;
        private Image chevron;
        private TextMeshProUGUI modeLabel;
        private TextMeshProUGUI hintLabel;
        private GameObject hintObject;
        private Button advanceButton;
        private RectTransform hudRow;
        private TextMeshProUGUI keyHintLabel;
        private RectTransform keyHintStrip;
        private GameObject hiddenNotice;
        private Button hiddenNoticeButton;

        /// <summary>True while the settings want the permanent key strip on screen.</summary>
        private bool showKeyHints = true;

        /// <summary>Whether the current line wants a name plate, kept across HideUi.</summary>
        private bool plateVisible;

        /// <summary>True while a modal screen covers the stage; it owns the HUD visibility too.</summary>
        private bool modalCoversHud;

        /// <summary>
        /// Live height of the reading box. It is <see cref="PanelHeight"/> while the story is told and gives room
        /// to the options while a menu is open - see <see cref="SetChoiceMode"/>.
        /// </summary>
        private float panelHeight = PanelHeight;

        /// <summary>True while the box is shrunk for a choice menu.</summary>
        private bool choiceMode;

        private readonly Button[] modeButtons = new Button[3];

        /// <summary>Runtime the HUD and the advance click talk to; null is tolerated.</summary>
        public IVNRuntime Runtime { get; set; }

        /// <summary>Text source; null means labels keep their keys (integration fallback).</summary>
        public ILocalizer Localizer { get; set; }

        /// <summary>
        /// Asks the presentation layer for the face of a speaker: takes the script label and the emotion of the
        /// line, returns the sprite to show or null when nobody has drawn that person. Bound by the bootstrap,
        /// because the UI module is not allowed to know the asset library - the same seam the interface sounds
        /// leave through. Null means the plate carries names only.
        /// </summary>
        public Func<string, string, Sprite> SpeakerFaceProvider { get; set; }

        /// <summary>Choice surface fed by <see cref="ShowChoices"/>.</summary>
        public ChoiceScreen Choices { get; set; }

        /// <summary>Every HUD button and the advance click funnel through this sink.</summary>
        public Action<VNCommand> CommandSink { get; set; }

        /// <summary>Raised when the runtime says typing has finished (bootstrap may schedule auto).</summary>
        public event Action TypingFinished;

        /// <summary>Raised whenever the busy state changes.</summary>
        public event Action<bool> BusyChanged;

        /// <summary>True while the typewriter is running.</summary>
        public bool IsBusy { get; private set; }

        /// <summary>True once the current line is fully on screen.</summary>
        public bool TypingComplete { get; private set; } = true;

        /// <summary>True while a menu is waiting for a decision.</summary>
        public bool ChoicePending { get; private set; }

        /// <summary>Last context painted - handy for save previews and debugging.</summary>
        public VNRenderContext LastContext { get; private set; }

        /// <summary>Current playback mode mirrored from SetRunMode.</summary>
        public VNRunMode Mode { get; private set; } = VNRunMode.Manual;

        /// <summary>
        /// The label the runtime reveals characters in. The typewriter works by capping the visible character
        /// count of a TMP component, so it needs the component itself - Render() only ever paints whole lines.
        /// </summary>
        public TMP_Text TypingTarget => bodyLabel;

        /// <summary>UI hidden by the HideUi command.</summary>
        public bool UiHidden { get; private set; }

        /// <summary>
        /// Shows or hides the permanent key strip. The settings own it; a test or the orchestrator may set it
        /// directly, and the strip still disappears with HideUi and behind any modal screen.
        /// </summary>
        public bool ShowKeyHints
        {
            get => showKeyHints;
            set
            {
                if (showKeyHints == value) return;
                showKeyHints = value;
                RefreshHud();
            }
        }

        private float fontSize = UiStyle.DialogueFontSize;

        /// <summary>
        /// Body text size, clamped into the 30..44 band the dialogue box fits. The label auto-sizes, so this is
        /// the ceiling it may use: a paragraph that needs more lines than the band holds still shrinks to fit.
        /// </summary>
        public float TextFontSize
        {
            get => fontSize;
            set
            {
                fontSize = Mathf.Clamp(value, UiStyle.DialogueFontSizeMin, UiStyle.DialogueFontSizeMax);
                if (bodyLabel == null) return;
                bodyLabel.fontSizeMax = fontSize;
                if (!bodyLabel.enableAutoSizing) bodyLabel.fontSize = fontSize;
            }
        }

        // ---------------------------------------------------------------- construction

        /// <summary>Builds the dialogue box on DialogueLayer and the HUD on HudLayer.</summary>
        public static DialogueScreen Mount(Transform parent = null)
        {
            var layer = parent != null ? parent : UIBuilder.GetLayer("DialogueLayer");
            var go = new GameObject("DialogueScreen", typeof(RectTransform));
            var screen = go.AddComponent<DialogueScreen>();
            screen.dialogueLayer = layer;
            screen.hudLayer = UIBuilder.GetLayer("HudLayer");
            UIBuilder.Safe("DialogueScreen.Build", screen.Build);
            return screen;
        }

        private void Build()
        {
            if (dialogueLayer == null) dialogueLayer = UIBuilder.GetLayer("DialogueLayer");
            if (hudLayer == null) hudLayer = UIBuilder.GetLayer("HudLayer");

            var rt = transform as RectTransform;
            rt.SetParent(dialogueLayer, false);
            UIBuilder.Stretch(rt);
            rootGroup = gameObject.AddComponent<CanvasGroup>();

            panel = UIBuilder.CreateNineSlicePanel("DialoguePanel", rt, UiStyle.DialogueBackdrop);
            // Stretched sideways with a fixed margin instead of a fixed pixel width: a 1600 px box is cut on both
            // sides of a portrait or a 20:9 canvas, and the reference resolution is not the screen the player has.
            //
            // 420 px, not the old 360: measured with the shipped font at the default 38 px the band holds about
            // 62 Cyrillic characters a line, and Act I has 264 lines longer than four lines. A box that cannot
            // hold the paragraph the author wrote is the reason the text used to run out of it in both directions.
            UIBuilder.SetRect(panel.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f),
                              new Vector2(0f, PanelBottom), new Vector2(-320f, PanelHeight));
            panel.raycastTarget = false;

            // The plate owns the top band of the box, so the body text starts under it: the first version
            // let both occupy the same 68 pixels and the speaker name was painted through the first line.
            //
            // The paragraph is laid out from the TOP of that band, not from its bottom. Bottom alignment kept
            // the block's lower edge fixed, so every wrap moved the first sentence up half a line and the
            // player's eye had to find the reading position again on every single click. Top alignment pins the
            // first line to one place: a wrap adds a line below it, and short lines leave the free space under
            // them, where the chevron already lives.
            //
            // The paragraph is painted into the label and only then capped character by character, so the layout
            // - and with it the position of the first line - is final before the first character is visible.
            // Nothing ever re-flows under the reader's eye.
            bodyLabel = UIBuilder.CreateText(rt, "DialogueText", fontSize, UiStyle.Text, true);
            UIBuilder.SetRect(bodyLabel.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f),
                              new Vector2(0f, TextBandBottom), new Vector2(-440f, TextBandTop - TextBandBottom));
            bodyLabel.alignment = TextAlignmentOptions.TopLeft;
            bodyLabel.overflowMode = TextOverflowModes.Overflow;
            bodyLabel.textWrappingMode = TextWrappingModes.Normal;
            bodyLabel.margin = new Vector4(70f, 12f, 70f, 12f);
            bodyLabel.lineSpacing = 8f;
            // A paragraph longer than the band shrinks instead of running off the screen. The size only ever
            // drops for the few lines that need it; the band keeps the player's chosen size as its ceiling.
            bodyLabel.enableAutoSizing = true;
            bodyLabel.fontSizeMin = UiStyle.DialogueFontSizeFitMin;
            bodyLabel.fontSizeMax = fontSize;
            bodyLabel.raycastTarget = false;

            chevron = UIBuilder.CreateRect("Chevron", rt).gameObject.AddComponent<Image>();
            chevron.sprite = UIBuilder.Chevron;
            chevron.color = UiStyle.AccentWarm;
            chevron.raycastTarget = false;
            UIBuilder.SetRect(chevron.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f),
                              new Vector2(-64f, 46f), new Vector2(28f, 18f));

            hintLabel = UIBuilder.CreateText(rt, "ChoicesHint", UiStyle.CaptionFontSize, UiStyle.TextDim, true);
            // In the gap between the top of the box and the lowest choice tile, clear of the HUD strip on the right.
            UIBuilder.SetRect(hintLabel.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f),
                              new Vector2(0f, PanelBottom + PanelHeight + HintGap), new Vector2(-1120f, 40f));
            hintLabel.alignment = TextAlignmentOptions.Midline;
            hintLabel.raycastTarget = false;
            UIBuilder.BindLocalized(hintLabel, "ui.game.choices_hint");
            hintObject = hintLabel.gameObject;
            hintObject.SetActive(false);

            modeLabel = UIBuilder.CreateText(rt, "ModeLabel", UiStyle.CaptionFontSize, UiStyle.Accent, false);
            // Top-right of the box, in the same band as the speaker plate: the body text now grows downward
            // from the plate, so a chip in the bottom-left used to sit under the sixth line of a long paragraph.
            UIBuilder.SetRect(modeLabel.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f),
                              new Vector2(-184f, PanelBottom + PanelHeight - PlateBandHeight + 16f), new Vector2(360f, 36f));
            modeLabel.alignment = TextAlignmentOptions.MidlineRight;
            modeLabel.raycastTarget = false;

            // Invisible click surface over the whole dialogue area: tap equals Advance.
            var advanceRt = UIBuilder.CreateRect("AdvanceArea", rt);
            UIBuilder.SetRect(advanceRt, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f),
                              Vector2.zero, new Vector2(-16f, -16f));
            var advanceImg = advanceRt.gameObject.AddComponent<Image>();
            advanceImg.color = new Color(1f, 1f, 1f, 0f);
            advanceImg.raycastTarget = true;
            advanceButton = advanceRt.gameObject.AddComponent<Button>();
            advanceButton.targetGraphic = advanceImg;
            advanceButton.transition = Selectable.Transition.None;
            advanceButton.onClick.AddListener(() => UIBuilder.Safe("advance", OnAdvanceClicked));

            BuildSpeakerPlate();
            BuildHud();
            BuildKeyHints();
            BuildHiddenNotice();
            SetRunMode(Mode);
        }

        private void BuildSpeakerPlate()
        {
            var plateRt = UIBuilder.CreateNineSlicePanel("SpeakerPlate", panel.transform, UiStyle.PanelActive);
            // Anchored to the top-left corner of the box and pulled inside it (a positive y would push the
            // plate above the panel, straight into the first line of the text).
            // The plate carries a face as well as a name, so it is a chip wider than the name alone needs.
            UIBuilder.SetRect(plateRt.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                              new Vector2(28f, -6f), new Vector2(PlateWidth, PlateBandHeight));
            speakerPlateImage = plateRt;
            speakerPlate = plateRt.gameObject;

            // The face of whoever speaks, in the corner of the plate: the answer to "who is talking" before the
            // eye reaches the name. It is the chat art of the roster, and it stays hidden for a line nobody has
            // drawn a face for - a coloured box with an asset key in it is not a portrait.
            var chipRt = UIBuilder.CreatePanel("SpeakerFace", plateRt.transform, Color.white);
            UIBuilder.SetRect(chipRt.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                              new Vector2(SpeakerChipInset, 0f), new Vector2(SpeakerChipSize, SpeakerChipSize));
            chipRt.preserveAspect = true;
            chipRt.raycastTarget = false;
            speakerFace = chipRt;
            speakerFaceObject = chipRt.gameObject;
            speakerFaceObject.SetActive(false);

            speakerLabel = UIBuilder.CreateText(plateRt.transform, "SpeakerName", UiStyle.SpeakerFontSize, UiStyle.Text, false);
            UIBuilder.Stretch(speakerLabel.rectTransform, SpeakerNameLeftInset, 24f, 4f, 4f);
            speakerLabel.alignment = TextAlignmentOptions.MidlineLeft;
            UIBuilder.ShrinkToFit(speakerLabel);
            speakerLabel.raycastTarget = false;
        }

        private void BuildHud()
        {
            hudRow = UIBuilder.CreateRect("DialogueHud", hudLayer);
            hudChips.Clear();
            // Ten chips with their gaps: a fixed width that does not match the tiles pushes the last chip off
            // the right edge of the screen, and the layout group never reports that as an error.
            // The strip lives in the top-right corner: the key-hint line got its own row underneath it.
            var hlg = hudRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = HudChipSpacing;
            hlg.childAlignment = TextAnchor.UpperRight;
            // HudButton gives every tile a LayoutElement width and height; a created rect is stretched, so with
            // the control flags off the tiles collapse to 0x0 and the whole HUD disappears.
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.reverseArrangement = true;

            modeButtons[0] = HudButton(KeyAuto, VNCommand.ToggleAuto);
            modeButtons[1] = HudButton(KeySkip, VNCommand.ToggleSkip);
            modeButtons[2] = HudButton(KeyFast, VNCommand.ToggleFast);
            HudButton(KeyHop, VNCommand.SkipToChoice);
            HudButton(KeyLog, VNCommand.OpenBacklog);
            HudButton(KeySave, VNCommand.OpenSettings, () =>
            {
                if (SaveRequested != null) SaveRequested();
                else OpenRouted(SaveLoadScreen.Id, SaveLoadMode.Save);
            });
            HudButton(KeyLoad, VNCommand.OpenSettings, () =>
            {
                if (LoadRequested != null) LoadRequested();
                else OpenRouted(SaveLoadScreen.Id, SaveLoadMode.Load);
            });
            HudButton(KeyMenu, VNCommand.OpenMenu);
            HudButton(KeyHelp, VNCommand.OpenHelp);
            HudButton(KeyHide, VNCommand.HideUi);

            FitHudToCanvas();
        }

        /// <summary>Full width of the strip for a given chip width, including padding.</summary>
        public static float HudStripWidth(float chipWidth)
        {
            return HudChipCount * chipWidth + (HudChipCount - 1) * HudChipSpacing + 16f;
        }

        /// <summary>
        /// Width one HUD chip gets on a canvas that is <paramref name="canvasUnits"/> reference pixels wide.
        ///
        /// Pure and public so the self-tests can assert the fit for a screen they cannot build: a full-width
        /// canvas keeps the designed chip, a portrait canvas gives width up, and the touch floor is never
        /// crossed - below it the strip overflows on purpose rather than become dots nobody can read.
        /// </summary>
        public static float HudChipWidthFor(float canvasUnits)
        {
            if (canvasUnits <= 1f) return HudChipWidth;
            if (canvasUnits - 48f >= HudStripWidth(HudChipWidth)) return HudChipWidth;
            return Mathf.Max(HudChipMinWidth,
                (canvasUnits - 48f - (HudChipCount - 1) * HudChipSpacing - 16f) / HudChipCount);
        }

        /// <summary>
        /// Size the strip and the ten tiles against the canvas they are actually drawn on.
        ///
        /// Measuring once at build time is not enough: the editor Game view is resizable, a phone rotates, and
        /// the first frames can report the boot resolution before the scaler settles. A strip that keeps the
        /// widths measured at 1920 units pushes the left-hand chips - menu, help and "hide interface" - past the
        /// left edge on a portrait canvas, and the player loses the way out of the dialogue with no warning.
        /// </summary>
        private void FitHudToCanvas()
        {
            if (hudRow == null) return;
            var available = UIBuilder.CanvasWidthInUnits(hudRow);
            if (available <= 1f) return;
            hudCanvasUnits = available;
            hudChipWidth = HudChipWidthFor(available);

            UIBuilder.SetRect(hudRow, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f),
                              new Vector2(-HudTopInset, -HudTopInset),
                              new Vector2(HudStripWidth(hudChipWidth), HudRowHeight));
            for (var i = 0; i < hudChips.Count; i++)
            {
                var le = hudChips[i];
                if (le == null) continue;
                le.minWidth = hudChipWidth;
                le.preferredWidth = hudChipWidth;
            }
            // Rebuilt only while the strip is on screen: an inactive RectTransform cannot be laid out, and
            // Unity answers the attempt with an error every time the HUD is hidden.
            if (hudRow.gameObject.activeInHierarchy)
                LayoutRebuilder.ForceRebuildLayoutImmediate(hudRow);
        }

        private void BuildKeyHints()
        {
            // Its own row below the HUD chips. The ten tiles are HudChipCount * HudChipWidth reference pixels
            // wide, which reaches past the middle of a 1920 screen, so any strip that shares their band is drawn
            // underneath them - and the row above the dialogue box belongs to the options.
            keyHintStrip = UIBuilder.CreateNineSlicePanel("KeyHints", hudLayer, UiStyle.Toast).rectTransform;
            // A reminder, not a control: clicks have to fall through to the advance layer behind it.
            keyHintStrip.GetComponent<Image>().raycastTarget = false;
            // The chip row occupies y -24..-88 (64 px tall from a -24 offset), so the strip starts under it.
            // Width follows the canvas instead of a fixed 1180 - on a narrow screen the reference width simply
            // falls off the right edge and the last key on every line disappears.
            UIBuilder.SetRect(keyHintStrip, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f),
                              new Vector2(24f, -100f), new Vector2(-48f, 48f));

            keyHintLabel = UIBuilder.CreateText(keyHintStrip, "Text", UiStyle.CaptionFontSize - 2f, UiStyle.TextDim, false);
            UIBuilder.Stretch(keyHintLabel.rectTransform, 16f, 16f, 2f, 2f);
            keyHintLabel.alignment = TextAlignmentOptions.MidlineLeft;
            // One line, clipped with an ellipsis if a language makes the strip too long: TMP has no "shrink"
            // overflow mode, and auto-sizing would fight the fixed 40 px band.
            keyHintLabel.textWrappingMode = TextWrappingModes.NoWrap;
            keyHintLabel.overflowMode = TextOverflowModes.Ellipsis;
            keyHintLabel.raycastTarget = false;
            RebuildKeyHintText();
        }

        /// <summary>
        /// One line of "key action" pairs built from the binding table, so the strip and the controls screen
        /// can never disagree. Re-read on every language switch.
        /// </summary>
        private void RebuildKeyHintText()
        {
            if (keyHintLabel == null) return;
            var rows = VNControlsTable.StripRows();
            var sb = new System.Text.StringBuilder(160);
            for (var i = 0; i < rows.Count; i++)
            {
                if (i > 0) sb.Append("   ");
                sb.Append(VNControlsTable.KeyText(rows[i].key)).Append(' ').Append(UIBuilder.T(rows[i].labelKey));
            }
            keyHintLabel.text = sb.ToString();
        }

        private void BuildHiddenNotice()
        {
            // The only affordance left when HideUi takes everything else away, so it lives on HudLayer and is
            // switched on by UiHidden itself. It doubles as the touch path back for a device without a keyboard.
            hiddenNotice = UIBuilder.CreateNineSlicePanel("UiHiddenNotice", hudLayer, UiStyle.Toast).gameObject;
            var rt = hiddenNotice.transform as RectTransform;
            // Stretched horizontally instead of a fixed 760: on a portrait canvas that plate reached past the
            // left edge and the only way back from HideUi hung off screen.
            UIBuilder.SetRect(rt, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f),
                              new Vector2(-24f, 20f), new Vector2(-48f, 64f));

            var label = UIBuilder.CreateLabel("ui.game.ui_hidden_notice", rt.transform, UiStyle.CaptionFontSize, UiStyle.Text, true);
            UIBuilder.Stretch(label.rectTransform, 20f, 20f, 6f, 6f);
            label.alignment = TextAlignmentOptions.MidlineLeft;
            UIBuilder.ShrinkToFit(label);
            label.raycastTarget = false;

            hiddenNoticeButton = hiddenNotice.AddComponent<Button>();
            hiddenNoticeButton.targetGraphic = hiddenNotice.GetComponent<Image>();
            hiddenNoticeButton.colors = UiStyle.ButtonColors(UiStyle.Toast);
            hiddenNoticeButton.onClick.AddListener(() => UIBuilder.Safe("notice.show_ui", () => CommandSink?.Invoke(VNCommand.HideUi)));
            UiSounds.EnsureClick(hiddenNotice, UiSounds.CueBack);
            hiddenNotice.SetActive(false);
        }

        /// <summary>Opens a registered modal screen; a no-op with a warning when the router is absent.</summary>
        private static void OpenRouted(string screenId, object payload)
        {
            var router = UiRouter.Instance;
            if (router == null)
            {
                VNLog.Warn(Area, "UiRouter is missing, cannot open " + screenId);
                return;
            }
            router.Open(screenId, payload);
        }

        /// <summary>Optional overrides so the orchestrator can route Save/Load to its own screens.</summary>
        public Action SaveRequested { get; set; }

        /// <summary>Optional override for the Load HUD button.</summary>
        public Action LoadRequested { get; set; }

        private Button HudButton(string key, VNCommand command, Action overrideAction = null)
        {
            var rt = UIBuilder.CreateNineSlicePanel("Hud_" + key, hudRow, UiStyle.Panel);
            var le = rt.gameObject.AddComponent<LayoutElement>();
            // A square tile is right for an icon and wrong for a Cyrillic caption: "Скрыть интерфейс" broke
            // into three stacked fragments. The chip keeps the touch height and buys the caption two lines.
            // hudChipWidth is the reference width shrunk to fit a narrow canvas - see BuildHud.
            le.minWidth = hudChipWidth;
            le.minHeight = UIBuilder.MinTouchSize;
            le.preferredWidth = hudChipWidth;
            le.preferredHeight = UiStyle.HudButtonSize;
            // Kept so FitHudToCanvas can re-fit the strip when the canvas changes size under us.
            hudChips.Add(le);

            var label = UIBuilder.CreateLabel(key, rt.transform, 18f, UiStyle.Text, false);
            UIBuilder.Stretch(label.rectTransform, 4f, 4f, 4f, 4f);
            label.alignment = TextAlignmentOptions.Center;
            UIBuilder.ShrinkToFit(label);
            label.textWrappingMode = TextWrappingModes.Normal;
            label.raycastTarget = false;

            var button = rt.gameObject.AddComponent<Button>();
            button.targetGraphic = rt;
            button.colors = UiStyle.ButtonColors(UiStyle.Panel);
            button.onClick.AddListener(() => UIBuilder.Safe("hud." + key, () =>
            {
                if (overrideAction != null) overrideAction();
                else CommandSink?.Invoke(command);
            }));
            // Hand-built tile, so the sound has to be attached here rather than by UIBuilder.BuildButton.
            UiSounds.EnsureClick(rt.gameObject);
            return button;
        }

        // The mini-game screen belongs to MiniGameStubHost, which raises its own modal panel in ModalLayer and
        // answers with the real completion callback. A second placeholder here used to hide itself and forward a
        // plain Advance: with a mini-game pending the machine ignores that, so its button would have done nothing.

        // ---------------------------------------------------------------- choice modal

        /// <summary>Bottom edge, in canvas units, where the lowest option tile may start.</summary>
        public float ChoiceListBottom
        {
            get { return PanelBottom + panelHeight + HintGap + ChoicesHintHeight + ChoicesHintGap; }
        }

        /// <summary>
        /// Shrinks the reading box to what the menu prompt actually needs and hands the rest of the screen to the
        /// options. Called by the bootstrap's modal hook from <see cref="ChoiceScreen.Show"/> and again from
        /// <see cref="ChoiceScreen.Hide"/>, so the box is whole again the moment an answer is taken - including the
        /// path where the list hides itself after a click.
        /// </summary>
        public void SetChoiceMode(bool on)
        {
            if (!on && !choiceMode) return;
            choiceMode = on;
            ApplyPanelHeight(on ? ModalPanelHeightForPrompt() : PanelHeight);
            // The list reads its floor from the box, so the new edge has to be pushed before FitBand measures -
            // that is the whole point of shrinking the panel. Without the push the options still start at the old
            // 506 and the height the box gave up stays empty.
            if (Choices != null) Choices.SetBandBottom(ChoiceListBottom);
        }

        /// <summary>
        /// Height the box needs for the prompt that is on screen right now: the paragraph the localizer already
        /// painted, plus the plate band and the two margins - never less than <see cref="ModalPanelMinHeight"/>,
        /// never more than the reading box of a normal line.
        /// </summary>
        private float ModalPanelHeightForPrompt()
        {
            var need = 0f;
            if (bodyLabel != null && !string.IsNullOrEmpty(bodyLabel.text))
            {
                var inner = bodyLabel.rectTransform.rect.width - bodyLabel.margin.x - bodyLabel.margin.z;
                if (inner > 40f) need = bodyLabel.GetPreferredValues(bodyLabel.text, inner, 0f).y;
            }
            return Mathf.Clamp(Mathf.Max(need + PanelTextChrome, ModalPanelMinHeight),
                               ModalPanelMinHeight, PanelHeight);
        }

        /// <summary>
        /// Re-anchors the four rects that hang off the height of the box. The speaker plate lives inside the panel
        /// with top anchors, so it follows the edge by itself; the hint line and the mode chip are anchored to the
        /// bottom of the screen and have to be moved by hand.
        /// </summary>
        private void ApplyPanelHeight(float height)
        {
            panelHeight = height;
            if (panel != null)
            {
                var pr = panel.rectTransform;
                pr.sizeDelta = new Vector2(pr.sizeDelta.x, height);
            }
            if (bodyLabel != null)
            {
                var br = bodyLabel.rectTransform;
                br.sizeDelta = new Vector2(br.sizeDelta.x, Mathf.Max(40f, height - PanelTextChrome));
            }
            if (hintLabel != null)
            {
                var hr = hintLabel.rectTransform;
                hr.anchoredPosition = new Vector2(hr.anchoredPosition.x, PanelBottom + height + HintGap);
            }
            if (modeLabel != null)
            {
                var mr = modeLabel.rectTransform;
                mr.anchoredPosition = new Vector2(mr.anchoredPosition.x,
                                                  PanelBottom + height - PlateBandHeight + 16f);
            }
        }

        // ---------------------------------------------------------------- IVNRuntimeView

        /// <summary>Paints one frame of the script.</summary>
        public void Render(VNRenderContext context)
        {
            if (context == null)
            {
                VNLog.Warn(Area, "Render(null) - showing an empty frame");
                ShowPlaceholder(string.Empty);
                return;
            }

            LastContext = context;
            if (context.mode != Mode) SetRunMode(context.mode);

            var text = context.text;
            if (string.IsNullOrEmpty(text) && context.node != null) text = context.node.text;
            PaintLine(text ?? string.Empty);

            var showPlate = ShouldShowPlate(context);
            plateVisible = showPlate;
            speakerPlate.SetActive(showPlate && !UiHidden);
            if (showPlate)
            {
                speakerLabel.text = ResolveSpeaker(context);
                speakerPlateImage.color = UiStyle.WithAlpha(UiStyle.AccentForRole(context.role), 210);
            }
            UpdateSpeakerFace(context, showPlate);

            ChoicePending = context.choicePending;
            TypingComplete = false;
            SetBusy(true);
            UpdateChevron();
        }

        /// <summary>
        /// Swaps the visible line for the same line in another language. Render() is the wrong tool here: it
        /// resets the typing state, so a finished line would lose its "click to continue" chevron on every
        /// language flip.
        /// </summary>
        public void UpdateLineText(string text)
        {
            if (bodyLabel == null) return;
            PaintLine(text ?? string.Empty);
            if (LastContext != null) LastContext.text = bodyLabel.text;
        }

        /// <summary>
        /// Writes the body label and opens the whole line. Assigning the text is not enough on its own: the
        /// typewriter hides the tail of a line by capping maxVisibleCharacters, and that cap survives the next
        /// assignment - a 40-character line would leave a 60-character one ending after character forty.
        /// StartTyping re-caps in the same frame, so a line that is being revealed never flashes whole.
        /// </summary>
        private void PaintLine(string text)
        {
            bodyLabel.text = text;
            bodyLabel.maxVisibleCharacters = text.Length;
        }

        /// <summary>
        /// Puts the face of the speaker in the corner of the plate, or takes the corner away.
        /// The question goes to the presentation layer as the script writes it - the label and the emotion the
        /// runtime heard - so the picture in the plate and the note of the line are decided from the same two
        /// facts. A line whose speaker has no face drawn gets no picture: a placeholder square in the corner of
        /// the text box reads as a broken game, and an empty corner reads as a person nobody has drawn yet.
        /// Narration and screen text have no speaker at all, so the corner follows the plate.
        /// </summary>
        private void UpdateSpeakerFace(VNRenderContext context, bool showPlate)
        {
            if (speakerFaceObject == null) return;
            var label = context.node != null ? context.node.speaker : null;
            Sprite face = null;
            if (showPlate && !string.IsNullOrEmpty(label) && SpeakerFaceProvider != null)
            {
                try
                {
                    face = SpeakerFaceProvider(label, context.speakerEmotion);
                }
                catch (Exception e)
                {
                    VNLog.Warn(Area, "SpeakerFaceProvider failed for '" + label + "': " + e.Message);
                }
            }
            if (speakerFace != null && !ReferenceEquals(face, speakerFace.sprite)) speakerFace.sprite = face;
            if (speakerFaceObject.activeSelf != (face != null)) speakerFaceObject.SetActive(face != null);
        }

        private static bool ShouldShowPlate(VNRenderContext context)
        {
            if (!string.IsNullOrEmpty(context.speakerName)) return true;
            if (string.IsNullOrEmpty(context.node == null ? null : context.node.speaker)) return false;
            switch (context.node.kind)
            {
                case VNNodeKind.Remark:
                case VNNodeKind.Narration:
                case VNNodeKind.Blank:
                case VNNodeKind.ScreenText:
                case VNNodeKind.MiniGame:
                    return false;
                default:
                    return true;
            }
        }

        private string ResolveSpeaker(VNRenderContext context)
        {
            if (!string.IsNullOrEmpty(context.speakerName)) return context.speakerName;

            var loc = Localizer != null ? Localizer : UIBuilder.Localizer;
            if (!string.IsNullOrEmpty(context.node == null ? null : context.node.speaker) && loc != null)
            {
                try
                {
                    var name = loc.SpeakerDisplayName(context.node.speaker);
                    if (!string.IsNullOrEmpty(name)) return name;
                }
                catch (Exception e) { VNLog.Warn(Area, "SpeakerDisplayName failed: " + e.Message); }
            }

            switch (context.role)
            {
                case VNSpeakerRole.Player: return UIBuilder.T("ui.speaker.player");
                case VNSpeakerRole.InnerVoice: return UIBuilder.T("ui.speaker.inner_voice");
                case VNSpeakerRole.System: return UIBuilder.T("ui.speaker.system");
                default: return string.Empty;
            }
        }

        /// <summary>Shows the menu options; the actual list lives in ChoiceScreen on ChoiceLayer.</summary>
        public void ShowChoices(VNNode menuNode, IReadOnlyList<string> localizedLabels,
                                IReadOnlyList<bool> enabledFlags)
        {
            ChoicePending = true;
            SetChevronVisible(false);
            if (hintObject != null) hintObject.SetActive(localizedLabels != null && localizedLabels.Count > 0);
            if (Choices != null) Choices.Show(menuNode, localizedLabels, enabledFlags);
            else VNLog.Warn(Area, "No ChoiceScreen mounted - the menu is invisible");
        }

        /// <summary>Hides the option list.</summary>
        public void HideChoices()
        {
            ChoicePending = false;
            if (hintObject != null) hintObject.SetActive(false);
            if (Choices != null) Choices.Hide();
            UpdateChevron();
        }

        /// <summary>Mirrors the playback mode into the HUD chips and the mode label.</summary>
        public void SetRunMode(VNRunMode mode)
        {
            Mode = mode;
            for (var i = 0; i < modeButtons.Length; i++)
            {
                var b = modeButtons[i];
                if (b == null) continue;
                var active = (i == 0 && (mode == VNRunMode.Auto))
                             || (i == 1 && (mode == VNRunMode.SkipUnseen))
                             || (i == 2 && (mode == VNRunMode.Fast));
                var img = b.targetGraphic as Image;
                if (img != null) img.color = active ? UiStyle.Accent : UiStyle.Panel;
                var label = b.GetComponentInChildren<TMP_Text>();
                if (label != null) label.color = active ? UiStyle.TextOnAccent : UiStyle.Text;
            }

            string key;
            switch (mode)
            {
                case VNRunMode.Auto: key = KeyAuto; break;
                case VNRunMode.SkipUnseen: key = KeySkip; break;
                case VNRunMode.Fast: key = KeyFast; break;
                default: key = null; break;
            }
            if (modeLabel != null) modeLabel.text = key == null ? string.Empty : UIBuilder.T(key).ToUpperInvariant();
            if (mode == VNRunMode.Fast) { TypingComplete = true; SetChevronVisible(true); }
        }

        /// <summary>The runtime tells us the line finished appearing; Auto timing starts from here.</summary>
        public void NotifyTypingFinished()
        {
            TypingComplete = true;
            SetBusy(false);
            SetChevronVisible(true);
            try { TypingFinished?.Invoke(); }
            catch (Exception e) { VNLog.Error(Area, "TypingFinished handler failed: " + e.Message); }
        }

        /// <summary>Busy while the typewriter runs: the chevron sleeps and taps only finish the line.</summary>
        public void NotifyBusy(bool busy)
        {
            SetBusy(busy);
            UpdateChevron();
        }

        /// <summary>
        /// Short engine message (quicksave, quickload). Toasts live above the modal stack, so the player hears
        /// about a quicksave even with the pause menu open; outside play mode they only reach the log.
        /// </summary>
        public void Notify(string localizationKey)
        {
            if (string.IsNullOrEmpty(localizationKey)) return;
            ToastService.Notify(localizationKey);
        }

        private void SetBusy(bool busy)
        {
            if (IsBusy == busy) return;
            IsBusy = busy;
            try { BusyChanged?.Invoke(busy); }
            catch (Exception e) { VNLog.Error(Area, "BusyChanged handler failed: " + e.Message); }
        }

        // ---------------------------------------------------------------- behaviour

        private void OnAdvanceClicked()
        {
            if (ChoicePending) return;
            var runtime = Runtime;
            if (runtime == null)
            {
                VNLog.Warn(Area, "Advance tapped but no runtime is bound");
                return;
            }
            if (runtime.IsTyping) runtime.CompleteTyping();
            else runtime.Advance();
        }

        private void UpdateChevron()
        {
            SetChevronVisible(!IsBusy && !ChoicePending && !UiHidden);
        }

        private void SetChevronVisible(bool value)
        {
            if (chevron != null) chevron.enabled = value;
        }

        private float blink;

        /// <summary>Countdown to the next HUD width probe; the size it guards against changes rarely.</summary>
        private float hudFitCheck;

        private void Update()
        {
            // The canvas can change size under a running story: the editor Game view, a rotated phone, a window
            // drag. BuildHud measured once, so the strip has to be re-measured against the screen it is now
            // drawn on. Sampled four times a second because the probe walks up to the canvas and its scaler.
            if (hudRow != null)
            {
                hudFitCheck -= Time.unscaledDeltaTime;
                if (hudFitCheck <= 0f)
                {
                    hudFitCheck = 0.25f;
                    var units = UIBuilder.CanvasWidthInUnits(hudRow);
                    if (units > 1f && Mathf.Abs(units - hudCanvasUnits) >= 1f)
                        UIBuilder.Safe("hud.refit", FitHudToCanvas);
                }
            }

            if (chevron == null || !chevron.enabled) return;
            blink += Time.unscaledDeltaTime;
            var a = 0.35f + 0.65f * Mathf.PingPong(blink * 2.2f, 1f);
            chevron.color = UiStyle.WithAlpha(UiStyle.AccentWarm, (byte)(a * 255f));
        }

        /// <summary>Empty-state text used when the registry or the localizer produced nothing.</summary>
        public void ShowPlaceholder(string text)
        {
            if (bodyLabel == null) return;
            PaintLine(string.IsNullOrEmpty(text)
                ? UIBuilder.T("ui.backlog.empty")
                : text);
            if (speakerPlate != null) speakerPlate.SetActive(false);
            // A placeholder line has no speaker, so the plate must not come back when HideUi is lifted later.
            plateVisible = false;
            TypingComplete = true;
            SetBusy(false);
            UpdateChevron();
        }

        /// <summary>HideUi: the reading text stays, everything else disappears.</summary>
        public void SetUiHidden(bool hidden)
        {
            UiHidden = hidden;
            RefreshHud();
            if (panel != null) panel.enabled = !hidden;
            // The plate is remembered, not probed: reading activeSelf here would ask a hidden object whether it
            // is visible, get false, and leave the speaker name off the screen until the next line.
            if (speakerPlate != null) speakerPlate.SetActive(!hidden && plateVisible);
            if (modeLabel != null) modeLabel.gameObject.SetActive(!hidden);
            SetChevronVisible(!hidden && !IsBusy && !ChoicePending);
        }

        /// <summary>Switches the whole reading surface (used by the main menu).</summary>
        public void SetVisible(bool visible)
        {
            gameObject.SetActive(visible);
            RefreshHud();
        }

        /// <summary>
        /// The HUD lives on the shared HudLayer so it survives between screens. It follows three owners:
        /// the reading surface (SetVisible), HideUi, and the modal stack - a menu that covers the stage
        /// has to hide the reading buttons too, or they float on top of it.
        /// </summary>
        private void RefreshHud()
        {
            var live = gameObject.activeSelf && !modalCoversHud;
            if (hudRow != null) hudRow.gameObject.SetActive(live && !UiHidden);
            if (keyHintStrip != null) keyHintStrip.gameObject.SetActive(live && !UiHidden && showKeyHints);

            // The notice is the opposite of the HUD: it only exists while the interface is switched off, and it
            // has to survive a modal so the pause menu can see the state it is reporting.
            if (hiddenNotice != null) hiddenNotice.SetActive(UiHidden && gameObject.activeSelf);
        }

        /// <summary>Re-reads every localized string on the HUD after a language switch.</summary>
        public void RefreshLocalized()
        {
            UIBuilder.Relocalize();
            RebuildKeyHintText();
            SetRunMode(Mode);
        }

        private void OnEnable()
        {
            var loc = Localizer != null ? Localizer : UIBuilder.Localizer;
            if (loc != null)
            {
                try { loc.LanguageChanged += OnLanguageChanged; } catch (Exception e) { VNLog.Warn(Area, e.Message); }
            }
            var router = UiRouter.Instance;
            if (router != null)
            {
                router.ScreenOpened += OnRouterStackChanged;
                router.ScreenClosed += OnRouterStackChanged;
                modalCoversHud = router.IsModalOpen;
            }
            RefreshHud();
        }

        private void OnDisable()
        {
            var loc = Localizer != null ? Localizer : UIBuilder.Localizer;
            if (loc != null)
            {
                try { loc.LanguageChanged -= OnLanguageChanged; } catch (Exception e) { VNLog.Warn(Area, e.Message); }
            }
            var router = UiRouter.Instance;
            if (router != null)
            {
                router.ScreenOpened -= OnRouterStackChanged;
                router.ScreenClosed -= OnRouterStackChanged;
            }
            modalCoversHud = false;
        }

        private void OnRouterStackChanged(IVNScreen screen)
        {
            var router = UiRouter.Instance;
            modalCoversHud = router != null && router.IsModalOpen;
            RefreshHud();
        }

        private void OnLanguageChanged(VNLanguage language)
        {
            UIBuilder.Safe("dialogue.relocalize", RefreshLocalized);
        }

        private void OnDestroy()
        {
            TypingFinished = null;
            BusyChanged = null;
            CommandSink = null;
            SaveRequested = null;
            LoadRequested = null;
        }
    }
}
