// REZONANCE VN ENGINE - the format-2 text markup helper (Docs/ACT_FORMAT_V2.md section 7).
// One whitelist, three outputs: a TMP render string, a stripped plain string and a visible-index map that ties
// them together. The rules the spec pins: the journal, the replica search, the localization keys, the typing
// speed and the voice score all read the PLAIN string, while the screen reads the RENDERED one; a tag is zero
// typed characters; <pause> survives instantText; the total pause of one line never exceeds five seconds.
// Everything unknown is dropped (with a single log line), never rendered literally - TMP would print the tag.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Rezonance.VN.Core
{
    /// <summary>One <pause> event: after this many plain characters, wait this many seconds.</summary>
    public struct VNMarkupPause
    {
        public int AfterPlainIndex;
        public float Seconds;
    }

    /// <summary>One inline <sfx:cue> event: after this many plain characters, play this cue key.</summary>
    public struct VNMarkupSfx
    {
        public int AfterPlainIndex;
        public string Cue;
    }

    /// <summary>Everything the engine and the typewriter need to know about one marked-up line.</summary>
    public sealed class VNPreparedLine
    {
        public string Original = string.Empty;
        public string Plain = string.Empty;
        public string Rendered = string.Empty;
        /// <summary>[i] = how many characters of Rendered are visible once i plain characters are shown. Length = Plain.Length + 1.</summary>
        public int[] PlainToRenderedVisible = new[] { 0 };
        public List<VNMarkupPause> Pauses = new List<VNMarkupPause>();
        public List<VNMarkupSfx> Sfx = new List<VNMarkupSfx>();
        public float ShakeSeconds;
        public int GlitchCount;
        public bool HasMarkup;

        /// <summary>Sum of the pause events; already capped at five seconds per line by the parser.</summary>
        public float TotalPauseSeconds
        {
            get
            {
                var t = 0f;
                for (var i = 0; i < Pauses.Count; i++) t += Pauses[i].Seconds;
                return t;
            }
        }

        /// <summary>Seconds the instant reveal must still wait for: the pauses. Zero means the legacy instant path.</summary>
        public float InstantRevealDelaySeconds => TotalPauseSeconds;

        public int RenderedVisibleLength => PlainToRenderedVisible[PlainToRenderedVisible.Length - 1];
    }

    /// <summary>Whitelist markup parser. Pure string work - it runs in tests with no scene and no player loop.</summary>
    public static class VNTextMarkup
    {
        /// <summary>Default length of a bare <c>&lt;pause&gt;</c> tag, matching the spec example of 350 ms.</summary>
        public const float DefaultPauseSeconds = 0.35f;

        /// <summary>Spec ceiling: all pauses of one line together never exceed this many seconds.</summary>
        public const float MaxPausePerLineSeconds = 5f;

        public const float DefaultShakeSeconds = 0.4f;
        public const float MinShakeSeconds = 0.05f;
        public const float MaxShakeSeconds = 2f;
        public const int DefaultGlitchCount = 2;
        public const int MinGlitchCount = 1;
        public const int MaxGlitchCount = 8;
        public const int MinSizePercent = 50;
        public const int MaxSizePercent = 250;

        /// <summary>
        /// Resolves the TMP face name for <c>&lt;mono&gt;</c> when the project carries the font; null drops the
        /// tag (the line stays readable in the regular face). Bound by the presentation layer, the parser itself
        /// never touches Resources.
        /// </summary>
        public static Func<string> MonoFontNameProvider;

        private static readonly HashSet<string> loggedUnknown = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>True when the string carries at least one whitelisted mark; cheap guard for the hot path.</summary>
        public static bool MayContainMarkup(string text)
        {
            return !string.IsNullOrEmpty(text) && (text.IndexOf('<') >= 0 || text.IndexOf("[[", StringComparison.Ordinal) >= 0);
        }

        /// <summary>Stripped plain text - what the journal, the search, the voice and the l10n keys must see.</summary>
        public static string Strip(string text)
        {
            if (!MayContainMarkup(text)) return text ?? string.Empty;
            return Prepare(text, null).Plain;
        }

        /// <summary>Parses one line. knownCues may be null (cue validity unchecked); never throws.</summary>
        public static VNPreparedLine Prepare(string text, Func<string, bool> knownCues)
        {
            var line = new VNPreparedLine { Original = text ?? string.Empty };
            if (!MayContainMarkup(line.Original))
            {
                line.Plain = line.Original;
                line.Rendered = line.Original;
                line.PlainToRenderedVisible = BuildIdentityMap(line.Original.Length);
                return line;
            }

            line.HasMarkup = true;
            var plain = new StringBuilder(line.Original.Length);
            var rendered = new StringBuilder(line.Original.Length + 16);
            var map = new List<int>(line.Original.Length + 2) { 0 };
            var visible = 0;
            var s = line.Original;
            var i = 0;

            while (i < s.Length)
            {
                var c = s[i];
                if (c == '<')
                {
                    var close = NextTagEnd(s, i);
                    if (close < 0)
                    {
                        EmitChar(plain, rendered, map, ref visible, c);
                        i++;
                        continue;
                    }
                    var body = s.Substring(i + 1, close - i - 1).Trim();
                    i = close + 1;
                    ApplyTag(body, plain, rendered, map, ref visible, line, s, plain.Length, knownCues);
                    // map tracks the plain length, and tags never add plain characters: the visible count after
                    // the tag belongs to the next plain character, so seal the current one here.
                    Seal(map, plain.Length, visible);
                    continue;
                }
                if (c == '[' && i + 1 < s.Length && s[i + 1] == '[')
                {
                    var end = s.IndexOf("]]", i + 2, StringComparison.Ordinal);
                    if (end < 0)
                    {
                        WarnOnce("unclosed-bracket", "E-MARKUP-UNCLOSED: '[[' without ']]' - printed as text");
                        EmitChar(plain, rendered, map, ref visible, c);
                        i++;
                        continue;
                    }
                    // Remark / whisper: italic on screen, plain in the journal, brackets nowhere.
                    rendered.Append("<i>");
                    var inner = s.Substring(i + 2, end - i - 2);
                    AppendAsText(inner, plain, rendered, map, ref visible);
                    rendered.Append("</i>");
                    i = end + 2;
                    continue;
                }
                EmitChar(plain, rendered, map, ref visible, c);
                i++;
            }

            Seal(map, plain.Length, visible);
            TrimPauses(line);

            line.Plain = plain.ToString();
            line.Rendered = rendered.ToString();
            line.PlainToRenderedVisible = map.ToArray();
            return line;
        }

        // ------------------------------------------------------------------ tag application

        private static void ApplyTag(string body, StringBuilder plain, StringBuilder rendered, List<int> map,
                                     ref int visible, VNPreparedLine line, string source, int plainIndex,
                                     Func<string, bool> knownCues)
        {
            var closing = body.Length > 0 && body[0] == '/';
            var name = (closing ? body.Substring(1) : body).Trim();
            string arg = null;
            var sep = name.IndexOfAny(new[] { '=', ':' });
            if (sep >= 0)
            {
                arg = name.Substring(sep + 1).Trim();
                name = name.Substring(0, sep).Trim().ToLowerInvariant();
            }
            else name = name.ToLowerInvariant();

            switch (name)
            {
                case "b": case "i": case "u": case "s":
                    rendered.Append(closing ? "</" + name + ">" : "<" + name + ">");
                    return;
                case "size":
                    if (closing) { rendered.Append("</size>"); return; }
                    int pct;
                    if (arg != null && int.TryParse(arg, NumberStyles.Integer, CultureInfo.InvariantCulture, out pct))
                    {
                        pct = VNV2Parse.ClampInt(pct, MinSizePercent, MaxSizePercent);
                        rendered.Append("<size=").Append(pct.ToString(CultureInfo.InvariantCulture)).Append("%>");
                    }
                    else WarnOnce("size", "E-MARKUP-*: <size> without a number - tag dropped");
                    return;
                case "c": case "color":
                    if (closing) { rendered.Append("</color>"); return; }
                    var hex = arg != null && arg.Length > 0 && arg[0] == '#' ? arg.Substring(1) : arg;
                    if (IsHex(hex)) rendered.Append("<color=#").Append(hex).Append('>');
                    else WarnOnce("color", "E-MARKUP-COLOR: <c> without a #rrggbb value - tag dropped");
                    return;
                case "mono":
                    var face = MonoFontNameProvider != null ? MonoFontNameProvider() : null;
                    if (!string.IsNullOrEmpty(face)) rendered.Append(closing ? "</font>" : "<font=\"" + face + "\">");
                    else if (!closing) WarnOnce("mono", "<mono> dropped: no mono TMP font is bound");
                    return;
                case "pause":
                    float seconds;
                    if (!TryPauseSeconds(arg, out seconds)) WarnOnce("pause", "E-MARKUP-*: <pause> with an unreadable length - default used");
                    line.Pauses.Add(new VNMarkupPause { AfterPlainIndex = plainIndex, Seconds = seconds });
                    return;
                case "shake":
                    float sh;
                    if (arg == null || !TrySeconds(arg, out sh)) sh = DefaultShakeSeconds;
                    line.ShakeSeconds = Math.Max(line.ShakeSeconds, Clamp(sh, MinShakeSeconds, MaxShakeSeconds));
                    return;
                case "glitch":
                    int gl;
                    if (arg == null || !int.TryParse(arg, NumberStyles.Integer, CultureInfo.InvariantCulture, out gl)) gl = DefaultGlitchCount;
                    line.GlitchCount = Math.Max(line.GlitchCount, VNV2Parse.ClampInt(gl, MinGlitchCount, MaxGlitchCount));
                    return;
                case "sfx":
                    if (string.IsNullOrEmpty(arg)) { WarnOnce("sfx", "E-MARKUP-*: <sfx> without a cue key - tag dropped"); return; }
                    if (knownCues != null && !knownCues(arg))
                    {
                        WarnOnce("sfx:" + arg, "E-CUE-NOSUCH: '<sfx:" + arg + "' is not a key of the act audioCues table - tag dropped");
                        return;
                    }
                    line.Sfx.Add(new VNMarkupSfx { AfterPlainIndex = plainIndex, Cue = arg });
                    return;
                case "ruby":
                    // TMP has no furigana layout: the annotation renders as a small raised tail after the
                    // previous word. It is visible on screen only - plain text and voice never see it.
                    if (!string.IsNullOrEmpty(arg))
                    {
                        rendered.Append("<size=60%><voffset=25%> ").Append(EscapeTiny(arg)).Append("</voffset></size>");
                        visible += AnnotationVisibleChars(arg);
                    }
                    return;
                default:
                    WarnOnce("unknown:" + name, "E-MARKUP-UNKNOWN: tag '<" + body + "' is not on the whitelist - dropped");
                    return;
            }
        }

        /// <summary>Visible TMP characters the annotation contributes: its length plus the inserted space.</summary>
        private static int AnnotationVisibleChars(string arg)
        {
            return arg.Length + 1;
        }

        private static string EscapeTiny(string arg)
        {
            // The annotation is content, not markup: strip any nested angle sequence inside it.
            var sb = new StringBuilder(arg.Length);
            var depth = 0;
            for (var i = 0; i < arg.Length; i++)
            {
                var c = arg[i];
                if (c == '<') depth++;
                else if (c == '>') { if (depth > 0) depth--; }
                else if (depth == 0) sb.Append(c);
            }
            return sb.ToString();
        }

        // ------------------------------------------------------------------ helpers

        private static void EmitChar(StringBuilder plain, StringBuilder rendered, List<int> map, ref int visible, char c)
        {
            plain.Append(c);
            rendered.Append(c);
            visible++;
            EnsureMapLength(map, plain.Length, visible);
        }

        /// <summary>Appends a run of text (inside [[...]]) to both views without re-scipping it for tags.</summary>
        private static void AppendAsText(string run, StringBuilder plain, StringBuilder rendered, List<int> map, ref int visible)
        {
            for (var i = 0; i < run.Length; i++)
            {
                var c = run[i];
                if (c == '<')
                {
                    // Brackets content is remark text; a tag inside it is not whitelisted (nesting is forbidden),
                    // so the angle bracket is printed as itself.
                    plain.Append(c); rendered.Append("<lt>");
                    visible++;
                    EnsureMapLength(map, plain.Length, visible);
                    continue;
                }
                plain.Append(c);
                rendered.Append(c);
                visible++;
                EnsureMapLength(map, plain.Length, visible);
            }
        }

        private static void EnsureMapLength(List<int> map, int plainLength, int visible)
        {
            while (map.Count <= plainLength) map.Add(visible);
            map[plainLength] = visible;
        }

        private static void Seal(List<int> map, int plainLength, int visible)
        {
            while (map.Count <= plainLength) map.Add(visible);
            map[plainLength] = visible;
        }

        private static int[] BuildIdentityMap(int length)
        {
            var m = new int[length + 1];
            for (var i = 0; i <= length; i++) m[i] = i;
            return m;
        }

        private static int NextTagEnd(string s, int from)
        {
            var end = s.IndexOf('>', from + 1);
            if (end < 0) return -1;
            // A '>' inside the argument (rare) is accepted; a '<' before the '>' means this is no tag at all.
            for (var i = from + 1; i < end; i++)
                if (s[i] == '<') return -1;
            return end;
        }

        private static bool TryPauseSeconds(string arg, out float seconds)
        {
            if (string.IsNullOrEmpty(arg)) { seconds = DefaultPauseSeconds; return true; }
            var ok = TrySeconds(arg, out seconds);
            if (!ok) seconds = DefaultPauseSeconds;
            return ok;
        }

        /// <summary>Accepts "350ms", "1.2s" and a bare number of seconds.</summary>
        private static bool TrySeconds(string raw, out float seconds)
        {
            seconds = 0f;
            if (string.IsNullOrEmpty(raw)) return false;
            var t = raw.Trim().ToLowerInvariant();
            double value;
            if (t.EndsWith("ms", StringComparison.Ordinal))
            {
                if (!double.TryParse(t.Substring(0, t.Length - 2), NumberStyles.Float, CultureInfo.InvariantCulture, out value)) return false;
                seconds = (float)(value / 1000.0);
                return true;
            }
            if (t.EndsWith("s", StringComparison.Ordinal))
            {
                if (!double.TryParse(t.Substring(0, t.Length - 1), NumberStyles.Float, CultureInfo.InvariantCulture, out value)) return false;
                seconds = (float)value;
                return true;
            }
            if (!double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out value)) return false;
            seconds = (float)value;
            return true;
        }

        /// <summary>Drops pause events past the five-seconds-per-line budget and trims the last one to fit.</summary>
        private static void TrimPauses(VNPreparedLine line)
        {
            var left = MaxPausePerLineSeconds;
            for (var i = line.Pauses.Count - 1; i >= 0; i--)
            {
                var p = line.Pauses[i];
                if (p.Seconds <= 0f || float.IsNaN(p.Seconds)) { line.Pauses.RemoveAt(i); continue; }
                if (p.Seconds >= left)
                {
                    if (left <= 0f) { line.Pauses.RemoveAt(i); continue; }
                    p.Seconds = left;
                    line.Pauses[i] = p;
                    left = 0f;
                }
                else left -= p.Seconds;
            }
        }

        private static float Clamp(float value, float lo, float hi)
        {
            if (value < lo) return lo;
            return value > hi ? hi : value;
        }

        private static bool IsHex(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            if (s.Length != 3 && s.Length != 4 && s.Length != 6 && s.Length != 8) return false;
            for (var i = 0; i < s.Length; i++)
            {
                var c = s[i];
                var ok = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                if (!ok) return false;
            }
            return true;
        }

        private static void WarnOnce(string identity, string message)
        {
            if (loggedUnknown.Contains(identity)) return;
            if (loggedUnknown.Count > 128) return;
            loggedUnknown.Add(identity);
            VNLog.Warn("markup", message);
        }

        /// <summary>Test seam: forget the one-per-tag warnings (the self-tests run the same samples twice).</summary>
        public static void ResetWarningCache()
        {
            loggedUnknown.Clear();
        }
    }
}
