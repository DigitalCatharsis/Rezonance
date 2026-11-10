// REZONANCE VN ENGINE - new Input System adapter (ARCHITECTURE.md 9.7).
// Only UnityEngine.InputSystem is used; legacy UnityEngine.Input is disabled in this project.
// Actions are built in code so the bindings match the table exactly and live in one readable place.
using System;
using System.Collections.Generic;
using Rezonance.VN.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace Rezonance.VN.Engine
{
    /// <summary>Keyboard/mouse/touch front-end that raises logical <see cref="VNCommand"/> values only.</summary>
    public sealed class VNInput : IVNInput
    {
        private const string Area = "Input";
        private const int MaxChoiceDigit = 9;

        private readonly List<InputAction> actions = new List<InputAction>(16);
        private readonly Dictionary<Key, VNCommand> keyCommands = new Dictionary<Key, VNCommand>(24);

        private InputAction advanceAction;
        private InputAction chooseAction;
        private InputAction navigateAction;
        private InputAction pointerAction;

        private bool enabled;
        private bool disposed;
        private bool captureUiOnly;
        private int choiceCount;
        private int lastNavigateIndex;

        /// <inheritdoc/>
        public event Action<VNCommand> Command;

        /// <inheritdoc/>
        public event Action<int> ChoiceSelected;

        /// <inheritdoc/>
        public event Action<Vector2> PointerDelta;

        /// <inheritdoc/>
        public bool CaptureUiOnly
        {
            get => captureUiOnly;
            set => captureUiOnly = value;
        }

        /// <inheritdoc/>
        public int ChoiceCount
        {
            get => choiceCount;
            set => choiceCount = value < 0 ? 0 : value;
        }

        /// <summary>Builds the bindings; nothing is polled until <see cref="Enable"/> is called.</summary>
        public VNInput()
        {
            // Advance: Space / Enter / left mouse button; tap on touch devices.
            advanceAction = Create("Advance", InputActionType.Button);
            advanceAction.AddBinding("<Keyboard>/space");
            advanceAction.AddBinding("<Keyboard>/enter");
            advanceAction.AddBinding("<Keyboard>/numpadEnter");
            advanceAction.AddBinding("<Mouse>/leftButton");
            advanceAction.AddBinding("<Touchscreen>/primaryTouch/press");
            advanceAction.performed += OnAdvance;

            // Choose: digits 1..9. Clicks on options are handled by the UI, which calls runtime.Choose itself.
            chooseAction = Create("Choose", InputActionType.Button);
            for (var d = 1; d <= MaxChoiceDigit; d++)
            {
                chooseAction.AddBinding("<Keyboard>/digit" + d);
                chooseAction.AddBinding("<Keyboard>/numpad" + d);
            }
            chooseAction.performed += OnChoose;

            navigateAction = Create("Navigate", InputActionType.PassThrough);
            navigateAction.AddBinding("<Keyboard>/upArrow");
            navigateAction.AddBinding("<Keyboard>/downArrow");
            navigateAction.AddBinding("<Keyboard>/leftArrow");
            navigateAction.AddBinding("<Keyboard>/rightArrow");
            navigateAction.performed += OnNavigate;

            pointerAction = Create("Pointer", InputActionType.PassThrough);
            pointerAction.AddBinding("<Mouse>/scroll");
            pointerAction.AddBinding("<Touchscreen>/primaryTouch/delta");
            pointerAction.performed += OnPointer;

            // One key per command; modifiers get both halves.
            Bind(VNCommand.ToggleAuto, Key.LeftCtrl, Key.RightCtrl);
            Bind(VNCommand.ToggleFast, Key.F);
            Bind(VNCommand.OpenMenu, Key.Escape, Key.Tab);
            Bind(VNCommand.QuickSave, Key.F5);
            Bind(VNCommand.QuickLoad, Key.F9);
            Bind(VNCommand.OpenBacklog, Key.H);
            Bind(VNCommand.OpenGlossary, Key.J);
            Bind(VNCommand.OpenSettings, Key.F1);
            Bind(VNCommand.HideUi, Key.Period);
            Bind(VNCommand.OpenHelp, Key.Slash);
            Bind(VNCommand.SkipToChoice, Key.Backspace);
            BindHold(VNCommand.SkipHoldStart, VNCommand.SkipHoldEnd, Key.LeftShift, Key.RightShift);
        }

        /// <inheritdoc/>
        public void Enable()
        {
            if (disposed || enabled) return;
            enabled = true;
            for (var i = 0; i < actions.Count; i++) actions[i].Enable();
            VNLog.Info(Area, "input enabled");
        }

        /// <inheritdoc/>
        public void Disable()
        {
            if (!enabled) return;
            enabled = false;
            for (var i = 0; i < actions.Count; i++) actions[i].Disable();
            VNLog.Info(Area, "input disabled");
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Disable();
            for (var i = 0; i < actions.Count; i++)
            {
                var action = actions[i];
                action.performed -= OnAdvance;
                action.performed -= OnChoose;
                action.performed -= OnNavigate;
                action.performed -= OnPointer;
                action.Dispose();
            }
            actions.Clear();
            keyCommands.Clear();
            Command = null;
            ChoiceSelected = null;
            PointerDelta = null;
        }

        // ------------------------------------------------------------------ callbacks

        private void OnAdvance(InputAction.CallbackContext ctx)
        {
            // A click that lands on a button, slider or any other UI graphic must not turn the page: the
            // graphic's own handler reacts to it and doing both would run the action twice. Keys and gamepad
            // buttons are not pointers, so they are never filtered - reading the pointer position for them too
            // is what made Space do nothing right after a mouse click, because the cursor stayed on the story
            // box and the press looked like another click on it.
            if (IsPointerControl(ctx.control))
            {
                if (IsPointerOverUi()) return;
            }
            else if (TextEntryFocused())
            {
                // Space belongs to the word the player is typing, not to the page.
                return;
            }
            Emit(VNCommand.Advance);
        }

        /// <summary>
        /// True while a text-entry field owns the keyboard - the search box in «Журнал» and «Глоссарий». Typed
        /// letters belong to that field, and without this gate they belonged to the game as well: the h inside a
        /// word opened the backlog, the f flipped the pace, Ctrl switched the keyboard layout and toggled Auto
        /// in the same breath, backspace hopped the story to the next question, and a digit answered a menu the
        /// player could not even see behind the panel. Escape still gets through, because a player who wants out
        /// of a field must not be trapped in it.
        /// </summary>
        private static bool TextEntryFocused()
        {
            var es = EventSystem.current;
            if (es == null) return false;
            var go = es.currentSelectedGameObject;
            if (go == null || !go.activeInHierarchy) return false;
            var tmp = go.GetComponent<TMPro.TMP_InputField>();
            if (tmp != null) return tmp.isActiveAndEnabled && tmp.isFocused;
            var legacy = go.GetComponent<UnityEngine.UI.InputField>();
            return legacy != null && legacy.isActiveAndEnabled && legacy.isFocused;
        }

        /// <summary>Commands that keep working while a text field has the keyboard.</summary>
        private static bool SurvivesTextEntry(VNCommand command)
        {
            switch (command)
            {
                case VNCommand.OpenMenu:
                case VNCommand.CloseMenu:
                    // Escape and Tab: leave the field, leave the panel.
                    return true;
                case VNCommand.SkipHoldEnd:
                    // A release has to reach the runtime even when the press was swallowed, or the skip mode
                    // the player never asked for would never be given back.
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>
        /// The text-entry rule as a pure function, so the self tests can check the whole command list without a
        /// live EventSystem and a focused field: everything a player can type into a search box must be off the
        /// command list, and the only keys that stay alive are the ones that mean "let me out".
        /// </summary>
        public static bool CommandSurvivesTextEntry(VNCommand command)
        {
            return SurvivesTextEntry(command);
        }

        /// <summary>True when the control that fired the action belongs to a pointing device.</summary>
        private static bool IsPointerControl(InputControl control)
        {
            var device = control != null ? control.device : null;
            return device is Mouse || device is Pen || device is Touchscreen;
        }

        private void OnChoose(InputAction.CallbackContext ctx)
        {
            var index = ChoiceIndexFromControl(ctx.control);
            if (index < 0) return;
            // Digits typed into the search box are letters, not answers to the question behind the panel.
            if (TextEntryFocused()) return;
            if (captureUiOnly) return;
            if (choiceCount > 0 && index >= choiceCount)
            {
                VNLog.Info(Area, "choice " + (index + 1) + " ignored, only " + choiceCount + " offered");
                return;
            }
            ChoiceSelected?.Invoke(index);
        }

        private void OnNavigate(InputAction.CallbackContext ctx)
        {
            // Arrows move the caret inside a focused field; they must not move the focus behind it.
            if (TextEntryFocused()) return;
            if (captureUiOnly) return;
            var dir = ctx.ReadValue<Vector2>();
            if (Mathf.Abs(dir.y) >= Mathf.Abs(dir.x))
                lastNavigateIndex += dir.y < 0f ? 1 : -1;
            else
                lastNavigateIndex += dir.x < 0f ? -1 : 1;

            var span = choiceCount > 0 ? choiceCount : 1;
            lastNavigateIndex = ((lastNavigateIndex % span) + span) % span;
            Command?.Invoke(VNCommand.Navigate);
        }

        private void OnPointer(InputAction.CallbackContext ctx)
        {
            var value = ctx.ReadValue<Vector2>();
            if (value.sqrMagnitude <= 0.0001f) return;
            PointerDelta?.Invoke(value);
        }

        private void Emit(VNCommand command)
        {
            // A field with the keyboard eats the letter keys; see TextEntryFocused.
            if (!SurvivesTextEntry(command) && TextEntryFocused()) return;
            // While a modal owns input: dialogue commands are dropped and Escape/Tab means "close it".
            if (captureUiOnly)
            {
                if (command == VNCommand.OpenMenu) Command?.Invoke(VNCommand.CloseMenu);
                else if (IsDialogueCommand(command)) { }
                else Command?.Invoke(command);
                return;
            }
            Command?.Invoke(command);
        }

        // ------------------------------------------------------------------ helpers

        /// <summary>Adds one action with the listed keys; the command is raised through <see cref="Emit"/>.</summary>
        private void Bind(VNCommand command, params Key[] keys)
        {
            var action = Create(command.ToString(), InputActionType.Button);
            for (var i = 0; i < keys.Length; i++)
            {
                action.AddBinding("<Keyboard>/" + keys[i]);
                keyCommands[keys[i]] = command;
            }
            action.performed += ctx => Emit(command);
        }

        private InputAction Create(string name, InputActionType type)
        {
            var action = new InputAction(name, type);
            actions.Add(action);
            return action;
        }

        /// <summary>
        /// Two commands on one physical key: the first fires while it is held down, the second the moment it
        /// comes up. Skip has to be a hold, and a release must survive a modal opening in between, or the player
        /// leaves the pause menu still skipping.
        /// </summary>
        private void BindHold(VNCommand down, VNCommand up, params Key[] keys)
        {
            var action = Create(down.ToString(), InputActionType.Button);
            for (var i = 0; i < keys.Length; i++)
            {
                action.AddBinding("<Keyboard>/" + keys[i]);
                keyCommands[keys[i]] = down;
            }
            action.started += ctx => Emit(down);
            action.canceled += ctx => Emit(up);
        }

        /// <summary>Maps "digit4" / "numpad4" to the zero-based option index, -1 when the control is not a digit.</summary>
        private static int ChoiceIndexFromControl(InputControl control)
        {
            if (control == null) return -1;
            var name = control.name;
            if (name == null) return -1;
            for (var i = name.Length - 1; i >= 0 && i >= name.Length - 4; i--)
            {
                var c = name[i];
                if (c < '0' || c > '9') continue;
                var digit = c - '0';
                return digit >= 1 && digit <= MaxChoiceDigit ? digit - 1 : -1;
            }
            return -1;
        }

        private static bool IsDialogueCommand(VNCommand command)
        {
            switch (command)
            {
                case VNCommand.Advance:
                case VNCommand.Choose:
                case VNCommand.ToggleAuto:
                case VNCommand.ToggleSkip:
                case VNCommand.ToggleFast:
                case VNCommand.HideUi:
                case VNCommand.Navigate:
                case VNCommand.SkipHoldStart:
                case VNCommand.SkipToChoice:
                    return true;
                default:
                    // SkipHoldEnd is deliberately missing: a release has to reach the runtime even when a
                    // modal swallowed the press, otherwise the skip mode would never be given back.
                    // OpenHelp is missing for the same reason - the slash key has to keep working over a modal,
                    // because the help screen is where a stuck player looks for the key that gets them out.
                    return false;
            }
        }

        private readonly List<RaycastResult> raycastResults = new List<RaycastResult>(8);
        private PointerEventData raycastData;
        private EventSystem raycastSystem;

        /// <summary>
        /// True when the pointing device currently rests on a raycastable UI graphic. The hit list is rebuilt
        /// for the live pointer position rather than asked from EventSystem.IsPointerOverGameObject(), which
        /// answers from the previous frame: a panel that only just appeared under the cursor, or a button the
        /// cursor reached in the same frame, reported "not over UI" and turned the page behind it.
        /// </summary>
        private bool IsPointerOverUi()
        {
            var es = EventSystem.current;
            if (es == null) return false;
            try
            {
                Vector2 screen;
                var touch = Touchscreen.current;
                if (touch != null && touch.primaryTouch.press.isPressed) screen = touch.primaryTouch.position.ReadValue();
                else
                {
                    var mouse = Mouse.current;
                    if (mouse == null) return false;
                    screen = mouse.position.ReadValue();
                }

                if (raycastData == null || !ReferenceEquals(raycastSystem, es))
                {
                    raycastData = new PointerEventData(es);
                    raycastSystem = es;
                }
                raycastData.position = screen;
                raycastResults.Clear();
                es.RaycastAll(raycastData, raycastResults);
                return raycastResults.Count > 0;
            }
            catch (Exception e)
            {
                // EventSystem can be mid-rebuild; treating it as "not over UI" keeps the story readable.
                VNLog.Warn(Area, "UI hover check failed: " + e.Message);
            }
            return false;
        }
    }
}
