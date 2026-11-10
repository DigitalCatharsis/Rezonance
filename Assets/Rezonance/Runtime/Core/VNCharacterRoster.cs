// REZONANCE VN ENGINE - character roster asset.
// One row per named person in the cast, and in that row everything the engine has to know about them: which
// script labels are theirs, what role they play, where they stand, how they are named, who plays their voice,
// and which picture belongs to which emotion.
//
// The split the Editor asked for is between two different jobs the same face does:
//   chat art  - the small picture in the name plate, left of the line. It answers "who is talking right now",
//               so it is a face, it is the same size on every line, and it changes with the emotion of the
//               sentence. It is UI, not staging.
//   scene art - the picture standing in the room. It answers "who is in this shot", it is big, it dims when
//               somebody else speaks, and a director decides whether it is up at all. It is staging.
// A character can have one, both, or neither. An empty cell is not a mistake: it means "use the default key
// for this emotion", and the default key is the naming rule every other asset in the project already follows.
//
// Nothing here is required for the game to run. VNContent resolves the asset scene-first, Resources-second,
// empty-instance-third, and every reader falls back to the convention when a row or a cell is missing, so a
// hand-filled table only ever adds information instead of gating a feature.
using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace Rezonance.VN.Core
{
    /// <summary>
    /// The instruments the note bank is actually baked for. The cast table stores a voice as one of these so the
    /// Inspector draws a popup instead of a text cell: a hand-typed instrument name is either "bass" or "basss",
    /// and the second one is a silent character - which is exactly the failure this enum exists to make
    /// impossible. A self test keeps the members in step with VNVoiceScore.Instruments, the bake list.
    /// <para>
    /// Eight families, three more registers wide than the original three, because the V9 cast cards are
    /// twenty-eight individual people. The numbers of the first members are load-bearing: the cast asset on disk
    /// stores them, so a family is only ever appended, never renumbered or reordered.
    /// </para>
    /// </summary>
    public enum VNInstrument
    {
        /// <summary>No instrument chosen; the code table in VNVoiceScore answers for this character instead.</summary>
        Unset = 0,
        Bass = 1,
        Nylon = 2,
        Ukulele = 3,

        /// <summary>The adult stopped string: weight, a price paid, a pause that decays.</summary>
        Cello = 4,

        /// <summary>The brighter working guitar: shifts, regulations, timetables, exact terms.</summary>
        Steel = 5,

        /// <summary>The long ring: grief, care, whatever keeps sounding after the sentence.</summary>
        Harp = 6,

        /// <summary>Struck rather than plucked: short level signals, no swell. The small and the nocturnal.</summary>
        Dulcimer = 7,

        /// <summary>The metal course that carries across a room of people: addresses and open threats.</summary>
        Bouzouki = 8,
    }

    /// <summary>Mapping between the enum and the lower-case clip folder each instrument bakes into.</summary>
    public static class VNInstruments
    {
        /// <summary>Clip-folder key of an instrument, or null for <see cref="VNInstrument.Unset"/>.</summary>
        public static string KeyOf(VNInstrument instrument)
        {
            switch (instrument)
            {
                case VNInstrument.Bass: return "bass";
                case VNInstrument.Nylon: return "nylon";
                case VNInstrument.Ukulele: return "ukulele";
                case VNInstrument.Cello: return "cello";
                case VNInstrument.Steel: return "steel";
                case VNInstrument.Harp: return "harp";
                case VNInstrument.Dulcimer: return "dulcimer";
                case VNInstrument.Bouzouki: return "bouzouki";
                default: return null;
            }
        }

        /// <summary>
        /// Human label of an instrument for the Inspector header and the reports - the family name a designer
        /// reads, not the clip folder. Null only for <see cref="VNInstrument.Unset"/>, which is a choice nobody
        /// has made rather than an instrument with no name.
        /// </summary>
        public static string LabelOf(VNInstrument instrument)
        {
            switch (instrument)
            {
                case VNInstrument.Bass: return "бас-гитара";
                case VNInstrument.Nylon: return "нейлоновая гитара";
                case VNInstrument.Ukulele: return "укулеле";
                case VNInstrument.Cello: return "виолончель";
                case VNInstrument.Steel: return "стальная гитара";
                case VNInstrument.Harp: return "арфа";
                case VNInstrument.Dulcimer: return "цимбалы";
                case VNInstrument.Bouzouki: return "бузуки";
                default: return null;
            }
        }

        /// <summary>
        /// The band of open strings this family can be given without a mode of anybody being clamped: the baked
        /// window minus the deepest register shift and minus the highest cadence. Asked of the score, because
        /// the window itself is one number written in one place only. Zero and minus one when the family has no
        /// clips at all.
        /// </summary>
        public static void ReachableRoots(VNInstrument instrument, out int lowRoot, out int highRoot)
        {
            int low = 0, high = -1;
            var key = KeyOf(instrument);
            if (!string.IsNullOrEmpty(key))
                Rezonance.VN.Presentation.VNVoiceScore.InstrumentRange(key, out low, out high);
            if (high < low) { lowRoot = 0; highRoot = -1; return; }
            lowRoot = low + DeepestShiftBelow;
            highRoot = high - HighestCadenceAbove;
            if (highRoot < lowRoot) highRoot = lowRoot;
        }

        /// <summary>How far below an open string the coldest mode of the score reaches (cold: -7).</summary>
        public const int DeepestShiftBelow = 7;

        /// <summary>How far above an open string the highest cadence reaches (a fifth up, then twelve).</summary>
        public const int HighestCadenceAbove = 19;

        /// <summary>Enum a written key names; Unset for anything the bank does not have.</summary>
        public static VNInstrument FromKey(string key)
        {
            VNInstrument parsed;
            return TryParse(key, out parsed) ? parsed : VNInstrument.Unset;
        }

        /// <summary>True when the text names an instrument, ignoring case, spaces and hyphens.</summary>
        public static bool TryParse(string key, out VNInstrument instrument)
        {
            instrument = VNInstrument.Unset;
            if (string.IsNullOrEmpty(key)) return false;
            var all = Enum.GetValues(typeof(VNInstrument));
            for (var i = 0; i < all.Length; i++)
            {
                var candidate = (VNInstrument)all.GetValue(i);
                var name = KeyOf(candidate);
                if (string.IsNullOrEmpty(name)) continue;
                if (string.Equals(key.Trim().ToLowerInvariant(), name, StringComparison.Ordinal))
                {
                    instrument = candidate;
                    return true;
                }
            }
            return false;
        }

        /// <summary>Every instrument the bank is baked for, taken from the enum rather than a second list.</summary>
        public static IEnumerable<string> Keys()
        {
            var all = Enum.GetValues(typeof(VNInstrument));
            for (var i = 0; i < all.Length; i++)
            {
                var key = KeyOf((VNInstrument)all.GetValue(i));
                if (!string.IsNullOrEmpty(key)) yield return key;
            }
        }
    }

    /// <summary>Hand authored cast table: labels, staging, voice and art of every named character.</summary>
    [CreateAssetMenu(menuName = "Rezonance/VN Character Roster", fileName = "VNCharacterRoster")]
    public sealed class VNCharacterRoster : ScriptableObject
    {
        /// <summary>Prefix of a chat picture key when the table leaves the cell empty.</summary>
        public const string ChatPrefix = "por_";

        /// <summary>Emotion row the chat picture falls back to when the requested face has no art.</summary>
        public const string FallbackEmotion = "neutral";

        /// <summary>
        /// The row the boot scene and every reader use. GameBootstrap assigns the resolved asset here once,
        /// the same way UIBuilder.Localizer is bound; a null value means "no table", and every reader of this
        /// class answers from the naming convention instead.
        /// </summary>
        public static VNCharacterRoster Current;

        [SerializeField] private List<VNCharacter> characters = new List<VNCharacter>();

        /// <summary>Rows in authoring order.</summary>
        public IReadOnlyList<VNCharacter> Characters => characters;

        /// <summary>Number of rows; the self tests report it rather than trusting a comment.</summary>
        public int Count => characters == null ? 0 : characters.Count;

        private Dictionary<string, VNCharacter> byId;
        private Dictionary<string, VNCharacter> byLabel;

        /// <summary>Rebuilds the lookup dictionaries. Called after a load and after any authored change.</summary>
        public void Reindex()
        {
            byId = new Dictionary<string, VNCharacter>(StringComparer.Ordinal);
            byLabel = new Dictionary<string, VNCharacter>(StringComparer.Ordinal);
            if (characters == null) return;
            for (var i = 0; i < characters.Count; i++)
            {
                var c = characters[i];
                if (c == null) continue;
                if (!string.IsNullOrEmpty(c.id)) byId[c.id] = c;
                if (c.labels == null) continue;
                for (var j = 0; j < c.labels.Count; j++)
                {
                    var label = c.labels[j];
                    if (string.IsNullOrEmpty(label)) continue;
                    byLabel[label] = c;
                    // The engine does not always hand a reader the label as the script wrote it: the voice
                    // player resolves a speaker to its slug first, so the transliterated spelling has to find
                    // the same row or the table would be invisible to exactly the caller that needs it most.
                    var slug = VNSlug.Of(label).ToLowerInvariant();
                    if (!string.IsNullOrEmpty(slug) && !byLabel.ContainsKey(slug)) byLabel[slug] = c;
                }
            }
        }

        /// <summary>Row of a character id, or null when the table does not list that person.</summary>
        public VNCharacter Find(string id)
        {
            if (byId == null) Reindex();
            VNCharacter c;
            if (id != null && byId.TryGetValue(id, out c)) return c;
            return null;
        }

        /// <summary>
        /// Row for a speaker label as the script writes it ("ИРЕНА", "Экран"). The label is tried as authored,
        /// then as its own ascii id, so a table that lists ids and not labels still answers. Null means the
        /// roster has never heard of this voice.
        /// </summary>
        public VNCharacter FindByLabel(string label)
        {
            if (string.IsNullOrEmpty(label)) return null;
            if (byId == null) Reindex();
            VNCharacter c;
            if (byLabel.TryGetValue(label, out c)) return c;
            var slug = VNSlug.Of(label).ToLowerInvariant();
            if (byLabel.TryGetValue(slug, out c)) return c;
            return byId.TryGetValue(slug, out c) ? c : null;
        }

        /// <summary>True when the table owns at least one row.</summary>
        public bool HasRows => Count > 0;

        /// <summary>
        /// Replaces the row that carries the same id, or appends a new one. The authoring seam the build menu
        /// uses, the way VNSpeakerMap.UpsertRow is the seam of the speaker map.
        /// </summary>
        public void Upsert(VNCharacter character)
        {
            if (character == null || string.IsNullOrEmpty(character.id)) return;
            if (characters == null) characters = new List<VNCharacter>();
            for (var i = 0; i < characters.Count; i++)
            {
                if (characters[i] == null) continue;
                if (!string.Equals(characters[i].id, character.id, StringComparison.Ordinal)) continue;
                characters[i] = character;
                byId = null;
                byLabel = null;
                return;
            }
            characters.Add(character);
            byId = null;
            byLabel = null;
        }

        /// <summary>Empties the table. Only a build pass that is about to refill it should call this.</summary>
        public void ClearRows()
        {
            if (characters != null) characters.Clear();
            byId = null;
            byLabel = null;
        }

        /// <summary>
        /// Character id a speaker label belongs to, or null when nobody by that name is in the cast.
        /// </summary>
        public string IdFor(string label)
        {
            var c = FindByLabel(label);
            return c == null ? null : c.id;
        }

        /// <summary>
        /// Picture for the name plate of a line: the keys to try, best first. A chat face is either a real face
        /// or it is not shown at all, so an emotion nobody drew yet still has to put something recognizable in
        /// the corner - the caller takes the first key its asset library answers yes to.
        /// </summary>
        public static List<string> ChatKeysFor(string labelOrId, string emotionId)
        {
            var keys = new List<string>(4);
            if (string.IsNullOrEmpty(labelOrId)) return keys;
            var emotion = PortraitEmotionName(emotionId);
            var c = RowFor(labelOrId);
            var id = c != null && !string.IsNullOrEmpty(c.id) ? c.id : DefaultIdOf(labelOrId);
            if (string.IsNullOrEmpty(id)) return keys;

            Add(keys, c != null ? c.ArtKeyFor(emotion, true) : null);
            Add(keys, DefaultKey(id, emotion));
            if (emotion != FallbackEmotion)
            {
                Add(keys, c != null ? c.ArtKeyFor(FallbackEmotion, true) : null);
                Add(keys, DefaultKey(id, FallbackEmotion));
            }
            return keys;
        }

        /// <summary>
        /// Picture authored for the stage slot of one character and emotion, or null when the cell is empty.
        /// No convention key and no fallback face here on purpose: an empty scene cell means "the staging
        /// decision already named the file", and the director has to keep drawing what the overlay asked for -
        /// with its labelled placeholder - even when nobody has drawn it yet.
        /// </summary>
        public static string SceneOverrideFor(string idOrLabel, string emotionId)
        {
            if (string.IsNullOrEmpty(idOrLabel)) return null;
            var c = RowFor(idOrLabel);
            if (c == null) return null;
            return c.ArtKeyFor(PortraitEmotionName(emotionId), false);
        }

        private static void Add(List<string> keys, string key)
        {
            if (string.IsNullOrEmpty(key)) return;
            var trimmed = key.Trim();
            for (var i = 0; i < keys.Count; i++)
                if (string.Equals(keys[i], trimmed, StringComparison.Ordinal)) return;
            keys.Add(trimmed);
        }

        /// <summary>Default art key of a character and emotion: "por_" + id + "_" + emotion.</summary>
        public static string DefaultKey(string id, string emotionId)
        {
            if (string.IsNullOrEmpty(id)) return null;
            return string.IsNullOrEmpty(emotionId) ? ChatPrefix + id : ChatPrefix + id + "_" + emotionId;
        }

        /// <summary>
        /// Id a bare label becomes when the cast table does not list the speaker: the transliterated slug, in
        /// lower case, because asset keys are lower case everywhere in this project.
        /// </summary>
        public static string DefaultIdOf(string label)
        {
            return string.IsNullOrEmpty(label) ? string.Empty : VNSlug.Of(label).ToLowerInvariant();
        }

        /// <summary>
        /// Voice of a character as the table says it: instrument key plus the open string they own. Only true
        /// when both cells are filled, so a half-authored row cannot silence a line by handing the score an
        /// instrument with no bank behind it.
        /// </summary>
        public static bool TryVoice(string idOrLabel, out string instrument, out int rootMidi)
        {
            instrument = null;
            rootMidi = 0;
            var c = RowFor(idOrLabel);
            if (c == null) return false;
            var key = c.InstrumentKey();
            if (string.IsNullOrEmpty(key) || c.rootMidi <= 0) return false;
            instrument = key;
            rootMidi = c.rootMidi;
            return true;
        }

        /// <summary>
        /// Instrument and open string of a row as a short text, so a signature of a voice can be compared:
        /// "ukulele/333", or empty when the row names no instrument at all.
        /// </summary>
        public static string VoiceSignature(string idOrLabel)
        {
            string instrument;
            int root;
            return TryVoice(idOrLabel, out instrument, out root)
                       ? instrument + "/" + root.ToString(CultureInfo.InvariantCulture)
                       : string.Empty;
        }

        /// <summary>Every row that carries a voice, for the score and the reports.</summary>
        public IEnumerable<VNCharacter> VoiceRows()
        {
            if (characters == null) yield break;
            for (var i = 0; i < characters.Count; i++)
            {
                var c = characters[i];
                if (c != null && !string.IsNullOrEmpty(c.id) && !string.IsNullOrEmpty(c.InstrumentKey()) &&
                    c.rootMidi > 0)
                    yield return c;
            }
        }

        private static VNCharacter RowFor(string idOrLabel)
        {
            if (Current == null || string.IsNullOrEmpty(idOrLabel)) return null;
            var c = Current.Find(idOrLabel);
            return c ?? Current.FindByLabel(idOrLabel);
        }

        /// <summary>
        /// Emotion id normalised for a key: the same transliteration the portrait resolver applies to a
        /// delivery brief, so an authored cell and a computed default key cannot disagree about spelling. An
        /// empty emotion means "the default face", whose key has no suffix at all.
        /// </summary>
        private static string PortraitEmotionName(string emotionId)
        {
            if (string.IsNullOrEmpty(emotionId)) return string.Empty;
            return VNSlug.Of(emotionId).ToLowerInvariant();
        }

        /// <summary>
        /// One person in the cast. Everything optional: a reader that cannot fill a gap from this row falls
        /// back to the naming convention, so an author can fill one cell at a time.
        /// </summary>
        [Serializable]
        public sealed class VNCharacter
        {
            [Tooltip("Ascii id used by art keys, flags and the voice table, e.g. \"irena\".")]
            public string id;

            [Tooltip("Speaker labels of this person as the script writes them. Filled from the speaker map; " +
                     "add a label here when a character speaks under two names.")]
            public List<string> labels = new List<string>();

            [Tooltip("Name plate key. Empty means the map's own name key.")]
            public string nameKey;

            public VNSpeakerRole role = VNSpeakerRole.Character;

            [Tooltip("Stage slot this person stands in when they are on screen. None keeps the staging overlay in charge.")]
            public PortraitSlot slot = PortraitSlot.None;

            [Header("Voice (the string this person speaks with)")]
            [Tooltip("Which instrument plays this person. A popup on purpose: the bank only exists for these " +
                     "three, so the cell cannot be mistyped. Unset leaves the answer to the code table.")]
            public VNInstrument voiceInstrument = VNInstrument.Unset;

            [Tooltip("MIDI number of the open string this character owns. Every emotion of theirs is played " +
                     "around this note, so changing it changes who they sound like, not how they feel. A note " +
                     "outside the baked window is not lost - the score clamps it onto the nearest clip.")]
            public int rootMidi;

            // The free-text cell the instrument used to be. The field keeps its old name so an asset written
            // before the popup still deserializes instead of losing its voice; MaterialiseLegacyInstrument
            // moves it onto the popup the next time the roster is rebuilt.
            [HideInInspector]
            [SerializeField] private string instrument;

            /// <summary>
            /// Instrument as the clip folders name it: the popup choice first, then the free-text cell an older
            /// asset still carries. Null when the row names no instrument at all.
            /// </summary>
            public string InstrumentKey()
            {
                var key = VNInstruments.KeyOf(voiceInstrument);
                if (!string.IsNullOrEmpty(key)) return key;
                return string.IsNullOrEmpty(instrument) ? null : instrument.Trim().ToLowerInvariant();
            }

            /// <summary>Text instrument cell of an authored row, for the reports.</summary>
            public string InstrumentText()
            {
                return InstrumentKey() ?? "-";
            }

            /// <summary>
            /// Writes the voice from a key - the seam the roster builder and the Inspector use. An unknown key
            /// is kept in the legacy cell rather than dropped: it will not sound, and the report says so, which
            /// is kinder than silently taking a different instrument away from the author.
            /// </summary>
            public void SetInstrument(string key)
            {
                VNInstrument parsed;
                if (VNInstruments.TryParse(key, out parsed))
                {
                    voiceInstrument = parsed;
                    instrument = null;
                    return;
                }
                voiceInstrument = VNInstrument.Unset;
                instrument = string.IsNullOrEmpty(key) ? null : key.Trim();
            }

            /// <summary>
            /// Moves a free-text instrument cell onto the popup field, so an asset written before the enum has a
            /// chance to become a normal row. True when the row changed, which is when the writer has to mark it.
            /// </summary>
            public bool MaterialiseLegacyInstrument()
            {
                if (voiceInstrument != VNInstrument.Unset || string.IsNullOrEmpty(instrument)) return false;
                VNInstrument parsed;
                if (!VNInstruments.TryParse(instrument, out parsed)) return false;
                voiceInstrument = parsed;
                instrument = null;
                return true;
            }

            [Header("Art (leave a cell empty to use por_<id>_<emotion>)")]
            [Tooltip("One row per emotion that needs its own file name instead of the default one.")]
            public List<VNEmotionArt> art = new List<VNEmotionArt>();

            /// <summary>Authored key of one emotion for one of the two jobs, or null when the cell is empty.</summary>
            public string ArtKeyFor(string emotionId, bool chat)
            {
                if (art == null || string.IsNullOrEmpty(emotionId)) return null;
                for (var i = 0; i < art.Count; i++)
                {
                    var row = art[i];
                    if (row == null || !Matches(row.emotion, emotionId)) continue;
                    var key = chat ? row.chatKey : row.sceneKey;
                    if (!string.IsNullOrEmpty(key)) return key.Trim();
                }
                return null;
            }

            /// <summary>
            /// Authored art rows of this character, oldest first, with the default key of the emotion next to
            /// them - what the Inspector cannot show, the roster report can.
            /// </summary>
            public string DescribeArt()
            {
                if (art == null || art.Count == 0) return "no authored art";
                var parts = new List<string>(art.Count);
                for (var i = 0; i < art.Count; i++)
                {
                    var row = art[i];
                    if (row == null || string.IsNullOrEmpty(row.emotion)) continue;
                    parts.Add(row.emotion + " chat=" + (string.IsNullOrEmpty(row.chatKey) ? "-" : row.chatKey) +
                              " scene=" + (string.IsNullOrEmpty(row.sceneKey) ? "-" : row.sceneKey));
                }
                return string.Join(", ", parts);
            }

            private static bool Matches(string authored, string wanted)
            {
                return !string.IsNullOrEmpty(authored) &&
                       string.Equals(authored.Trim(), wanted, StringComparison.OrdinalIgnoreCase);
            }
        }

        /// <summary>One emotion of one character: the two pictures that can stand in for the default key.</summary>
        [Serializable]
        public sealed class VNEmotionArt
        {
            [Tooltip("One of the sixteen portrait emotions, lower case.")]
            public string emotion;

            [Tooltip("Picture in the name plate for this emotion. Empty means por_<id>_<emotion>.")]
            public string chatKey;

            [Tooltip("Picture standing in the room for this emotion. Empty means the same key as the chat one.")]
            public string sceneKey;
        }
    }
}
