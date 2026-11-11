// REZONANCE VN ENGINE - the dialogue state machine.
// Owns branch traversal (ARCHITECTURE.md 5), conditional gating (9.5), menus with return to the
// mainline, run modes, seen/flag ledgers, backlog, autosave points and quick slots. It talks to the
// world only through Runtime/Core contracts, so it is testable without a scene.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using Cysharp.Threading.Tasks;
using Rezonance.VN.Core;
using TMPro;
using UnityEngine;

namespace Rezonance.VN.Engine
{
    /// <summary>Localization keys and tunables used by the engine module only.</summary>
    public static class VNDefaults
    {
        // Interface keys (ARCHITECTURE.md 9.8); the engine never prints a literal sentence.
        public const string KeyChoicesHint = "ui.game.choices_hint";
        public const string KeySpeakerPlayer = "ui.speaker.player";
        public const string KeySpeakerInnerVoice = "ui.speaker.inner_voice";
        public const string KeySpeakerSystem = "ui.speaker.system";

        // Flag name prefixes written by the engine and readable from conditionExpr.
        public const string ChosenFlagPrefix = "chosen.";
        public const string SeenFlagPrefix = "seen.";
        public const string MenuFlagPrefix = "menu.";
        public const string SceneFlagPrefix = "scene.";
        public const string ChapterFlagPrefix = "chapter.";
        public const string MiniGameFlagPrefix = "minigame.";
        // Entries into one branch, per branch id: the counter a "you already asked her about this" line needs.
        public const string VisitFlagPrefix = "visit.";

        // Pacing and ranges.
        public const float PunctuationHoldScale = 0.25f;
        public const float FastMultiplier = 4f;
        public const float AutoDelayMin = 0.4f;
        public const float AutoDelayMax = 4f;
        public const float ReadDelayMin = 0.05f;
        public const float ReadDelayMax = 1f;
        public const float SkipStepSeconds = 0.02f;

        /// <summary>
        /// Poll interval used while a modal owns the screen, so auto and skip re-arm themselves when it closes.
        /// </summary>
        public const float UiWaitSeconds = 0.25f;

        /// <summary>Slowest readable crawl; anything below this on the slider means "instant" (see CpsFor).</summary>
        public const float TextCpsMin = VNSettings.InstantBelowCps;
        public const float TextCpsMax = VNSettings.MaxTextSpeedCps;

        /// <summary>How long a diegetic screen line stays before the engine walks on by itself.</summary>
        public const float PlateHoldMin = 1.6f;
        public const float PlateHoldMax = 8f;

        // One-shot interface cues owned by the engine (naming canon, ARCHITECTURE.md 8).
        public const string CueAdvance = "sfx_text_advance";
        public const string CueScreenText = "sfx_screen_text";
        public const int BacklogMin = 16;
        public const int BacklogMax = 2000;
        public const int TraversalCap = 20000;
    }

    /// <summary>Implements <see cref="IVNRuntime"/> over a <see cref="VNDataRegistry"/>.</summary>
    public sealed class VNRuntime : IVNRuntime, IConditionSource, IDisposable
    {
        private readonly VNRuntimeDependencies deps;
        private readonly string logArea;
        private readonly FlagLedger flags = new FlagLedger();
        private readonly HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
        private readonly List<string> seenOrder = new List<string>();
        private readonly List<string> resumeStack = new List<string>();
        private readonly HashSet<string> warnedKeys = new HashSet<string>(StringComparer.Ordinal);
        private readonly ConditionEvaluator evaluator = ConditionEvaluator.Shared;
        private readonly Backlog history;
        private readonly VNRuntimeClock clock;
        private readonly VNRenderContext context = new VNRenderContext();

        private VNRunMode mode = VNRunMode.Manual;
        /// <summary>Mode the player was in before the skip key went down; given back when it comes up.</summary>
        private VNRunMode modeBeforeHold = VNRunMode.Manual;
        private bool skipHeld;
        /// <summary>True while one hop-to-choice walks the script without showing anything.</summary>
        private bool hopToChoice;
        private VNBranchDef currentBranch;
        private VNSceneDef currentScene;
        private VNNode currentNode;
        private VNStageCues currentCues = VNStageCues.Empty;
        private string currentText = string.Empty;
        /// <summary>
        /// The string actually painted in the body label: format-1 text equals the localized line, a format-2
        /// line carries its marked-up TMP form here so finishing or repainting a reveal cannot drop the tags.
        /// </summary>
        private string currentRendered = string.Empty;
        /// <summary>Prepared markup of the current line; null for every format-1 node.</summary>
        private VNPreparedLine prepared;
        /// <summary>Resolved "who speaks" of the current line; null for format 1.</summary>
        private VNSpeakerAnswer currentSpeaker;
        private VNSpeakerResolver speakers;
        private int unboundConditions;
        private int nodeIndexInBranch;
        private bool choicePending;
        /// <summary>Frame the last answer was taken in; an advance press in that same frame belongs to the choice.</summary>
        private int chooseFrame = -1;
        private bool typing;
        private bool typingResolved;
        private bool miniGamePending;
        private bool finished;
        private bool viewWarned;
        private bool disposed;
        private bool suppressBacklog;
        private bool autoWireInput = true;
        private int generation;
        private CancellationTokenSource pendingCts;
        private CancellationTokenSource typingCts;
        private string lastAutosaveKey;

        /// <inheritdoc/>
        public event Action<VNRenderContext> NodeChanged;

        /// <inheritdoc/>
        public event Action<VNNode> MenuOpened;

        /// <inheritdoc/>
        public event Action MenuClosed;

        /// <inheritdoc/>
        public event Action<VNBranchDef> BranchChanged;

        /// <inheritdoc/>
        public event Action<VNSceneDef> SceneChanged;

        /// <inheritdoc/>
        public event Action Finished;

        /// <summary>Creates the machine. Only Registry is required; anything else degrades to a warning.</summary>
        public VNRuntime(VNRuntimeDependencies deps)
        {
            this.deps = deps ?? VNRuntimeDependencies.CreateEmpty();
            logArea = string.IsNullOrEmpty(this.deps.LogArea) ? "Engine" : this.deps.LogArea;
            history = new Backlog(SettingsNow().backlogMaxEntries);
            clock = this.deps.Clock ?? new VNRuntimeClock(this.deps);
            this.deps.Clock = clock;

            var missing = this.deps.Missing(false);
            if (missing.Length > 0) VNLog.Warn(logArea, "dependencies not supplied: " + missing);

            if (this.deps.Settings != null)
            {
                this.deps.Settings.Changed += OnSettingsChanged;
                ApplyVolumes(SettingsNow());
            }
            if (this.deps.Localizer != null) this.deps.Localizer.LanguageChanged += OnLanguageChanged;
            if (this.deps.Input != null)
            {
                this.deps.Input.Command += OnInputCommand;
                this.deps.Input.ChoiceSelected += OnInputChoice;
                this.deps.Input.Enable();
            }
        }

        /// <summary>
        /// TMP component the typewriter reveals into. GameBootstrap binds the dialogue body label here;
        /// unbound, the engine still paces each line but the whole sentence appears at once and the first
        /// click of a line only finishes a reveal nobody can see.
        /// </summary>
        public TMP_Text TargetText { get; set; }

        /// <summary>
        /// True (default) means the runtime listens to <see cref="IVNInput"/> and maps commands itself.
        /// Set false when the UI prefers to call Advance/Choose from its own handlers, to avoid double advance.
        /// </summary>
        public bool AutoWireInput
        {
            get => autoWireInput;
            set
            {
                if (autoWireInput == value || deps.Input == null) return;
                autoWireInput = value;
                if (value)
                {
                    deps.Input.Command += OnInputCommand;
                    deps.Input.ChoiceSelected += OnInputChoice;
                }
                else
                {
                    deps.Input.Command -= OnInputCommand;
                    deps.Input.ChoiceSelected -= OnInputChoice;
                }
            }
        }

        /// <summary>Typed flag store; conditions read it through this runtime, tools and tests may peek.</summary>
        public FlagLedger Flags => flags;

        /// <summary>Ring buffer of shown lines; <see cref="IVNRuntime.Backlog"/> is its read-only face.</summary>
        public Backlog History => history;

        /// <summary>Session playtime, paused while a menu or a mini-game owns the screen.</summary>
        public VNRuntimeClock Clock => clock;

        /// <summary>Condition evaluator used by this runtime (shared cache).</summary>
        public ConditionEvaluator Evaluator => evaluator;

        /// <summary>Branch a fork returns to, innermost of the stack; null on the mainline.</summary>
        public string ResumeBranchId => resumeStack.Count > 0 ? resumeStack[resumeStack.Count - 1] : null;

        /// <summary>How many distinct nodes the player has already seen.</summary>
        public int SeenCount => seen.Count;

        /// <summary>True when the node id was shown at least once.</summary>
        public bool IsSeen(string nodeId) => !string.IsNullOrEmpty(nodeId) && seen.Contains(nodeId);

        /// <summary>Text currently on screen, already localized.</summary>
        public string CurrentText => currentText;

        // ------------------------------------------------------------------ IVNRuntime surface

        /// <inheritdoc/>
        public VNRunMode Mode => mode;

        /// <inheritdoc/>
        public VNNode CurrentNode => currentNode;

        /// <inheritdoc/>
        public VNBranchDef CurrentBranch => currentBranch;

        /// <inheritdoc/>
        public VNSceneDef CurrentScene => currentScene;

        /// <inheritdoc/>
        public bool ChoicePending => choicePending;

        /// <inheritdoc/>
        public bool IsTyping => typing;

        /// <inheritdoc/>
        public bool AtEndOfAct => finished;

        /// <inheritdoc/>
        public IReadOnlyList<VNBacklogEntry> Backlog => history.Entries;

        /// <inheritdoc/>
        public void StartAct(string sceneId = null)
        {
            var registry = deps.Registry;
            if (registry == null)
            {
                VNLog.Error(logArea, "StartAct: no VNDataRegistry - the game cannot start");
                return;
            }
            if (registry.Scenes.Count == 0)
            {
                VNLog.Error(logArea, "StartAct: registry has no scenes");
                return;
            }

            finished = false;
            if (deps.View == null && !viewWarned)
            {
                viewWarned = true;
                VNLog.Warn(logArea, "no IVNRuntimeView mounted - the act advances but nothing is painted on screen");
            }
            // A new run starts at the pace the player will choose from now on, not at the pace the last one was
            // left in: reaching the menu with auto on, picking "New game" and watching the first line walk past
            // on its own reads as a broken start.
            ResetRunMode();
            lastAutosaveKey = null;
            seen.Clear();
            seenOrder.Clear();
            flags.Clear();
            history.Clear();
            resumeStack.Clear();
            CloseMenuUi();
            CancelPendingTimers();
            nodeIndexInBranch = 0;
            currentNode = null;

            VNSceneDef scene;
            if (string.IsNullOrEmpty(sceneId)) scene = registry.Scenes[0];
            else
            {
                scene = registry.GetScene(sceneId);
                if (scene == null)
                {
                    VNLog.Error(logArea, "StartAct: unknown scene id '" + sceneId + "'");
                    return;
                }
            }

            currentScene = scene;
            // A format-2 act registers its scenes as stubs, so the scene the run starts in is read here - the
            // one call that format-1 data answers instantly (nothing is registered as a loader).
            registry.EnsureScene(scene.id);
            registry.PreloadNextScene(scene.id);
            SceneChanged?.Invoke(scene);

            var branch = scene.branches != null && scene.branches.Count > 0 ? scene.branches[0] : null;
            if (branch == null)
            {
                VNLog.Warn(logArea, "scene '" + scene.id + "' has no branches, the act ends here");
                FinishAct();
                return;
            }
            EnterBranch(branch, 0);
        }

        /// <inheritdoc/>
        public bool StartBranch(string branchId, string resumeBranchId = null)
        {
            var registry = deps.Registry;
            if (registry == null)
            {
                VNLog.Error(logArea, "StartBranch: no registry");
                return false;
            }
            var branch = registry.GetBranch(branchId);
            if (branch == null)
            {
                VNLog.Warn(logArea, "StartBranch: unknown branch '" + branchId + "'");
                return false;
            }

            finished = false;
            CancelPendingTimers();
            ResetRunMode();
            CloseMenuUi();
            resumeStack.Clear();
            if (!string.IsNullOrEmpty(resumeBranchId) && !string.Equals(resumeBranchId, branchId, StringComparison.Ordinal))
                resumeStack.Add(resumeBranchId);

            EnterBranch(branch, 0);
            return currentBranch != null;
        }

        /// <inheritdoc/>
        public bool JumpToNode(string nodeId)
        {
            var registry = deps.Registry;
            if (registry == null) return false;
            var node = registry.GetNode(nodeId);
            if (node == null)
            {
                VNLog.Warn(logArea, "JumpToNode: unknown node '" + nodeId + "'");
                return false;
            }
            var branch = FindBranchOf(registry, node, nodeId);
            if (branch == null)
            {
                VNLog.Warn(logArea, "JumpToNode: node '" + nodeId + "' is not indexed in any branch");
                return false;
            }

            finished = false;
            CancelPendingTimers();
            CloseMenuUi();
            var index = IndexOf(branch, nodeId);
            EnterBranch(branch, index < 0 ? 0 : index);
            return currentNode != null;
        }

        /// <inheritdoc/>
        public void Advance()
        {
            if (finished) return;
            if (deps.Registry == null || currentBranch == null)
            {
                WarnOnce("advance-no-start", "Advance before StartAct/RestoreState does nothing");
                return;
            }
            if (deps.Input != null && deps.Input.CaptureUiOnly) return;
            // The press that answered a question is still in the air for the rest of this frame. The token is
            // spent on the first advance that meets it: a test harness walking the script in one synchronous
            // loop never moves to a new frame, and a guard that just compares would freeze the story on the
            // answer forever. In play the duplicate arrives in the same frame as the choice, so nothing is lost.
            if (Time.frameCount == chooseFrame)
            {
                chooseFrame = -1;
                return;
            }
            if (miniGamePending)
            {
                WarnOnce("advance-minigame", "Advance ignored: a mini-game owns the screen");
                return;
            }
            if (choicePending)
            {
                WarnOnce("advance-menu", "Advance ignored: a choice is pending, call Choose");
                return;
            }
            if (typing)
            {
                CompleteTyping();
                return;
            }
            PlayAdvanceCue();
            AdvanceCurrent();
        }

        /// <summary>
        /// The soft sound that tells the player the engine heard the press. Only a deliberate press in manual or
        /// auto gets it: auto-play, skip and fast walk are machine steps and would machine-gun the ear at the
        /// pace of the skip timer, and the typewriter already sounds through the voice blips.
        /// </summary>
        private void PlayAdvanceCue()
        {
            if (mode != VNRunMode.Manual && mode != VNRunMode.Auto) return;
            deps.Audio?.Play(VNAudioBus.Sfx, VNDefaults.CueAdvance, 0f, false);
        }

        /// <inheritdoc/>
        public void Choose(int optionIndex)
        {
            var menu = currentNode;
            // The keyboard path already refuses to choose under a modal (VNInput.OnChoose), but the option tiles
            // are pressed by the mouse straight through ChoiceScreen. A panel that only dims the choices behind it
            // would let a click through the dim land a decision the player never saw, so the machine guards it.
            if (deps.Input != null && deps.Input.CaptureUiOnly)
            {
                WarnOnce("choose-modal", "Choose(" + optionIndex + ") ignored: a modal owns the screen");
                return;
            }
            if (!choicePending || menu == null || menu.kind != VNNodeKind.Menu || menu.options == null)
            {
                WarnOnce("choose-no-menu", "Choose(" + optionIndex + ") with no menu open");
                return;
            }
            if (optionIndex < 0 || optionIndex >= menu.options.Count)
            {
                VNLog.Warn(logArea, "Choose: index " + optionIndex + " out of range (0.." + (menu.options.Count - 1) + ")");
                return;
            }

            var option = menu.options[optionIndex];
            if (option == null)
            {
                VNLog.Warn(logArea, "Choose: null option " + optionIndex + " in menu '" + menu.id + "'");
                return;
            }
            var registry = deps.Registry;

            // «назад» is not an answer: it closes the list it was opened from. Nothing is written to the journal
            // and no flag moves, because backing out of a sub-list must not read as a decision in the ledger.
            if (option.backToParent)
            {
                if (resumeStack.Count == 0)
                {
                    VNLog.Warn(logArea, "option '" + option.id + "' is marked back but no parent list is open");
                    return;
                }
                CloseMenuUi();
                chooseFrame = Time.frameCount;
                if (PopResume()) return;
                // The parent entry was stale: fall through to the target the importer resolved, if any.
                if (string.IsNullOrEmpty(option.targetBranchId)) return;
            }
            if (string.IsNullOrEmpty(option.targetBranchId))
            {
                VNLog.Warn(logArea, "menu option '" + (option.id ?? optionIndex.ToString(CultureInfo.InvariantCulture)) +
                                    "' has no target branch, the importer left it unresolved");
                return;
            }
            var target = registry != null ? registry.GetBranch(option.targetBranchId) : null;
            if (target == null)
            {
                VNLog.Warn(logArea, "menu option '" + option.id + "' points at missing branch '" + option.targetBranchId + "'");
                return;
            }

            flags.RecordChoice(new VNChoiceEntry
            {
                menuId = menu.id,
                optionIndex = optionIndex,
                optionId = option.id,
                targetBranchId = option.targetBranchId
            });

            // Where the fork must return to: the importer writes it on the menu node, next branch is the fallback.
            var resume = menu.resumeBranchId;
            if (string.IsNullOrEmpty(resume))
            {
                var following = registry != null ? registry.NextBranch(currentBranch) : null;
                resume = following != null ? following.id : null;
            }

            if (option.returnsToMenu)
            {
                // A question, not a step: the answer branch hands this very menu back, so reading an answer does
                // not move the scene on. The resume entry is the menu node id, which lands the player on the
                // choice itself instead of replaying the lines that led to it.
                // Asking the same question twice must stack one return, not two: a leftover entry would reopen
                // the menu after the story already moved past it.
                while (resumeStack.Contains(menu.id)) resumeStack.Remove(menu.id);
                resumeStack.Add(menu.id);
                flags.SetText(VNDefaults.MenuFlagPrefix + menu.id + ".return", menu.id);
            }
            else if (!string.IsNullOrEmpty(resume) && !string.Equals(resume, option.targetBranchId, StringComparison.Ordinal))
            {
                resumeStack.Add(resume);
                flags.SetText(VNDefaults.MenuFlagPrefix + menu.id + ".resume", resume);
            }

            CloseMenuUi();
            // One press, one action: the Enter or Space that answered the question is still being read by the
            // advance binding in the same frame, and without this the first line of the answer branch would be
            // "completed" the moment it appeared - the player never sees it typed.
            chooseFrame = Time.frameCount;
            EnterBranch(target, 0);
        }

        /// <summary>
        /// Puts the pacing back to the plain click-through default and stops anything still counting down.
        /// A fresh run and a trip back to the main menu both mean "the machine is not walking by itself".
        /// </summary>
        private void ResetRunMode()
        {
            mode = VNRunMode.Manual;
            modeBeforeHold = VNRunMode.Manual;
            skipHeld = false;
            hopToChoice = false;
            BeginGeneration();
            deps.View?.SetRunMode(mode);
        }

        /// <inheritdoc/>
        public void Halt()
        {
            // Order matters: CancelPendingTimers retires the generation the running timer belongs to, and
            // ResetRunMode then hands the HUD back the plain click-through chip. Doing it the other way round
            // would paint Manual over a line the old Auto task is still scheduling.
            CancelPendingTimers();
            ResetRunMode();
        }

        /// <inheritdoc/>
        public void SetMode(VNRunMode runMode)
        {
            var previous = mode;
            mode = runMode;
            deps.View?.SetRunMode(mode);

            // Both fast modes are a request to stop watching characters appear, so entering them finishes the
            // line that is mid-animation instead of waiting for it - otherwise the first Shift press does nothing
            // until the typewriter runs out on its own.
            if ((runMode == VNRunMode.Fast || runMode == VNRunMode.SkipUnseen) && typing) CompleteTyping();

            // A countdown left over from auto or skip must die with the mode that asked for it: without this the
            // player presses the manual chip, the story keeps walking on its own for one more line and the click
            // that was meant to stop it lands on the next node instead.
            if (!WalksByItself(runMode) && (previous == VNRunMode.Auto || previous == VNRunMode.SkipUnseen))
            {
                BeginGeneration();
                if (pendingCts != null) pendingCts.Cancel();
            }

            if (runMode == VNRunMode.SkipUnseen && previous != runMode &&
                !choicePending && !miniGamePending && !typing && !finished)
            {
                AdvanceCurrent();
            }
            else if (runMode == VNRunMode.Auto && !typing && !choicePending && !miniGamePending && !finished)
            {
                ScheduleContinuation();
            }
        }

        /// <inheritdoc/>
        public void CompleteTyping()
        {
            if (!typing) return;
            typing = false;
            deps.Voices?.End();
            if (typingCts != null && !typingCts.IsCancellationRequested) typingCts.Cancel();
            // The marked-up string is what the label holds; finishing the legacy field would print the tags.
            if (TargetText != null) Typewriter.Finish(TargetText, currentRendered);
            ResolveTyping();
            PlayLineSfx(currentNode, SfxAt.End, 0);
            ScheduleContinuation();
        }

        /// <summary>True while the skip key is physically held.</summary>
        public bool SkipHeld => skipHeld;

        /// <summary>
        /// Re-resolves the line on screen and the whole backlog after a language switch. The strings are
        /// resolved once when a node is shown, so without this the chrome changes language and the text the
        /// player is reading stays in the old one - the first thing a bilingual player does is flip and look.
        /// </summary>
        public void Relocalize()
        {
            if (currentNode != null)
            {
                var text = LocalizedText(currentNode);
                var body = BodyText(currentNode, text);
                currentText = text;
                if (currentNode.v2 != null)
                {
                    prepared = VNTextMarkup.Prepare(text, IsKnownCue);
                    currentRendered = prepared.Rendered;
                    body = BodyText(currentNode, currentRendered);
                }
                context.text = body;
                context.speakerName = ResolveSpeaker(currentNode);
                if (body.Length == 0 && text.Length > 0) deps.ScreenText?.ShowPersistent(text);
                if (typing)
                {
                    // A half-revealed line written in two alphabets is unreadable, so the switch finishes it;
                    // CompleteTyping paints currentText, which is already the new language.
                    CompleteTyping();
                }
                else deps.View?.UpdateLineText(body);
            }

            var entries = history.Entries;
            for (var i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                if (entry == null || string.IsNullOrEmpty(entry.nodeId)) continue;
                var node = deps.Registry != null ? deps.Registry.GetNode(entry.nodeId) : null;
                if (node == null) continue;
                // The journal reads the stripped line: a colour tag must not become two rows of letters.
                entry.text = LocalizedText(node);
                if (node.v2 != null && VNTextMarkup.MayContainMarkup(entry.text))
                    entry.text = VNTextMarkup.Strip(entry.text);
                entry.speakerName = ResolveSpeaker(node);
            }
        }

        /// <inheritdoc/>
        public void SetSkipHeld(bool held)
        {
            if (held == skipHeld) return;
            skipHeld = held;

            if (held)
            {
                if (finished || deps.Input != null && deps.Input.CaptureUiOnly) return;
                if (mode == VNRunMode.SkipUnseen) return;
                if (choicePending || miniGamePending) return;
                modeBeforeHold = mode;
                SetMode(VNRunMode.SkipUnseen);
                return;
            }

            // The release always returns the mode, even if the press was swallowed by a menu, so a session can
            // never be left walking forward on its own.
            var backTo = modeBeforeHold == VNRunMode.SkipUnseen ? VNRunMode.Manual : modeBeforeHold;
            modeBeforeHold = VNRunMode.Manual;
            if (mode == VNRunMode.SkipUnseen) SetMode(backTo);
        }

        /// <inheritdoc/>
        public void SkipToNextChoice()
        {
            if (finished) return;
            if (deps.Input != null && deps.Input.CaptureUiOnly) return;
            if (deps.Registry == null || currentBranch == null)
            {
                WarnOnce("advance-no-start", "SkipToNextChoice before StartAct/RestoreState does nothing");
                return;
            }
            if (choicePending) return;
            if (miniGamePending)
            {
                WarnOnce("advance-minigame", "SkipToNextChoice ignored: a mini-game owns the screen");
                return;
            }

            CancelPendingTimers();
            typingResolved = false;
            hopToChoice = true;
            VNLog.Info(logArea, "hopping to the next choice");
            Traverse(true);
            // No menu and no title card left in the act: Traverse stopped wherever the story did.
            hopToChoice = false;
            // The hop writes one save at the landing point instead of one per branch it crossed, so "Continue"
            // drops the player on the menu they stopped at rather than in the middle of a skipped stretch.
            Autosave(true);
        }

        /// <inheritdoc/>
        public VNGameState CaptureState()
        {
            var state = new VNGameState
            {
                formatVersion = VNDataFormat.Version,
                actId = deps.Registry != null && deps.Registry.Data != null ? deps.Registry.Data.actId : null,
                sceneId = currentScene != null ? currentScene.id : null,
                branchId = currentBranch != null ? currentBranch.id : null,
                nodeId = currentNode != null ? currentNode.id : null,
                nodeIndexInBranch = nodeIndexInBranch,
                resumeBranchId = ResumeBranchId,
                language = LanguageNow(),
                playtimeSeconds = clock.PlaytimeSeconds,
                savedAtUtcTicks = DateTime.UtcNow.Ticks
            };
            for (var i = 0; i < seenOrder.Count; i++) state.seenNodeIds.Add(seenOrder[i]);
            state.flags = flags.ToEntries();
            for (var i = 0; i < flags.Choices.Count; i++) state.choices.Add(flags.Choices[i]);
            state.backlogNodeIds = history.NodeIds();
            return state;
        }

        /// <inheritdoc/>
        public bool RestoreState(VNGameState state)
        {
            if (state == null)
            {
                VNLog.Warn(logArea, "RestoreState: null state");
                return false;
            }
            var registry = deps.Registry;
            if (registry == null)
            {
                VNLog.Error(logArea, "RestoreState: no registry loaded");
                return false;
            }
            if (state.formatVersion > VNDataFormat.Version)
                VNLog.Warn(logArea, "RestoreState: save format " + state.formatVersion + " is newer than " + VNDataFormat.Version);

            CancelPendingTimers();
            CloseMenuUi();
            flags.Clear();
            seen.Clear();
            seenOrder.Clear();
            resumeStack.Clear();
            history.Clear();
            finished = false;
            currentNode = null;
            nodeIndexInBranch = 0;

            flags.FromEntries(state.flags);
            flags.FromChoices(state.choices);
            for (var i = 0; i < state.seenNodeIds.Count; i++) MarkSeenRaw(state.seenNodeIds[i]);

            if (deps.Localizer != null && state.language != deps.Localizer.Language) deps.Localizer.SetLanguage(state.language);
            clock.Set(state.playtimeSeconds);

            var branch = ResolveBranch(registry, state);
            if (branch == null)
            {
                // The save points at a branch that no longer exists - the usual symptom of content that changed
                // after somebody pressed Save. Starting the act from scene one here looked like a load and really
                // did destroy the autosave, so the caller keeps the menu and the player keeps both saves.
                VNLog.Warn(logArea, "RestoreState: branch '" + (state.branchId ?? "<null>") + "' is gone, nothing was loaded");
                return false;
            }

            if (!string.IsNullOrEmpty(state.resumeBranchId) &&
                !string.Equals(state.resumeBranchId, branch.id, StringComparison.Ordinal))
                resumeStack.Add(state.resumeBranchId);

            SetMode(VNRunMode.Manual);

            // The restored node is painted but must not duplicate the backlog rows coming from the save.
            suppressBacklog = true;
            EnterBranch(branch, IndexOf(branch, state.nodeId) < 0 ? Clamp(state.nodeIndexInBranch, 0, Math.Max(0, branch.Count - 1)) : IndexOf(branch, state.nodeId));
            suppressBacklog = false;

            if (state.backlogNodeIds != null && state.backlogNodeIds.Count > 0)
                history.Restore(state.backlogNodeIds, RebuildEntry);

            VNLog.Info(logArea, "restored at " + (currentNode != null ? currentNode.id : branch.id) + ", seen " + seen.Count);
            return currentNode != null;
        }

        // ------------------------------------------------------------------ traversal

        /// <summary>Moves one step forward from the current node, honouring gates, modes and branch ends.</summary>
        private void AdvanceCurrent()
        {
            Traverse(true);
        }

        private void Traverse(bool advanceFirst)
        {
            if (deps.Registry == null) return;
            var guard = 0;
            while (guard++ < VNDefaults.TraversalCap)
            {
                if (finished) return;

                if (currentBranch == null)
                {
                    if (!AdvanceToFollowingBranch()) return;
                    continue;
                }

                if (advanceFirst && !MoveNext()) return;
                advanceFirst = true;

                var nodes = currentBranch.nodes;
                if (nodes == null || nodeIndexInBranch >= nodes.Count)
                {
                    if (!AdvanceToFollowingBranch()) return;
                    continue;
                }

                var node = nodes[nodeIndexInBranch];
                if (node == null) continue;
                if (!PassesGate(node)) continue;
                if (IsSkippedByMode(node)) continue;
                if (IsAutoSkippable(node)) continue;

                Show(node);
                return;
            }
            VNLog.Error(logArea, "traversal hit the " + VNDefaults.TraversalCap + " node guard, stopping to stay responsive");
            // A loop in the data (a resume branch that points back at itself) means the click did nothing at all,
            // which the player reads as a crash. Ending the act here is the only visible, escapable answer.
            FinishAct();
        }

        private bool MoveNext()
        {
            nodeIndexInBranch++;
            var nodes = currentBranch != null ? currentBranch.nodes : null;
            if (nodes == null || nodeIndexInBranch >= nodes.Count) return AdvanceToFollowingBranch();
            return true;
        }

        private bool AdvanceToFollowingBranch()
        {
            var registry = deps.Registry;

            // A fork left a resume entry: the branch that just ended was only an answer, the story goes back
            // to where the question is still on screen.
            if (PopResume()) return true;

            var next = registry != null ? registry.NextBranch(currentBranch) : null;
            if (next != null)
            {
                SetBranch(next, 0);
                return true;
            }

            var crossScene = registry != null ? registry.FirstBranchOfNextScene(currentScene) : null;
            if (crossScene != null)
            {
                SetBranch(crossScene, 0);
                return true;
            }

            FinishAct();
            return false;
        }

        /// <summary>
        /// Takes the top resume entry and lands on it. A branch id is the plain fork resume; a node id is the
        /// question form - the player goes back to the open menu itself, not to the lines that led to it.
        /// False when the stack is empty or the entry no longer resolves, which is how the caller falls back
        /// to the mainline.
        /// </summary>
        private bool PopResume()
        {
            var registry = deps.Registry;
            if (resumeStack.Count == 0) return false;
            var resumeId = resumeStack[resumeStack.Count - 1];
            resumeStack.RemoveAt(resumeStack.Count - 1);

            var resume = registry != null ? registry.GetBranch(resumeId) : null;
            if (resume != null)
            {
                SetBranch(resume, 0);
                return true;
            }

            // A resume written as a node id is the question that asked to come back: land on that very node
            // - the open menu - instead of replaying the lines that led to it.
            var landing = registry != null ? registry.GetNode(resumeId) : null;
            if (landing != null)
            {
                var host = FindBranchOf(registry, landing, resumeId);
                if (host != null)
                {
                    SetBranch(host, IndexOf(host, resumeId));
                    return true;
                }
            }
            VNLog.Warn(logArea, "resume branch '" + resumeId + "' is missing, continuing on the mainline");
            return false;
        }

        private void EnterBranch(VNBranchDef branch, int index)
        {
            if (SetBranch(branch, index)) Traverse(false);
        }

        /// <summary>Points the machine at a branch and announces it; no traversal happens here.</summary>
        private bool SetBranch(VNBranchDef branch, int index)
        {
            if (branch == null)
            {
                FinishAct();
                return false;
            }

            currentBranch = branch;
            nodeIndexInBranch = Clamp(index, 0, Math.Max(0, branch.Count));

            var registry = deps.Registry;
            var scene = registry != null ? registry.GetScene(branch.sceneId) : null;
            if (scene != null && (currentScene == null || !string.Equals(scene.id, currentScene.id, StringComparison.Ordinal)))
            {
                currentScene = scene;
                // Entering a scene is the moment the next file is worth reading: the boundary itself is already
                // paid for by AdvanceToFollowingBranch, so a lookahead of one costs nothing the player would feel.
                if (registry != null) registry.PreloadNextScene(scene.id);
                SceneChanged?.Invoke(scene);
                Autosave(true);
            }

            BranchChanged?.Invoke(branch);
            flags.Inc(VNDefaults.ChapterFlagPrefix + "visited", 1L);
            if (!string.IsNullOrEmpty(branch.sceneId)) flags.Set(VNDefaults.SceneFlagPrefix + branch.sceneId, true);
            if (!string.IsNullOrEmpty(branch.id)) flags.Set(VNDefaults.ChapterFlagPrefix + branch.id, true);
            // How many times this very branch has been entered. "chapter.<id>" only says the branch was reached at
            // least once, so an authored line about asking the same question again has nothing to read; this counter
            // is what makes "if you already asked her" a condition the engine can answer, and it is written before
            // the first node of the visit is judged, so the second entry reads as 2.
            if (!string.IsNullOrEmpty(branch.id)) flags.Inc(VNDefaults.VisitFlagPrefix + branch.id, 1L);
            Autosave(false);
            return true;
        }

        private void FinishAct()
        {
            if (finished) return;
            finished = true;
            CancelPendingTimers();
            CloseMenuUi();
            typing = false;
            deps.View?.NotifyBusy(false);
            if (deps.Input != null) deps.Input.ChoiceCount = 0;
            Finished?.Invoke();
            VNLog.Info(logArea, currentNode != null ? "act finished after " + currentNode.id : "act finished");
        }

        // ------------------------------------------------------------------ one node

        private void Show(VNNode node)
        {
            currentNode = node;
            miniGamePending = false;
            typingResolved = false;
            BeginGeneration();

            var cues = CuesFor(node);
            currentCues = cues;
            var text = LocalizedText(node);
            currentText = text;

            // Format 2 only: the whitelist markup is parsed once per line and the three views of it - the plain
            // string the journal/voice/keys read, the TMP string the screen paints, the pause and sfx events -
            // travel together. A format-1 node leaves prepared null and every branch below collapses to today.
            prepared = node.v2 != null ? VNTextMarkup.Prepare(text, IsKnownCue) : null;
            var rendered = prepared != null ? prepared.Rendered : text;
            currentRendered = rendered;

            // The three answers of section 6, resolved before the presentation layer is told anything: the plate
            // and the face come out of it, the voice never does.
            currentSpeaker = node.v2 != null ? Speakers().Resolve(node, true) : null;

            if (node.v2 != null) ApplyStateWrites(node);

            var body = BodyText(node, rendered);
            MarkSeen(node);

            // Cues reach presentation first, the view sees the node afterwards (section 5).
            ApplyPresentation(node, cues, rendered);

            if (!suppressBacklog) history.Add(node, ResolveSpeaker(node), prepared != null ? prepared.Plain : text);
            EmitNode(node, cues, body);

            if (node.kind == VNNodeKind.MiniGame)
            {
                RunMiniGame(node, cues);
                return;
            }

            if (node.kind == VNNodeKind.Menu && !OpenMenu(node)) return;
            StartTyping(body, cues);
        }

        /// <summary>
        /// The resolver for the content the registry holds. Rebuilt whenever the act changes, because an act
        /// switch swaps the registry under a runtime that keeps walking (the menu's act list does exactly that).
        /// </summary>
        private VNSpeakerResolver Speakers()
        {
            var act = deps.Registry != null ? deps.Registry.Act : null;
            if (speakers != null && ReferenceEquals(speakersAct, act)) return speakers;
            speakersAct = act;
            speakers = new VNSpeakerResolver(act, this);
            return speakers;
        }

        private VNActDataV2 speakersAct;

        /// <summary>
        /// A format-2 line may write state the file declares (spec section 9). The engine's own ledgers already
        /// own the seen/visit/chosen/menu/minigame prefixes, so a declaration is checked against them instead of
        /// written twice; anything outside them is one honest flag row.
        /// </summary>
        private void ApplyStateWrites(VNNode node)
        {
            var writes = node.v2 != null ? node.v2.StateWrites : null;
            if (writes == null) return;
            for (var i = 0; i < writes.Count; i++)
            {
                var w = writes[i];
                if (string.IsNullOrEmpty(w)) continue;
                if (w.StartsWith(VNDefaults.SeenFlagPrefix, StringComparison.Ordinal))
                {
                    MarkSeenRaw(w.Substring(VNDefaults.SeenFlagPrefix.Length));
                    continue;
                }
                // Engine-owned declarations: the choice recorder, the branch counter and the mini-game result
                // already write these keys at the moment they mean something. Re-writing them here would double
                // a counter or mark a choice the player has not made yet.
                if (w.StartsWith(VNDefaults.ChosenFlagPrefix, StringComparison.Ordinal) ||
                    w.StartsWith(VNDefaults.MenuFlagPrefix, StringComparison.Ordinal) ||
                    w.StartsWith(VNDefaults.MiniGameFlagPrefix, StringComparison.Ordinal) ||
                    w.StartsWith(VNDefaults.VisitFlagPrefix, StringComparison.Ordinal))
                    continue;
                flags.Set(w, true);
            }
        }

        /// <summary>True when the act's audioCues table knows the key - the check markup and sfx[] share.</summary>
        private bool IsKnownCue(string cueKey)
        {
            var act = deps.Registry != null ? deps.Registry.Act : null;
            if (act == null) return false;
            return act.AudioCue(cueKey) != null;
        }

        /// <summary>
        /// What the dialogue box gets for this node. A screen-text node whose line was not staged separately
        /// speaks only through the diegetic plate, so the box stays empty - printing the sentence in both places
        /// is what looked like a mystery textbox appearing on its own.
        /// </summary>
        private string BodyText(VNNode node, string text)
        {
            if (node == null || node.kind != VNNodeKind.ScreenText || string.IsNullOrEmpty(text)) return text;
            if (currentCues != null && !string.IsNullOrEmpty(currentCues.screenText)) return text;
            return string.Empty;
        }

        /// <summary>Soft mechanical sound for a plate that just lit up; silent when nobody authored the cue.</summary>
        private void PlayScreenTextCue()
        {
            deps.Audio?.Play(VNAudioBus.Sfx, VNDefaults.CueScreenText, 0f, false);
        }

        private VNStageCues CuesFor(VNNode node)
        {
            var overlay = deps.Overlay;
            var cues = overlay != null ? overlay.ForNode(node) : null;
            if (node == null || node.v2 == null) return cues ?? VNStageCues.Empty;
            return MergeV2Cues(node.v2, cues ?? VNStageCues.Empty);
        }

        /// <summary>
        /// The file's own staging fields folded onto the hand-authored cue row. Section 8 puts the line's explicit
        /// field above every table, so a screen text, a hold or a per-line speed written in the act wins; what the
        /// file leaves empty stays whatever the overlay said, which is the format-1 answer.
        /// </summary>
        private static VNStageCues MergeV2Cues(VNNodeV2Payload payload, VNStageCues from)
        {
            var cues = new VNStageCues
            {
                backdropKey = from.backdropKey,
                fade = from.fade,
                fadeSeconds = from.fadeSeconds,
                portraits = from.portraits,
                hideAllPortraits = from.hideAllPortraits,
                audio = from.audio,
                screenText = from.screenText,
                holdSeconds = from.holdSeconds,
                typingSpeed = from.typingSpeed,
                miniGameId = from.miniGameId
            };
            if (!string.IsNullOrEmpty(payload.ScreenText)) cues.screenText = payload.ScreenText;
            if (payload.Hold > 0f) cues.holdSeconds = payload.Hold;
            if (!string.IsNullOrEmpty(payload.miniGameId)) cues.miniGameId = payload.miniGameId;
            var type = payload.Type;
            if (type != null && type.speed > 0f) cues.typingSpeed = type.speed;
            if (string.Equals(from.backdropKey, "inherit", StringComparison.OrdinalIgnoreCase)) cues.backdropKey = null;
            return cues;
        }

        private void ApplyPresentation(VNNode node, VNStageCues cues, string text)
        {
            var settings = SettingsNow();

            var backdrop = deps.Backdrop;
            if (backdrop != null)
            {
                var key = !string.IsNullOrEmpty(cues.backdropKey) ? cues.backdropKey : node.backdropHint;
                if (!string.IsNullOrEmpty(key) && !string.Equals(key, backdrop.CurrentKey, StringComparison.Ordinal))
                    backdrop.Show(key, cues.fade, cues.fadeSeconds);
            }

            var screenText = deps.ScreenText;
            if (screenText != null)
            {
                if (!string.IsNullOrEmpty(cues.screenText))
                {
                    // Staged plate over a spoken line: it glows for its own duration and the box keeps the text.
                    screenText.Show(cues.screenText, ScreenTextSeconds(cues));
                    PlayScreenTextCue();
                }
                else if (node.kind == VNNodeKind.ScreenText && !string.IsNullOrEmpty(text))
                {
                    // The plate is the line and the dialogue box is empty, so a timed fade would delete the only
                    // words the player came here to read. It stays until the engine walks past this node.
                    screenText.ShowPersistent(text);
                    PlayScreenTextCue();
                }
                else screenText.Hide();
            }

            ApplyAudio(cues);
            ApplyPortraits(node, cues, settings);
            ApplyFx(node);
            PlayLineSfx(node, SfxAt.Start, 0);
        }

        /// <summary>
        /// Scene effects of a format-2 line, handed to the director by id. Nothing is invented here: the director
        /// draws the kinds the project really has a layer for and files the rest, once per id, in its own report.
        /// </summary>
        private void ApplyFx(VNNode node)
        {
            var fx = deps.Fx;
            if (fx == null || node == null || node.v2 == null) return;
            var ids = node.v2.Fx;
            if (ids != null && ids.Count > 0) fx.Apply(ids);
        }

        /// <summary>
        /// Line sound effects (spec sections 5 and 10). Everything speaks in audioCues keys: the bus, the loop
        /// flag and the default level come from the act table, and a key that is not in the table is not played
        /// at all - that is the validator's E-CUE-NOSUCH, the runtime only has to stay quiet about it once.
        /// </summary>
        private void PlayLineSfx(VNNode node, SfxAt at, int plainIndex)
        {
            var player = deps.LineSfx;
            if (player == null || node == null || node.v2 == null) return;
            var list = node.v2.Sfx;
            if (list == null) return;
            var act = deps.Registry != null ? deps.Registry.Act : null;

            for (var i = 0; i < list.Count; i++)
            {
                var sfx = list[i];
                if (sfx == null || string.IsNullOrEmpty(sfx.cue)) continue;
                if (VNV2Parse.At(sfx.at) != at) continue;
                if (at == SfxAt.Char && sfx.index != plainIndex) continue;
                if (at != SfxAt.Char && sfx.index != 0) continue;

                if (sfx.stop)
                {
                    player.Stop(sfx.cue);
                    continue;
                }
                var row = act != null ? act.AudioCue(sfx.cue) : null;
                if (row == null)
                {
                    WarnOnce("cue:" + sfx.cue,
                             "E-CUE-NOSUCH: sfx '" + sfx.cue + "' is not a key of the act audioCues table - silence");
                    continue;
                }
                player.Play(sfx.cue, sfx.volume * row.defaultVolume);
            }
        }

        private void ApplyAudio(VNStageCues cues)
        {
            var audio = deps.Audio;
            if (audio == null || cues.audio == null) return;
            for (var i = 0; i < cues.audio.Length; i++)
            {
                var cue = cues.audio[i];
                if (cue.stop || string.IsNullOrEmpty(cue.cueId))
                {
                    audio.Stop(cue.bus, cue.fadeSeconds);
                    continue;
                }
                // Naming convention: sfx_* is a one-shot, music and ambience loop.
                var loop = !cue.cueId.StartsWith("sfx_", StringComparison.Ordinal);
                audio.Play(cue.bus, cue.cueId, cue.fadeSeconds, loop);
            }
        }

        private void ApplyPortraits(VNNode node, VNStageCues cues, VNSettings settings)
        {
            var portraits = deps.Portraits;
            if (portraits == null) return;
            if (cues.hideAllPortraits) portraits.HideAll(cues.fadeSeconds);
            var refs = cues.portraits;

            var speakingSlot = PortraitSlot.None;
            if (refs != null)
            {
                for (var i = 0; i < refs.Length; i++)
                {
                    var p = refs[i];
                    if (!p.IsValid) continue;
                    portraits.Show(p, cues.fadeSeconds);
                    if (SpeakingMatch(node, p)) speakingSlot = p.slot;
                }
            }

            // Staging rows win, but an unstyled scene still has to show who is talking: the speaker map gives
            // the slot, the delivery brief gives the emotion. Repeating the same portrait is a no-op inside the
            // director, so this runs on every line without restarting the fade.
            if (node.v2 != null) ApplyFaceV2(node, cues, ref speakingSlot);
            else if (!cues.hideAllPortraits)
            {
                var spoken = SpokenPortrait(node, speakingSlot);
                if (spoken.HasValue && spoken.Value.IsValid)
                {
                    portraits.Show(spoken.Value, cues.fadeSeconds);
                    speakingSlot = spoken.Value.slot;
                }
            }

            if (speakingSlot != PortraitSlot.None)
                portraits.SetFocus(speakingSlot, Clamp(settings.portraitDimming, 0f, 1f));
        }

        /// <summary>
        /// The face answer of a format-2 line, in the section 8 order: what the file named, then what the reveal
        /// state allows, then the cast row, then the naming rules. A silhouette is a procedural mask - the slot
        /// holds a flat dark shape, never a new portrait (section 6, honesty rule 3).
        /// </summary>
        private void ApplyFaceV2(VNNode node, VNStageCues cues, ref PortraitSlot speakingSlot)
        {
            var answer = currentSpeaker;
            var portraits = deps.Portraits;
            if (answer == null || portraits == null) return;
            var faces = deps.Portraits as IVNFaceDirector;

            if (string.Equals(node.v2.faceMode, "inherit", StringComparison.Ordinal))
            {
                if (answer.Face.HasValue) speakingSlot = answer.Face.Value.slot;
                return;
            }

            if (answer.FaceHidden)
            {
                portraits.HideAll(cues.fadeSeconds);
                speakingSlot = PortraitSlot.None;
                return;
            }

            var fade = cues.fadeSeconds;
            if (answer.Silhouette)
            {
                var shape = FaceReference(answer, node);
                if (faces != null && shape.HasValue)
                {
                    faces.ShowSilhouette(shape.Value, fade);
                    speakingSlot = shape.Value.slot;
                }
                else WarnOnce("silhouette", "<silhouette> needs an IVNFaceDirector - the portrait layer bound here" +
                                            " has no mask, the slot is left as it is");
                return;
            }

            if (!string.IsNullOrEmpty(answer.FaceKey))
            {
                if (faces != null)
                {
                    faces.ShowKey(answer.FaceKey, answer.SlotValue, fade);
                    if (answer.SlotValue != PortraitSlot.None) speakingSlot = answer.SlotValue;
                }
                else WarnOnce("facekey", "an explicit face.portrait key needs an IVNFaceDirector - ignored");
                return;
            }

            var face = FaceReference(answer, node);
            if (face.HasValue && face.Value.IsValid)
            {
                portraits.Show(face.Value, fade);
                speakingSlot = face.Value.slot;
                return;
            }

            // Layer 5: the file named nobody the tables know, so the naming rules answer - the format-1 path.
            if (!cues.hideAllPortraits)
            {
                var spoken = SpokenPortrait(node, speakingSlot);
                if (spoken.HasValue && spoken.Value.IsValid)
                {
                    portraits.Show(spoken.Value, cues.fadeSeconds);
                    speakingSlot = spoken.Value.slot;
                }
            }
        }

        /// <summary>
        /// The portrait the resolved answer points at. The emotion goes through the resolver of the project,
        /// because that is where the closed set of sixteen lives: a face word the artist has no drawing for is
        /// reported and downgraded there, never invented here.
        /// </summary>
        private PortraitRef? FaceReference(VNSpeakerAnswer answer, VNNode node)
        {
            var face = answer.Face;
            if (!face.HasValue)
            {
                if (answer.SlotValue == PortraitSlot.None || string.IsNullOrEmpty(answer.Voice)) return null;
                face = new PortraitRef(answer.Voice, string.Empty, answer.SlotValue);
            }
            var emotions = deps.Emotions;
            var emotion = emotions != null
                ? emotions.EmotionFor(answer.Voice, node != null ? node.delivery : null, face.Value.emotionId)
                : face.Value.emotionId;
            return new PortraitRef(face.Value.characterId, emotion, face.Value.slot);
        }

        /// <summary>
        /// Portrait of the speaking character: the staged slot when one exists, otherwise the slot authored in
        /// the speaker map. Null when the node is not a spoken line or the label has no portrait (ambient voice).
        /// </summary>
        private PortraitRef? SpokenPortrait(VNNode node, PortraitSlot stagedSlot)
        {
            var emotions = deps.Emotions;
            if (emotions == null || node == null) return null;
            if (node.kind != VNNodeKind.Dialogue) return null;
            if (string.IsNullOrEmpty(node.speaker)) return null;
            var forced = stagedSlot == PortraitSlot.None ? (PortraitSlot?)null : stagedSlot;
            return emotions.ResolvePortrait(node.speaker, node.delivery, null, forced);
        }

        /// <summary>
        /// Mode of the spoken line for the voice score: the emotion the staging put on this character's
        /// portrait when staging has one, otherwise whatever the delivery brief says. Narration and screen
        /// text have no voice, so they get nothing and cost nothing.
        /// </summary>
        private string VoiceEmotion(VNNode node, VNStageCues cues)
        {
            if (node == null || node.kind != VNNodeKind.Dialogue || string.IsNullOrEmpty(node.speaker)) return null;
            var staged = cues != null ? cues.portraits : null;
            if (staged != null)
            {
                for (var i = 0; i < staged.Length; i++)
                {
                    var p = staged[i];
                    if (p.IsValid && SpeakingMatch(node, p)) return p.emotionId;
                }
            }
            var emotions = deps.Emotions;
            return emotions != null ? emotions.EmotionFor(node.speaker, node.delivery, null) : null;
        }

        /// <summary>Best-effort "who is talking" test between a speaker label and a portrait asset key.</summary>
        private static bool SpeakingMatch(VNNode node, PortraitRef portrait)
        {
            if (string.IsNullOrEmpty(node.speaker) || string.IsNullOrEmpty(portrait.characterId)) return false;
            var slug = VNSlug.Of(node.speaker);
            return slug.Length > 0 && portrait.characterId.IndexOf(slug, StringComparison.Ordinal) >= 0;
        }

        private void EmitNode(VNNode node, VNStageCues cues, string text)
        {
            context.node = node;
            context.text = text;
            context.speakerName = ResolveSpeaker(node);
            context.role = node.role;
            context.delivery = node.delivery;
            context.speakerEmotion = VoiceEmotion(node, cues);
            context.choicePending = node.kind == VNNodeKind.Menu;
            context.mode = mode;
            context.cues = cues;

            NodeChanged?.Invoke(context);
            deps.View?.Render(context);
        }

        /// <summary>
        /// Puts a question on screen. False means the menu was unusable and the engine already walked past it, so
        /// the caller must not type the menu line or wait for an answer.
        /// </summary>
        private bool OpenMenu(VNNode menu)
        {
            var options = menu.options;
            var count = options != null ? options.Count : 0;
            var usable = 0;
            for (var i = 0; i < count; i++)
                if (OptionAvailable(options[i])) usable++;

            if (usable == 0)
            {
                // A question nobody can answer is not a stop, it is a hole in the data: every option points at a
                // branch that is missing or the list is empty. Waiting here would freeze the game with the click
                // dead and the autosave already overwritten, so the line is dropped with a loud error instead.
                VNLog.Error(logArea, "menu '" + menu.id + "' has " + count + " option(s) and none of them points at " +
                                     "a branch that exists - the act cannot continue here, advancing past it");
                AdvanceCurrent();
                return false;
            }

            choicePending = true;
            clock.SetPaused(VNRuntimeClock.PauseSource.Menu, true);

            var labels = new List<string>(count);
            var enabled = new List<bool>(count);
            for (var i = 0; i < count; i++)
            {
                var option = options[i];
                labels.Add(OptionText(menu, i, option));
                enabled.Add(OptionAvailable(option));
            }

            if (deps.Input != null) deps.Input.ChoiceCount = count;
            deps.View?.ShowChoices(menu, labels, enabled);
            MenuOpened?.Invoke(menu);
            Autosave(true);
            return true;
        }

        private void CloseMenuUi()
        {
            if (deps.Input != null) deps.Input.ChoiceCount = 0;
            if (!choicePending) return;
            choicePending = false;
            clock.SetPaused(VNRuntimeClock.PauseSource.Menu, false);
            deps.View?.HideChoices();
            MenuClosed?.Invoke();
        }

        private bool OptionAvailable(VNMenuOption option)
        {
            if (option == null) return false;
            // A way back is not a route: it needs a list underneath this one, not a branch in the act. Asking it
            // to carry a target would grey out the one option whose whole job is to leave, and a list that only
            // offers the way back would read as an unusable menu and get skipped.
            if (option.backToParent) return resumeStack.Count > 0;
            if (string.IsNullOrEmpty(option.targetBranchId)) return false;
            var registry = deps.Registry;
            if (registry == null) return true;
            return registry.GetBranch(option.targetBranchId) != null;
        }

        // ------------------------------------------------------------------ typing

        private void StartTyping(string text, VNStageCues cues)
        {
            var cps = CpsFor(cues);
            if (cps <= 0f || string.IsNullOrEmpty(text) || IsInstantText())
            {
                // Nothing appears letter by letter, so there is nothing to beep under: instant text with a
                // strobe of blips is the sound of a machine gun, not of a character talking.
                deps.Voices?.End();
                typing = false;

                // Section 7 rule 5 is the one exception the instant path has to keep: an authored <pause> stays,
                // the letters do not. Only a manual run waits - fast, skip and a hop asked not to be held up.
                if (prepared != null && prepared.Pauses.Count > 0 && mode == VNRunMode.Manual && !hopToChoice)
                {
                    PlayPreparedInstant(text, cps);
                    return;
                }

                ResolveTyping();
                PlayLineSfx(currentNode, SfxAt.End, 0);
                ScheduleContinuation();
                return;
            }

            deps.Voices?.Begin(currentNode != null ? currentNode.speaker : null,
                               currentNode != null ? currentNode.role : VNSpeakerRole.Unknown,
                               prepared != null ? prepared.Plain : text, VoiceEmotion(currentNode, cues));
            typing = true;
            deps.View?.NotifyBusy(true);
            if (typingCts != null) typingCts.Cancel();
            typingCts = new CancellationTokenSource();
            if (prepared != null)
            {
                PlayPreparedTyping(text, cps, typingCts.Token, generation, prepared.Plain.Length).Forget();
                return;
            }
            PlayTyping(text, cps, typingCts.Token, generation, text.Length).Forget();
        }

        /// <summary>
        /// A format-2 line typed through its markup map: the pace counts visible characters only, so a tag costs
        /// nothing, and the two event lists - pause and inline sfx - fire at their plain index.
        /// </summary>
        private async UniTaskVoid PlayPreparedTyping(string text, float cps, CancellationToken ct, int gen, int length)
        {
            var line = prepared;
            try
            {
                await Typewriter.PlayPrepared(
                    line,
                    TargetText,
                    cps,
                    Clamp(SettingsNow().autoReadDelaySeconds, VNDefaults.ReadDelayMin, VNDefaults.ReadDelayMax),
                    mode == VNRunMode.Fast || mode == VNRunMode.SkipUnseen ? VNDefaults.FastMultiplier : 1f,
                    ct,
                    revealed =>
                    {
                        if (gen != generation) return;
                        deps.Voices?.OnCharacter(revealed);
                        PlaySfxAtChar(line, revealed);
                        if (revealed >= length) TypingRevealed();
                    });
            }
            catch (OperationCanceledException) { return; }
            catch (Exception e)
            {
                VNLog.Warn(logArea, "typewriter failed: " + e.Message);
            }
            if (gen != generation || disposed) return;
            typing = false;
            ResolveTyping();
            PlayLineSfx(currentNode, SfxAt.End, 0);
            ScheduleContinuation();
        }

        /// <summary>
        /// The instant reveal with pauses kept: the whole line is painted at once, then the authored waits run.
        /// A click finishes it early, because the player is still the one who decides to move on.
        /// </summary>
        private void PlayPreparedInstant(string text, float cps)
        {
            var line = prepared;
            typing = true;
            deps.View?.NotifyBusy(true);
            if (typingCts != null) typingCts.Cancel();
            typingCts = new CancellationTokenSource();
            PlayPreparedWaits(line, typingCts.Token, generation, text).Forget();
        }

        private async UniTaskVoid PlayPreparedWaits(VNPreparedLine line, CancellationToken ct, int gen, string text)
        {
            try
            {
                await Typewriter.PlayPrepared(
                    line, TargetText, 0f, 0f, 1f, ct,
                    revealed =>
                    {
                        if (gen != generation) return;
                        PlaySfxAtChar(line, revealed);
                    });
            }
            catch (OperationCanceledException) { return; }
            catch (Exception e)
            {
                VNLog.Warn(logArea, "pause run failed: " + e.Message);
            }
            if (gen != generation || disposed) return;
            typing = false;
            ResolveTyping();
            PlayLineSfx(currentNode, SfxAt.End, 0);
            ScheduleContinuation();
        }

        /// <summary>The inline <c>&lt;sfx:cue&gt;</c> events that belong to one revealed character count.</summary>
        private void PlaySfxAtChar(VNPreparedLine line, int revealedPlainCount)
        {
            var player = deps.LineSfx;
            if (player == null || line == null || line.Sfx.Count == 0) return;
            var act = deps.Registry != null ? deps.Registry.Act : null;
            for (var i = 0; i < line.Sfx.Count; i++)
            {
                var e = line.Sfx[i];
                if (e.AfterPlainIndex != revealedPlainCount || string.IsNullOrEmpty(e.Cue)) continue;
                var row = act != null ? act.AudioCue(e.Cue) : null;
                if (row == null)
                {
                    WarnOnce("cue:" + e.Cue,
                             "E-CUE-NOSUCH: inline sfx '" + e.Cue + "' is not a key of the act audioCues table - silence");
                    continue;
                }
                player.Play(e.Cue, row.defaultVolume);
            }
        }

        private async UniTaskVoid PlayTyping(string text, float cps, CancellationToken ct, int gen, int length)
        {
            try
            {
                await Typewriter.Play(
                    text,
                    TargetText,
                    cps,
                    Clamp(SettingsNow().autoReadDelaySeconds, VNDefaults.ReadDelayMin, VNDefaults.ReadDelayMax),
                    mode == VNRunMode.Fast || mode == VNRunMode.SkipUnseen ? VNDefaults.FastMultiplier : 1f,
                    0,
                    ct,
                    // The reading pause that follows the last character is a pause, not unfinished text. Once the
                    // sentence is on screen the line counts as done, otherwise that pause swallows the next click
                    // as a "finish the reveal" press on text the player has already read.
                    revealed =>
                    {
                        if (gen != generation) return;
                        // The blips ride the very hook that painted the letter, so sound and glyph cannot drift
                        // apart - the player hears exactly the characters appearing on screen.
                        deps.Voices?.OnCharacter(revealed);
                        if (revealed >= length) TypingRevealed();
                    });
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception e)
            {
                VNLog.Warn(logArea, "typewriter failed: " + e.Message);
            }
            if (gen != generation || disposed) return;
            typing = false;
            ResolveTyping();
            ScheduleContinuation();
        }

        private void TypingRevealed()
        {
            if (!typing) return;
            typing = false;
            deps.Voices?.End();
            ResolveTyping();
        }

        private void ResolveTyping()
        {
            if (typingResolved) return;
            typingResolved = true;
            deps.View?.NotifyBusy(false);
            deps.View?.NotifyTypingFinished();
        }

        private float CpsFor(VNStageCues cues)
        {
            // The switch on the settings page is the player talking, the cue on the node is the author talking,
            // and a reader who asked for the whole line at once is not served by either of them being slow.
            if (SettingsNow().instantText) return 0f;
            var cps = cues != null && cues.typingSpeed > 0f ? cues.typingSpeed : SettingsNow().textSpeedCps;
            if (float.IsNaN(cps) || float.IsInfinity(cps)) return 0f;
            // The bottom of the slider is a request, not a speed: what the player means by zero or by the two
            // per cent crawl left over from the old range is "no typewriter at all", and 0 makes StartTyping take
            // the instant path. Anything above the floor is clamped to the readable band.
            if (cps < VNDefaults.TextCpsMin) return 0f;
            return Clamp(cps, VNDefaults.TextCpsMin, VNDefaults.TextCpsMax);
        }

        /// <summary>
        /// Fast and skip never animate the typewriter - a player who asked to move on must not be held by the
        /// character counter. The same holds for one hop-to-choice, which never shows a node anyway.
        /// </summary>
        private bool IsInstantText()
        {
            return hopToChoice || mode == VNRunMode.Fast || mode == VNRunMode.SkipUnseen;
        }

        private float ScreenTextSeconds(VNStageCues cues)
        {
            if (cues != null && cues.holdSeconds > 0f) return cues.holdSeconds;
            return Clamp(SettingsNow().autoReadDelaySeconds * 6f, 1f, 8f);
        }

        // ------------------------------------------------------------------ continuation

        private void ScheduleContinuation()
        {
            if (finished || choicePending || miniGamePending) return;
            switch (mode)
            {
                case VNRunMode.Auto:
                {
                    var settings = SettingsNow();
                    var hold = currentCues != null && currentCues.holdSeconds > 0f
                        ? currentCues.holdSeconds
                        : Clamp(settings.autoReadDelaySeconds, VNDefaults.ReadDelayMin, VNDefaults.ReadDelayMax);
                    var wait = Clamp(settings.autoNodeDelaySeconds, VNDefaults.AutoDelayMin, VNDefaults.AutoDelayMax) + hold;
                    Schedule(wait);
                    break;
                }
                case VNRunMode.SkipUnseen:
                    Schedule(VNDefaults.SkipStepSeconds);
                    break;
                default:
                    break;
            }
        }

        /// <summary>True for the modes that walk the story without being told to, auto and skip.</summary>
        private static bool WalksByItself(VNRunMode runMode)
        {
            return runMode == VNRunMode.Auto || runMode == VNRunMode.SkipUnseen;
        }

        private void Schedule(float seconds)
        {
            BeginGeneration();
            Delay(seconds, generation).Forget();
        }

        private async UniTaskVoid Delay(float seconds, int gen)
        {
            try
            {
                await UniTask.Delay(
                    TimeSpan.FromSeconds(Math.Max(0f, seconds)),
                    DelayType.UnscaledDeltaTime,
                    PlayerLoopTiming.Update,
                    pendingCts.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            if (gen != generation || disposed) return;
            if (finished || choicePending || miniGamePending) return;
            if (deps.Input != null && deps.Input.CaptureUiOnly)
            {
                // A modal stole the screen while the countdown ran. Auto and skip must come back on their own
                // once it closes - silently returning here left the story frozen in auto after one trip to the
                // settings, which reads as "auto is broken".
                if (WalksByItself(mode)) Schedule(VNDefaults.UiWaitSeconds);
                return;
            }
            AdvanceCurrent();
        }

        private void BeginGeneration()
        {
            generation++;
            if (pendingCts != null) pendingCts.Cancel();
            pendingCts = new CancellationTokenSource();
            // A live typewriter belongs to the generation that started it. Without this cancel the old task
            // keeps painting its sentence letter by letter on top of the line the player is now shown, which is
            // what happened when a choice was taken while the menu line was still animating.
            if (typingCts != null) typingCts.Cancel();
            deps.Voices?.End();
        }

        private void CancelPendingTimers()
        {
            generation++;
            if (pendingCts != null) pendingCts.Cancel();
            if (typingCts != null) typingCts.Cancel();
            // Anything that steers the machine by hand (jump, restore, hop) also ends an in-flight hop - and the
            // blips under it, or a restore would leave a half-spoken line still ticking away over the new one.
            deps.Voices?.End();
            typing = false;
            // The HUD chevron and the busy flag follow the typing state, so a hand-steered line has to release
            // them too - a jump that left IsBusy true made the game look frozen while it was waiting for a click.
            ResolveTyping();
            hopToChoice = false;

            // A puzzle panel that outlived the node which opened it is a dead screen: its button now talks to a
            // caller that no longer exists, so the player is stuck under it until they find the Esc key. The
            // pending flag goes first - the close reports failure, and that report must not walk the new state on.
            if (miniGamePending)
            {
                miniGamePending = false;
                clock.SetPaused(VNRuntimeClock.PauseSource.MiniGame, false);
                deps.MiniGames?.Cancel();
            }
        }

        // ------------------------------------------------------------------ mini-games

        private void RunMiniGame(VNNode node, VNStageCues cues)
        {
            var id = MiniGameId(node, cues);
            if (string.IsNullOrEmpty(id))
            {
                VNLog.Warn(logArea, "mini-game node '" + node.id + "' carries no id, skipping");
                AdvanceCurrent();
                return;
            }

            var host = deps.MiniGames;
            if (host == null)
            {
                VNLog.Warn(logArea, "no IVNMiniGameHost wired, mini-game '" + id + "' skipped");
                flags.SetText(VNDefaults.MiniGameFlagPrefix + id, "skipped");
                AdvanceCurrent();
                return;
            }
            if (!host.Has(id))
            {
                VNLog.Warn(logArea, "mini-game '" + id + "' is not registered with the host, skipping");
                flags.SetText(VNDefaults.MiniGameFlagPrefix + id, "unknown");
                AdvanceCurrent();
                return;
            }

            miniGamePending = true;
            clock.SetPaused(VNRuntimeClock.PauseSource.MiniGame, true);
            // The host owns the screen: MiniGameStubHost raises its own modal panel in ModalLayer, so there is
            // deliberately no second placeholder on the dialogue side and no event for one to subscribe to.
            host.Launch(id, completed => OnMiniGameCompleted(id, completed));
        }

        private void OnMiniGameCompleted(string id, bool success)
        {
            if (!miniGamePending) return;
            miniGamePending = false;
            clock.SetPaused(VNRuntimeClock.PauseSource.MiniGame, false);
            flags.Set(VNDefaults.MiniGameFlagPrefix + id, success);
            flags.Inc(VNDefaults.MiniGameFlagPrefix + id + ".plays", 1L);
            AdvanceCurrent();
        }

        private static string MiniGameId(VNNode node, VNStageCues cues)
        {
            if (cues != null && !string.IsNullOrEmpty(cues.miniGameId)) return cues.miniGameId;
            if (node != null && !string.IsNullOrEmpty(node.targetBranchId)) return node.targetBranchId;
            return node != null ? node.id : null;
        }

        // ------------------------------------------------------------------ gates and modes

        /// <summary>9.5: a non-empty conditionExpr that evaluates false hides the node entirely.</summary>
        private bool PassesGate(VNNode node)
        {
            var expression = node.conditionExpr;
            if (string.IsNullOrEmpty(expression))
            {
                // A conditional marker with no bound expression cannot be judged: the importer lists it.
                if (node.kind == VNNodeKind.Conditional) return false;
                return true;
            }
            var result = evaluator.Evaluate(expression, this);
            return result;
        }

        /// <summary>
        /// What the current mode walks past. A hop to the next choice swallows everything except the beats the
        /// player asked to stop on; skip takes the read-already rule unless the settings say otherwise.
        /// Menu, mini-game and title card never get swallowed - they are where a skip stops by contract.
        /// </summary>
        private bool IsSkippedByMode(VNNode node)
        {
            if (node == null) return false;
            if (node.kind == VNNodeKind.Menu || node.kind == VNNodeKind.MiniGame || node.kind == VNNodeKind.ScreenText)
                return false;
            if (hopToChoice) return true;
            if (mode != VNRunMode.SkipUnseen) return false;
            return SettingsNow().skipAlsoUnread || IsSeen(node.id);
        }

        /// <summary>Spacer and structural nodes never stop the reader; empty lines are dropped too.</summary>
        private bool IsAutoSkippable(VNNode node)
        {
            switch (node.kind)
            {
                case VNNodeKind.Blank:
                case VNNodeKind.Unknown:
                case VNNodeKind.SceneTitle:
                case VNNodeKind.BranchTitle:
                case VNNodeKind.GlossaryEntry:
                case VNNodeKind.Conditional:
                    return true;
                case VNNodeKind.Menu:
                case VNNodeKind.MiniGame:
                    return false;
                default:
                    return string.IsNullOrEmpty(LocalizedText(node));
            }
        }

        // ------------------------------------------------------------------ text and speakers

        private string LocalizedText(VNNode node)
        {
            var settings = SettingsNow();
            if (settings.devShowKeys && !string.IsNullOrEmpty(node.id)) return node.id;

            var localizer = deps.Localizer;
            if (localizer != null && !string.IsNullOrEmpty(node.id))
            {
                if (localizer.TryGet(node.id, out var byId) && !string.IsNullOrEmpty(byId)) return byId;
            }

            if (node.kind == VNNodeKind.Menu) return node.menuPrompt ?? node.text ?? string.Empty;
            return node.text ?? string.Empty;
        }

        private string ResolveSpeaker(VNNode node)
        {
            if (node.kind != VNNodeKind.Dialogue && node.kind != VNNodeKind.InnerVoice) return null;

            // Format 2: the plate is the second of the three answers, so it is read from the resolved line, not
            // from node.speaker - node.speaker holds the canonical voice, which must never paint a name.
            if (node.v2 != null)
            {
                var answer = currentSpeaker != null && ReferenceEquals(currentNode, node)
                    ? currentSpeaker
                    : Speakers().Resolve(node, false);
                var key = answer != null ? answer.PlateLabelKey : null;
                if (!string.IsNullOrEmpty(key))
                {
                    var named = KeyText(key);
                    if (!string.IsNullOrEmpty(named)) return named;
                }
                if (answer != null && !string.IsNullOrEmpty(answer.PlateLabel)) return answer.PlateLabel;
                if (answer != null && string.IsNullOrEmpty(answer.LabelLayer)) return null;
                // No label at all: the role plate below is the format-1 answer and the right one here too.
            }

            var localizer = deps.Localizer;
            if (!string.IsNullOrEmpty(node.speaker) && localizer != null)
            {
                var name = localizer.SpeakerDisplayName(node.speaker);
                if (!string.IsNullOrEmpty(name)) return name;
            }
            if (!string.IsNullOrEmpty(node.speaker)) return node.speaker;

            switch (node.role)
            {
                case VNSpeakerRole.Player: return KeyText(VNDefaults.KeySpeakerPlayer);
                case VNSpeakerRole.InnerVoice: return KeyText(VNDefaults.KeySpeakerInnerVoice);
                case VNSpeakerRole.System: return KeyText(VNDefaults.KeySpeakerSystem);
                default: return null;
            }
        }

        private string OptionText(VNNode menu, int index, VNMenuOption option)
        {
            if (option == null) return string.Empty;
            var localizer = deps.Localizer;
            if (localizer != null)
            {
                if (!string.IsNullOrEmpty(option.id) && localizer.TryGet(option.id, out var byId) && !string.IsNullOrEmpty(byId))
                    return byId;
                if (!string.IsNullOrEmpty(option.label) && localizer.TryGet(option.label, out var byLabel) && !string.IsNullOrEmpty(byLabel))
                    return byLabel;
            }
            if (!string.IsNullOrEmpty(option.label)) return option.label;
            return KeyText(VNDefaults.KeyChoicesHint) + " " + (index + 1).ToString(CultureInfo.InvariantCulture);
        }

        private string KeyText(string key)
        {
            var localizer = deps.Localizer;
            if (localizer == null) return string.Empty;
            return localizer.Get(key) ?? string.Empty;
        }

        private VNBacklogEntry RebuildEntry(string nodeId)
        {
            var registry = deps.Registry;
            var node = registry != null ? registry.GetNode(nodeId) : null;
            if (node == null) return null;
            return new VNBacklogEntry
            {
                nodeId = nodeId,
                speakerName = ResolveSpeaker(node),
                text = LocalizedText(node),
                kind = node.kind
            };
        }

        // ------------------------------------------------------------------ input commands

        private void OnInputCommand(VNCommand command)
        {
            switch (command)
            {
                case VNCommand.Advance:
                    Advance();
                    break;
                case VNCommand.ToggleAuto:
                    SetMode(mode == VNRunMode.Auto ? VNRunMode.Manual : VNRunMode.Auto);
                    break;
                case VNCommand.ToggleSkip:
                    SetMode(mode == VNRunMode.SkipUnseen ? VNRunMode.Manual : VNRunMode.SkipUnseen);
                    break;
                case VNCommand.SkipHoldStart:
                    SetSkipHeld(true);
                    break;
                case VNCommand.SkipHoldEnd:
                    SetSkipHeld(false);
                    break;
                case VNCommand.SkipToChoice:
                    SkipToNextChoice();
                    break;
                case VNCommand.ToggleFast:
                    SetMode(mode == VNRunMode.Fast ? VNRunMode.Manual : VNRunMode.Fast);
                    break;
                case VNCommand.QuickSave:
                    QuickSave();
                    break;
                case VNCommand.QuickLoad:
                    QuickLoad();
                    break;
                default:
                    // OpenMenu/CloseMenu/Backlog/Glossary/Settings/HideUi/Navigate belong to the UI screens.
                    break;
            }
        }

        private void OnInputChoice(int index)
        {
            if (choicePending) Choose(index);
        }

        /// <summary>Writes the quickslot; warns once when the save layer is not wired.</summary>
        public void QuickSave()
        {
            var save = deps.Save;
            if (save == null)
            {
                WarnOnce("no-save", "QuickSave without ISaveService");
                return;
            }
            var slot = save.QuicksaveSlotId;
            if (string.IsNullOrEmpty(slot))
            {
                WarnOnce("no-quicksave-slot", "ISaveService.QuicksaveSlotId is empty");
                return;
            }
            if (save.Save(slot, CaptureState()))
            {
                VNLog.Info(logArea, "quicksaved to " + slot);
                deps.View?.Notify("ui.toast.saved");
            }
            else deps.View?.Notify("ui.toast.save_failed");
        }

        /// <summary>Reads the quickslot; a broken one only warns, the current state stays on screen.</summary>
        public void QuickLoad()
        {
            // Loading replaces the whole session under the player's feet: an open save, settings or pause screen
            // keeps showing a state that no longer exists, and a mini-game panel stays on top of the new line.
            // Saving is still allowed - it changes nothing on screen - so a quick save from the pause menu works.
            if (deps.Input != null && deps.Input.CaptureUiOnly)
            {
                WarnOnce("quickload-modal", "QuickLoad refused: a screen owns the input, close it first");
                return;
            }
            var save = deps.Save;
            if (save == null)
            {
                WarnOnce("no-save", "QuickLoad without ISaveService");
                return;
            }
            var slot = save.QuicksaveSlotId;
            if (string.IsNullOrEmpty(slot))
            {
                WarnOnce("no-quicksave-slot", "ISaveService.QuicksaveSlotId is empty");
                return;
            }
            if (!save.TryLoad(slot, out var state))
            {
                VNLog.Warn(logArea, "quickload failed from " + slot);
                deps.View?.Notify("ui.toast.load_failed");
                return;
            }
            RestoreState(state);
            deps.View?.Notify("ui.toast.loaded");
        }

        // ------------------------------------------------------------------ autosave

        private void Autosave(bool force)
        {
            var save = deps.Save;
            if (save == null) return;
            // A hop crosses dozens of branches; saving each one would only bury the real landing point, which
            // SkipToNextChoice writes with force once the walk stops.
            if (hopToChoice && !force) return;
            var slot = save.AutosaveSlotId;
            if (string.IsNullOrEmpty(slot))
            {
                WarnOnce("no-autosave-slot", "ISaveService.AutosaveSlotId is empty");
                return;
            }
            var key = (currentNode != null ? currentNode.id : currentBranch != null ? currentBranch.id : "start") + "|" + nodeIndexInBranch;
            if (!force && string.Equals(key, lastAutosaveKey, StringComparison.Ordinal)) return;
            lastAutosaveKey = key;
            if (save.Save(slot, CaptureState())) VNLog.Info(logArea, "autosaved at " + key);
        }

        // ------------------------------------------------------------------ settings and language

        private VNSettings SettingsNow()
        {
            var store = deps.Settings;
            var settings = store != null ? store.Current : null;
            return settings ?? DefaultSettings;
        }

        private static readonly VNSettings DefaultSettings = new VNSettings();

        private VNLanguage LanguageNow()
        {
            var localizer = deps.Localizer;
            if (localizer != null) return localizer.Language;
            return SettingsNow().language;
        }

        private void OnSettingsChanged(VNSettings settings)
        {
            if (settings == null) return;
            history.Resize(Clamp(settings.backlogMaxEntries, VNDefaults.BacklogMin, VNDefaults.BacklogMax));
            ApplyVolumes(settings);
            if (deps.Localizer != null && deps.Localizer.Language != settings.language) deps.Localizer.SetLanguage(settings.language);
        }

        private void ApplyVolumes(VNSettings s)
        {
            var audio = deps.Audio;
            if (audio == null) return;
            audio.SetBusVolume(VNAudioBus.Master, Clamp(s.masterVolume, 0f, 1f));
            audio.SetBusVolume(VNAudioBus.Music, Clamp(s.musicVolume, 0f, 1f));
            audio.SetBusVolume(VNAudioBus.Ambience, Clamp(s.ambienceVolume, 0f, 1f));
            audio.SetBusVolume(VNAudioBus.Sfx, Clamp(s.sfxVolume, 0f, 1f));
            audio.SetBusVolume(VNAudioBus.Voice, Clamp(s.voiceVolume, 0f, 1f));
        }

        /// <summary>Re-reads the on-screen line when the tables switch language (definition of done 5).</summary>
        private void OnLanguageChanged(VNLanguage language)
        {
            if (currentNode == null || currentBranch == null) return;
            var text = LocalizedText(currentNode);
            currentText = text;
            EmitNode(currentNode, currentCues, text);
        }

        // ------------------------------------------------------------------ helpers

        private VNBranchDef ResolveBranch(VNDataRegistry registry, VNGameState state)
        {
            if (!string.IsNullOrEmpty(state.branchId))
            {
                var byId = registry.GetBranch(state.branchId);
                if (byId != null) return byId;
            }
            if (!string.IsNullOrEmpty(state.nodeId))
            {
                var node = registry.GetNode(state.nodeId);
                var parsed = new VNNodeId(state.nodeId);
                var byNode = registry.GetBranch(parsed.BranchId);
                if (byNode != null && IndexOf(byNode, state.nodeId) >= 0) return byNode;
                if (node != null) return FindBranchOf(registry, node, state.nodeId);
            }
            return null;
        }

        private static VNBranchDef FindBranchOf(VNDataRegistry registry, VNNode node, string nodeId)
        {
            var parsed = new VNNodeId(nodeId);
            var direct = registry.GetBranch(parsed.BranchId);
            if (direct != null && IndexOf(direct, nodeId) >= 0) return direct;

            var scenes = registry.Scenes;
            for (var s = 0; s < scenes.Count; s++)
            {
                var branches = scenes[s].branches;
                if (branches == null) continue;
                for (var b = 0; b < branches.Count; b++)
                {
                    var branch = branches[b];
                    if (branch == null || branch.nodes == null) continue;
                    for (var i = 0; i < branch.nodes.Count; i++)
                    {
                        var n = branch.nodes[i];
                        if (n == node) return branch;
                        if (n != null && string.Equals(n.id, nodeId, StringComparison.Ordinal)) return branch;
                    }
                }
            }
            return null;
        }

        private static int IndexOf(VNBranchDef branch, string nodeId)
        {
            if (branch == null || branch.nodes == null || string.IsNullOrEmpty(nodeId)) return -1;
            for (var i = 0; i < branch.nodes.Count; i++)
            {
                var node = branch.nodes[i];
                if (node != null && string.Equals(node.id, nodeId, StringComparison.Ordinal)) return i;
            }
            return -1;
        }

        private void MarkSeen(VNNode node)
        {
            if (node != null) MarkSeenRaw(node.id);
        }

        private void MarkSeenRaw(string nodeId)
        {
            if (string.IsNullOrEmpty(nodeId) || seen.Contains(nodeId)) return;
            seen.Add(nodeId);
            seenOrder.Add(nodeId);
            flags.Set(VNDefaults.SeenFlagPrefix + nodeId, true);
        }

        // IConditionSource --------------------------------------------------

        bool IConditionSource.IsSeen(string nodeId) => IsSeen(nodeId);

        bool IConditionSource.TryFlag(string name, out VNConditionValue value)
        {
            if (flags.TryGet(name, out var stored))
            {
                value = ToCondition(stored);
                return true;
            }
            value = default;
            return false;
        }

        int IConditionSource.ChosenIndex(string menuId)
        {
            if (string.IsNullOrEmpty(menuId)) return -1;
            if (!flags.TryGet(VNDefaults.ChosenFlagPrefix + menuId, out var v)) return -1;
            if (v.kind == VNFlagKind.Bool) return v.boolValue ? 0 : -1;
            var n = v.AsNumber();
            if (double.IsNaN(n) || n < 0) return -1;
            return (int)n;
        }

        bool IConditionSource.WasChosen(string menuId) => ((IConditionSource)this).ChosenIndex(menuId) >= 0;

        private static VNConditionValue ToCondition(VNFlagValue v)
        {
            switch (v.kind)
            {
                case VNFlagKind.Bool: return VNConditionValue.From(v.boolValue);
                case VNFlagKind.Int: return VNConditionValue.From((double)v.intValue);
                case VNFlagKind.Float: return VNConditionValue.From(v.floatValue);
                case VNFlagKind.Str: return VNConditionValue.FromText(v.AsText());
                default: return VNConditionValue.Nothing();
            }
        }

        private void WarnOnce(string key, string message)
        {
            if (warnedKeys.Count > 64 || warnedKeys.Contains(key)) return;
            warnedKeys.Add(key);
            VNLog.Warn(logArea, message);
        }

        private static float Clamp(float value, float lo, float hi)
        {
            if (value < lo) return lo;
            return value > hi ? hi : value;
        }

        private static int Clamp(int value, int lo, int hi)
        {
            if (value < lo) return lo;
            return value > hi ? hi : value;
        }

        /// <summary>Stops timers and unsubscribes from every service this runtime listened to.</summary>
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            CancelPendingTimers();
            if (deps.Settings != null) deps.Settings.Changed -= OnSettingsChanged;
            if (deps.Localizer != null) deps.Localizer.LanguageChanged -= OnLanguageChanged;
            if (deps.Input != null)
            {
                deps.Input.Command -= OnInputCommand;
                deps.Input.ChoiceSelected -= OnInputChoice;
                deps.Input.Disable();
            }
        }
    }
}
