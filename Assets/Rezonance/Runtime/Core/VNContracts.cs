// REZONANCE VN ENGINE - public contracts between engine, presentation, UI and services.
// Modules talk to each other ONLY through these types. Owner: contract layer.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Rezonance.VN.Core
{
    /// <summary>Static log helper. Every module logs through it so dev builds can filter by area.</summary>
    public static class VNLog
    {
        /// <summary>Set true in development builds to get verbose traces.</summary>
        public static bool Dev = true;

        /// <summary>
        /// Test seam: receives (area, message) for every line that is written, whatever the Unity console does
        /// with it. Null by default and never touched by the engine itself - the self-tests of the act format
        /// read the resolution log through it, because "each layer verifiable in log" has to be verifiable
        /// outside a running player too.
        /// </summary>
        public static Action<string, string> Observer;

        /// <summary>Verbose trace; dropped unless <see cref="Dev"/> is on.</summary>
        public static void Info(string area, string message)
        {
            Observe("info", area, message);
            if (Dev) Debug.Log("[VN:" + area + "] " + message);
        }

        public static void Warn(string area, string message)
        {
            Observe("warn", area, message);
            Debug.LogWarning("[VN:" + area + "] " + message);
        }

        public static void Error(string area, string message)
        {
            Observe("error", area, message);
            Debug.LogError("[VN:" + area + "] " + message);
        }

        private static void Observe(string level, string area, string message)
        {
            var sink = Observer;
            if (sink == null) return;
            try { sink(area, level + " " + message); }
            catch (Exception)
            {
                // A logging hook must never break the game it is watching.
            }
        }
    }

    /// <summary>Everything a scene node asks the presentation layer to do.</summary>
    public sealed class VNStageCues
    {
        public string backdropKey;
        public VNFadeKind fade = VNFadeKind.CrossFade;
        public float fadeSeconds = 0.6f;
        public PortraitRef[] portraits = Array.Empty<PortraitRef>();
        public bool hideAllPortraits;
        public AudioCue[] audio = Array.Empty<AudioCue>();
        public string screenText;
        /// <summary>Extra hold after typing finishes; 0 = use settings default.</summary>
        public float holdSeconds;
        /// <summary>Per-node typing speed override in characters per second; 0 = use settings.</summary>
        public float typingSpeed;
        public string miniGameId;

        public static readonly VNStageCues Empty = new VNStageCues();
    }

    /// <summary>Hand-authored staging layer keyed by node/branch/scene id. Overlay beats inline hints.</summary>
    public interface IStageOverlay
    {
        /// <summary>Returns cues bound to the node, or <see cref="VNStageCues.Empty"/>. Must never return null.</summary>
        VNStageCues ForNode(VNNode node);
        /// <summary>True when some cue exists for the node - used by the importer to report coverage.</summary>
        bool HasCues(VNNode node);
    }

    /// <summary>Pre-resolved payload for one frame of dialogue: what the UI must paint.</summary>
    public sealed class VNRenderContext
    {
        public VNNode node;
        /// <summary>Text already localized through ILocalizer.</summary>
        public string text;
        /// <summary>Speaker display name already localized; null when the node has no name plate.</summary>
        public string speakerName;
        public VNSpeakerRole role;
        public string delivery;
        /// <summary>
        /// Emotion the speaker of this line is playing, the same one the voice score hears. Computed by the
        /// runtime because deciding it needs the staging cues and the delivery brief; the view uses it to pick
        /// the face in the name plate, so the picture and the note of a line never disagree.
        /// Null when the node has no speaker.
        /// </summary>
        public string speakerEmotion;
        public bool choicePending;
        public VNRunMode mode;
        public VNStageCues cues;
    }

    /// <summary>Backlog line stored for the history screen.</summary>
    public sealed class VNBacklogEntry
    {
        public string nodeId;
        public string speakerName;
        public string text;
        public VNNodeKind kind;
    }

    /// <summary>What the runtime asks the view (UI) to do. Implemented by the UI module.</summary>
    public interface IVNRuntimeView
    {
        void Render(VNRenderContext context);
        /// <summary>
        /// Replaces the body text of the line already on screen without touching typing or advance state.
        /// A language switch mid-line uses it, so the text being read follows the interface.
        /// </summary>
        void UpdateLineText(string text);
        void ShowChoices(VNNode menuNode, IReadOnlyList<string> localizedLabels, IReadOnlyList<bool> enabledFlags);
        void HideChoices();
        void SetRunMode(VNRunMode mode);
        /// <summary>Called when typing animation completes (or is skipped) - runtime may use it for auto timing.</summary>
        void NotifyTypingFinished();
        void NotifyBusy(bool busy);
        /// <summary>
        /// Short, non-blocking message for the player (quicksave result, jump failure). The key is a
        /// canonical ui.* localization key; the view resolves it and drops it when nothing can show toasts.
        /// </summary>
        void Notify(string localizationKey);
    }

    /// <summary>The dialogue machine. UI and bootstrap drive it; it drives view and directors.</summary>
    public interface IVNRuntime
    {
        VNRunMode Mode { get; }
        VNNode CurrentNode { get; }
        VNBranchDef CurrentBranch { get; }
        VNSceneDef CurrentScene { get; }
        bool ChoicePending { get; }
        bool IsTyping { get; }
        bool AtEndOfAct { get; }
        IReadOnlyList<VNBacklogEntry> Backlog { get; }

        event Action<VNRenderContext> NodeChanged;
        event Action<VNNode> MenuOpened;
        event Action MenuClosed;
        event Action<VNBranchDef> BranchChanged;
        event Action<VNSceneDef> SceneChanged;
        event Action Finished;

        void StartAct(string sceneId = null);
        bool StartBranch(string branchId, string resumeBranchId = null);
        bool JumpToNode(string nodeId);
        /// <summary>Advance one node. Ignored while a choice is pending or text is still typing (unless skip requested).</summary>
        void Advance();
        /// <summary>
        /// Leaves the session: nothing keeps counting down and the pace goes back to Manual. The title screen is
        /// not a modal, so without this an Auto or Skip timer that was already running can walk the story
        /// behind the menu until the next StartAct.
        /// </summary>
        void Halt();
        void Choose(int optionIndex);
        void SetMode(VNRunMode mode);
        /// <summary>Finish typing instantly (input: tap / space during animation).</summary>
        void CompleteTyping();
        /// <summary>
        /// Hold-to-skip: true enters the skip mode remembering what the player was doing, false leaves it
        /// again. A release is never dropped, so no session can stay stuck in skip.
        /// </summary>
        void SetSkipHeld(bool held);
        /// <summary>Fast-forward until the next menu or title card, whatever the player has already read.</summary>
        void SkipToNextChoice();
        VNGameState CaptureState();
        bool RestoreState(VNGameState state);
    }

    /// <summary>Background image layer with crossfade. Implemented by presentation.</summary>
    public interface IBackdropDirector
    {
        string CurrentKey { get; }
        void Show(string backdropKey, VNFadeKind fade, float seconds);
        void Hide(float seconds);
    }

    /// <summary>Character portrait layer. Unknown characters resolve through the speaker map before this is called.</summary>
    public interface IPortraitDirector
    {
        void Show(PortraitRef portrait, float seconds);
        void Hide(PortraitSlot slot, float seconds);
        void HideAll(float seconds);
        /// <summary>Dims everyone who is not speaking. Value 1 = no dimming.</summary>
        void SetFocus(PortraitSlot speaking, float dimTo);
    }

    /// <summary>
    /// Turns "who speaks and how" into the portrait variant to show. The delivery brief of a line
    /// ("шёпотом", "сквозь зубы") is the mood; the implementation also downgrades to drawn art, so an
    /// emotion the artist has not produced yet never paints a placeholder plate over the speaking slot.
    /// </summary>
    public interface IVNEmotionResolver
    {
        PortraitRef? ResolvePortrait(string speakerLabel, string delivery, string overlayEmotion = null,
                                     PortraitSlot? forcedSlot = null);

        /// <summary>
        /// Emotion id of a line without any portrait arithmetic: which mode the voice score plays it in.
        /// Never null; a line nobody styled is "neutral".
        /// </summary>
        string EmotionFor(string speakerLabel, string delivery, string overlayEmotion = null);
    }

    /// <summary>Four-channel audio with fades. Silent placeholder clips until real assets arrive.</summary>
    public interface IAudioDirector
    {
        void Play(VNAudioBus bus, string cueId, float fadeSeconds, bool loop);
        void Stop(VNAudioBus bus, float fadeSeconds);
        void SetBusVolume(VNAudioBus bus, float volume01);
        float GetBusVolume(VNAudioBus bus);
    }

    /// <summary>
    /// Plucked-string speech: one note per few revealed characters, the note owned by the speaker and the mode
    /// owned by the emotion, so a line sounds like somebody is talking without the project carrying a voiced
    /// script. Only the tempo is implied - the engine keeps revealing the text, and a line the player never
    /// animates (fast, skip, instant) never sounds at all.
    /// </summary>
    public interface IVoiceBlips
    {
        /// <summary>
        /// Starts one line; null or unknown speakers stay silent for the whole reveal. The emotion id picks the
        /// mode the line is played in; null means the score's neutral mode.
        /// </summary>
        void Begin(string speakerLabel, VNSpeakerRole role, string text, string emotion = null);
        /// <summary>Called for every character the typewriter reveals; the player decides whether this one sounds.</summary>
        void OnCharacter(int revealedIndex);
        /// <summary>The line is over: finished, cancelled, jumped or muted. Must be safe to call twice.</summary>
        void End();
    }

    /// <summary>Diegetic on-screen text (the backtick lines in the script).</summary>
    public interface IScreenTextPresenter
    {
        void Show(string text, float seconds);

        /// <summary>
        /// Shows the plate with no timer of its own: it stays until Hide or the next Show. Used when the plate is
        /// the line itself, so nothing can erase the only text on screen while the player is still reading it.
        /// </summary>
        void ShowPersistent(string text);

        void Hide();
    }

    /// <summary>
    /// Line sound effects of the act file format 2 (Docs/ACT_FORMAT_V2.md sections 5 and 10). Optional: the
    /// engine skips the whole feature when nothing is bound. Everything speaks in audioCues keys - a path never
    /// reaches this interface, and a key with no clip on disk is silence plus one log line, not an exception.
    /// </summary>
    public interface IVNLineSfx
    {
        /// <summary>Plays one authored line cue. volume multiplies the cue's own defaultVolume; 0 stays silent.</summary>
        void Play(string cueKey, float volume);

        /// <summary>Stops a cue the same node started (the ambience beds a line turns off).</summary>
        void Stop(string cueKey);

        /// <summary>True when the key is in the act's audioCues table, whatever the disk holds.</summary>
        bool HasCue(string cueKey);

        /// <summary>Cue keys asked for and not found on disk, first-seen order - the sound budget slice of section 12.</summary>
        IReadOnlyList<string> MissingCues { get; }
    }

    /// <summary>
    /// Scene effects named by the act's effects table (format 2, section 8). The director applies what the
    /// project can really draw and reports the rest; it never throws and never warns twice for one id.
    /// </summary>
    public interface IVNFxDirector
    {
        /// <summary>Turns the named effect ids on. Unknown ids are recorded and ignored.</summary>
        void Apply(IReadOnlyList<string> effectIds);

        /// <summary>Clears every effect the director put up.</summary>
        void Clear();

        /// <summary>True when this effects[].kind actually draws something on this build.</summary>
        bool Supports(string kind);

        /// <summary>Effect ids seen and not implemented as a real layer, first-seen order (budget slice).</summary>
        IReadOnlyList<string> StubbedEffects { get; }
    }

    /// <summary>
    /// The reveal state of format 2 needs one answer the portrait layer cannot give through IPortraitDirector:
    /// a silhouette. It is a procedural mask - the slot holds a flat dark shape, no new art (section 6, rule 3) -
    /// so it lives behind its own optional interface and the director that has no idea of it is simply not asked.
    /// </summary>
    public interface IVNFaceDirector
    {
        void ShowSilhouette(PortraitRef portrait, float seconds);

        /// <summary>
        /// Shows one art key named by the file (face.portrait or an explicit reveal.before.face). The director
        /// draws it as it would any portrait; a key with no art on disk yields the usual placeholder, not a guess.
        /// </summary>
        void ShowKey(string assetKey, PortraitSlot slot, float seconds);
    }

    /// <summary>Host for the "[Mini-igra]" markers. Prototype ships a stub; real games register later.</summary>
    public interface IVNMiniGameHost

    {
        bool Has(string miniGameId);
        void Launch(string miniGameId, Action<bool> onComplete);

        /// <summary>
        /// Closes a panel the player no longer owns - a load, a jump or the end of the act happened underneath it.
        /// Reports failure to the callback it was launched with, so the engine never waits on a vanished screen.
        /// </summary>
        void Cancel();
    }

    /// <summary>Key based text tables. Keys equal node ids for script text and "ui.*" for interface.</summary>
    public interface ILocalizer
    {
        VNLanguage Language { get; }
        string Get(string key);
        bool TryGet(string key, out string text);
        /// <summary>Speaker label -> display name in the current language.</summary>
        string SpeakerDisplayName(string speakerLabel);
        void SetLanguage(VNLanguage language);
        event Action<VNLanguage> LanguageChanged;
        int MissingInCurrentLanguage { get; }
        int TotalKeys { get; }
    }

    /// <summary>Serializable flag row (bool/int/string kept as text to survive JsonUtility).</summary>
    [Serializable]
    public sealed class VNFlagEntry
    {
        public string name;
        public string value;
    }

    /// <summary>Serializable record of one taken decision.</summary>
    [Serializable]
    public sealed class VNChoiceEntry
    {
        public string menuId;
        public int optionIndex;
        public string optionId;
        public string targetBranchId;
    }

    /// <summary>Full restore point of a play session.</summary>
    [Serializable]
    public sealed class VNGameState
    {
        public int formatVersion = VNDataFormat.Version;
        public string actId;
        public string sceneId;
        public string branchId;
        public string nodeId;
        public int nodeIndexInBranch;
        /// <summary>Branch a forked path must return to; null when playing the mainline.</summary>
        public string resumeBranchId;
        public List<string> seenNodeIds = new List<string>();
        public List<VNFlagEntry> flags = new List<VNFlagEntry>();
        public List<VNChoiceEntry> choices = new List<VNChoiceEntry>();
        public List<string> backlogNodeIds = new List<string>();
        public VNLanguage language;
        public float playtimeSeconds;
        public long savedAtUtcTicks;
    }

    /// <summary>Row shown in the save/load screen.</summary>
    public sealed class SaveSlotInfo
    {
        public string slotId;
        public string displayName;
        public bool exists;
        public bool corrupted;
        public long savedAtUtcTicks;
        public float playtimeSeconds;
        public string sceneTitle;
        public string previewText;
        public string thumbnailPngPath;
    }

    /// <summary>Persistent save access. Implemented by services; JSON on Application.persistentDataPath.</summary>
    public interface ISaveService
    {
        void Initialize();
        IReadOnlyList<SaveSlotInfo> ListSlots();

        /// <summary>
        /// Same rows, plus the rotated autosave generations. The load screen asks for them because reading an
        /// older autosave is a feature; the save screen must not, or a press would write over a generation the
        /// player never chose.
        /// </summary>
        IReadOnlyList<SaveSlotInfo> ListSlots(bool includeAutosaveHistory);
        bool Save(string slotId, VNGameState state);
        bool TryLoad(string slotId, out VNGameState state);
        bool Exists(string slotId);
        bool Delete(string slotId);
        SaveSlotInfo Describe(string slotId);
        /// <summary>Autosave and quicksave slot ids, plus manual slots "slot_0".."slot_11".</summary>
        string AutosaveSlotId { get; }
        string QuicksaveSlotId { get; }
    }

    /// <summary>Player facing settings, persisted separately from game saves.</summary>
    [Serializable]
    public sealed class VNSettings
    {
        /// <summary>
        /// Slowest speed that still types out a line. Anything under it - the whole bottom end of the settings
        /// slider included - means the text appears at once, so the player has one control for both.
        /// </summary>
        public const float InstantBelowCps = 4f;

        /// <summary>Highest speed the slider offers; the reader clamps to the same number.</summary>
        public const float MaxTextSpeedCps = 120f;

        public VNLanguage language = VNLanguage.Ru;
        [Range(0f, 1f)] public float masterVolume = 1f;
        [Range(0f, 1f)] public float musicVolume = 0.7f;
        [Range(0f, 1f)] public float ambienceVolume = 0.6f;
        [Range(0f, 1f)] public float sfxVolume = 0.8f;
        [Range(0f, 1f)] public float voiceVolume = 1f;
        /// <summary>
        /// Which bank the voice bus asks for: 0 = the synthesised strings, 1 = the recordings baked from the
        /// sample pack. Same notes, same characters, same emotion tables - only the colour of the string
        /// changes, so a reader can compare the two without the cast table moving anywhere. Anything but 1 reads
        /// as 0; the real bank is the one that has to be baked on purpose.
        /// </summary>
        public int voiceTimbre;
        /// <summary>Characters per second; below <see cref="InstantBelowCps"/> the line is shown all at once.</summary>
        public float textSpeedCps = 42f;
        /// <summary>
        /// Show every line whole the moment it appears. The speed slider can reach this by falling under
        /// InstantBelowCps, but a player who wants it has to hunt for the bottom of a bar; this is the switch
        /// with a word on it. On, it outranks the slider and a scene's own typing cue.
        /// </summary>
        public bool instantText;
        public float autoNodeDelaySeconds = 1.2f;
        public float autoReadDelaySeconds = 0.35f;
        public int backlogMaxEntries = 400;
        public float portraitDimming = 0.65f;
        public bool fullscreen = true;
        /// <summary>Permanent bottom strip that lists the live keyboard bindings.</summary>
        public bool showKeyHints = true;
        /// <summary>Hold-skip also walks through lines the player has never read; off means read-only skip.</summary>
        public bool skipAlsoUnread = true;
        /// <summary>Body text multiplier around the reference dialogue size.</summary>
        public float textScale = 1f;
        /// <summary>Show localization keys instead of text - QA tool.</summary>
        public bool devShowKeys;
        public bool devVerboseLog;

        public VNSettings Clone() => (VNSettings)MemberwiseClone();
    }

    /// <summary>Settings persistence and broadcast. Implemented by services.</summary>
    public interface ISettingsStore
    {
        VNSettings Current { get; }
        void Apply(VNSettings settings);
        void Save();
        void Load();
        void ResetToDefaults();
        event Action<VNSettings> Changed;
    }
}
