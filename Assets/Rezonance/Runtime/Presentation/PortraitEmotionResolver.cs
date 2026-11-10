// REZONANCE VN ENGINE - turns a delivery brief into a portrait emotion id.
// The engine hands the raw markdown brief ("shtopotom", "neglyako", "krikom") to presentation through
// the directors; this helper keeps that vocabulary in one place. Unknown text falls back to neutral.
// The library is consulted before a variant is proposed: art arrives per character, so an emotion the
// artist has not drawn yet must show the neutral portrait instead of a flat placeholder plate.
using System;
using System.Collections.Generic;
using Rezonance.VN.Core;

namespace Rezonance.VN.Presentation
{
    /// <summary>Maps delivery hints and overlay hints onto emotion ids used in por_&lt;character&gt;_&lt;emotion&gt; keys.</summary>
    public sealed class PortraitEmotionResolver : IVNEmotionResolver
    {
        /// <summary>Emotion used when nothing else matched.</summary>
        public const string DefaultEmotion = "neutral";

        private const string LogArea = "emotion";

        private static readonly string[] EmotionNames =
        {
            "neutral", "soft", "angry", "sad", "smile", "happy", "surprised", "serious",
            "thinking", "mocking", "worried", "tense", "cold", "calm", "tired", "blank"
        };

        // Keys are already ascii slugs; VNSlug transliterates the Cyrillic brief before lookup.
        private static readonly Dictionary<string, string> TokenMap = BuildTokenMap();

        private static readonly List<string> OrderedTokens = SortedKeys(TokenMap);

        private readonly Dictionary<string, string> custom = new Dictionary<string, string>(StringComparer.Ordinal);

        // Existence probes are asked per line; Resources.Load is cheap but not free, and the answer never
        // changes inside a session unless art is imported, so the cache is allowed to be sticky.
        private readonly Dictionary<string, bool> existence = new Dictionary<string, bool>(StringComparer.Ordinal);

        private VNSpeakerMap speakerMap;
        private AssetLibrary assets;

        /// <summary>Creates the resolver. Both arguments may be null and assigned later.</summary>
        public PortraitEmotionResolver(VNSpeakerMap map = null, AssetLibrary library = null)
        {
            speakerMap = map;
            assets = library ?? AssetLibrary.Shared;
        }

        /// <summary>Speaker map consulted for per-character default emotions.</summary>
        public VNSpeakerMap SpeakerMap
        {
            get => speakerMap;
            set => speakerMap = value;
        }

        /// <summary>
        /// Optional existence rule, used instead of the asset library. Tests and editor tools set it to answer
        /// without touching Resources; a null probe means "ask the library and remember the answer".
        /// </summary>
        public Func<string, bool> AssetProbe { get; set; }

        /// <summary>Asset source used to test whether an emotion variant is actually drawn.</summary>
        public AssetLibrary Assets
        {
            get => assets;
            set { assets = value; existence.Clear(); }
        }

        /// <summary>Drops the existence cache, for example after importing new portrait art.</summary>
        public void ForgetExistence()
        {
            existence.Clear();
        }


        /// <summary>Emotion ids this resolver recognises.</summary>
        public static IEnumerable<string> KnownEmotions => EmotionNames;

        /// <summary>Adds or overrides a delivery token, e.g. "skvoz Zuby" to "angry".</summary>
        public void RegisterToken(string deliveryToken, string emotionId)
        {
            if (string.IsNullOrEmpty(deliveryToken) || string.IsNullOrEmpty(emotionId)) return;
            custom[Compact(VNSlug.Of(deliveryToken))] = NormalizeEmotion(emotionId);
        }

        /// <summary>True when the text is one of the known emotion ids.</summary>
        public static bool IsKnownEmotion(string emotion)
        {
            if (string.IsNullOrEmpty(emotion)) return false;
            var slug = VNSlug.Of(emotion);
            for (var i = 0; i < EmotionNames.Length; i++)
                if (string.Equals(EmotionNames[i], slug, StringComparison.Ordinal)) return true;
            return false;
        }

        /// <summary>Lowercase ascii emotion id; unknown values return themselves so an authored set still works.</summary>
        public static string NormalizeEmotion(string emotion)
        {
            if (string.IsNullOrEmpty(emotion)) return DefaultEmotion;
            return VNSlug.Of(emotion);
        }

        /// <summary>Emotion implied by a delivery brief, or null when the brief says nothing.</summary>
        public string FromDelivery(string delivery)
        {
            if (string.IsNullOrEmpty(delivery)) return null;

            // VNSlug keeps the separators a Cyrillic phrase gains ("ele slyshno" to "ele-slyshno"), so both
            // sides of every lookup use the compact form. Without this the real act briefs - "шёпотом",
            // "еле слышно", "вполголоса" - never meet the vocabulary and every line keeps the default face.
            var compact = Compact(VNSlug.Of(delivery));
            if (string.IsNullOrEmpty(compact) || compact == "untitled") return null;

            var local = custom.Count > 0;
            if (local && custom.TryGetValue(compact, out var customHit)) return customHit;
            if (TokenMap.TryGetValue(compact, out var exact)) return exact;

            foreach (var token in OrderedTokens)
            {
                if (token.Length < 4) continue;
                if (compact.IndexOf(token, StringComparison.Ordinal) < 0) continue;
                return TokenMap[token];
            }

            if (IsKnownEmotion(compact)) return compact;
            return null;
        }

        /// <summary>
        /// Resolution order: explicit overlay emotion, delivery brief, speaker map default, neutral.
        /// </summary>
        public string Resolve(string overlayEmotion, string delivery, string speakerLabel)
        {
            if (!string.IsNullOrEmpty(overlayEmotion)) return NormalizeEmotion(overlayEmotion);

            var fromDelivery = FromDelivery(delivery);
            if (!string.IsNullOrEmpty(fromDelivery)) return fromDelivery;

            var fromMap = DefaultEmotionFor(speakerLabel);
            if (!string.IsNullOrEmpty(fromMap)) return NormalizeEmotion(fromMap);

            return DefaultEmotion;
        }

        /// <inheritdoc/>
        public string EmotionFor(string speakerLabel, string delivery, string overlayEmotion = null)
        {
            return Resolve(overlayEmotion, delivery, speakerLabel);
        }

        /// <summary>Convenience overload for a node: reads speaker and delivery straight from the data.</summary>
        public string ResolveForNode(VNNode node, string overlayEmotion = null)
        {
            if (node == null) return DefaultEmotion;
            return Resolve(overlayEmotion, node.delivery, node.speaker);
        }

        /// <summary>
        /// Builds a portrait reference for a speaker label. Returns null when the speaker map has no
        /// portrait for that label (ambient voices), so the caller can skip the slot entirely.
        /// The emotion is downgraded to the authored default when the variant has no art yet.
        /// </summary>
        public PortraitRef? ResolvePortrait(string speakerLabel, string delivery, string overlayEmotion = null,
                                            PortraitSlot? forcedSlot = null)
        {
            if (string.IsNullOrEmpty(speakerLabel)) return null;

            var wanted = Resolve(overlayEmotion, delivery, speakerLabel);

            VNSpeakerRow row;
            if (speakerMap != null && speakerMap.TryGet(speakerLabel, out row) && row != null)
            {
                if (string.IsNullOrEmpty(row.characterId)) return null;
                var slot = forcedSlot ?? row.defaultSlot;
                if (slot == PortraitSlot.None) return null;
                return new PortraitRef(row.characterId, PickEmotion(row.characterId, wanted, row.defaultEmotion), slot);
            }

            if (forcedSlot == null || forcedSlot == PortraitSlot.None) return null;
            var slug = VNSlug.Of(speakerLabel);
            return new PortraitRef(slug, PickEmotion(slug, wanted, null), forcedSlot.Value);
        }

        /// <summary>True when a portrait texture or sprite exists for this character and emotion.</summary>
        public bool HasArt(string characterId, string emotion)
        {
            if (string.IsNullOrEmpty(characterId)) return false;
            var key = new PortraitRef(characterId,
                                      string.IsNullOrEmpty(emotion) ? DefaultEmotion : emotion,
                                      PortraitSlot.Left).AssetKey;
            return HasAsset(key);
        }

        /// <summary>
        /// Emotion to draw: the wanted variant when its art exists, else the authored default, else neutral,
        /// else the wanted value itself (no art at all yet - the placeholder plate is then the honest answer).
        /// </summary>
        public string PickEmotion(string characterId, string wanted, string authoredDefault)
        {
            if (string.IsNullOrEmpty(characterId) || string.IsNullOrEmpty(wanted)) return wanted;
            if (HasArt(characterId, wanted)) return wanted;
            if (!string.IsNullOrEmpty(authoredDefault) && HasArt(characterId, authoredDefault))
                return NormalizeEmotion(authoredDefault);
            if (HasArt(characterId, DefaultEmotion)) return DefaultEmotion;
            return wanted;
        }

        private bool HasAsset(string key)
        {
            var probe = AssetProbe;
            if (probe != null) return probe(key);
            if (assets == null) return true;
            bool cached;
            if (existence.TryGetValue(key, out cached)) return cached;
            var found = assets.Has(key);
            existence[key] = found;
            return found;
        }


        /// <summary>Default emotion authored for a speaker label.</summary>
        public string DefaultEmotionFor(string speakerLabel)
        {
            if (speakerMap == null || string.IsNullOrEmpty(speakerLabel)) return null;
            if (!speakerMap.TryGet(speakerLabel, out var row) || row == null) return null;
            return string.IsNullOrEmpty(row.defaultEmotion) ? null : row.defaultEmotion;
        }

        private static List<string> SortedKeys(Dictionary<string, string> map)
        {
            // Longest token first so "neglyako" wins over a short substring that appears inside it.
            var keys = new List<string>(map.Keys);
            keys.Sort((a, b) =>
            {
                var byLength = b.Length.CompareTo(a.Length);
                return byLength != 0 ? byLength : string.CompareOrdinal(a, b);
            });
            return keys;
        }

        private static Dictionary<string, string> BuildTokenMap()
        {
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            Add(map, "soft", "shtopotom", "shopotom", "polushopotom", "polugolosom", "negromko",
                    "whisper", "whispering", "quietly", "softly", "underhisbreath", "inhalfearnest");
            Add(map, "angry", "krikom", "krichit", "krik", "rezko", "rykom", "grubo", "vysokimtomom",
                    "nesteryadno", "skvozzuby", "shout", "shouting", "shouts", "scream", "screaming",
                    "angrily", "harshly", "barked", "snarled", "furiously");
            Add(map, "sad", "plachet", "solezami", "pechalno", "tikhopechalno", "upalo", "vnachale",
                    "crying", "weeping", "sadly", "mournfully", "tearfully");
            Add(map, "smile", "uLybaetsya", "sulybkoy", "uLybka", "dobro", "myagko", "smiling",
                    "withasmile", "smiles", "warmly", "fondly", "gently");
            Add(map, "happy", "veselo", "radostno", "livko", "happy", "joyfully", "cheerfully", "delighted");
            Add(map, "surprised", "udivlyonno", "izumlyonno", "astronomicheski", "smtuleniem",
                    "surprised", "astonished", "startled", "inconvenience", "confused", "puzzled");
            Add(map, "serious", "serlezno", "seriozno", "strogo", "suho", "ofitsialno", "solemnly",
                    "gravely", "strictly", "sternly", "businesslike");
            Add(map, "thinking", "zadumchivo", "zadumalsya", "razmyshlyaem", "podoumluya",
                    "thoughtfully", "pondering", "musing", "considering", "reflective");
            Add(map, "mocking", "nasmeshlivo", "ilyonno", "irenichno", "sarkasticheski", "kogto", "mocking",
                    "sarcastic", "sarcastically", "teasing", "ironically", "smugly");
            Add(map, "worried", "vstrevozhno", "bespokoyno", "trevozhno", "nedoumenno", "anxious",
                    "worried", "uneasily", "apprehensive", "nervously", "troubled");
            Add(map, "tense", "napryazhenno", "rezko", "tensely", "taut", "strained", "tight");
            Add(map, "cold", "kholodno", "otstranenno", "bezzhalno", "coldly", "detached", "flatly",
                    "impersonal", "icily");
            Add(map, "calm", "spokoyno", "roavno", "medlenno", "calmly", "evenly", "composed", "placidly", "level");
            Add(map, "tired", "ustalo", "tomno", "iznurenno", "wearily", "tiredly", "exhausted", "weary");
            Add(map, "blank", "neglyako", "bezrazlichno", "avtomaticheski", "nonchalant", "blankly",
                    "indifferently", "flat", "neutral", "matteroffactly");

            // The vocabulary of this act: the words the READABLE text actually uses in a speaker head.
            // Keys are written in their compact slug form because that is what a lookup compares against and
            // VNSlug is what produces it from Cyrillic. Briefs that say who is addressed or where the
            // character stands ("Глории, коротко", "от двери, не оборачиваясь", "текст на чипе",
            // "внутренний голос") are deliberately absent: they are staging or a channel, not a face, and the
            // authored default is the honest answer.
            Add(map, "soft", "shepotom", "shtopotom", "tikho", "vpolgolosa", "polugolosom", "ele slyshno");
            Add(map, "calm", "rovno", "bez izmeneniya intonatsii");
            Add(map, "cold", "glukho");
            Add(map, "serious", "korotko", "chetko", "sukho");
            Add(map, "mocking", "skepticheski", "skepsis");
            Add(map, "tired", "tyazhelo");
            Add(map, "angry", "ryvom", "sderzhannaya zlost");
            return map;
        }

        private static void Add(Dictionary<string, string> map, string emotion, params string[] tokens)
        {
            for (var i = 0; i < tokens.Length; i++)
            {
                var slug = Compact(VNSlug.Of(tokens[i]));
                if (string.IsNullOrEmpty(slug) || slug == "untitled") continue;
                map[slug] = emotion;
            }
        }

        /// <summary>Drops the separators a transliterated phrase gains, so "ele-slyshno" and "eleslyshno" agree.</summary>
        static string Compact(string slug)
        {
            if (string.IsNullOrEmpty(slug)) return slug;
            if (slug.IndexOf('-') < 0 && slug.IndexOf('_') < 0 && slug.IndexOf(' ') < 0) return slug;
            var sb = new System.Text.StringBuilder(slug.Length);
            for (var i = 0; i < slug.Length; i++)
            {
                var c = slug[i];
                if (c == '-' || c == '_' || c == ' ') continue;
                sb.Append(c);
            }
            return sb.ToString();
        }
    }
}
