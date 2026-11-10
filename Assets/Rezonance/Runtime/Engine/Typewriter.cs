// REZONANCE VN ENGINE - character reveal for TMP text.
// Driven as a UniTask loop: no per-character allocation (the visible window moves through one string
// assignment) and punctuation holds of 0.25 * autoReadDelaySeconds. A Mono coroutine fallback runs only
// when the caller passed a MonoBehaviour and UniTask is unavailable at runtime.
using System;
using System.Collections;
using Cysharp.Threading.Tasks;
using Rezonance.VN.Core;
using TMPro;
using UnityEngine;

namespace Rezonance.VN.Engine
{
    /// <summary>Progressive text reveal helper. Static so the runtime needs no scene object of its own.</summary>
    public static class Typewriter
    {
        private const int PunctuationBudget = 4;

        /// <summary>Em dash, the long pause mark in the source.</summary>
        public const char Dash = '\u2014';

        /// <summary>Vertical ellipsis.</summary>
        public const char Ellipsis = '\u2026';

        /// <summary>True when the character makes the reader pause.</summary>
        public static bool IsPauseChar(char c)
        {
            return c == '.' || c == ',' || c == ':' || c == ';' || c == '!' || c == '?' || c == Dash || c == Ellipsis;
        }

        /// <summary>
        /// Reveals <paramref name="content"/> one character at a time inside <paramref name="target"/>.
        /// Completion (natural, cancelled or instant) resolves the returned task.
        /// </summary>
        /// <param name="content">Full localized line.</param>
        /// <param name="target">TMP component to reveal; null = timing only, nothing is painted.</param>
        /// <param name="cps">Characters per second; zero or negative means instant.</param>
        /// <param name="readDelay">Base reading delay, scaled by punctuation.</param>
        /// <param name="speedMultiplier">Fast mode multiplier from the runtime.</param>
        /// <param name="startVisible">How many characters start already shown (resuming a partial reveal).</param>
        /// <param name="ct">Cancellation from the owning node; the text stays where it was left.</param>
        /// <param name="onChar">Optional per-character hook for SFX; may be null.</param>
        public static async UniTask Play(
            string content,
            TMP_Text target,
            float cps,
            float readDelay,
            float speedMultiplier,
            int startVisible,
            System.Threading.CancellationToken ct,
            Action<int> onChar = null)
        {
            var length = content != null ? content.Length : 0;
            var revealed = Clamp(startVisible, 0, length);

            if (target != null)
            {
                // Paint the line, then cap it. The order matters twice over: a cap without the new text would
                // reveal the previous line, and a host that resets the window on assignment would otherwise
                // show the finished sentence for the first frame of every reveal.
                if (target.text != content) target.text = content;
                target.maxVisibleCharacters = revealed;
            }

            if (string.IsNullOrEmpty(content)) return;

            if (cps <= 0f || speedMultiplier <= 0f || ct.IsCancellationRequested)
            {
                ShowAll(target, content);
                return;
            }

            var lastApplied = revealed;

            var baseStep = 1f / cps;
            var punctuation = 0;
            var punctuationSeconds = 0f;
            var nextStep = baseStep;
            var elapsed = 0f;
            var lastTime = Time.unscaledTime;

            while (!ct.IsCancellationRequested && revealed < length)
            {
                var now = Time.unscaledTime;
                var frame = now - lastTime;
                // Tabbed-out frames are skipped by the player, not paid for by the text.
                if (frame > 0.25f) frame = baseStep;
                lastTime = now;
                elapsed += frame * speedMultiplier;

                while (elapsed >= nextStep && revealed < length && !ct.IsCancellationRequested)
                {
                    elapsed -= nextStep;
                    var c = content[revealed];
                    revealed++;
                    onChar?.Invoke(revealed);

                    nextStep = baseStep;
                    if (IsPauseChar(c) && punctuation < PunctuationBudget)
                    {
                        punctuation++;
                        var scaled = readDelay * VNDefaults.PunctuationHoldScale;
                        if (scaled > 0f) punctuationSeconds += scaled;
                        nextStep += scaled;
                    }
                }

                if (target != null && revealed != lastApplied)
                {
                    target.maxVisibleCharacters = revealed;
                    lastApplied = revealed;
                }

                if (revealed >= length) break;
                await UniTask.Yield(PlayerLoopTiming.Update, ct);
            }

            // The reading hold is cancelled together with the node, so it only matters on the natural path.
            var tail = punctuationSeconds - elapsed;
            if (tail > 0f && !ct.IsCancellationRequested)
            {
                await UniTask.Delay(TimeSpan.FromSeconds(tail), DelayType.UnscaledDeltaTime, PlayerLoopTiming.Update, ct);
            }
            ShowAll(target, content);
        }

        /// <summary>
        /// Format-2 reveal of one marked-up line. The pace is counted in plain characters - a tag costs the
        /// reader nothing - while the window moves over the rendered string, so the colors and the glitch arrive
        /// with the syllable they belong to. Authored &lt;pause&gt; beats are paid at their plain index and share
        /// the fast-mode multiplier; a click cancels the token and the line stops where it stands.
        /// cps zero or negative paints the whole line first and then runs only the waits, which is what the
        /// "text at once" switch asks for: the words arrive together, the pauses still separate them.
        /// </summary>
        public static async Cysharp.Threading.Tasks.UniTask PlayPrepared(
            VNPreparedLine line,
            TMP_Text target,
            float cps,
            float readDelay,
            float speedMultiplier,
            System.Threading.CancellationToken ct,
            Action<int> onChar = null)
        {
            if (line == null) return;
            var plain = line.Plain ?? string.Empty;
            var rendered = line.Rendered ?? string.Empty;
            var length = plain.Length;

            if (target != null)
            {
                // Same order as Play: the new text first, then the window, or the previous line flashes.
                if (target.text != rendered) target.text = rendered;
                target.maxVisibleCharacters = VisibleOf(line, 0);
            }

            if (length == 0)
            {
                await FlushPauses(line, 0, speedMultiplier, ct);
                return;
            }

            if (cps <= 0f || speedMultiplier <= 0f || ct.IsCancellationRequested)
            {
                ShowAll(target, rendered);
                await FlushPauses(line, length, speedMultiplier, ct);
                return;
            }

            var revealed = 0;
            var lastApplied = VisibleOf(line, 0);
            var pausesRun = 0;

            var baseStep = 1f / cps;
            var punctuation = 0;
            var punctuationSeconds = 0f;
            var nextStep = baseStep;
            var elapsed = 0f;
            var lastTime = Time.unscaledTime;

            while (!ct.IsCancellationRequested && revealed < length)
            {
                var now = Time.unscaledTime;
                var frame = now - lastTime;
                if (frame > 0.25f) frame = baseStep;
                lastTime = now;
                elapsed += frame * speedMultiplier;

                while (elapsed >= nextStep && revealed < length && !ct.IsCancellationRequested)
                {
                    elapsed -= nextStep;
                    var c = plain[revealed];
                    revealed++;
                    onChar?.Invoke(revealed);

                    nextStep = baseStep;
                    if (IsPauseChar(c) && punctuation < PunctuationBudget)
                    {
                        punctuation++;
                        var scaled = readDelay * VNDefaults.PunctuationHoldScale;
                        if (scaled > 0f) punctuationSeconds += scaled;
                        nextStep += scaled;
                    }
                }

                if (target != null && revealed != lastApplied)
                {
                    target.maxVisibleCharacters = VisibleOf(line, revealed);
                    lastApplied = revealed;
                }

                if (revealed >= length) break;

                // An authored beat sits between characters, so it is paid in the middle of the line, unlike the
                // reader's punctuation hold, which stays a tail and is spent once at the end exactly as Play does.
                pausesRun = await FlushPauses(line, revealed, speedMultiplier, ct, pausesRun);
                if (ct.IsCancellationRequested) break;

                await UniTask.Yield(PlayerLoopTiming.Update, ct);
            }

            if (ct.IsCancellationRequested) return;

            // The reading hold is cancelled together with the node, so it only matters on the natural path.
            var tail = punctuationSeconds - elapsed;
            if (tail > 0f)
            {
                await UniTask.Delay(TimeSpan.FromSeconds(tail / speedMultiplier),
                                    DelayType.UnscaledDeltaTime, PlayerLoopTiming.Update, ct);
            }

            // A beat written after the last character is paid while the finished line stands on screen, so the
            // auto-advance waits for it the way the reader does.
            ShowAll(target, rendered);
            await FlushPauses(line, length, speedMultiplier, ct, pausesRun);
        }

        /// <summary>
        /// Waits out every pause whose plain index the reveal has reached. Returns how many of the line's pauses
        /// are spent, so the caller can call it again without paying a beat twice.
        /// </summary>
        private static async Cysharp.Threading.Tasks.UniTask<int> FlushPauses(
            VNPreparedLine line, int revealed, float speedMultiplier, System.Threading.CancellationToken ct,
            int alreadyRun = 0)
        {
            if (line == null || line.Pauses == null || ct.IsCancellationRequested) return alreadyRun;
            var multiplier = speedMultiplier > 0f ? speedMultiplier : 1f;
            var run = alreadyRun;
            while (run < line.Pauses.Count && line.Pauses[run].AfterPlainIndex <= revealed)
            {
                var seconds = line.Pauses[run].Seconds / multiplier;
                run++;
                if (seconds <= 0f) continue;
                await UniTask.Delay(TimeSpan.FromSeconds(seconds),
                                    DelayType.UnscaledDeltaTime, PlayerLoopTiming.Update, ct);
                if (ct.IsCancellationRequested) return run;
            }
            return run;
        }

        /// <summary>How much of the rendered string is visible once this many plain characters are shown.</summary>
        private static int VisibleOf(VNPreparedLine line, int plainIndex)
        {
            var map = line.PlainToRenderedVisible;
            if (map == null || map.Length == 0) return 0;
            var i = Clamp(plainIndex, 0, map.Length - 1);
            return Clamp(map[i], 0, (line.Rendered ?? string.Empty).Length);
        }

        /// <summary>Instantly finishes a line already being revealed.</summary>
        public static void Finish(TMP_Text target, string content)
        {
            ShowAll(target, content);
        }

        /// <summary>
        /// Coroutine variant for hosts that drive presentation from a MonoBehaviour.
        /// Same pacing rules as <see cref="Play"/>; stop it by calling <see cref="Finish"/>.
        /// </summary>
        public static IEnumerator PlayCoroutine(
            string content,
            TMP_Text target,
            float cps,
            float readDelay,
            float speedMultiplier,
            System.Threading.CancellationToken ct)
        {
            if (string.IsNullOrEmpty(content) || cps <= 0f)
            {
                ShowAll(target, content);
                yield break;
            }

            // Same paint-then-cap order as Play, for the same reason: the window closes over the new line.
            if (target != null) target.text = content;
            var length = content.Length;
            var revealed = 0;
            if (target != null) target.maxVisibleCharacters = 0;
            var baseStep = 1f / cps;
            var punctuation = 0;
            var nextStep = baseStep;
            var elapsed = 0f;
            var lastTime = Time.unscaledTime;

            while (revealed < length && !ct.IsCancellationRequested)
            {
                var now = Time.unscaledTime;
                var frame = now - lastTime;
                if (frame > 0.25f) frame = baseStep;
                lastTime = now;
                elapsed += frame * speedMultiplier;

                while (elapsed >= nextStep && revealed < length)
                {
                    elapsed -= nextStep;
                    var c = content[revealed];
                    revealed++;
                    nextStep = baseStep;
                    if (IsPauseChar(c) && punctuation < PunctuationBudget)
                    {
                        punctuation++;
                        nextStep += readDelay * VNDefaults.PunctuationHoldScale;
                    }
                }

                if (target != null) target.maxVisibleCharacters = revealed;
                yield return null;
            }

            ShowAll(target, content);
        }

        private static void ShowAll(TMP_Text target, string content)
        {
            if (target == null) return;
            if (!string.IsNullOrEmpty(content)) target.text = content;
            target.maxVisibleCharacters = content != null ? content.Length : 0;
        }

        private static int Clamp(int value, int lo, int hi)
        {
            if (value < lo) return lo;
            return value > hi ? hi : value;
        }
    }
}
