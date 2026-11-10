// REZONANCE VN ENGINE - Inspector for the cast table (editor module).
// The roster is the one asset the Editor edits by hand, so this drawer does the two things the default one
// cannot: it draws the instrument as the popup the enum gives for free - the three names the clip bank has,
// and nothing else - and it says out loud what the engine will actually play for the row: the cue of the first
// note of a neutral line, the window that instrument was baked for, and the note the typed root lands on after
// the clamp. That readout is computed from the row on screen rather than from any remembered table, which is
// the answer to "I changed the instrument and heard the old voice": if the line under the popup moves, the
// game will move with it, and if it does not move, the box above says why.
//
// The header also states whether this asset is still unsaved and offers Save & apply, because the other way a
// voice edit "does not apply" is that it never reached the disk: a row changed during Play mode, or one left
// unsaved before an import, is quietly gone. A row that repeats another person's instrument and string is
// called out in red for the same reason - two people on one string are indistinguishable in play.
//
// Nothing here writes anything the default drawer would not: the same SerializedObject, one foldout per row,
// and the free-text instrument cell an older asset still carries stays hidden until a rebuild moves it.
using System;
using System.Collections.Generic;
using System.Globalization;
using Rezonance.VN.Core;
using Rezonance.VN.Presentation;
using UnityEditor;
using UnityEngine;

namespace Rezonance.VN.EditorTools
{
    /// <summary>Folded, voice-aware Inspector for <see cref="VNCharacterRoster"/>.</summary>
    [CustomEditor(typeof(VNCharacterRoster))]
    public sealed class VNCharacterRosterInspector : Editor
    {
        /// <summary>Which rows are open, remembered across selections by character id.</summary>
        private static readonly Dictionary<string, bool> Folds = new Dictionary<string, bool>(StringComparer.Ordinal);

        /// <summary>Rows start open once somebody opened the asset; the buttons below change the memory.</summary>
        private static bool _defaultOpen = true;

        public override void OnInspectorGUI()
        {
            var roster = (VNCharacterRoster)target;
            serializedObject.Update();
            var rows = serializedObject.FindProperty("characters");
            if (rows == null)
            {
                DrawDefaultInspector();
                return;
            }

            EditorGUILayout.Space();
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Expand all", GUILayout.Width(88)))
                {
                    _defaultOpen = true;
                    for (var i = 0; i < rows.arraySize; i++) Folds[KeyOf(roster, i)] = true;
                }
                if (GUILayout.Button("Collapse all", GUILayout.Width(88)))
                {
                    _defaultOpen = false;
                    for (var i = 0; i < rows.arraySize; i++) Folds[KeyOf(roster, i)] = false;
                }
                // The one button that answers "I changed the voice and heard the old one": it writes the asset
                // and tells the score to forget every remembered note, so the next pluck comes from this screen.
                if (GUILayout.Button("Save & apply", GUILayout.Width(96))) SaveAndApply(roster);
                GUILayout.Label(EditorUtility.IsDirty(roster) ? "unsaved" : "saved on disk", EditorStyles.miniLabel);
                GUILayout.FlexibleSpace();
                GUILayout.Label(rows.arraySize + " in the cast, " + VNVoiceScore.Instruments.Length +
                                " instruments baked", EditorStyles.miniLabel);
            }
            EditorGUILayout.Space();

            DrawVoiceWarnings(roster, rows);

            for (var i = 0; i < rows.arraySize; i++)
                DrawRow(rows.GetArrayElementAtIndex(i), roster, i);

            serializedObject.ApplyModifiedProperties();
        }

        /// <summary>
        /// The two ways a hand edit silently fails to reach the player, said before the rows instead of after
        /// the fact: a change made during Play mode is thrown away when Play stops, and a change nobody saved
        /// is thrown away by the next import or domain reload.
        /// </summary>
        private static void DrawVoiceWarnings(VNCharacterRoster roster, SerializedProperty rows)
        {
            if (Application.isPlaying)
            {
                EditorGUILayout.HelpBox("Play mode: what you set here is discarded when Play stops. Stop the " +
                                        "game first, then press Save & apply.", MessageType.Warning);
            }
            else if (EditorUtility.IsDirty(roster))
            {
                EditorGUILayout.HelpBox("This asset has unsaved changes. Ctrl+S, or the Save & apply button " +
                                        "above - an import or a domain reload throws the unsaved rows away.",
                                        MessageType.Info);
            }

            var twins = DuplicateVoices(rows);
            for (var i = 0; i < twins.Count; i++)
                EditorGUILayout.HelpBox("Two people, one voice: " + twins[i] + ". They will sound identical, " +
                                        "which is what \"the voice did not change\" usually turns out to be.",
                                        MessageType.Error);
        }

        /// <summary>
        /// Rows that name the same instrument on the same open string, as "a and b both play bass 64".
        /// A row with no instrument is skipped: the code table answers for it, and that table is checked
        /// by the self tests instead of guessed from here.
        /// </summary>
        private static List<string> DuplicateVoices(SerializedProperty rows)
        {
            var found = new List<string>();
            var seen = new Dictionary<string, string>(StringComparer.Ordinal);
            for (var i = 0; i < rows.arraySize; i++)
            {
                var row = rows.GetArrayElementAtIndex(i);
                var voice = VoiceKeyOf(row);
                if (voice == null) continue;
                var id = row.FindPropertyRelative("id");
                var name = id == null || string.IsNullOrEmpty(id.stringValue) ? "row " + i : id.stringValue;
                string other;
                if (seen.TryGetValue(voice, out other)) found.Add(other + " and " + name);
                else seen[voice] = name;
            }
            return found;
        }

        /// <summary>
        /// "ukulele 95" for a row that names its own voice, null when the code table answers. The number is the
        /// string that actually sounds, not the one typed in the cell: the score clamps a row outside the baked
        /// window to its edge, so ukulele 95 and ukulele 200 are one and the same voice — comparing raw numbers
        /// called them two different people and hid the duplicate the author was looking for.
        /// </summary>
        private static string VoiceKeyOf(SerializedProperty row)
        {
            var instrument = row.FindPropertyRelative("voiceInstrument");
            var key = instrument == null ? null : VNInstruments.KeyOf((VNInstrument)instrument.enumValueIndex);
            if (string.IsNullOrEmpty(key))
            {
                var legacy = row.FindPropertyRelative("instrument");
                key = legacy == null ? null : legacy.stringValue;
            }
            if (string.IsNullOrEmpty(key)) return null;
            key = key.Trim().ToLowerInvariant();
            var property = row.FindPropertyRelative("rootMidi");
            var root = property == null ? 0 : property.intValue;
            int low;
            int high;
            VNVoiceScore.InstrumentRange(key, out low, out high);
            if (high >= low) root = root < low ? low : (root > high ? high : root);
            return key + " " + root.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Writes the drawer's edits and drops every note the score remembered, so the game plays the row on
        /// screen from the next pluck. The label in the header going back to "saved on disk" is the proof.
        /// </summary>
        private void SaveAndApply(VNCharacterRoster roster)
        {
            serializedObject.ApplyModifiedProperties();
            EditorUtility.SetDirty(roster);
            AssetDatabase.SaveAssets();
            roster.Reindex();
            VNVoiceScore.InvalidateRosterCache();
            VNLog.Info("roster", "saved and the remembered notes dropped: " + roster.Count + " rows");
        }

        /// <summary>
        /// One row, drawn defensively: this panel is the Editor's only way into the cast, so a helper that ever
        /// throws here has to fall back to the default drawer for that row instead of taking the whole Inspector
        /// down with it. The message stays on screen - a silent fallback would hide the very thing to fix.
        /// </summary>
        private void DrawRow(SerializedProperty row, VNCharacterRoster roster, int index)
        {
            var savedIndent = EditorGUI.indentLevel;
            try
            {
                DrawRowBody(row, roster, index);
            }
            catch (Exception e)
            {
                EditorGUI.indentLevel = savedIndent;
                EditorGUILayout.HelpBox("This row fell back to the plain drawer: " + e.Message, MessageType.Error);
                EditorGUILayout.PropertyField(row, true);
            }
        }

        private void DrawRowBody(SerializedProperty row, VNCharacterRoster roster, int index)
        {
            var idProperty = row.FindPropertyRelative("id");
            var id = idProperty == null ? string.Empty : idProperty.stringValue;
            var foldKey = KeyOf(roster, index);
            bool open;
            if (!Folds.TryGetValue(foldKey, out open))
            {
                open = _defaultOpen;
                Folds[foldKey] = open;
            }

            var instrument = row.FindPropertyRelative("voiceInstrument");
            var root = row.FindPropertyRelative("rootMidi");
            using (new EditorGUILayout.HorizontalScope())
            {
                open = EditorGUILayout.Foldout(open, string.IsNullOrEmpty(id) ? "(empty row)" : id, true);
                GUILayout.FlexibleSpace();
                GUILayout.Label(VoiceSummaryOf(instrument, root), EditorStyles.miniLabel);
            }
            Folds[foldKey] = open;
            if (!open) return;

            EditorGUI.indentLevel++;
            if (idProperty != null) EditorGUILayout.PropertyField(idProperty);
            var labels = row.FindPropertyRelative("labels");
            if (labels != null) EditorGUILayout.PropertyField(labels, true);
            var nameKey = row.FindPropertyRelative("nameKey");
            if (nameKey != null) EditorGUILayout.PropertyField(nameKey);
            var role = row.FindPropertyRelative("role");
            if (role != null) EditorGUILayout.PropertyField(role);
            var slot = row.FindPropertyRelative("slot");
            if (slot != null) EditorGUILayout.PropertyField(slot);

            EditorGUILayout.LabelField("Voice", EditorStyles.boldLabel);
            if (instrument != null)
                EditorGUILayout.PropertyField(instrument, new GUIContent("Instrument",
                    "Only the instruments with baked clips can be chosen, so the cell cannot be mistyped. " +
                    "Unset leaves the answer to the code table in VNVoiceScore."));
            if (root != null)
                EditorGUILayout.PropertyField(root, new GUIContent("Open string (MIDI)",
                    "The note every emotion of this character is played around."));
            DrawVoiceReadout(row, instrument, root);

            EditorGUILayout.LabelField("Art", EditorStyles.boldLabel);
            var art = row.FindPropertyRelative("art");
            if (art != null)
                EditorGUILayout.PropertyField(art, new GUIContent("Emotion rows (empty cell = por_<id>_<emotion>)"),
                                               true);
            EditorGUI.indentLevel--;
        }

        /// <summary>The one-line summary the fold header shows: what this person is played with.</summary>
        private static string VoiceSummaryOf(SerializedProperty instrument, SerializedProperty root)
        {
            var key = instrument == null ? null : VNInstruments.KeyOf((VNInstrument)instrument.enumValueIndex);
            if (string.IsNullOrEmpty(key)) return "voice: code table";
            return "voice: " + key + " " + (root == null ? 0 : root.intValue);
        }

        /// <summary>The cue the engine will ask for, the baked window, and any disagreement between them.</summary>
        private static void DrawVoiceReadout(SerializedProperty row, SerializedProperty instrument,
                                             SerializedProperty root)
        {
            var key = instrument == null ? null : VNInstruments.KeyOf((VNInstrument)instrument.enumValueIndex);
            if (string.IsNullOrEmpty(key))
            {
                var legacy = row.FindPropertyRelative("instrument");
                var text = legacy == null ? null : legacy.stringValue;
                EditorGUILayout.HelpBox(string.IsNullOrEmpty(text)
                    ? "No instrument chosen: VNVoiceScore answers for this character. The cue the engine asks " +
                      "for is the one its own table gives."
                    : "This row still carries the typed instrument \"" + text + "\". It is used exactly as " +
                      "written - and if the bank has no folder by that name, the character is silent. " +
                      "Rebuilding the roster moves the cell onto the popup.",
                    string.IsNullOrEmpty(text) ? MessageType.Info : MessageType.Warning);
                return;
            }

            var midi = root == null ? 0 : root.intValue;
            var low = VNVoiceScore.BakedLow(key);
            var high = VNVoiceScore.BakedHigh(key);
            // The cue comes from the score itself, not from a copy of its arithmetic: the number under the
            // popup is the string the engine will hand the audio director, clamp and all.
            var firstCue = VNVoiceScore.FirstCueOf(key, midi, "neutral");
            EditorGUILayout.LabelField("First note of a neutral line",
                                       string.IsNullOrEmpty(firstCue) ? "(no clips for this instrument)" : firstCue,
                                       EditorStyles.miniLabel);

            if (midi >= low && midi <= high)
            {
                EditorGUILayout.LabelField("Baked window for " + key, low + " .. " + high, EditorStyles.miniLabel);
                return;
            }
            EditorGUILayout.HelpBox("MIDI " + midi + " is outside the baked window of " + key + " (" + low + ".." +
                                    high + "). The score clamps it and the engine plays the note the line above " +
                                    "shows, so the pitch is not what the cell says. Pick a root inside the " +
                                    "window to hear the difference the row makes.", MessageType.Warning);
        }

        private static string KeyOf(VNCharacterRoster roster, int index)
        {
            var c = roster != null && roster.Characters != null && index < roster.Characters.Count
                        ? roster.Characters[index]
                        : null;
            return c == null || string.IsNullOrEmpty(c.id)
                       ? "#" + index.ToString(CultureInfo.InvariantCulture)
                       : c.id;
        }
    }
}
