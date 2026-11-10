// REZONANCE VN ENGINE - plucked-string speech (presentation module).
// One note every couple of revealed characters, so a line reads as somebody talking without the project
// carrying a voiced script. Which note is not this code's business: VNVoiceScore owns the score - one string
// per character, one mode per emotion - and this file only keeps the tempo, resolves a speaker to a voice id
// and asks the score for the next cue.
// A character the score does not list stays silent, and adding one is a row in that table plus a run of
// vn_audio_synth.cjs, never an edit here.
using System;
using System.Collections.Generic;
using Rezonance.VN.Core;
using UnityEngine;

namespace Rezonance.VN.Presentation
{
    /// <summary><see cref="IVoiceBlips"/> over the Voice bus.</summary>
    public sealed class VoiceBlipPlayer : IVoiceBlips
    {
        /// <summary>How many visible characters pass between two notes.</summary>
        public const int CharactersPerBlip = 2;

        /// <summary>Never fire two notes nearer than this, whatever the typing speed says.</summary>
        public const float MinGapSeconds = 0.055f;

        private const string LogArea = "voice";

        /// <summary>
        /// Test-batch aliases: a label or role that has no voice of its own borrows one the score already
        /// plays. "operator" is the machine behind the glass, "player" is the protagonist; a character the
        /// Editor gives an id of its own needs no alias, only a row in VNVoiceScore.
        /// </summary>
        private static readonly Dictionary<string, string> Aliases = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "golos_za_steklom", "operator" },
            { "golos_za_dveryu", "operator" },
            { "golos_iz_terminala", "operator" },
            { "golos_sistemy", "operator" },
            { "terminal", "operator" },
            { "ekran", "operator" },
            { "ekran_peredatchika", "operator" },
            { "system", "operator" },
            { "vy", "player" },
            { "player", "player" },
            { "inner_voice", "player" },
        };

        private readonly IAudioDirector audio;
        private readonly AssetLibrary assets;
        private VNSpeakerMap map;

        private readonly Dictionary<string, string> resolved = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly Dictionary<string, bool> cueExists = new Dictionary<string, bool>(StringComparer.Ordinal);
        private readonly List<string> candidates = new List<string>(6);

        private string voice;
        private string emotion;
        private string text;
        private int blipOrdinal;
        private int nonSpace;
        private float lastBlipAt = -1f;
        private int warnedVoices;

        /// <summary>Set false to stop the score without rewiring the engine (the settings screen could own a switch later).</summary>
        public bool Enabled = true;

        /// <summary>
        /// Clock the gap guard reads. Time.unscaledTime does not advance outside Play mode, so without a seam
        /// here a headless or editor run would hear the first note of a line and nothing after it.
        /// </summary>
        public Func<float> Clock = () => Time.unscaledTime;

        /// <summary>
        /// Optional existence rule used instead of the asset library, the way the emotion resolver takes one:
        /// tests and editor tools answer from a set rather than from Resources.
        /// </summary>
        public Func<string, bool> NoteProbe { get; set; }

        /// <summary>Notes handed to the audio director since construction - the self-test reads it.</summary>
        public int PlayedCount { get; private set; }

        /// <summary>Cue of the last note that actually sounded - the self-test reads it.</summary>
        public string LastCue { get; private set; }

        /// <summary>Creates the player. Any argument may be null; the result is a silent, inert player.</summary>
        public VoiceBlipPlayer(IAudioDirector audioDirector, AssetLibrary library, VNSpeakerMap speakerMap)
        {
            audio = audioDirector;
            assets = library ?? AssetLibrary.Shared;
            map = speakerMap;
        }

        /// <summary>
        /// Re-points the player at a rebuilt speaker map without replacing the instance the runtime already
        /// holds; the per-label cache has to go with the old map.
        /// </summary>
        public void SetSpeakerMap(VNSpeakerMap speakerMap)
        {
            if (ReferenceEquals(map, speakerMap)) return;
            map = speakerMap;
            resolved.Clear();
        }

        /// <inheritdoc/>
        public void Begin(string speakerLabel, VNSpeakerRole role, string content, string emotionId = null)
        {
            End();
            text = content;
            emotion = PortraitEmotionResolver.NormalizeEmotion(emotionId);
            if (!Enabled || audio == null || string.IsNullOrEmpty(content)) return;

            voice = Resolve(speakerLabel, role);
            if (string.IsNullOrEmpty(voice)) return;
            if (!VNVoiceScore.HasVoice(voice))
            {
                // A label that resolves to a character nobody scored is the normal case for the crowd:
                // say it once per voice, then stay quiet.
                if (warnedVoices < 12 && !string.IsNullOrEmpty(voice))
                {
                    warnedVoices++;
                    VNLog.Info(LogArea, "voice '" + voice + "' has no row in VNVoiceScore, the speaker stays silent");
                }
                voice = null;
                return;
            }
            if (!HasNote(VNVoiceScore.CueFor(voice, emotion, 0)))
            {
                if (warnedVoices < 12)
                {
                    warnedVoices++;
                    VNLog.Warn(LogArea, "no clips baked for voice '" + voice + "', the speaker stays silent");
                }
                voice = null;
                return;
            }
        }

        /// <inheritdoc/>
        public void OnCharacter(int revealedIndex)
        {
            if (!Enabled || audio == null || string.IsNullOrEmpty(voice)) return;
            if (text == null || revealedIndex <= 0 || revealedIndex > text.Length) return;

            var c = text[revealedIndex - 1];
            // Whitespace never sounds: a line of 200 characters with 40 spaces would otherwise pluck 100 times.
            if (c == ' ' || c == '\n' || c == '\r' || c == '\t' || c == ' ') return;

            nonSpace++;
            if (nonSpace % CharactersPerBlip != 0) return;

            var now = Clock != null ? Clock() : Time.unscaledTime;
            if (lastBlipAt >= 0f && now - lastBlipAt < MinGapSeconds) return;
            lastBlipAt = now;

            // A pause mark takes the cadence of the mode: the drop to its last degree is what makes a period audible.
            var cue = IsPauseChar(c)
                ? VNVoiceScore.CadenceCueFor(voice, emotion)
                : VNVoiceScore.CueFor(voice, emotion, blipOrdinal);
            blipOrdinal++;
            if (string.IsNullOrEmpty(cue) || !HasNote(cue)) return;

            audio.Play(VNAudioBus.Voice, cue, 0f, false);
            LastCue = cue;
            PlayedCount++;
        }

        /// <inheritdoc/>
        public void End()
        {
            voice = null;
            emotion = null;
            text = null;
            blipOrdinal = 0;
            nonSpace = 0;
            lastBlipAt = -1f;
        }

        /// <summary>
        /// Voice id of a speaker: its own character id first, then the transliterated label, then the role,
        /// each of them allowed to alias onto an existing voice. Answers are cached per label, negative ones too,
        /// so an unvoiced cast costs one dictionary hit per line instead of a Resources probe.
        /// </summary>
        private string Resolve(string speakerLabel, VNSpeakerRole role)
        {
            var cacheKey = (speakerLabel ?? string.Empty) + "|" + role;
            if (resolved.TryGetValue(cacheKey, out var known)) return known;

            candidates.Clear();
            if (!string.IsNullOrEmpty(speakerLabel))
            {
                var characterId = map != null && map.TryGet(speakerLabel, out var row) && row != null
                    ? row.characterId
                    : null;
                if (!string.IsNullOrEmpty(characterId)) candidates.Add(Normalize(characterId));
                candidates.Add(Normalize(VNSlug.Of(speakerLabel)));
            }
            if (role != VNSpeakerRole.Unknown && role != VNSpeakerRole.Character)
                candidates.Add(Normalize(role.ToString()));
            if (role == VNSpeakerRole.Character && !string.IsNullOrEmpty(speakerLabel))
                candidates.Add(Normalize(VNSlug.Of(speakerLabel)));

            string found = null;
            for (var i = 0; i < candidates.Count; i++)
            {
                var key = candidates[i];
                if (string.IsNullOrEmpty(key)) continue;
                if (Aliases.TryGetValue(key, out var alias) && VNVoiceScore.HasVoice(alias)) { found = alias; break; }
                if (VNVoiceScore.HasVoice(key)) { found = key; break; }
            }

            resolved[cacheKey] = found;
            return found;
        }

        /// <summary>
        /// Existence of one baked note. Answers are remembered: a line plucks every two characters and a
        /// Resources probe each time would cost more than the sound.
        /// </summary>
        private bool HasNote(string cue)
        {
            if (string.IsNullOrEmpty(cue)) return false;
            bool known;
            if (cueExists.TryGetValue(cue, out known)) return known;
            var probe = NoteProbe;
            known = probe != null ? probe(cue) : assets != null && assets.HasAudio(VNAudioBus.Voice, cue);
            cueExists[cue] = known;
            return known;
        }

        /// <summary>Drops the baked-clip cache, for example after re-running the synth script.</summary>
        public void ForgetNotes()
        {
            cueExists.Clear();
        }

        /// <summary>Asset-name safe form of a slug or id: lower case, underscores only.</summary>
        private static string Normalize(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return null;
            return raw.Trim().ToLowerInvariant().Replace('-', '_').Replace(' ', '_');
        }

        /// <summary>
        /// Voice key a script label borrows through the alias table, or null when the label stands on its own.
        /// Readable because the cast table is written from it: "Голос за стеклом" and "Вы" have no character id
        /// in the speaker map, and the one file that knows whose voice they use is this one. Without the seam the
        /// roster would seed fourteen rows and leave the operator and the protagonist out of the Inspector.
        /// </summary>
        public static string AliasedVoice(string speakerLabel)
        {
            var key = Normalize(VNSlug.Of(speakerLabel));
            if (string.IsNullOrEmpty(key)) return null;
            string target;
            return Aliases.TryGetValue(key, out target) ? target : null;
        }

        /// <summary>
        /// Same marks the typewriter holds on. Restated here instead of borrowed from the engine module: a
        /// presentation file must not depend on engine internals, and the set is one line of punctuation.
        /// </summary>
        private static bool IsPauseChar(char c)
        {
            return c == '.' || c == ',' || c == ':' || c == ';' || c == '!' || c == '?'
                   || c == '—' || c == '…';
        }
    }
}
