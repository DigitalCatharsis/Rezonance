// REZONANCE VN ENGINE - interface sound feedback (UI module).
// The UI never references the presentation module, so every cue leaves through one delegate the
// composition root binds to the Sfx bus. Silence is the default: without Bind() every call is a no-op,
// which keeps the headless tests and the bare scenes free of audio warnings.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Rezonance.VN.Core;

namespace Rezonance.VN.UI
{
    /// <summary>Static sink for interface cues; the cue ids are the sfx_* keys of ARCHITECTURE.md 8.</summary>
    public static class UiSounds
    {
        /// <summary>Log area tag.</summary>
        public const string Area = "sound";

        public const string CueClick = "sfx_ui_click";
        public const string CueHover = "sfx_ui_hover";
        public const string CueBack = "sfx_ui_back";
        public const string CueOpen = "sfx_ui_open";
        public const string CueClose = "sfx_ui_close";
        public const string CueChoose = "sfx_ui_choose";
        public const string CueConfirm = "sfx_ui_confirm";
        public const string CueError = "sfx_ui_error";
        public const string CuePage = "sfx_ui_page";
        public const string CueToggleOn = "sfx_ui_toggle_on";
        public const string CueToggleOff = "sfx_ui_toggle_off";
        public const string CueAdvance = "sfx_text_advance";
        public const string CueScreenText = "sfx_screen_text";

        /// <summary>Two identical cues nearer than this are one press, not two (a click that also advances).</summary>
        public const float RepeatGuardSeconds = 0.045f;

        private static readonly Dictionary<string, float> lastPlayed = new Dictionary<string, float>(StringComparer.Ordinal);
        private static Action<string> sink;

        /// <summary>Set false from a test or a debug overlay to mute the interface without touching the bus level.</summary>
        public static bool Enabled = true;

        /// <summary>Number of cues handed to the sink since the last Bind (diagnostics and self-tests).</summary>
        public static int PlayedCount { get; private set; }

        /// <summary>
        /// Installs the player. The composition root passes "cue id on the Sfx bus" to something that can play it;
        /// null returns to silence.
        /// </summary>
        public static void Bind(Action<string> playCue)
        {
            sink = playCue;
            PlayedCount = 0;
            lastPlayed.Clear();
        }

        /// <summary>True once a sink is installed - the boot report uses it to say whether the UI has a voice.</summary>
        public static bool IsBound => sink != null;

        /// <summary>Plays one cue; swallowed silently when nothing is bound, disabled or inside the repeat guard.</summary>
        public static void Play(string cueId)
        {
            if (sink == null || !Enabled || string.IsNullOrEmpty(cueId)) return;
            var now = Time.unscaledTime;
            if (lastPlayed.TryGetValue(cueId, out var last) && now - last < RepeatGuardSeconds) return;
            lastPlayed[cueId] = now;
            try
            {
                sink(cueId);
                PlayedCount++;
            }
            catch (Exception e)
            {
                // A cue is never worth a broken click: the press still does its job, the sound is dropped.
                VNLog.Warn(Area, "ui sound '" + cueId + "' failed: " + e.Message);
            }
        }

        public static void Click() => Play(CueClick);
        public static void Hover() => Play(CueHover);
        public static void Open() => Play(CueOpen);
        public static void Close() => Play(CueClose);
        public static void Back() => Play(CueBack);
        public static void Choose() => Play(CueChoose);
        public static void Confirm() => Play(CueConfirm);
        public static void Error() => Play(CueError);
        public static void Page() => Play(CuePage);
        public static void Advance() => Play(CueAdvance);
        public static void ScreenText() => Play(CueScreenText);

        /// <summary>Checkbox feedback: the two states must not sound identical or the player cannot hear the switch.</summary>
        public static void Toggle(bool on) => Play(on ? CueToggleOn : CueToggleOff);

        /// <summary>
        /// Chooses the cue a toast deserves. Failure rows carry the "_failed" suffix of the ui.toast.* canon, so the
        /// bad-news click can be told apart without the callers having to say which kind they are sending.
        /// </summary>
        public static void Toast(string localizationKey)
        {
            if (!string.IsNullOrEmpty(localizationKey) && localizationKey.EndsWith("_failed", StringComparison.Ordinal))
                Error();
            else Confirm();
        }

        /// <summary>Attaches the hover blip to a control; idempotent.</summary>
        public static UiHoverSound EnsureHover(GameObject target, string cueId = null)
        {
            if (target == null) return null;
            var sound = target.GetComponent<UiHoverSound>();
            if (sound == null) sound = target.AddComponent<UiHoverSound>();
            if (!string.IsNullOrEmpty(cueId)) sound.CueId = cueId;
            return sound;
        }

        /// <summary>
        /// Attaches the click blip to a hand-built button so it sounds like the ones UIBuilder makes. Idempotent,
        /// and the hover blip comes with it: a control the player can click is a control they can point at.
        /// </summary>
        public static UiButtonSound EnsureClick(GameObject target, string cueId = null)
        {
            if (target == null) return null;
            EnsureHover(target);
            var sound = target.GetComponent<UiButtonSound>();
            if (sound == null) sound = target.AddComponent<UiButtonSound>();
            if (!string.IsNullOrEmpty(cueId)) sound.CueId = cueId;
            return sound;
        }

        /// <summary>
        /// Gives a slider the single commit blip at the end of a drag. UGUI's Slider exposes no drag-end event,
        /// so this listens to the pointer beside it; the drag itself deliberately stays quiet.
        /// </summary>
        public static UiSliderCommitSound EnsureSliderCommit(GameObject target)
        {
            if (target == null) return null;
            EnsureHover(target);
            var sound = target.GetComponent<UiSliderCommitSound>();
            if (sound == null) return target.AddComponent<UiSliderCommitSound>();
            return sound;
        }

        /// <summary>Drops the sink and the counters; used by the teardown path of the integration tests.</summary>
        public static void Unbind()
        {
            sink = null;
            lastPlayed.Clear();
            PlayedCount = 0;
        }
    }

    /// <summary>
    /// Plays one cue when the pointer enters the object it sits on. Keyboard and gamepad focus stay silent on
    /// purpose: a tabbed menu would otherwise rattle on every arrow press.
    /// </summary>
    public sealed class UiHoverSound : MonoBehaviour, IPointerEnterHandler
    {
        /// <summary>Cue played on pointer enter; empty falls back to the hover blip.</summary>
        public string CueId = UiSounds.CueHover;

        void IPointerEnterHandler.OnPointerEnter(PointerEventData eventData)
        {
            UiSounds.Play(string.IsNullOrEmpty(CueId) ? UiSounds.CueHover : CueId);
        }
    }

    /// <summary>
    /// Plays the click cue of a button that was built by hand instead of through UIBuilder. It listens to the
    /// pointer rather than to Button.onClick, so a control wired somewhere else cannot lose its sound and one
    /// press can never produce two: the engine-side advance uses a different cue.
    /// </summary>
    public sealed class UiButtonSound : MonoBehaviour, IPointerClickHandler
    {
        /// <summary>Cue played on click; empty falls back to the plain interface click.</summary>
        public string CueId = UiSounds.CueClick;

        void IPointerClickHandler.OnPointerClick(PointerEventData eventData)
        {
            // A greyed-out control must stay silent: it did nothing, so it must not sound like it did.
            var selectable = GetComponent<Selectable>();
            if (selectable != null && !selectable.interactable) return;
            UiSounds.Play(string.IsNullOrEmpty(CueId) ? UiSounds.CueClick : CueId);
        }
    }

    /// <summary>
    /// One blip when a slider handle is released after a drag that actually moved the value. Dragging itself is
    /// silent on purpose: a sound per pixel is noise, and the player was watching the number change anyway.
    /// </summary>
    public sealed class UiSliderCommitSound : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        /// <summary>Cue played on release; empty falls back to the plain interface click.</summary>
        public string CueId = UiSounds.CueClick;

        private float startValue;
        private bool moved;

        void IBeginDragHandler.OnBeginDrag(PointerEventData eventData)
        {
            var slider = GetComponent<Slider>();
            startValue = slider != null ? slider.value : 0f;
            moved = false;
        }

        void IDragHandler.OnDrag(PointerEventData eventData)
        {
            moved = true;
        }

        void IEndDragHandler.OnEndDrag(PointerEventData eventData)
        {
            if (!moved) return;
            moved = false;
            var slider = GetComponent<Slider>();
            if (slider != null && Mathf.Approximately(slider.value, startValue)) return;
            UiSounds.Play(string.IsNullOrEmpty(CueId) ? UiSounds.CueClick : CueId);
        }
    }
}
