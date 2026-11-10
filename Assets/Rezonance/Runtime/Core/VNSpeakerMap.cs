// REZONANCE VN ENGINE - speaker map asset.
// Split out of VNOverlay.cs: a ScriptableObject class only resolves from its asset when the file name
// matches the class name, otherwise Unity writes m_Script: {fileID: 0} and the typed load returns null.
// Maps the raw Cyrillic labels found in the script to character ids, roles and portrait slots.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Rezonance.VN.Core
{
    /// <summary>Maps script speaker labels to characters, roles and portrait slots.</summary>
    [CreateAssetMenu(menuName = "Rezonance/VN Speaker Map", fileName = "VNSpeakerMap")]
    public sealed class VNSpeakerMap : ScriptableObject
    {
        [SerializeField] private List<VNSpeakerRow> rows = new List<VNSpeakerRow>();

        public IReadOnlyList<VNSpeakerRow> Rows => rows;

        private Dictionary<string, VNSpeakerRow> byLabel;

        public void Reindex()
        {
            byLabel = new Dictionary<string, VNSpeakerRow>(StringComparer.Ordinal);
            foreach (var r in rows)
            {
                if (r != null && !string.IsNullOrEmpty(r.label)) byLabel[r.label] = r;
            }
        }

        public bool TryGet(string label, out VNSpeakerRow row)
        {
            if (byLabel == null) Reindex();
            row = null;
            return label != null && byLabel.TryGetValue(label, out row);
        }

        /// <summary>Role for a label, falling back to Ambient for unknown one-off voices.</summary>
        public VNSpeakerRole RoleOf(string label)
        {
            VNSpeakerRow row;
            return TryGet(label, out row) ? row.role : VNSpeakerRole.Ambient;
        }

        public string NameKeyFor(string label)
        {
            VNSpeakerRow row;
            if (TryGet(label, out row) && !string.IsNullOrEmpty(row.nameKey)) return row.nameKey;
            return "name." + VNSlug.Of(label ?? string.Empty);
        }

        public PortraitRef? PortraitFor(string label, string emotion = null)
        {
            VNSpeakerRow row;
            if (!TryGet(label, out row)) return null;
            if (string.IsNullOrEmpty(row.characterId) || row.defaultSlot == PortraitSlot.None) return null;
            var emo = string.IsNullOrEmpty(emotion) ? row.defaultEmotion : emotion;
            return new PortraitRef(row.characterId, emo, row.defaultSlot);
        }

        public void UpsertRow(VNSpeakerRow row)
        {
            if (row == null || string.IsNullOrEmpty(row.label)) return;
            for (var i = 0; i < rows.Count; i++)
            {
                if (rows[i] != null && rows[i].label == row.label) { rows[i] = row; return; }
            }
            rows.Add(row);
            byLabel = null;
        }
    }
}
