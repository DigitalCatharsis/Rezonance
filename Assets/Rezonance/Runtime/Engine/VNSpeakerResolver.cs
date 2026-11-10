// REZONANCE VN ENGINE - "who speaks", answered three ways at once (Docs/ACT_FORMAT_V2.md sections 6 and 8).
// The voice, the plate label and the face are separate answers: the Operator's line is played by the Operator's
// instrument even while the plate reads "ГОЛОС ЗА СТЕКЛОМ" and the slot holds a silhouette. The order the answer
// is assembled in is fixed by section 8 - explicit field, reveal state, characters table, inheritance from the
// previous line of the same branch, the naming rules, a placeholder - and every line writes which layer won, so
// a decision can be read back from the log instead of guessed from a screenshot.
using System;
using System.Collections.Generic;
using Rezonance.VN.Core;

namespace Rezonance.VN.Engine
{
    /// <summary>One line's answer to the three questions, plus the layer that produced it.</summary>
    public sealed class VNSpeakerAnswer
    {
        /// <summary>Canonical voice id: the instrument key. Never rewritten by a reveal.</summary>
        public string Voice;

        /// <summary>Localization key of the plate label, null when the line carries a literal label.</summary>
        public string PlateLabelKey;

        /// <summary>Plate text as authored; used when PlateLabelKey is absent or the table has no row.</summary>
        public string PlateLabel;

        /// <summary>explicit | reveal | characters | inherit | naming | placeholder.</summary>
        public string LabelLayer = "naming";

        public string FaceLayer = "naming";

        /// <summary>True when the slot must hold the procedural silhouette instead of a face.</summary>
        public bool Silhouette;

        /// <summary>True when the reveal state or the file says no face at all.</summary>
        public bool FaceHidden;

        /// <summary>Explicit art key from the file (face.portrait or an explicit before.face); null = derive.</summary>
        public string FaceKey;

        /// <summary>Face the characters table / reveal state asks for; null when the naming rules decide.</summary>
        public PortraitRef? Face;

        /// <summary>Slot the answer put the face in (None = the naming rules or the overlay choose).</summary>
        public PortraitSlot SlotValue = PortraitSlot.None;

        /// <summary>One readable line for the log: node, three answers, winning layers.</summary>
        public string Trace = string.Empty;
    }

    /// <summary>
    /// Resolves format-2 speaker fields onto the three answers. Holds no state but the inheritance memory of the
    /// last shown line, which is exactly what section 8 layer 4 means.
    /// </summary>
    public sealed class VNSpeakerResolver
    {
        private readonly VNActDataV2 act;
        private readonly IConditionSource source;
        private readonly Dictionary<string, VNSpeakerAnswer> lastByBranch = new Dictionary<string, VNSpeakerAnswer>(StringComparer.Ordinal);
        private readonly HashSet<string> warned = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>Set by the self-tests (and by nobody else in a shipped build) to capture the layer trace.</summary>
        public static bool TraceToLog = true;

        public VNSpeakerResolver(VNActDataV2 act, IConditionSource source)
        {
            this.act = act;
            this.source = source;
        }

        /// <summary>The reveal state of a character id: false = canonical, true = still hidden, null = no reveal row.</summary>
        public bool? IsBeforeReveal(string characterId)
        {
            var row = act != null ? act.Character(characterId) : null;
            return row != null ? IsBeforeReveal(row) : (bool?)null;
        }

        /// <summary>
        /// Reveal state of one cast row: before until reveal.after matches. The four matches the spec allows are
        /// read through the same condition source the DSL uses, so a reveal and a condition can never disagree.
        /// </summary>
        public bool IsBeforeReveal(VNCharacterV2 row)
        {
            if (row == null) return false;
            return IsBeforeReveal(row.reveal);
        }

        /// <summary>Reveal state of an explicit reveal object (a line may override the table).</summary>
        public bool IsBeforeReveal(VNRevealV2 reveal)
        {
            if (reveal == null) return false;
            var after = reveal.after;
            if (after == null || string.IsNullOrEmpty(after.id)) return false;
            return !MatchHappened(after);
        }

        private bool MatchHappened(VNRevealAfterV2 after)
        {
            if (source == null) return false;
            switch ((after.match ?? string.Empty).Trim())
            {
                case "nodeReached":
                    return source.IsSeen(after.id);
                case "flagSeen":
                    return source.TryFlag(after.id, out var value) && value.Truthy();
                case "chosen":
                    return source.WasChosen(after.id);
                case "sceneSeen":
                    return source.TryFlag(VNDefaults.SceneFlagPrefix + after.id, out var scene) && scene.Truthy();
                default:
                    WarnOnce("match:" + after.match,
                             "E-FORMAT: reveal match '" + after.match + "' is not one of nodeReached|flagSeen|chosen|sceneSeen" +
                             " - the character stays unrevealed");
                    return false;
            }
        }

        /// <summary>
        /// Answers one node. The caller has already localized nothing: the label comes back as a key plus the
        /// authored literal, because the plate text belongs to the view and the voice must not wait for it.
        /// commit=false reads the answer without touching the inheritance memory - the backlog and the save
        /// screens re-resolve old lines, and a rebuild must not become the line a later branch inherits from.
        /// </summary>
        public VNSpeakerAnswer Resolve(VNNode node, bool commit = true)
        {
            var answer = new VNSpeakerAnswer();
            var payload = node != null ? node.v2 : null;
            if (payload == null) return answer;

            var speaker = payload.Speaker;
            answer.Voice = !string.IsNullOrEmpty(node.speaker) ? node.speaker : payload.labelRaw;

            var voiceRow = act != null ? act.Character(answer.Voice) : null;
            var labelRow = act != null ? act.Character(payload.labelRaw) : null;
            var row = voiceRow ?? labelRow;

            // Layer 1: the line's own field. reveal:"auto" means the table owns the state, anything else names a
            // row whose state this line plays - that is how a character pretends to be somebody else.
            var reveal = payload.Speaker != null && payload.Speaker.UsesTableReveal
                ? (row != null ? row.reveal : null)
                : ExplicitReveal(payload.labelRaw, speaker.reveal);
            var before = IsBeforeReveal(reveal);

            // ---- the plate
            if (reveal != null && reveal.before != null && !string.IsNullOrEmpty(reveal.before.label))
            {
                if (before)
                {
                    answer.PlateLabel = reveal.before.label;
                    answer.LabelLayer = "reveal";
                }
                else
                {
                    answer.PlateLabelKey = CanonicalLabelKey(row, payload);
                    answer.PlateLabel = payload.labelRaw;
                    answer.LabelLayer = "reveal";
                }
            }
            else if (row != null)
            {
                answer.PlateLabelKey = !string.IsNullOrEmpty(payload.labelKey) ? payload.labelKey : row.nameKey;
                answer.PlateLabel = payload.labelRaw;
                answer.LabelLayer = "characters";
            }
            else if (!string.IsNullOrEmpty(payload.labelRaw) || !string.IsNullOrEmpty(payload.labelKey))
            {
                answer.PlateLabelKey = payload.labelKey;
                answer.PlateLabel = payload.labelRaw;
                answer.LabelLayer = "explicit";
            }
            else if (node.role == VNSpeakerRole.Player || node.role == VNSpeakerRole.InnerVoice ||
                     node.role == VNSpeakerRole.System)
            {
                // No name of its own: the engine's role plate, which is what format 1 already prints.
                answer.LabelLayer = "explicit";
            }
            else
            {
                VNSpeakerAnswer last;
                if (lastByBranch.TryGetValue(BranchKey(node), out last) && last != null &&
                    (!string.IsNullOrEmpty(last.PlateLabel) || !string.IsNullOrEmpty(last.PlateLabelKey)))
                {
                    answer.PlateLabelKey = last.PlateLabelKey;
                    answer.PlateLabel = last.PlateLabel;
                    answer.LabelLayer = "inherit";
                }
                else
                {
                    answer.LabelLayer = "placeholder";
                    WarnOnce("label:" + node.id,
                             "E-SPEAKER-NOSUCH: line '" + node.id + "' names no cast row and carries no label -" +
                             " the plate stays on the role fallback");
                }
            }

            // ---- the face (the voice is never touched from here on)
            var mode = payload.faceMode;
            if (string.Equals(mode, "inherit", StringComparison.Ordinal))
            {
                answer.FaceLayer = "inherit";
                answer.Face = LastFace(node);
            }
            else if (string.Equals(mode, "hide-all", StringComparison.Ordinal) ||
                     (before && reveal != null && reveal.before != null &&
                      string.Equals(reveal.before.face, "none", StringComparison.OrdinalIgnoreCase)))
            {
                answer.FaceHidden = true;
                answer.FaceLayer = "reveal";
            }
            else if (before && reveal != null && reveal.before != null)
            {
                var face = (reveal.before.face ?? "silhouette").Trim();
                answer.FaceLayer = "reveal";
                answer.Slot(row, payload);
                if (string.Equals(face, "silhouette", StringComparison.OrdinalIgnoreCase)) answer.Silhouette = true;
                else if (string.Equals(face, "placeholder", StringComparison.OrdinalIgnoreCase)) answer.FaceKey = null;
                else answer.FaceKey = face;
            }
            else if (!string.IsNullOrEmpty(payload.portraitKey))
            {
                answer.FaceKey = payload.portraitKey;
                answer.FaceLayer = "explicit";
                answer.Slot(row, payload);
            }
            else if (row != null)
            {
                answer.FaceLayer = "characters";
                answer.Slot(row, payload);
                answer.Face = new PortraitRef(row.id, payload.emotion, answer.SlotValue);
            }
            else
            {
                answer.FaceLayer = "naming";
            }

            answer.Trace = "speaker " + node.id + ": voice=" + F(answer.Voice) +
                           " plate=" + F(AnsweredLabel(answer)) + "@" + answer.LabelLayer +
                           " face=" + FaceDescription(answer) + "@" + answer.FaceLayer;

            if (TraceToLog && commit) VNLog.Info("v2", answer.Trace);
            if (commit) Remember(node, answer);
            return answer;
        }

        /// <summary>The label a resolved answer prints once the caller has looked its key up.</summary>
        public static string AnsweredLabel(VNSpeakerAnswer answer)
        {
            if (answer == null) return string.Empty;
            return !string.IsNullOrEmpty(answer.PlateLabel) ? answer.PlateLabel : answer.PlateLabelKey ?? string.Empty;
        }

        private static string FaceDescription(VNSpeakerAnswer answer)
        {
            if (answer == null) return "none";
            if (answer.FaceHidden) return "hidden";
            if (answer.Silhouette) return "silhouette";
            if (!string.IsNullOrEmpty(answer.FaceKey)) return answer.FaceKey;
            if (answer.Face.HasValue) return answer.Face.Value.AssetKey;
            return "naming";
        }

        private VNRevealV2 ExplicitReveal(string labelRaw, string revealWord)
        {
            // An explicit reveal names another cast row: "play this line as that character's state".
            var row = act != null ? act.Character(revealWord) : null;
            if (row != null && row.reveal != null) return row.reveal;
            // "none" (and anything unknown) says this line has no hidden state at all.
            if (string.Equals(revealWord, "none", StringComparison.OrdinalIgnoreCase)) return null;
            WarnOnce("reveal:" + revealWord,
                     "E-SPEAKER-NOSUCH: speaker.reveal '" + (revealWord ?? string.Empty) +
                     "' is neither \"auto\" nor a cast row - the line is played canonically");
            return null;
        }

        private static string CanonicalLabelKey(VNCharacterV2 row, VNNodeV2Payload payload)
        {
            if (payload != null && !string.IsNullOrEmpty(payload.labelKey)) return payload.labelKey;
            return row != null ? row.nameKey : null;
        }

        private static string BranchKey(VNNode node)
        {
            var id = node != null ? node.id : null;
            if (string.IsNullOrEmpty(id)) return string.Empty;
            return new VNNodeId(id).BranchId;
        }

        private void Remember(VNNode node, VNSpeakerAnswer answer)
        {
            lastByBranch[BranchKey(node)] = answer;
        }

        private PortraitRef? LastFace(VNNode node)
        {
            VNSpeakerAnswer last;
            return lastByBranch.TryGetValue(BranchKey(node), out last) ? last.Face : (PortraitRef?)null;
        }

        private void WarnOnce(string identity, string message)
        {
            if (warned.Contains(identity)) return;
            if (warned.Count > 256) return;
            warned.Add(identity);
            VNLog.Warn("v2", message);
        }

        private static string F(string value)
        {
            return string.IsNullOrEmpty(value) ? "-" : value;
        }
    }

    /// <summary>Slot arithmetic of the resolver, kept apart so Resolve stays one screen tall.</summary>
    internal static class VNSpeakerAnswerSlots
    {
        /// <summary>Slot of the line: the file's word first, then the cast row, then None for the naming rules.</summary>
        public static void Slot(this VNSpeakerAnswer answer, VNCharacterV2 row, VNNodeV2Payload payload)
        {
            var explicitSlot = payload != null ? payload.faceSlot : PortraitSlot.None;
            answer.SlotValue = explicitSlot != PortraitSlot.None ? explicitSlot
                             : row != null ? row.Slot
                             : PortraitSlot.None;
        }
    }
}
