// REZONANCE VN ENGINE - the voice score (presentation module).
// Speech is not a beep here: every voiced character owns one string of one instrument, and the emotion of
// the line decides which mode that note is played in. This is the idea of the Editor, taken literally -
// «нота ми другого лада»: the root never changes, so a character keeps her identity from the first word to
// the last, while the mode, the register and the articulation turn the same note into anger or tenderness.
//
//   character -> instrument + open string   (who is talking)
//   emotion   -> register shift, scale walk, articulation   (how they are talking)
//
// The audio files are baked, not filtered at runtime: vn_audio_synth.cjs renders one plucked clip for every
// note inside the window each profile declares, in all three articulations, so the bank is a little wider than
// the reach of the tables on purpose - the clamp in NoteFor maps any hand-edited row onto a note that exists.
// The self-test recomputes the reachable set, checks every file it can ask for is on disk, and prints how many
// baked notes the current score does not reach; that difference is reported, not failed, because it is the
// safety margin rather than a mistake.
//
// Adding a character is one row in Profiles plus, if the instrument is new, one line in Instruments, one member
// of VNInstrument and a re-run of the synth script. Which instrument a person gets is a rule, not an ear: the
// temperament classes live in Tools/vn_audio_synth.cjs (PALETTE), the windows and the reasoning in
// Docs/INSTRUMENT_PALETTE_V1.md, and vn_voice_check.cjs compares the three of them. Nothing in VoiceBlipPlayer
// changes - and a family the recording pack does not hold keeps sounding from the synthesised bank when the
// real timbre is on, because a switch of colour is not a reason for a character to stop talking.
using System;
using System.Collections.Generic;
using Rezonance.VN.Core;

namespace Rezonance.VN.Presentation
{
    /// <summary>One voiced character: which instrument plays them and which string is their home note.</summary>
    public sealed class VNVoiceProfile
    {
        /// <summary>Instrument key, one of <see cref="VNVoiceScore.Instruments"/>; names the baked clip folder.</summary>
        public string Instrument;

        /// <summary>MIDI note of the open string this character owns. The root of every line they speak.</summary>
        public int RootMidi;

        /// <summary>Lowest note baked for this instrument; anything below is clamped into it.</summary>
        public int MinMidi;

        /// <summary>Highest note baked for this instrument; anything above is clamped into it.</summary>
        public int MaxMidi;

        public VNVoiceProfile(string instrument, int rootMidi, int minMidi, int maxMidi)
        {
            Instrument = instrument;
            RootMidi = rootMidi;
            MinMidi = minMidi;
            MaxMidi = maxMidi;
        }
    }

    /// <summary>One emotion: how far the root moves, which steps the line walks, how hard the string is picked.</summary>
    public sealed class VNVoiceEmotion
    {
        /// <summary>Semitones added to the character root. Negative is bassier, positive is brighter and higher.</summary>
        public int Shift;

        /// <summary>
        /// Scale degrees the line walks through, in semitones over the shifted root. The mode is what makes
        /// anger and worry sound different on the same character: the walk changes, the root does not.
        /// </summary>
        public readonly int[] Degrees;

        /// <summary>Articulation key, one of <see cref="VNVoiceScore.Articulations"/>.</summary>
        public string Articulation;

        public VNVoiceEmotion(int shift, int[] degrees, string articulation)
        {
            Shift = shift;
            Degrees = degrees ?? new int[] { 0 };
            Articulation = articulation;
        }

        /// <summary>Step the pause mark takes: the last degree of the mode, which is its cadence.</summary>
        public int CadenceDegree
        {
            get { return Degrees[Degrees.Length - 1]; }
        }

        /// <summary>Step of a blip counted from the start of the line.</summary>
        public int DegreeAt(int step)
        {
            if (step < 0) step = 0;
            return Degrees[step % Degrees.Length];
        }
    }

    /// <summary>The score: character rows, emotion rows and the cue names they resolve to.</summary>
    public static class VNVoiceScore
    {
        /// <summary>Pick of the last four frets: dark, round, long decay. Grief, whisper, exhaustion.</summary>
        public const string Mellow = "mellow";

        /// <summary>Mid string, nothing added. The speaking register.</summary>
        public const string Plain = "plain";

        /// <summary>Near the bridge, bright and short. Shouts, jokes, surprises.</summary>
        public const string Sharp = "sharp";

        /// <summary>The three articulations the synth bakes; the emotion table picks one of them.</summary>
        public static readonly string[] Articulations = { Mellow, Plain, Sharp };

        /// <summary>
        /// Instrument keys in bake order. A new instrument is one row here plus one row per character.
        /// <para>
        /// Eight families, ordered by register, because the cast outgrew three: the V9 character cards list
        /// twenty-eight individual people and three windows cannot hand twenty-eight of them a different note
        /// each. Which family a person belongs to is not a matter of taste - the temperament classes and the
        /// band of roots each class may sit in are written down as a table in Tools/vn_audio_synth.cjs
        /// (PALETTE) and compared against this file by Tools/vn_voice_check.cjs, and the reasoning with the
        /// quotations from the cards is Docs/INSTRUMENT_PALETTE_V1.md.
        /// </para>
        /// </summary>
        public static readonly string[] Instruments = { "bass", "cello", "nylon", "steel", "ukulele", "harp", "dulcimer", "bouzouki" };

        /// <summary>Cue prefix of the synthesised note bank; kept so the voice bus has one namespace.</summary>
        public const string CuePrefix = "vo_";

        /// <summary>
        /// Cue prefix of the bank baked from real recordings. The rest of the name is identical - same
        /// instrument key, same midi, same articulation - because a timbre is a different recording of the same
        /// note, not a different note. That is what lets one switch change the colour of every voice in the act
        /// without touching a single row of the cast table.
        /// </summary>
        public const string RealCuePrefix = "vr_";

        /// <summary>
        /// Which real family plays which instrument key when the real timbre is chosen. The instrument stays the
        /// authoring name - the register and the baked window of a character do not move with the switch - so
        /// this table is only a cast list for the recordings: the low plucked string, the nylon guitar, the
        /// mandolin above it. Two readers take these rows: Rezonance/Editor/Tools/VNVoiceLab.cs bakes from them
        /// and refuses a family it cannot find in the pack, and Tools/vn_voice_check.cjs re-reads them offline
        /// and listens to what the bake produced, so the score and the bank cannot disagree quietly.
        /// <para>
        /// The table is deliberately shorter than <see cref="Instruments"/>. Five families were added when the
        /// cast outgrew three instruments, and a recording session does not extend itself by a line of code: the
        /// pack has no cello, no steel string, no harp, no hammered dulcimer and no bouzouki in it. An
        /// instrument missing here is not a bug and not a silence - it is a family the engine keeps playing from
        /// the synthesised bank, note for the same note, see <see cref="PrefixFor"/>.
        /// </para>
        /// </summary>
        public static readonly string[] RealFamilies =
        {
            "bass:double-bass",
            "nylon:guitar",
            "ukulele:mandolin",
        };

        /// <summary>
        /// Instrument keys of the palette the sample pack has no recordings for, in the order of
        /// <see cref="Instruments"/>. Declared rather than derived so the absence is a fact the tools can quote:
        /// an instrument here is not missing, it is synthesised by design, and <see cref="PrefixFor"/> keeps it
        /// playing from vo_* when the real timbre is on. The self test asserts that this list, RealFamilies and
        /// Instruments together account for every family exactly once.
        /// </summary>
        public static readonly string[] SynthesisedFamilies =
        {
            "cello",
            "steel",
            "harp",
            "dulcimer",
            "bouzouki",
        };

        /// <summary>True when the family has no recordings behind it and is played from the synthesised bank.</summary>
        public static bool IsSynthesised(string instrument)
        {
            if (string.IsNullOrEmpty(instrument)) return false;
            for (var i = 0; i < SynthesisedFamilies.Length; i++)
                if (SynthesisedFamilies[i] == instrument) return true;
            return false;
        }

        /// <summary>
        /// True when the game should ask the recordings instead of the synthesised strings. One field of the
        /// settings (VNSettings.voiceTimbre), applied by the boot at every settings change: the cue name is
        /// computed per note, so a line already on screen changes colour on the next blip rather than after a
        /// restart.
        /// </summary>
        public static bool RealTimbre;

        /// <summary>Prefix the engine asks for right now, for an instrument that has recordings behind it.</summary>
        public static string Prefix
        {
            get { return RealTimbre ? RealCuePrefix : CuePrefix; }
        }

        /// <summary>
        /// Prefix the engine asks one note with. This is the fallback the palette needs: the recordings cover
        /// three families and the cast now speaks with eight, so a switched timbre must answer per instrument and
        /// not once for the whole game. A family the pack does not hold keeps playing from the synthesised bank,
        /// which is the same note, the same articulation and the same window - a slightly different colour of the
        /// same voice - instead of asking for a clip nobody baked. VoiceBlipPlayer treats such a miss as "this
        /// speaker has no clips" and the whole cast of the added families would go quiet with one field in the
        /// settings; the switch is a reader's preference and never a reason for a character to stop talking.
        /// </summary>
        public static string PrefixFor(string instrument)
        {
            return RealTimbre && !string.IsNullOrEmpty(FamilyFor(instrument)) ? RealCuePrefix : CuePrefix;
        }

        /// <summary>Sample-pack family of an instrument key, or null when the instrument has no recording behind it.</summary>
        public static string FamilyFor(string instrument)
        {
            if (string.IsNullOrEmpty(instrument)) return null;
            for (var i = 0; i < RealFamilies.Length; i++)
            {
                var parts = RealFamilies[i].Split(':');
                if (parts.Length == 2 && parts[0] == instrument) return parts[1];
            }
            return null;
        }

        /// <summary>Instrument keys that have a real family named for them, in bake order.</summary>
        public static List<string> RealInstruments()
        {
            var list = new List<string>();
            for (var i = 0; i < RealFamilies.Length; i++)
            {
                var parts = RealFamilies[i].Split(':');
                if (parts.Length == 2 && !string.IsNullOrEmpty(parts[1]) && !list.Contains(parts[0]))
                    list.Add(parts[0]);
            }
            return list;
        }

        /// <summary>
        /// Who plays whom. The keys are the voice ids VoiceBlipPlayer resolves a speaker to (character id or
        /// alias), not the Cyrillic labels. Registers follow the character cards, not the range of the ear.
        /// <para>
        /// Eight families, eight temperaments, and inside each one the root is the person. The classes are the
        /// cards' own words about what kind of person is being described; the full argument per line is
        /// Docs/INSTRUMENT_PALETTE_V1.md, and Tools/vn_audio_synth.cjs (PALETTE) holds the same claim as data,
        /// which is what vn_voice_check.cjs compares this table against.
        ///   bass - the people who signed things. Salvator at B1 is the lowest voice in the act: the guilt of
        ///     the two creators sits under everybody else's feet. The operator owns the open E a fourth above
        ///     him: the machine is not the deepest, it is the most certain. Minerva takes the B an octave over
        ///     Salvator's - the same note name, one register apart, the co-author of the same project. Teren
        ///     closes the family on the open E one octave over the operator's, a tired man in the machine's key.
        ///   cello - adult weight: the hands that did something and went on living with the price. Adel, the
        ///     surgeon of the smugglers, sits on F2 - below every other woman in the cast and six semitones
        ///     over Salvator's B1: she is the only other person here who has opened a body. Sera at B2 holds a
        ///     pause the length of a decay, and Miron at E3 is the comforter whose sluggishness and precision
        ///     are the same string played in two registers. Ruta closes it at G3: the workshop owner of
        ///     fifty-one whose principle is that help is never free when the price is somebody else's safety,
        ///     and who already paid that price once for a boy she hid.
        ///   nylon - the people who walk in the street and the inside of the protagonist. Agata on E3, a fourth
        ///     under the player's A3: the doctor always speaks from below, from where she stood at the table.
        ///     The bartender owns G3, a tone under the player's A: the darkest room on the string that cold
        ///     can still drop out of. The player's open A is the reference the whole act is tuned against;
        ///     Semen a tone over him, an ordinary man a step too close. Irena takes E4 - the same note name as
        ///     Gloria's open string, one instrument lower and far longer ringing. Rem ends the family on A4, the
        ///     player's own note an octave up: the man who is only ever addressed.
        ///   steel - the people who trust a procedure: a shift, a regulation, a schedule, a rule of the body.
        ///     Ilmar the technician on G3, a working register, and Elias the man who believes in the regulation
        ///     a third over him. Taliya, who counts beats instead of feeling them, at D4; Hemera, who keeps a
        ///     timetable against the night at F#4; and Edda Koval, seventy-three and readable only in irony, at
        ///     the top of the family's band, B4 - the brightest of the working strings and the last note a mode
        ///     of hers can lift to without being clamped.
        ///   ukulele - the shortest, brightest strings: sentences that land before the thought is finished.
        ///     Nika on B3, Gloria on the open E, Liberty a fifth over her - the technician is the brightest
        ///     sound in the cast.
        ///   harp - what does not let go: the note keeps ringing after the sentence has stopped. Liora on A3,
        ///     the same note name as the player's open string one instrument below - she remembers a voice, not
        ///     a pain, and the register says so. Maya at D4 buried a live child and still speaks in the terms of
        ///     giving; Mora at F#4 treats kindness as a currency, which a harp answers best, because it is the
        ///     one family whose every note is a gift of air; Eva at B4 is assembled from the profiles of people
        ///     who were destroyed, so she is the family's highest ringing string.
        ///   dulcimer - the small struck voices: a hammer cannot swell, and three of the cast are built out of
        ///     signals that arrive short and level. Tomo at A4, sixteen, whose shift is a laundry and not a
        ///     quest; Sayya at D5, who is mute and prints exact labels, never a whisper as a reward; Nikta at
        ///     A5, the night half of one body, who answers a schedule with an accident.
        ///   bouzouki - the addresses to a crowd and the people who are dangerous in a room. Ina at G4, a
        ///     former liquidator whose sentences are short and level; Pacifica at E5, whose voice is trained for
        ///     a noisy hall and carries a slogan the way this instrument carries over people.
        /// Every root sits at least seven semitones above the bottom of its instrument and at least nineteen
        /// below the top, so the deepest mode (cold, -7) and the highest cadence (+12 over a +7 shift) reach
        /// real baked notes instead of clamping against a wall.
        /// </para>
        /// </summary>
        private static readonly Dictionary<string, VNVoiceProfile> Profiles =
            new Dictionary<string, VNVoiceProfile>(StringComparer.Ordinal)
            {
                { "salvator", new VNVoiceProfile("bass", 35, 28, 71) },
                { "operator", new VNVoiceProfile("bass", 40, 28, 71) },
                { "minerva", new VNVoiceProfile("bass", 47, 28, 71) },
                { "teren", new VNVoiceProfile("bass", 52, 28, 71) },

                { "adel", new VNVoiceProfile("cello", 41, 33, 76) },
                { "sera", new VNVoiceProfile("cello", 47, 33, 76) },
                { "miron", new VNVoiceProfile("cello", 52, 33, 76) },
                { "ruta", new VNVoiceProfile("cello", 55, 33, 76) },

                { "agata", new VNVoiceProfile("nylon", 52, 45, 88) },
                { "bartender", new VNVoiceProfile("nylon", 55, 45, 88) },
                { "player", new VNVoiceProfile("nylon", 57, 45, 88) },
                { "semen", new VNVoiceProfile("nylon", 59, 45, 88) },
                { "irena", new VNVoiceProfile("nylon", 64, 45, 88) },
                { "rem", new VNVoiceProfile("nylon", 69, 45, 88) },

                { "ilmar", new VNVoiceProfile("steel", 55, 47, 90) },
                { "elias", new VNVoiceProfile("steel", 59, 47, 90) },
                { "taliya", new VNVoiceProfile("steel", 62, 47, 90) },
                { "hemera", new VNVoiceProfile("steel", 67, 47, 90) },
                { "edda", new VNVoiceProfile("steel", 71, 47, 90) },

                { "nika", new VNVoiceProfile("ukulele", 59, 52, 95) },
                { "gloria", new VNVoiceProfile("ukulele", 64, 52, 95) },
                { "liberty", new VNVoiceProfile("ukulele", 71, 52, 95) },

                { "liora", new VNVoiceProfile("harp", 57, 50, 93) },
                { "maya", new VNVoiceProfile("harp", 62, 50, 93) },
                { "mora", new VNVoiceProfile("harp", 66, 50, 93) },
                { "eva", new VNVoiceProfile("harp", 71, 50, 93) },

                { "tomo", new VNVoiceProfile("dulcimer", 69, 60, 103) },
                { "sayya", new VNVoiceProfile("dulcimer", 74, 60, 103) },
                { "nikta", new VNVoiceProfile("dulcimer", 81, 60, 103) },

                { "ina", new VNVoiceProfile("bouzouki", 67, 57, 100) },
                { "pacifica", new VNVoiceProfile("bouzouki", 76, 57, 100) },
            };

        /// <summary>
        /// How each of the sixteen portrait emotions is played. Shift is the register, Degrees is the mode,
        /// Articulation is the string. The walks stay inside one octave plus an octave jump so that a line of
        /// forty plucks reads as a melody instead of an alarm; every last degree is a cadence, which is what
        /// a full stop has to sound like.
        /// </summary>
        private static readonly Dictionary<string, VNVoiceEmotion> Scores =
            new Dictionary<string, VNVoiceEmotion>(StringComparer.Ordinal)
            {
                // the speaking register: major pentatonic, the only mode that never sounds wrong
                { "neutral", new VNVoiceEmotion(0, new[] { 0, 4, 7, 4, 2 }, Plain) },
                // soft is the root an octave and a third up, picked with the flesh of the thumb
                { "soft", new VNVoiceEmotion(7, new[] { 0, 3, 7, 5, 3 }, Mellow) },
                // anger drops the root and takes the minor second: the half step is the whole threat
                { "angry", new VNVoiceEmotion(-5, new[] { 0, 1, 6, 3, 0 }, Sharp) },
                { "sad", new VNVoiceEmotion(-3, new[] { 0, 3, 5, 8, 5 }, Mellow) },
                // a smile is the major third leaning upward, and it ends on the leading tone it never resolves
                { "smile", new VNVoiceEmotion(4, new[] { 0, 4, 7, 11, 7 }, Plain) },
                { "happy", new VNVoiceEmotion(7, new[] { 0, 4, 7, 12, 9 }, Sharp) },
                // lydian: the raised fourth is the sound of a person stopping mid-sentence
                { "surprised", new VNVoiceEmotion(7, new[] { 0, 4, 8, 12, 8 }, Sharp) },
                { "serious", new VNVoiceEmotion(-2, new[] { 0, 3, 7, 5, 3 }, Plain) },
                // dorian, and it wanders: thinking does not finish its phrase
                { "thinking", new VNVoiceEmotion(0, new[] { 0, 2, 3, 7, 10, 7 }, Mellow) },
                // mixolydian flat two: a mode that deliberately lands on the wrong note, which is a joke
                { "mocking", new VNVoiceEmotion(5, new[] { 0, 1, 4, 7, 10 }, Sharp) },
                // the diminished walk keeps no home note, which is what worry is
                { "worried", new VNVoiceEmotion(1, new[] { 0, 3, 6, 8, 6 }, Plain) },
                { "tense", new VNVoiceEmotion(-1, new[] { 0, 1, 3, 6, 1 }, Sharp) },
                // phrygian under an octave: the coldest voice in the cast still plays a minor second
                { "cold", new VNVoiceEmotion(-7, new[] { 0, 3, 8, 6, 3 }, Mellow) },
                { "calm", new VNVoiceEmotion(0, new[] { 0, 5, 7, 5, 2 }, Mellow) },
                { "tired", new VNVoiceEmotion(-5, new[] { 0, 3, 5, 3, 0 }, Mellow) },
                // blank is one note, repeated: the delivery that has no intonation has no mode either
                { "blank", new VNVoiceEmotion(0, new[] { 0, 0, 0, 0 }, Plain) },
            };

        /// <summary>Emotion rows of the score, in the order the portrait dictionary lists them.</summary>
        public static IEnumerable<string> Emotions { get { return Scores.Keys; } }

        /// <summary>
        /// Voice keys the code table lists. Use <see cref="Voices"/> to ask who can actually speak: the cast
        /// table in VNCharacterRoster can add a character without a row here.
        /// </summary>
        public static IEnumerable<string> ScoredVoices { get { return Profiles.Keys; } }

        /// <summary>
        /// Voice keys with a string: the code table plus every row the cast table carries a voice for. The
        /// roster wins, which is what makes the Inspector the place a designer changes a character's instrument.
        /// </summary>
        public static IEnumerable<string> Voices
        {
            get
            {
                var seen = new HashSet<string>(StringComparer.Ordinal);
                var list = new List<string>();
                foreach (var key in Profiles.Keys)
                    if (seen.Add(key)) list.Add(key);
                var roster = VNCharacterRoster.Current;
                if (roster != null)
                {
                    foreach (var c in roster.VoiceRows())
                        if (SeenInstrument(c.InstrumentKey()) && seen.Add(c.id)) list.Add(c.id);
                }
                list.Sort(StringComparer.Ordinal);
                return list;
            }
        }

        /// <summary>True when the instrument has a baked bank behind it.</summary>
        public static bool SeenInstrument(string instrument)
        {
            if (string.IsNullOrEmpty(instrument)) return false;
            for (var i = 0; i < Instruments.Length; i++)
                if (Instruments[i] == instrument) return true;
            return false;
        }

        /// <summary>True when this voice id owns a string; everyone else stays silent.</summary>
        public static bool HasVoice(string voiceKey)
        {
            return ProfileFor(voiceKey) != null;
        }

        /// <summary>
        /// Profile of a voice key, or null when the character has no string. The cast table answers first: an
        /// instrument and an open set in the Inspector are the author's decision, and this table is the default
        /// for a character nobody wrote down. A row naming an instrument that was never baked is ignored,
        /// because a cue into a missing folder is a silent speaker rather than a melody in the wrong key.
        /// <para>
        /// The cache below is keyed by what the row says, not by the row: an Inspector edit changes the numbers
        /// inside the same asset instance, so an entry remembered from before the edit would keep playing the
        /// old instrument forever. Comparing the signature is what makes a hand edit land on the first blip
        /// after it instead of the first restart.
        /// </para>
        /// </summary>
        public static VNVoiceProfile ProfileFor(string voiceKey)
        {
            if (string.IsNullOrEmpty(voiceKey)) return null;

            var roster = VNCharacterRoster.Current;
            if (roster == null)
            {
                VNVoiceProfile fromCode;
                return Profiles.TryGetValue(voiceKey, out fromCode) ? fromCode : null;
            }

            if (!ReferenceEquals(rosterSource, roster))
            {
                rosterSource = roster;
                rosterCache.Clear();
            }

            string instrument;
            int root;
            var hasRow = VNCharacterRoster.TryVoice(voiceKey, out instrument, out root);
            var signature = hasRow ? instrument + "/" + root : string.Empty;

            CachedProfile remembered;
            if (rosterCache.TryGetValue(voiceKey, out remembered) && remembered.Signature == signature)
                return remembered.Profile;

            VNVoiceProfile profile = null;
            if (hasRow && SeenInstrument(instrument))
                profile = new VNVoiceProfile(instrument, root, BakedLow(instrument), BakedHigh(instrument));
            // The code table is the second answer, not the first: a row naming an instrument that was never
            // baked, or a row that names nothing at all, must not silence a character the table already knows.
            if (profile == null) Profiles.TryGetValue(voiceKey, out profile);
            rosterCache[voiceKey] = new CachedProfile(signature, profile);
            return profile;
        }

        /// <summary>
        /// Drops every remembered profile. The seam an authoring pass calls after it rewrote rows in place; the
        /// cache is self-checking now, so nothing has to call it to see an edit, but a tool that swapped the
        /// whole asset by hand can say so out loud.
        /// </summary>
        public static void InvalidateRosterCache()
        {
            rosterSource = null;
            rosterCache.Clear();
        }

        /// <summary>Lowest note baked for an instrument, from the windows the code table declares for it.</summary>
        public static int BakedLow(string instrument)
        {
            var lo = int.MaxValue;
            foreach (var p in Profiles.Values)
                if (p.Instrument == instrument && p.MinMidi < lo) lo = p.MinMidi;
            return lo == int.MaxValue ? 0 : lo;
        }

        /// <summary>Highest note baked for an instrument, from the windows the code table declares for it.</summary>
        public static int BakedHigh(string instrument)
        {
            var hi = int.MinValue;
            foreach (var p in Profiles.Values)
                if (p.Instrument == instrument && p.MaxMidi > hi) hi = p.MaxMidi;
            return hi == int.MinValue ? 0 : hi;
        }

        private static VNCharacterRoster rosterSource;

        /// <summary>One remembered answer plus the row text it was computed from.</summary>
        private sealed class CachedProfile
        {
            public readonly string Signature;
            public readonly VNVoiceProfile Profile;

            public CachedProfile(string signature, VNVoiceProfile profile)
            {
                Signature = signature;
                Profile = profile;
            }
        }

        private static readonly Dictionary<string, CachedProfile> rosterCache =
            new Dictionary<string, CachedProfile>(StringComparer.Ordinal);

        /// <summary>
        /// Emotion row, falling back to neutral. An emotion the score does not know is a face the score does
        /// not know either: better a plain root note than a silent line.
        /// </summary>
        public static VNVoiceEmotion EmotionFor(string emotionId)
        {
            VNVoiceEmotion e;
            if (!string.IsNullOrEmpty(emotionId) && Scores.TryGetValue(emotionId, out e)) return e;
            return Scores["neutral"];
        }

        /// <summary>True when the emotion has its own row instead of the neutral fallback.</summary>
        public static bool KnowsEmotion(string emotionId)
        {
            return !string.IsNullOrEmpty(emotionId) && Scores.ContainsKey(emotionId);
        }

        /// <summary>
        /// MIDI note of one blip: root, register shift, mode step, then clamped into the range this
        /// instrument was actually baked for. The clamp is what lets a hand-edited row never produce silence.
        /// </summary>
        public static int NoteFor(VNVoiceProfile profile, VNVoiceEmotion emotion, int step)
        {
            if (profile == null) return 0;
            var e = emotion ?? EmotionFor(null);
            return Clamp(profile.RootMidi + e.Shift + e.DegreeAt(step), profile.MinMidi, profile.MaxMidi);
        }

        /// <summary>MIDI note a pause mark gets: the cadence degree of the same mode.</summary>
        public static int CadenceNoteFor(VNVoiceProfile profile, VNVoiceEmotion emotion)
        {
            if (profile == null) return 0;
            var e = emotion ?? EmotionFor(null);
            return Clamp(profile.RootMidi + e.Shift + e.CadenceDegree, profile.MinMidi, profile.MaxMidi);
        }

        /// <summary>
        /// Cue name of one baked clip in the bank the engine is currently asking: the recordings where the pack
        /// has them, the synthesised string where it does not. See <see cref="PrefixFor"/>.
        /// </summary>
        public static string Cue(string instrument, int midi, string articulation)
        {
            return CueWith(PrefixFor(instrument), instrument, midi, articulation);
        }

        /// <summary>
        /// Cue name of one baked clip with a prefix chosen by the caller. The audition tools and the bank
        /// reports read both timbres side by side, so they cannot go through the switch the game is sitting on.
        /// </summary>
        public static string CueWith(string prefix, string instrument, int midi, string articulation)
        {
            return (string.IsNullOrEmpty(prefix) ? CuePrefix : prefix) + instrument + "_" + midi + "_" + articulation;
        }

        /// <summary>
        /// Cue of the blip at step index, or null when the voice owns no string. This is the only entry point
        /// the player needs: everything musical lives in the two tables above.
        /// </summary>
        public static string CueFor(string voiceKey, string emotionId, int step)
        {
            var p = ProfileFor(voiceKey);
            if (p == null) return null;
            var e = EmotionFor(emotionId);
            return Cue(p.Instrument, NoteFor(p, e, step), e.Articulation);
        }

        /// <summary>Cue of the pause mark of a line, or null when the voice owns no string.</summary>
        public static string CadenceCueFor(string voiceKey, string emotionId)
        {
            var p = ProfileFor(voiceKey);
            if (p == null) return null;
            var e = EmotionFor(emotionId);
            return Cue(p.Instrument, CadenceNoteFor(p, e), e.Articulation);
        }

        /// <summary>
        /// The cue the engine would ask for if a character were played with this instrument and this open
        /// string, exactly as the score computes it for the first blip of a line - clamp included. The Inspector
        /// and the voice report show it under the cells the author is editing, so what the table says and what
        /// the bank can play are never two different answers in two different places.
        /// </summary>
        public static string FirstCueOf(string instrument, int rootMidi, string emotionId)
        {
            if (string.IsNullOrEmpty(instrument) || !SeenInstrument(instrument)) return null;
            var e = EmotionFor(emotionId);
            var profile = new VNVoiceProfile(instrument, rootMidi, BakedLow(instrument), BakedHigh(instrument));
            return Cue(instrument, NoteFor(profile, e, 0), e.Articulation);
        }

        /// <summary>
        /// Every cue the score can actually ask for, named exactly the way the engine names it: the recordings
        /// for the three families the pack holds, the synthesised bank for the five it does not. The synth
        /// script bakes this set and the self-test checks it against the files on disk, so an unreachable note
        /// is never produced and a reachable one is never missing - which is the same thing as saying that no
        /// character is ever handed a clip the player does not have.
        /// </summary>
        public static List<string> ReachableCues()
        {
            return ReachableCues(null);
        }

        /// <summary>
        /// The same set forced into one bank, named by its prefix. Both banks have to be complete for every
        /// note the score reaches: the switch is a reader's choice, and a hole in the real bank would make the
        /// same line sound in two colours by accident. A null prefix means "ask each instrument its own".
        /// </summary>
        public static List<string> ReachableCues(string prefix)
        {
            var set = new List<string>();
            foreach (var key in Voices)
            {
                var p = ProfileFor(key);
                if (p == null) continue;
                var chosen = prefix ?? PrefixFor(p.Instrument);
                foreach (var emo in Scores.Keys)
                {
                    var e = Scores[emo];
                    for (var i = 0; i < e.Degrees.Length; i++)
                        set.Add(CueWith(chosen, p.Instrument, NoteFor(p, e, i), e.Articulation));
                    set.Add(CueWith(chosen, p.Instrument, CadenceNoteFor(p, e), e.Articulation));
                }
            }
            set.Sort(StringComparer.Ordinal);
            var unique = new List<string>(set.Count);
            for (var i = 0; i < set.Count; i++)
                if (i == 0 || set[i] != set[i - 1]) unique.Add(set[i]);
            return unique;
        }

        /// <summary>Every note an instrument has to carry, whatever the score does with it later.</summary>
        public static void InstrumentRange(string instrument, out int minMidi, out int maxMidi)
        {
            minMidi = int.MaxValue;
            maxMidi = int.MinValue;
            foreach (var p in Profiles.Values)
            {
                if (p.Instrument != instrument) continue;
                if (p.MinMidi < minMidi) minMidi = p.MinMidi;
                if (p.MaxMidi > maxMidi) maxMidi = p.MaxMidi;
            }
            if (minMidi > maxMidi)
            {
                minMidi = 0;
                maxMidi = -1;
            }
        }

        private static int Clamp(int v, int a, int b)
        {
            return v < a ? a : v > b ? b : v;
        }
    }
}
