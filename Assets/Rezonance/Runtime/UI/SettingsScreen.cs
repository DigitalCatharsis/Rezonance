// REZONANCE VN ENGINE - settings screen (UI module).
// Every control writes through ISettingsStore (Apply + Save), so the engine and the persistence layer
// always agree. Keys are the ui.settings.* canon of ARCHITECTURE.md 9.8.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Rezonance.VN.Core;

namespace Rezonance.VN.UI
{
    /// <summary>Audio, text timing, language and developer switches.</summary>
    [DisallowMultipleComponent]
    public sealed class SettingsScreen : MonoBehaviour, IVNScreen
    {
        /// <summary>Router id.</summary>
        public const string Id = "settings";

        private const string Area = "settings";

        /// <summary>Shown in the speed row instead of a number when the slider reaches its instant end.</summary>
        public const string InstantKey = "ui.settings.instant";

        /// <summary>Caption of the named switch that turns the typewriter off; the self test looks for this row.</summary>
        public const string InstantTextKey = "ui.settings.instant_text";

        private readonly List<Button> buttons = new List<Button>();
        private readonly List<Slider> sliders = new List<Slider>();

        private RectTransform root;
        private TextMeshProUGUI titleLabel;
        private SettingsRow masterRow;
        private SettingsRow musicRow;
        private SettingsRow ambienceRow;
        private SettingsRow sfxRow;
        private SettingsRow voiceRow;
        private SettingsRow textSpeedRow;
        private SettingsRow autoDelayRow;
        private SettingsRow readDelayRow;
        private TMP_Dropdown languageDropdown;

        /// <summary>
        /// Which of the two voice banks the engine reads. The screens never load a clip themselves; they write
        /// the int, <c>GameBootstrap.ApplySettings</c> flips the cue prefix, and the next blip is another bank.
        /// </summary>
        private TMP_Dropdown timbreDropdown;

        /// <summary>Language the timbre captions were built in; -1 forces the first rebuild.</summary>
        private VNLanguage timbreCaptionsIn = (VNLanguage)(-1);

        private Toggle instantTextToggle;
        private Toggle fullscreenToggle;
        private Toggle devKeysToggle;
        private Toggle keyHintsToggle;
        private Toggle skipUnreadToggle;
        private SettingsRow textScaleRow;
        private bool suppressEvents;

        /// <summary>Settings source; the concrete store is preferred but any implementation works.</summary>
        public ISettingsStore Store { get; set; }

        /// <summary>Text source.</summary>
        public ILocalizer Localizer { get; set; }

        /// <summary>Optional override of the close action; the router pops the screen by default.</summary>
        public Action OnClose { get; set; }

        public string ScreenId => Id;

        public bool IsModal => true;

        private sealed class SettingsRow
        {
            public Slider slider;
            public TMP_Text value;
            public float min;
            public float max;
            public bool percent;

            /// <summary>
            /// Above max means this row has no special word for its low end. When it carries a number and the
            /// value drops below it, the label shows "instant" instead - the engine reads the same threshold.
            /// </summary>
            public float instantBelow = float.MaxValue;
        }

        // ---------------------------------------------------------------- construction

        /// <summary>Creates the screen on ModalLayer, hidden.</summary>
        public static SettingsScreen Mount(Transform parent = null)
        {
            var layer = parent != null ? parent : UIBuilder.GetLayer("ModalLayer");
            var go = new GameObject("SettingsScreen", typeof(RectTransform));
            var screen = go.AddComponent<SettingsScreen>();
            UIBuilder.Safe("SettingsScreen.Build", () => screen.Build(layer));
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
            UIBuilder.Stretch(panel.rectTransform, 240f, 240f, 80f, 80f);

            titleLabel = UIBuilder.CreateLabel("ui.settings.title", panel.transform, UiStyle.HeadingFontSize, UiStyle.Text, true);
            UIBuilder.SetRect(titleLabel.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                              new Vector2(0f, -12f), new Vector2(-48f, 72f));
            titleLabel.alignment = TextAlignmentOptions.MidlineLeft;
            titleLabel.fontStyle = FontStyles.Bold;
            titleLabel.raycastTarget = false;

            var area = UIBuilder.CreateRect("Area", panel.transform);
            // Stops above the footer band (60..156 px over the panel bottom): the list is longer than the
            // viewport, and a scroll area that runs under the buttons hides the only way out of the screen.
            UIBuilder.SetRect(area, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f),
                              new Vector2(0f, 48f), new Vector2(-48f, -288f));
            RectTransform content;
            var scroll = UIBuilder.CreateScrollList("Scroll", area, out content);
            scroll.scrollSensitivity = 60f;

            var footer = UIBuilder.CreateRect("Footer", panel.transform);
            UIBuilder.SetRect(footer, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f),
                              new Vector2(0f, 60f), new Vector2(-48f, 96f));
            var hlg = footer.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 16f;
            hlg.childAlignment = TextAnchor.MiddleRight;
            // The buttons are created stretched, so the group has to read their LayoutElement sizes or every
            // caption collapses to zero height and the footer looks empty.
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;

            // A freshly created Slider fires onValueChanged the moment minValue clamps its default value, and a
            // Toggle does the same on its first assignment - all of it happens before the store is bound, so the
            // callbacks would log "No settings store bound" on every boot. They stay deaf until the widgets exist.
            suppressEvents = true;
            try
            {
                masterRow = AddSlider(content, "ui.settings.master", 0f, 1f, true, v => s => s.masterVolume = v);
                musicRow = AddSlider(content, "ui.settings.music", 0f, 1f, true, v => s => s.musicVolume = v);
                ambienceRow = AddSlider(content, "ui.settings.ambience", 0f, 1f, true, v => s => s.ambienceVolume = v);
                sfxRow = AddSlider(content, "ui.settings.sfx", 0f, 1f, true, v => s => s.sfxVolume = v);
                voiceRow = AddSlider(content, "ui.settings.voice", 0f, 1f, true, v => s => s.voiceVolume = v);

                // Both banks ship complete (a recording-less cue carries the synthesised take under the real
                // prefix), so switching is a listen-only choice and can never fall back to silence.
                timbreDropdown = UIBuilder.CreateDropdown("ui.settings.timbre", content, TimbreCaptions(),
                    index =>
                    {
                        if (suppressEvents) return;
                        Mutate(s => s.voiceTimbre = index == 1 ? 1 : 0);
                    });

                // Spelled out as a switch with a caption, because the same behaviour lives at the very bottom of
                // the speed bar below: a player looking for "show the line at once" has no reason to guess that
                // dragging a slider to zero is the control, and none of the row names say it.
                instantTextToggle = UIBuilder.CreateToggle("ui.settings.instant_text", content, on =>
                {
                    if (suppressEvents) return;
                    Mutate(s => s.instantText = on);
                });

                textSpeedRow = AddSlider(content, "ui.settings.text_speed", 0f, VNSettings.MaxTextSpeedCps, false, v => s => s.textSpeedCps = v);
                // The speed row owns the one word the engine agrees with: under the floor there is no typewriter,
                // and a number there would describe the opposite of what the player is about to see.
                textSpeedRow.instantBelow = VNSettings.InstantBelowCps;
                autoDelayRow = AddSlider(content, "ui.settings.auto_delay", 0.2f, 8f, false, v => s => s.autoNodeDelaySeconds = v);
                readDelayRow = AddSlider(content, "ui.settings.read_delay", 0f, 8f, false, v => s => s.autoReadDelaySeconds = v);
                textScaleRow = AddSlider(content, "ui.settings.text_scale", 0.8f, 1.15f, false, v => s => s.textScale = v);

                languageDropdown = UIBuilder.CreateDropdown("ui.settings.language", content,
                    new List<string> { "RU", "EN" }, index =>
                    {
                        if (suppressEvents) return;
                        ApplyLanguage(index == 1 ? VNLanguage.En : VNLanguage.Ru);
                    });

                fullscreenToggle = UIBuilder.CreateToggle("ui.settings.fullscreen", content, on =>
                {
                    if (suppressEvents) return;
                    Mutate(s => s.fullscreen = on);
                });

                devKeysToggle = UIBuilder.CreateToggle("ui.settings.show_keys", content, on =>
                {
                    if (suppressEvents) return;
                    Mutate(s => s.devShowKeys = on);
                    UIBuilder.Relocalize();
                });

                keyHintsToggle = UIBuilder.CreateToggle("ui.settings.key_hints", content, on =>
                {
                    if (suppressEvents) return;
                    Mutate(s => s.showKeyHints = on);
                });

                skipUnreadToggle = UIBuilder.CreateToggle("ui.settings.skip_unread", content, on =>
                {
                    if (suppressEvents) return;
                    Mutate(s => s.skipAlsoUnread = on);
                });

                var reset = UIBuilder.CreateButton("ui.settings.reset", footer, ResetDefaults);
                var close = UIBuilder.CreateButton("ui.settings.close", footer, CloseRequested);
                buttons.Add(reset);
                buttons.Add(close);
                foreach (var b in buttons)
                {
                    var le = b.GetComponent<LayoutElement>();
                    if (le == null) continue;
                    le.preferredHeight = UiStyle.ButtonHeight;
                    le.preferredWidth = 320f;
                }
                UIBuilder.ChainNavigation(buttons);
            }
            finally
            {
                suppressEvents = false;
            }

            root.gameObject.SetActive(false);
        }

        private static List<string> TimbreCaptions()
        {
            return new List<string>
            {
                UIBuilder.T("ui.settings.timbre.synth"),
                UIBuilder.T("ui.settings.timbre.real"),
            };
        }

        /// <summary>
        /// TMP keeps the option strings it was handed, so a language switch leaves the closed dropdown showing
        /// last language's words. Rebuild only on the change itself: ClearOptions destroys the cloned items.
        /// </summary>
        private void SyncTimbreCaptions(VNLanguage language)
        {
            if (timbreDropdown == null || timbreCaptionsIn == language) return;
            timbreCaptionsIn = language;
            timbreDropdown.ClearOptions();
            timbreDropdown.AddOptions(TimbreCaptions());
            timbreDropdown.RefreshShownValue();
        }

        private SettingsRow AddSlider(Transform parent, string key, float min, float max, bool percent,
                                      Func<float, Action<VNSettings>> bind)
        {
            TextMeshProUGUI valueLabel;
            var row = UIBuilder.CreateSlider(key, parent, out valueLabel, value =>
            {
                if (suppressEvents) return;
                Mutate(bind(value));
            });
            row.minValue = min;
            row.maxValue = max;
            row.wholeNumbers = false;

            var settingsRow = new SettingsRow
            {
                slider = row,
                value = valueLabel,
                min = min,
                max = max,
                percent = percent
            };
            sliders.Add(row);
            return settingsRow;
        }

        // ---------------------------------------------------------------- state

        /// <summary>Pushes the store values into the widgets without echoing back to the store.</summary>
        public void Refresh()
        {
            var store = Store;
            if (store == null || store.Current == null) return;
            var s = store.Current;
            suppressEvents = true;
            try
            {
                Set(masterRow, s.masterVolume);
                Set(musicRow, s.musicVolume);
                Set(ambienceRow, s.ambienceVolume);
                Set(sfxRow, s.sfxVolume);
                Set(voiceRow, s.voiceVolume);
                Set(textSpeedRow, s.textSpeedCps, s.instantText);
                Set(autoDelayRow, s.autoNodeDelaySeconds);
                Set(readDelayRow, s.autoReadDelaySeconds);
                Set(textScaleRow, s.textScale);

                if (languageDropdown != null) languageDropdown.SetValueWithoutNotify(s.language == VNLanguage.En ? 1 : 0);
                SyncTimbreCaptions(s.language);
                if (timbreDropdown != null) timbreDropdown.SetValueWithoutNotify(s.voiceTimbre == 1 ? 1 : 0);
                if (instantTextToggle != null) instantTextToggle.SetIsOnWithoutNotify(s.instantText);
                if (fullscreenToggle != null) fullscreenToggle.SetIsOnWithoutNotify(s.fullscreen);
                if (devKeysToggle != null) devKeysToggle.SetIsOnWithoutNotify(s.devShowKeys);
                if (keyHintsToggle != null) keyHintsToggle.SetIsOnWithoutNotify(s.showKeyHints);
                if (skipUnreadToggle != null) skipUnreadToggle.SetIsOnWithoutNotify(s.skipAlsoUnread);
            }
            finally
            {
                suppressEvents = false;
            }
        }

        private static void Set(SettingsRow row, float value)
        {
            Set(row, value, false);
        }

        private static void Set(SettingsRow row, float value, bool overriddenToInstant)
        {
            if (row == null || row.slider == null) return;
            var shown = Mathf.Clamp(value, row.min, row.max);
            row.slider.SetValueWithoutNotify(shown);
            if (row.value == null) return;
            if (overriddenToInstant || (row.instantBelow < float.MaxValue && value < row.instantBelow))
            {
                row.value.text = UIBuilder.T(InstantKey);
                return;
            }
            // The number has to be the number the slider is standing on: a hand-edited settings file with an
            // out-of-range value used to print "200" next to a handle parked at the top, which read as a control
            // that ignored the player.
            row.value.text = row.percent
                ? Mathf.RoundToInt(Mathf.Clamp01(shown) * 100f).ToString() + "%"
                : shown.ToString("0.##");
        }

        private void Mutate(Action<VNSettings> change)
        {
            var store = Store;
            if (store == null)
            {
                VNLog.Warn(Area, "No settings store bound");
                return;
            }
            try
            {
                var copy = store.Current != null ? store.Current.Clone() : new VNSettings();
                change(copy);
                store.Apply(copy);
                store.Save();
            }
            catch (Exception e)
            {
                VNLog.Error(Area, "Settings update failed: " + e.Message);
            }
            Refresh();
        }

        private void ApplyLanguage(VNLanguage language)
        {
            var loc = Localizer != null ? Localizer : UIBuilder.Localizer;
            try { loc?.SetLanguage(language); }
            catch (Exception e) { VNLog.Error(Area, "SetLanguage failed: " + e.Message); }
            Mutate(s => s.language = language);
        }

        private void ResetDefaults()
        {
            var store = Store;
            if (store == null) return;
            try
            {
                store.ResetToDefaults();
                var loc = Localizer != null ? Localizer : UIBuilder.Localizer;
                if (loc != null) loc.SetLanguage(store.Current.language);
            }
            catch (Exception e) { VNLog.Error(Area, "Reset failed: " + e.Message); }
            Refresh();
            UIBuilder.Relocalize();
            ToastService.Notify("ui.toast.settings_saved");
        }

        private void CloseRequested()
        {
            var handler = OnClose;
            if (handler != null) { handler(); return; }
            var router = UiRouter.Instance;
            if (router != null && router.IsOpen(Id)) router.Pop();
            else Hide();
        }

        // ---------------------------------------------------------------- IVNScreen

        void IVNScreen.OnScreenShown(object payload)
        {
            UIBuilder.Safe("settings.show", () => Show());
        }

        void IVNScreen.OnScreenHidden()
        {
            Hide();
        }

        /// <summary>Shows the screen and syncs widgets with the store.</summary>
        public void Show()
        {
            if (root == null) UIBuilder.Safe("SettingsScreen.Build", () => Build(UIBuilder.GetLayer("ModalLayer")));
            root.gameObject.SetActive(true);
            Refresh();
            if (buttons.Count > 0) UIBuilder.Focus(buttons[0]);
        }

        /// <summary>Hides the screen.</summary>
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
            var store = Store;
            if (store != null)
            {
                try { store.Changed += OnStoreChanged; } catch (Exception e) { VNLog.Warn(Area, e.Message); }
            }
        }

        private void OnDisable()
        {
            var loc = Localizer != null ? Localizer : UIBuilder.Localizer;
            if (loc != null)
            {
                try { loc.LanguageChanged -= OnLanguageChanged; } catch (Exception e) { VNLog.Warn(Area, e.Message); }
            }
            var store = Store;
            if (store != null)
            {
                try { store.Changed -= OnStoreChanged; } catch (Exception e) { VNLog.Warn(Area, e.Message); }
            }
        }

        private void OnLanguageChanged(VNLanguage language)
        {
            UIBuilder.Safe("settings.relocalize", () =>
            {
                UIBuilder.Relocalize();
                Refresh();
            });
        }

        private void OnStoreChanged(VNSettings settings)
        {
            if (gameObject.activeInHierarchy) UIBuilder.Safe("settings.refresh", Refresh);
        }

        private void OnDestroy()
        {
            OnClose = null;
            buttons.Clear();
            sliders.Clear();
        }
    }
}
