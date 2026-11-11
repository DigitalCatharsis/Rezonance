// REZONANCE VN ENGINE - projection of format-2 scene files onto the format-1 script model.
// The whole machine (traversal, menus, conditions, saves, backlog) keeps running on VNNode/VNBranchDef/VNSceneDef;
// a v2 node becomes such a node plus a VNNode payload that carries everything the flat model cannot hold
// (face object, fx, sfx, type, hold, stateWrites, goto, the reveal override, the End marker). Ids keep the act
// prefix the spec requires (act2.scene.branch.node), so seen./visit./chosen. keys of two acts never collide
// and the Act I keys stay exactly where the format-1 importer wrote them (spec section 15.7).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Rezonance.VN.Core
{
    /// <summary>Text fix-ups that make a spec file JsonUtility-parsable without hand editing it.</summary>
    public static class VNJsonV2
    {
        /// <summary>
        /// The scene schema uses the key "goto", which is a C# reserved word and cannot be a field name.
        /// The key is renamed to "gotoV2" (the field of <see cref="VNNodeV2"/>) right before parsing. Only the
        /// key position ("goto" followed by a colon) is touched, so a quoted word inside text stays intact.
        /// </summary>
        public static string NormalizeGoto(string json)
        {
            if (string.IsNullOrEmpty(json) || json.IndexOf("goto", StringComparison.Ordinal) < 0) return json;
            var sb = new StringBuilder(json.Length + 16);
            var i = 0;
            while (i < json.Length)
            {
                if (json[i] == '"' && StartsWithKeyword(json, i, "goto"))
                {
                    var j = i + 1 + "goto".Length; // just past the closing quote
                    while (j < json.Length && (json[j] == ' ' || json[j] == '\t' || json[j] == '\r' || json[j] == '\n')) j++;
                    if (j < json.Length && json[j] == ':')
                    {
                        sb.Append("\"gotoV2\"");
                        i = j;
                        continue;
                    }
                }
                sb.Append(json[i]);
                i++;
            }
            return sb.ToString();
        }

        private static bool StartsWithKeyword(string text, int quoteIndex, string keyword)
        {
            if (text[quoteIndex] != '"') return false;
            var start = quoteIndex + 1;
            if (start + keyword.Length >= text.Length) return false;
            for (var k = 0; k < keyword.Length; k++)
                if (text[start + k] != keyword[k]) return false;
            return text[start + keyword.Length] == '"';
        }
    }

    /// <summary>Projects one parsed scene file onto the flat script model and merges it into a registry stub.</summary>
    public static class VNActProjector
    {
        /// <summary>Full dotted branch id of a local branch id inside a scene ("b2" -> "act2.scene.b2").</summary>
        public static string FullBranchId(string sceneId, string branchRef)
        {
            if (string.IsNullOrEmpty(branchRef)) return null;
            // A reference that already carries the scene prefix is taken verbatim (tolerates full ids).
            if (!string.IsNullOrEmpty(sceneId) && branchRef.StartsWith(sceneId + ".", StringComparison.Ordinal)) return branchRef;
            return sceneId + "." + branchRef;
        }

        /// <summary>
        /// Turns the raw file into VNBranchDef/VNNode rows. Branch ids get the scene prefix; node ids are used
        /// exactly as authored (the spec makes the act prefix mandatory, the runtime does not invent one).
        /// </summary>
        public static List<VNBranchDef> Project(VNSceneDataV2 scene, VNActDataV2 act)
        {
            var list = new List<VNBranchDef>();
            if (scene == null || scene.branches == null) return list;
            for (var b = 0; b < scene.branches.Count; b++)
            {
                var raw = scene.branches[b];
                if (raw == null || string.IsNullOrEmpty(raw.id)) continue;
                var branch = new VNBranchDef
                {
                    id = FullBranchId(scene.id, raw.id),
                    sceneId = scene.id,
                    title = raw.title,
                    sourceLine = raw.sourceLine,
                    nodes = new List<VNNode>()
                };
                if (raw.nodes != null)
                    for (var n = 0; n < raw.nodes.Count; n++)
                    {
                        var node = ProjectNode(raw.nodes[n], branch.id, scene.id, act);
                        if (node != null) branch.nodes.Add(node);
                    }
                list.Add(branch);
            }
            return list;
        }

        private static VNNode ProjectNode(VNNodeV2 raw, string branchId, string sceneId, VNActDataV2 act)
        {
            if (raw == null || string.IsNullOrEmpty(raw.id)) return null;
            bool isEnd;
            var kind = VNV2Parse.Kind(raw.kind, out isEnd);
            if (kind == VNNodeKind.Unknown)
                VNLog.Warn("v2", "node '" + raw.id + "' has unknown kind '" + raw.kind + "' - it will never show");

            var speaker = raw.speaker;
            var voice = speaker != null && !string.IsNullOrEmpty(speaker.voice) ? speaker.voice : null;
            // The plate label of a format-1 node lives in node.speaker; for v2 the canonical voice owns it so
            // the voice score always hears the right person, and the label travels in the v2 payload.
            var label = speaker != null ? (!string.IsNullOrEmpty(speaker.labelRaw) ? speaker.labelRaw : null) : null;

            var node = new VNNode
            {
                id = raw.id,
                kind = kind,
                speaker = voice ?? label,
                text = raw.text,
                delivery = raw.delivery,
                role = VNV2Parse.Role(speaker != null ? speaker.role : null,
                                      string.IsNullOrEmpty(voice) ? VNSpeakerRole.Ambient : VNSpeakerRole.Character),
                conditionExpr = raw.condition != null ? raw.condition.expr : null,
                conditionRaw = raw.condition != null ? raw.condition.raw : null,
                backdropHint = BackdropHint(raw, act, sceneId),
                menuPrompt = kind == VNNodeKind.Menu ? raw.text : null,
            };

            if (raw.options != null && raw.options.Count > 0)
            {
                node.options = new List<VNMenuOption>(raw.options.Count);
                for (var i = 0; i < raw.options.Count; i++)
                {
                    var o = raw.options[i];
                    if (o == null) continue;
                    var target = FullBranchId(sceneId, o.BranchRef);
                    // The flow of a marked act is the author's word; an unmarked file answers through the
                    // legacy bool, and a goto.menu is never overridden by a flow that arrived later.
                    var flow = o.FlowOrLegacy;
                    node.options.Add(new VNMenuOption
                    {
                        id = o.id ?? (branchId + ".opt" + (i + 1).ToString(CultureInfo.InvariantCulture)),
                        label = o.label,
                        targetBranchId = target,
                        resolved = !string.IsNullOrEmpty(target),
                        matchMode = "v2",
                        // A goto with a "menu" is the question form the format-1 binder marks the same way.
                        returnsToMenu = o.BackToMenu || flow == "return" || flow == "submenu",
                        flow = flow,
                        marker = o.marker,
                        badge = o.badge,
                        backToParent = o.backToParent || flow == "back"
                    });
                }
            }

            if (raw.gotoV2 != null)
            {
                // The flat model already carries a branch target field; the machine reads it for the
                // conditional jump and for the mini-game id fallback, so a goto of any shape lands there.
                if (!string.IsNullOrEmpty(raw.gotoV2.branch))
                    node.targetBranchId = FullBranchId(sceneId, raw.gotoV2.branch);
                if (!string.IsNullOrEmpty(raw.gotoV2.resume))
                    node.resumeBranchId = FullBranchId(sceneId, raw.gotoV2.resume);
                else if (!string.IsNullOrEmpty(raw.gotoV2.menu))
                    node.resumeBranchId = raw.gotoV2.menu;
            }

            node.v2 = new VNNodeV2Payload
            {
                raw = raw,
                isEnd = isEnd,
                kindWord = raw.kind,
                gotoBranch = raw.gotoV2 != null ? FullBranchId(sceneId, raw.gotoV2.branch) : null,
                sceneId = sceneId,
                miniGameId = MiniGameWrite(raw),
                labelKey = speaker != null ? speaker.labelKey : null,
                labelRaw = speaker != null ? speaker.labelRaw : null,
                emotion = raw.face != null ? raw.face.emotion : null,
                portraitKey = raw.face != null ? raw.face.portrait : null,
                faceSlot = VNV2Parse.Slot(raw.face != null ? raw.face.slot : null),
                faceMode = raw.face != null ? raw.face.ModeLower : "set"
            };
            return node;
        }

        /// <summary>
        /// The mini-game a node runs: the generator declares it as a <c>minigame.&lt;id&gt;</c> state write,
        /// which is the only place the id appears. Null means the node declares none and the engine falls back
        /// to the format-1 rules (overlay id, target branch, node id).
        /// </summary>
        private static string MiniGameWrite(VNNodeV2 raw)
        {
            var writes = raw.stateWrites;
            if (writes == null) return null;
            for (var i = 0; i < writes.Count; i++)
            {
                var w = writes[i];
                if (string.IsNullOrEmpty(w)) continue;
                if (w.StartsWith("minigame.", StringComparison.Ordinal) && w.Length > 9)
                    return w.Substring(9);
            }
            return null;
        }

        /// <summary>Backdrop key the file asks for; "inherit" and empty answer null so the scene keeps its own.</summary>
        private static string BackdropHint(VNNodeV2 raw, VNActDataV2 act, string sceneId)
        {
            var b = (raw.backdrop ?? string.Empty).Trim();
            if (b.Length == 0 || string.Equals(b, "inherit", StringComparison.OrdinalIgnoreCase)) return null;
            if (act != null && b.StartsWith("loc.", StringComparison.Ordinal))
            {
                var loc = act.Location(b);
                if (loc != null && !string.IsNullOrEmpty(loc.backdropKey)) return loc.backdropKey;
            }
            return b;
        }
    }

    /// <summary>
    /// The format-2 payload hung on <see cref="VNNode.v2"/>: the raw node object plus the few values the
    /// projector already resolved. It is never serialized itself - act1.json has no such field, and a v2 node
    /// reaches the runtime only through the projector.
    /// </summary>
    [Serializable]
    public sealed class VNNodeV2Payload
    {
        public VNNodeV2 raw;
        public bool isEnd;
        public string kindWord;
        public string gotoBranch;
        public string sceneId;
        /// <summary>Mini-game id declared by a stateWrite, null when the node declares none.</summary>
        public string miniGameId;
        /// <summary>speaker.labelKey / speaker.labelRaw - the two authored answers to the plate question.</summary>
        public string labelKey;
        public string labelRaw;
        /// <summary>face.* resolved onto the flat vocabulary; faceMode is already lower case.</summary>
        public string emotion;
        public string portraitKey;
        public PortraitSlot faceSlot;
        public string faceMode = "set";

        public VNSpeakerV2 Speaker => raw != null ? raw.speaker : null;
        public VNFaceV2 Face => raw != null ? raw.face : null;
        public List<VNSfxV2> Sfx => raw != null ? raw.sfx : null;
        public List<string> Fx => raw != null ? raw.fx : null;
        public VNTypeV2 Type => raw != null ? raw.type : null;
        public List<string> StateWrites => raw != null ? raw.stateWrites : null;
        public float Hold => raw != null ? raw.hold : 0f;
        public string ScreenText => raw != null ? raw.screenText : null;
    }
}
