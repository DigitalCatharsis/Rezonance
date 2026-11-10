// REZONANCE VN ENGINE - staging overlay asset.
// One class per file is not a style choice here: Unity resolves a ScriptableObject asset by the MonoScript
// whose class name matches the file name. With two ScriptableObject classes in one file the importer wrote
// "m_Script: {fileID: 0}" and every typed load of VNStageOverlay.asset returned null.
// The hand-authored layer: the markdown stays the text source of truth, this carries "how it looks and sounds".
using System.Collections.Generic;
using UnityEngine;

namespace Rezonance.VN.Core
{
    /// <summary>
    /// Staging overlay. Field-level merge: a Branch row supplies only the fields it actually sets,
    /// a Scene row fills the rest. That keeps per-scene defaults cheap and per-node overrides precise.
    /// </summary>
    [CreateAssetMenu(menuName = "Rezonance/VN Stage Overlay", fileName = "VNStageOverlay")]
    public sealed class VNStageOverlay : ScriptableObject, IStageOverlay
    {
        [SerializeField] private List<VNStageCueRow> rows = new List<VNStageCueRow>();

        public IReadOnlyList<VNStageCueRow> Rows => rows;

        private readonly Dictionary<string, VNStageCueRow> byNode = new Dictionary<string, VNStageCueRow>();
        private readonly Dictionary<string, VNStageCueRow> byBranch = new Dictionary<string, VNStageCueRow>();
        private readonly Dictionary<string, VNStageCueRow> byScene = new Dictionary<string, VNStageCueRow>();
        private bool indexed;

        public void Reindex()
        {
            byNode.Clear(); byBranch.Clear(); byScene.Clear();
            foreach (var row in rows)
            {
                if (row == null || string.IsNullOrEmpty(row.matchId)) continue;
                switch (row.match)
                {
                    case VNMatchKind.Node: byNode[row.matchId] = row; break;
                    case VNMatchKind.Branch: byBranch[row.matchId] = row; break;
                    case VNMatchKind.Scene: byScene[row.matchId] = row; break;
                }
            }
            indexed = true;
        }

        public VNStageCues ForNode(VNNode node)
        {
            if (node == null) return VNStageCues.Empty;
            if (!indexed) Reindex();

            byScene.TryGetValue(new VNNodeId(node.id).SceneId, out var sceneRow);
            byBranch.TryGetValue(new VNNodeId(node.id).BranchId, out var branchRow);
            byNode.TryGetValue(node.id, out var nodeRow);

            if (sceneRow == null && branchRow == null && nodeRow == null) return VNStageCues.Empty;

            var cues = new VNStageCues();
            Merge(cues, sceneRow);
            Merge(cues, branchRow);
            Merge(cues, nodeRow);
            return cues;
        }

        public bool HasCues(VNNode node)
        {
            if (node == null) return false;
            if (!indexed) Reindex();
            var parsed = new VNNodeId(node.id);
            return byNode.ContainsKey(node.id) || byBranch.ContainsKey(parsed.BranchId) || byScene.ContainsKey(parsed.SceneId);
        }

        /// <summary>Adds or replaces a row. Used by the importer to seed stubs without clobbering edits.</summary>
        public void UpsertRow(VNStageCueRow row)
        {
            if (row == null || string.IsNullOrEmpty(row.matchId)) return;
            for (var i = 0; i < rows.Count; i++)
            {
                if (rows[i] != null && rows[i].match == row.match && rows[i].matchId == row.matchId)
                {
                    rows[i] = row;
                    indexed = false;
                    return;
                }
            }
            rows.Add(row);
            indexed = false;
        }

        private static void Merge(VNStageCues cues, VNStageCueRow row)
        {
            if (row == null) return;
            if (!string.IsNullOrEmpty(row.backdropKey)) cues.backdropKey = row.backdropKey;
            if (row.fadeSpecified)
            {
                cues.fade = row.fade;
                cues.fadeSeconds = row.fadeSeconds;
            }
            if (row.portraits != null && row.portraits.Count > 0) cues.portraits = row.portraits.ToArray();
            if (row.hideAllPortraits) cues.hideAllPortraits = true;
            if (row.audio != null && row.audio.Count > 0)
            {
                var list = new List<AudioCue>(cues.audio);
                foreach (var a in row.audio)
                {
                    if (a == null || string.IsNullOrEmpty(a.cueId)) continue;
                    list.Add(new AudioCue(a.bus, a.cueId, a.fadeSeconds, a.stop, a.loop));
                }
                cues.audio = list.ToArray();
            }
            if (!string.IsNullOrEmpty(row.screenText)) cues.screenText = row.screenText;
            if (row.holdSeconds > 0f) cues.holdSeconds = row.holdSeconds;
            if (row.typingSpeed > 0f) cues.typingSpeed = row.typingSpeed;
            if (!string.IsNullOrEmpty(row.miniGameId)) cues.miniGameId = row.miniGameId;
        }
    }
}
