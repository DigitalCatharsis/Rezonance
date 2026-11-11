// REZONANCE VN ENGINE - composition root and orchestrator.
// One component builds the whole game: content, services, canvas, screens, presentation, runtime,
// then routes the commands neither the engine nor the screens own (menus, backlog, settings, hide UI).
// The scene VN_Boot holds exactly one GameObject "VN_Game" with this component; everything else is code.
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using Rezonance.VN.Core;
using Rezonance.VN.Engine;
using Rezonance.VN.Presentation;
using Rezonance.VN.Services;
using Rezonance.VN.UI;

namespace Rezonance.VN.Bootstrap
{
    /// <summary>Builds the VN game object graph and owns the play/session transitions.</summary>
    [DefaultExecutionOrder(-100)]
    [DisallowMultipleComponent]
    public sealed class GameBootstrap : MonoBehaviour
    {
        private const string Area = "Boot";

        /// <summary>Name of the GameObject this component lives on in the boot scene.</summary>
        public const string RootName = "VN_Game";

        /// <summary>Single live instance; the boot scene holds one.</summary>
        public static GameBootstrap Instance { get; private set; }

        [Header("Content (assigned in the VN_Boot scene)")]
        [SerializeField] private string actId = "act1";
        [SerializeField] private VNStageOverlay stageOverlay;
        [SerializeField] private VNSpeakerMap speakerMap;

        [Tooltip("Cast table of the named characters: faces, voices and labels. Optional - without it every " +
                 "reader falls back to the naming rules. Rezonance/Build Character Roster writes one from the " +
                 "speaker map and the voice score.")]
        [SerializeField] private VNCharacterRoster characterRoster;
        [Tooltip("Cyrillic-capable TMP font produced by Rezonance/Tools/Generate TMP Font Assets.")]
        [SerializeField] private TMP_FontAsset fontRegular;

        [Header("Startup")]
        [Tooltip("Show the title screen instead of jumping straight into the act.")]
        [SerializeField] private bool openMainMenuFirst = true;
        [Tooltip("Debug: scene id to start from when not opening the menu (empty = first scene).")]
        [SerializeField] private string debugStartSceneId = string.Empty;
        [Tooltip("Debug: node id to jump to after the act starts (empty = first node).")]
        [SerializeField] private string debugStartNodeId = string.Empty;

        [Header("Diagnostics")]
        [Tooltip("Print the boot report (content counters, missing tables) into the log.")]
        [SerializeField] private bool verboseBootLog = true;

        public VNContent Content { get; private set; }
        public VNDataRegistry Registry => Content != null ? Content.Registry : null;
        public SettingsStore Settings { get; private set; }
        public LocalizationService Localizer { get; private set; }
        public SaveService Saves { get; private set; }
        public VNInput Input { get; private set; }
        public VNRuntime Runtime { get; private set; }
        public PresentationRoot Presentation { get; private set; }
        public UiRouter Router { get; private set; }
        public DialogueScreen Dialogue { get; private set; }
        public ChoiceScreen Choices { get; private set; }
        public MainMenuScreen MainMenu { get; private set; }
        public PauseMenuScreen PauseMenu { get; private set; }
        public SaveLoadScreen SaveLoad { get; private set; }
        public SettingsScreen SettingsUi { get; private set; }
        public BacklogScreen BacklogUi { get; private set; }
        public GlossaryScreen GlossaryUi { get; private set; }
        public HelpScreen HelpUi { get; private set; }

        /// <summary>True while the player is inside the act (the title screen is closed).</summary>
        public bool IsInGame { get; private set; }

        /// <summary>Boot notes: every fallback that happened, one string for the log and the debug overlay.</summary>
        public string BootReport { get; private set; }

        private bool built;
        private bool sessionEnded;
        private VNRuntimeDependencies runtimeDeps;

        // ------------------------------------------------------------------ lifecycle

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            TryCatch("build", Build);
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            Unwire();
        }

        private void OnApplicationQuit()
        {
            if (Settings != null) Settings.Save();
        }

        // ------------------------------------------------------------------ build

        private void Build()
        {
            if (built) return;
            built = true;

            name = RootName;
            DontDestroyOnLoad(gameObject);

            ApplyFont();

            Settings = new SettingsStore(false);
            Settings.Load();
            Settings = SanitizeStore(Settings);

            Localizer = new LocalizationService(Settings.Current.language);
            Localizer.DevShowKeysProvider = () => Settings != null && Settings.Current.devShowKeys;
            UIBuilder.Localizer = Localizer;

            Content = VNContent.Load(actId, stageOverlay, speakerMap, characterRoster);

            // The constructor already bound the registry and the localizer; calling the parameterless
            // Initialize() here would wipe both and every save slot would fall back to raw ids.
            Saves = new SaveService(Content.Registry, Localizer);

            Input = new VNInput();

            UIBuilder.EnsureCanvas();
            Router = UiRouter.Instance;
            if (Router != null) Router.BindInput(Input);

            Presentation = PresentationRoot.Create(Content.Overlay, Content.SpeakerMap, Settings);
            if (Presentation != null)
            {
                Presentation.RebindLayers();
                Presentation.AttachLocalizer(Localizer.Get);
            }

            // The UI module is not allowed to know the audio director, so interface sounds leave it through one
            // delegate bound here: every click, hover, toggle and toast lands on the Sfx bus.
            UiSounds.Bind(cue =>
            {
                var audio = Presentation != null ? Presentation.Audio : null;
                if (audio != null) audio.Play(VNAudioBus.Sfx, cue, 0f, false);
            });

            BuildRuntime();
            BuildScreens();
            WireCommands();
            ApplySettings(Settings.Current);
            Settings.Changed += OnSettingsChanged;
            Localizer.LanguageChanged += OnLanguageChanged;

            BootReport = BuildReport();
            if (verboseBootLog) VNLog.Info(Area, "boot report:\n" + BootReport);

            if (openMainMenuFirst) ShowMenu();
            else StartNewGame();
        }

        private void BuildRuntime()
        {
            var deps = VNRuntimeDependencies.CreateEmpty();
            runtimeDeps = deps;
            deps.Registry = Content.Registry;
            deps.Localizer = Localizer;
            deps.Overlay = Content.Overlay;
            deps.Settings = Settings;
            deps.Save = Saves;
            deps.Input = Input;
            if (Presentation != null)
            {
                deps.Backdrop = Presentation.Backdrop;
                deps.Portraits = Presentation.Portraits;
                deps.Emotions = Presentation.Emotions;
                deps.Audio = Presentation.Audio;
                deps.ScreenText = Presentation.ScreenText;
                deps.MiniGames = Presentation.MiniGames;
                // Per-character speech blips: the engine hands the typewriter's letter hook to the player that
                // owns the voice bus, so a speaker is heard while its line is being written.
                deps.Voices = Presentation.Voices;
            }
            deps.LogArea = "Engine";

            // The view is mounted after the runtime exists; the engine reads deps.View lazily.
            Runtime = new VNRuntime(deps);
            Runtime.Finished += OnActFinished;
            Runtime.SceneChanged += OnSceneChanged;
        }

        private void BuildScreens()
        {
            Dialogue = DialogueScreen.Mount();
            Choices = ChoiceScreen.Mount();
            if (Dialogue != null)
            {
                Dialogue.Choices = Choices;
                Dialogue.Runtime = Runtime;
                Dialogue.Localizer = Localizer;
                // The face in the corner of the name plate is art, and art is the presentation module's job, so
                // the screen asks through one delegate - the same seam the interface sounds leave through.
                Dialogue.SpeakerFaceProvider = (label, emotion) =>
                    Presentation != null ? Presentation.SpeakerFace(label, emotion) : null;
                Dialogue.SetVisible(false);
                if (runtimeDeps != null) runtimeDeps.View = Dialogue;
                // The typewriter animates the visible character window of this label. Without the binding the
                // engine still paces the line internally, but nothing is revealed gradually: the full sentence
                // appears at once and the first click only finishes a reveal nobody can see.
                Runtime.TargetText = Dialogue.TypingTarget;
            }
            if (Choices != null) Choices.SetChooser(index => TryCatch("choose", () => Runtime.Choose(index)));
            // The two screens share one vertical space and neither knows the other's size, so the list asks the
            // reading box for its spare height through this seam. Eight answers used to grow straight through the
            // HUD and off the top of the screen because the only room the box left was 426 px.
            if (Choices != null) Choices.ModalHook = on => { if (Dialogue != null) Dialogue.SetChoiceMode(on); };

            MainMenu = MainMenuScreen.Mount();
            if (MainMenu != null)
            {
                MainMenu.Saves = Saves;
                MainMenu.Settings = Settings;
                MainMenu.Localizer = Localizer;
                MainMenu.OnNewGame = StartNewGame;
                MainMenu.OnContinue = state => ContinueFrom(state);
                MainMenu.OnLoadRequested = () => OpenScreen(SaveLoadScreen.Id, SaveLoadMode.Load);
                MainMenu.OnSettingsRequested = () => OpenScreen(SettingsScreen.Id);
                MainMenu.OnHelpRequested = () => OpenScreen(HelpScreen.Id);
                MainMenu.OnQuit = QuitGame;
            }

            PauseMenu = PauseMenuScreen.Mount();
            if (PauseMenu != null)
            {
                PauseMenu.Localizer = Localizer;
                PauseMenu.Input = Input;
                // The screen closes itself before calling this, so the guard is what keeps a second Pop from
                // removing whatever still sits under the pause menu (the settings panel, for one).
                PauseMenu.OnResume = () => { if (Router != null && Router.IsOpen(PauseMenuScreen.Id)) Router.Pop(); };
                PauseMenu.OnHelp = () => OpenScreen(HelpScreen.Id);
                PauseMenu.OnToggleUi = () =>
                {
                    ToggleHiddenUi();
                    // The menu stays open, so the row has to re-read the state it just changed - otherwise it
                    // keeps offering the action the player already took.
                    if (PauseMenu != null) PauseMenu.RefreshUiState();
                };
                PauseMenu.UiHiddenProvider = () => Dialogue != null && Dialogue.UiHidden;
                PauseMenu.PlaytimeProvider = PlaytimeText;
                PauseMenu.OnQuitToMenu = ShowMenu;
                PauseMenu.OnQuitGame = QuitGame;
            }

            SaveLoad = SaveLoadScreen.Mount();
            if (SaveLoad != null)
            {
                SaveLoad.Saves = Saves;
                SaveLoad.Localizer = Localizer;
                SaveLoad.Runtime = Runtime;
                SaveLoad.OnStateChangedLoaded = state => TryCatch("load.apply", () => ContinueFrom(state));
                SaveLoad.OnDeleteSlot = slot => TryCatch("delete", () =>
                {
                    if (Saves.Delete(slot)) ToastService.Notify("ui.toast.deleted");
                    else ToastService.Notify("ui.toast.load_failed");
                });
            }

            SettingsUi = SettingsScreen.Mount();
            if (SettingsUi != null)
            {
                SettingsUi.Store = Settings;
                SettingsUi.Localizer = Localizer;
            }

            BacklogUi = BacklogScreen.Mount();
            if (BacklogUi != null)
            {
                BacklogUi.Localizer = Localizer;
                BacklogUi.Runtime = Runtime;
                // Clicking a remembered line takes the player back to it - the standard VN backlog gesture.
                BacklogUi.OnEntryClicked = entry => JumpFromBacklog(entry);
            }

            GlossaryUi = GlossaryScreen.Mount();
            if (GlossaryUi != null)
            {
                GlossaryUi.Localizer = Localizer;
                GlossaryUi.Registry = Content.Registry;
                // A row that looks pressable has to answer. Copying the definition is the gesture a reader
                // actually wants: the term goes into a note or a message without retyping it off the screen.
                GlossaryUi.OnTermClicked = CopyGlossaryTerm;
            }

            HelpUi = HelpScreen.Mount();
            if (HelpUi != null) HelpUi.Localizer = Localizer;

            if (Router != null)
            {
                Router.Register(MainMenu);
                Router.Register(PauseMenu);
                Router.Register(SaveLoad);
                Router.Register(SettingsUi);
                Router.Register(BacklogUi);
                Router.Register(GlossaryUi);
                Router.Register(HelpUi);
            }
        }

        private void WireCommands()
        {
            if (Input != null) Input.Command += OnGlobalCommand;
            if (Dialogue != null)
            {
                Dialogue.CommandSink = OnHudCommand;
                Dialogue.SaveRequested = () => OpenScreen(SaveLoadScreen.Id, SaveLoadMode.Save);
                Dialogue.LoadRequested = () => OpenScreen(SaveLoadScreen.Id, SaveLoadMode.Load);
            }
            // Both directions matter: a session clock that keeps running behind the backlog tells the player
            // they spent an hour on the story when they spent it reading a menu.
            if (Router != null)
            {
                Router.ScreenOpened += OnScreenOpened;
                Router.ScreenClosed += OnScreenClosed;
            }
        }

        private void Unwire()
        {
            if (Input != null) { Input.Command -= OnGlobalCommand; Input.Dispose(); Input = null; }
            if (Router != null)
            {
                Router.ScreenOpened -= OnScreenOpened;
                Router.ScreenClosed -= OnScreenClosed;
            }
            if (Settings != null) Settings.Changed -= OnSettingsChanged;
            if (Localizer != null) Localizer.LanguageChanged -= OnLanguageChanged;
            if (Runtime != null)
            {
                Runtime.Finished -= OnActFinished;
                Runtime.SceneChanged -= OnSceneChanged;
                Runtime.Dispose();
                Runtime = null;
            }
            UIBuilder.Localizer = null;
        }

        // ------------------------------------------------------------------ session transitions

        /// <summary>Starts the act from the beginning (or from the debug scene id when set).</summary>
        public void StartNewGame()
        {
            if (!built || Runtime == null) return;
            CloseScreens();
            IsInGame = true;
            sessionEnded = false;
            if (MainMenu != null) MainMenu.Hide();
            if (Dialogue != null) Dialogue.SetVisible(true);
            if (Input != null) Input.Enable();

            var sceneId = string.IsNullOrEmpty(debugStartSceneId) ? null : debugStartSceneId;
            TryCatch("start-act", () => Runtime.StartAct(sceneId));

            if (!string.IsNullOrEmpty(debugStartNodeId))
                TryCatch("start-node", () => { Runtime.JumpToNode(debugStartNodeId); });
        }

        /// <summary>Restores a saved session and shows the dialogue.</summary>
        public void ContinueFrom(VNGameState state)
        {
            if (!built || Runtime == null || state == null)
            {
                ToastService.Notify("ui.toast.load_failed");
                return;
            }
            var ok = false;
            TryCatch("restore", () => { ok = Runtime.RestoreState(state); });
            if (!ok)
            {
                ToastService.Notify("ui.toast.load_failed");
                VNLog.Warn(Area, "RestoreState refused the save (format " + state.formatVersion + ", act " + state.actId + ")");
                return;
            }
            CloseScreens();
            IsInGame = true;
            sessionEnded = false;
            if (MainMenu != null) MainMenu.Hide();
            if (Dialogue != null) Dialogue.SetVisible(true);
            if (Input != null) Input.Enable();
            ToastService.Notify("ui.toast.loaded");
        }

        /// <summary>Continue button: newest existing slot, whatever it is.</summary>
        public void ContinueGame()
        {
            var latest = FindLatestSave();
            if (latest == null)
            {
                StartNewGame();
                return;
            }
            VNGameState state;
            if (!Saves.TryLoad(latest.slotId, out state))
            {
                ToastService.Notify("ui.toast.load_failed");
                return;
            }
            ContinueFrom(state);
        }

        /// <summary>Pauses the session into the in-game menu.</summary>
        public void OpenPauseMenu()
        {
            if (!IsInGame || Router == null) return;
            Router.Open(PauseMenuScreen.Id);
        }

        /// <summary>Leaves the act, rotates the autosave history and shows the title screen.</summary>
        public void ShowMenu()
        {
            if (!built) return;
            CloseScreens();
            // The title screen does not count as a modal, so the machine has to be stopped here by hand: an Auto
            // countdown that was still running when the player left would keep walking the act behind the menu.
            if (Runtime != null) TryCatch("runtime-halt", () => Runtime.Halt());
            if (IsInGame && Saves != null) TryCatch("rotate-autosave", () => Saves.RotateAutosaveHistory());
            IsInGame = false;
            if (Dialogue != null) Dialogue.SetVisible(false);
            if (Choices != null) Choices.Hide();
            if (Presentation != null)
            {
                TryCatch("audio-stop", () => Presentation.Audio.StopAll(0.4f));
                TryCatch("presentation-reset", () => Presentation.ResetAll());
            }
            if (Input != null) Input.Disable();
            if (MainMenu != null) MainMenu.Show();
        }

        /// <summary>Quits the player (editor-safe: stops play mode instead of killing the editor).</summary>
        public void QuitGame()
        {
            if (Settings != null) Settings.Save();
            Application.Quit();
        }

        /// <summary>Jumps the runtime to one node id - used by tests, the debug overlay and QA cheats.</summary>
        public bool JumpTo(string nodeId)
        {
            if (Runtime == null || string.IsNullOrEmpty(nodeId)) return false;
            var ok = false;
            TryCatch("jump", () => { ok = Runtime.JumpToNode(nodeId); });
            if (ok && !IsInGame)
            {
                IsInGame = true;
                if (MainMenu != null) MainMenu.Hide();
                if (Dialogue != null) Dialogue.SetVisible(true);
                if (Input != null) Input.Enable();
            }
            return ok;
        }

        // ------------------------------------------------------------------ commands

        /// <summary>Keyboard/gamepad path: the engine already owns Advance, modes and quick slots.</summary>
        private void OnGlobalCommand(VNCommand command)
        {
            switch (command)
            {
                case VNCommand.OpenMenu:
                    if (IsInGame) OpenPauseMenu();
                    break;
                case VNCommand.CloseMenu:
                    CloseTopScreen();
                    break;
                case VNCommand.OpenBacklog:
                    ToggleScreen(BacklogScreen.Id);
                    break;
                case VNCommand.OpenGlossary:
                    ToggleScreen(GlossaryScreen.Id);
                    break;
                case VNCommand.OpenSettings:
                    ToggleScreen(SettingsScreen.Id);
                    break;
                case VNCommand.OpenHelp:
                    // Only in a session: on the title screen the keyboard is switched off, and the menu carries
                    // its own reference button.
                    if (IsInGame) ToggleScreen(HelpScreen.Id);
                    break;
                case VNCommand.HideUi:
                    ToggleHiddenUi();
                    break;
                default:
                    break;
            }
        }

        /// <summary>HUD buttons do not pass through IVNInput, so the engine-side commands are applied here.</summary>
        private void OnHudCommand(VNCommand command)
        {
            switch (command)
            {
                case VNCommand.Advance:
                    if (Runtime == null) return;
                    if (Runtime.IsTyping) Runtime.CompleteTyping();
                    else Runtime.Advance();
                    break;
                case VNCommand.ToggleAuto:
                    ToggleMode(VNRunMode.Auto);
                    break;
                case VNCommand.ToggleSkip:
                    ToggleMode(VNRunMode.SkipUnseen);
                    break;
                case VNCommand.ToggleFast:
                    ToggleMode(VNRunMode.Fast);
                    break;
                case VNCommand.SkipToChoice:
                    // Keyboard reaches the same method through VNRuntime.OnInputCommand; a chip click has to be
                    // steered here because HUD buttons never pass through IVNInput.
                    if (Runtime != null) Runtime.SkipToNextChoice();
                    break;
                default:
                    OnGlobalCommand(command);
                    break;
            }
        }

        private void ToggleMode(VNRunMode target)
        {
            if (Runtime == null) return;
            Runtime.SetMode(Runtime.Mode == target ? VNRunMode.Manual : target);
        }

        private void ToggleHiddenUi()
        {
            if (Dialogue == null) return;
            Dialogue.SetUiHidden(!Dialogue.UiHidden);
            ToastService.Notify(Dialogue.UiHidden ? "ui.toast.ui_hidden" : "ui.toast.ui_shown");
        }

        private void CloseTopScreen()
        {
            if (Router == null) return;
            if (!Router.HandleEscape() && IsInGame) OpenPauseMenu();
        }

        private void OpenScreen(string screenId, object payload = null)
        {
            if (Router == null || string.IsNullOrEmpty(screenId)) return;
            Router.Open(screenId, payload);
        }

        /// <summary>
        /// Opens a reference screen, or closes it when it is already the one on top. A key that only ever opens
        /// leaves the player pressing it again and again with nothing happening; making it a toggle means the
        /// same press that shows the panel is the one that dismisses it.
        /// </summary>
        private void ToggleScreen(string screenId)
        {
            if (Router != null && Router.IsOpen(screenId)) CloseTopScreen();
            else OpenScreen(screenId);
        }

        private void CloseScreens()
        {
            if (Router != null) Router.CloseAll();
        }

        // ------------------------------------------------------------------ settings & language

        private void OnSettingsChanged(VNSettings settings)
        {
            TryCatch("apply-settings", () => ApplySettings(settings));
            Settings.Save();
        }

        private void OnLanguageChanged(VNLanguage language)
        {
            TryCatch("language", () =>
            {
                UIBuilder.Relocalize();
                UIBuilder.ReloadFont();
                // First the engine, so the line on screen and the backlog are re-resolved before the screens
                // repaint themselves; the order is what keeps the body text and the chrome in one language.
                if (Runtime != null) Runtime.Relocalize();
                if (MainMenu != null) MainMenu.ApplyLanguage(language);
                if (Dialogue != null) Dialogue.RefreshLocalized();
                if (SettingsUi != null) SettingsUi.Refresh();
                if (BacklogUi != null) BacklogUi.Refresh();
                if (GlossaryUi != null) GlossaryUi.Refresh();
                if (SaveLoad != null) SaveLoad.Refresh();
            });
        }

        private void ApplySettings(VNSettings settings)
        {
            if (settings == null) return;
            Screen.fullScreen = settings.fullscreen;
            if (Localizer != null && Localizer.Language != settings.language) Localizer.SetLanguage(settings.language);
            if (Dialogue != null)
            {
                Dialogue.ShowKeyHints = settings.showKeyHints;
                Dialogue.TextFontSize = UiStyle.DialogueFontSize * settings.textScale;
            }
            // Which bank the voice bus asks for. A cue is computed per note, so a line that is already on screen
            // changes colour on its next blip instead of after a restart - and the baked-clip cache has to go
            // with the switch, because a note the old bank never had would otherwise stay remembered as missing.
            VNVoiceScore.RealTimbre = settings.voiceTimbre == 1;
            if (Presentation != null && Presentation.Voices != null) Presentation.Voices.ForgetNotes();
        }

        private void ApplyFont()
        {
            if (fontRegular == null) return;
            try
            {
                TMP_Settings.defaultFontAsset = fontRegular;
                VNLog.Info(Area, "default TMP font set to " + fontRegular.name);
            }
            catch (Exception e)
            {
                VNLog.Warn(Area, "could not set the default TMP font: " + e.Message);
            }
        }

        private static SettingsStore SanitizeStore(SettingsStore store)
        {
            // SettingsStore.Load already sanitizes; the hook exists so a future migration has one place.
            return store;
        }

        // ------------------------------------------------------------------ runtime events

        private void OnSceneChanged(VNSceneDef scene)
        {
            if (scene == null) return;
            VNLog.Info(Area, "scene: " + scene.id + " (" + (scene.title ?? string.Empty) + ")");
        }

        private void OnActFinished()
        {
            if (sessionEnded) return;
            sessionEnded = true;
            VNLog.Info(Area, "act finished");
            if (Saves != null) TryCatch("final-autosave-rotate", () => Saves.RotateAutosaveHistory());
            ToastService.Notify("ui.game.end_of_act", 4f);
        }

        private void OnScreenOpened(IVNScreen screen)
        {
            if (screen == null) return;
            VNLog.Info(Area, "screen open: " + screen.ScreenId);
            FreezeClockBehindModals();
        }

        private void OnScreenClosed(IVNScreen screen)
        {
            if (screen == null) return;
            VNLog.Info(Area, "screen close: " + screen.ScreenId);
            FreezeClockBehindModals();
        }

        /// <summary>
        /// Stops the playtime counter while a modal covers the stage and starts it again once the stack is
        /// empty. The mask keeps the menu path (which pauses through the engine) and this one out of each other's way.
        /// </summary>
        private void FreezeClockBehindModals()
        {
            if (Runtime == null) return;
            var modal = Router != null && Router.IsModalOpen;
            Runtime.Clock.SetPaused(VNRuntimeClock.PauseSource.Modal, modal);
        }

        // ------------------------------------------------------------------ helpers

        /// <summary>
        /// Backlog click: jump the machine back to a remembered line. The screen closes because the player
        /// asked to read the story again, not to keep browsing history.
        /// </summary>
        /// <summary>
        /// Puts one glossary entry on the clipboard as "term - definition". Same reason as the backlog copy
        /// button: quoting a term should not mean retyping it off a screen.
        /// </summary>
        private void CopyGlossaryTerm(VNGlossaryEntry entry)
        {
            if (entry == null) return;
            var text = (entry.term ?? string.Empty).Trim();
            var definition = (entry.definition ?? string.Empty).Trim();
            if (definition.Length > 0) text = text.Length == 0 ? definition : text + " — " + definition;
            if (string.IsNullOrEmpty(text)) return;
            GUIUtility.systemCopyBuffer = text;
            ToastService.Notify("ui.toast.copied");
        }

        private void JumpFromBacklog(VNBacklogEntry entry)
        {
            if (entry == null || Runtime == null || string.IsNullOrEmpty(entry.nodeId)) return;
            var ok = false;
            TryCatch("backlog-jump", () => { ok = Runtime.JumpToNode(entry.nodeId); });
            if (!ok)
            {
                ToastService.Notify("ui.toast.jump_failed");
                return;
            }
            CloseScreens();
        }

        /// <summary>Session clock for the pause menu, in the same h:mm:ss shape the save cards use.</summary>
        private string PlaytimeText()
        {
            if (Runtime == null) return string.Empty;
            return SaveLoadScreen.FormatPlaytime(Runtime.Clock.PlaytimeSeconds);
        }

        private SaveSlotInfo FindLatestSave()        {
            if (Saves == null) return null;
            var slots = Saves.ListSlots(true);
            SaveSlotInfo best = null;
            for (var i = 0; i < slots.Count; i++)
            {
                var s = slots[i];
                if (s == null || !s.exists || s.corrupted) continue;
                if (best == null || s.savedAtUtcTicks > best.savedAtUtcTicks) best = s;
            }
            return best;
        }

        private string BuildReport()
        {
            var lines = new List<string>(8);
            lines.Add("act '" + (Content != null ? Content.ActId : actId) + "': " +
                      (Content != null ? Content.Summary() : "no content"));
            lines.Add("l10n: " + (Localizer != null ? Localizer.CoverageSummary : "no localizer"));
            lines.Add("saves: " + FolderSummary(SaveService.FolderPath));
            lines.Add("settings: " + FolderSummary(SettingsStore.FilePath));
            lines.Add("canvas: " + (UIBuilder.Canvas != null ? "VNCanvas ready" : "MISSING"));
            lines.Add("presentation: " + (Presentation != null && Presentation.IsBound ? "bound" : "NOT BOUND"));
            lines.Add("cast: " + (Content != null && Content.Roster != null
                                  ? Content.Roster.Count + " characters in the roster"
                                  : "no roster asset - faces and voices come from the naming rules"));
            if (Content != null && !string.IsNullOrEmpty(Content.Notes)) lines.Add("fallbacks: " + Content.Notes);
            return string.Join("\n", lines);
        }

        private static string FolderSummary(string path)
        {
            try
            {
                if (System.IO.Directory.Exists(path)) return System.IO.Directory.GetFiles(path).Length + " files in " + path;
                if (System.IO.File.Exists(path)) return "file exists";
                return "empty (" + path + ")";
            }
            catch (Exception e)
            {
                return "unreadable: " + e.Message;
            }
        }

        private static void TryCatch(string what, Action action)
        {
            if (action == null) return;
            try
            {
                action();
            }
            catch (Exception e)
            {
                VNLog.Error(Area, what + " failed: " + e.Message + "\n" + e.StackTrace);
            }
        }
    }
}
