// REZONANCE VN ENGINE - act file format v2 runtime model (Docs/ACT_FORMAT_V2.md).
// Shape rules (ARCHITECTURE.md 4.2, JsonUtility): every file is parsed into one root object, every list is a
// List<T> of a [Serializable] class, and no enum field is read straight from JSON: the spec writes enumerables
// as words, so every enum-ish value here is a string parsed by the helpers below. The classes in this file are
// raw data only; the projection onto the format-1 model (VNSceneDef/VNBranchDef/VNNode + the VNNode.v2 payload)
// happens in VNActProjector so the whole state machine keeps running on one model.
using System;
using System.Collections.Generic;

namespace Rezonance.VN.Core
{
    // ------------------------------------------------------------------ index.json

    /// <summary>Root of Resources/Rezonance/data/acts/index.json - which acts exist and which one starts.</summary>
    [Serializable]
    public sealed class VNActsIndexData
    {
        public int format;
        public string startAct;
        public List<VNActIndexEntry> acts;

        /// <summary>Enabled entries sorted by order; the menu list.</summary>
        public List<VNActIndexEntry> OrderedEnabled()
        {
            var list = new List<VNActIndexEntry>();
            if (acts == null) return list;
            for (var i = 0; i < acts.Count; i++)
                if (acts[i] != null && acts[i].enabled) list.Add(acts[i]);
            list.Sort((a, b) => a.order.CompareTo(b.order));
            return list;
        }

        public VNActIndexEntry Find(string actId)
        {
            if (acts == null || string.IsNullOrEmpty(actId)) return null;
            for (var i = 0; i < acts.Count; i++)
                if (acts[i] != null && string.Equals(acts[i].id, actId, StringComparison.Ordinal)) return acts[i];
            return null;
        }

        public bool HasAny => acts != null && acts.Count > 0;
    }

    /// <summary>One row of the root index.</summary>
    [Serializable]
    public sealed class VNActIndexEntry
    {
        public string id;
        public string dir;
        public string title;
        public int order;
        public bool enabled = true;
        public string contentSha;
        public int scenes;

        /// <summary>Resources subfolder of the act: acts/&lt;dir&gt; (dir falls back to id).</summary>
        public string Folder => string.IsNullOrEmpty(dir) ? id : dir;
    }

    // ------------------------------------------------------------------ act.json

    /// <summary>Root of acts/&lt;dir&gt;/act.json: act meta plus every resource table of the act.</summary>
    [Serializable]
    public sealed class VNActDataV2
    {
        public int format;
        public string id;
        public string title;
        public string titleKey;
        public VNActEngineV2 engine;
        public VNActSourceV2 source;
        public List<VNGlossaryEntryV2> glossary;
        public List<VNLocationV2> locations;
        public List<VNEffectV2> effects;
        public List<VNAudioCueV2> audioCues;
        public List<VNMiniGameV2> miniGames;
        public List<VNCharacterV2> characters;
        public List<VNSceneRefV2> scenes;

        private readonly Dictionary<string, VNLocationV2> locationsById = new Dictionary<string, VNLocationV2>(StringComparer.Ordinal);
        private readonly Dictionary<string, VNEffectV2> effectsById = new Dictionary<string, VNEffectV2>(StringComparer.Ordinal);
        private readonly Dictionary<string, VNAudioCueV2> cuesById = new Dictionary<string, VNAudioCueV2>(StringComparer.Ordinal);
        private readonly Dictionary<string, VNCharacterV2> charactersById = new Dictionary<string, VNCharacterV2>(StringComparer.Ordinal);
        private readonly Dictionary<string, VNCharacterV2> charactersByLabel = new Dictionary<string, VNCharacterV2>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, VNSceneRefV2> scenesById = new Dictionary<string, VNSceneRefV2>(StringComparer.Ordinal);
        private bool indexed;

        /// <summary>Builds the lookup dictionaries (the Reindex pattern of the hand authored assets).</summary>
        public void Reindex()
        {
            locationsById.Clear(); effectsById.Clear(); cuesById.Clear();
            charactersById.Clear(); charactersByLabel.Clear(); scenesById.Clear();
            if (locations != null)
                for (var i = 0; i < locations.Count; i++)
                    if (locations[i] != null && !string.IsNullOrEmpty(locations[i].id)) locationsById[locations[i].id] = locations[i];
            if (effects != null)
                for (var i = 0; i < effects.Count; i++)
                    if (effects[i] != null && !string.IsNullOrEmpty(effects[i].id)) effectsById[effects[i].id] = effects[i];
            if (audioCues != null)
                for (var i = 0; i < audioCues.Count; i++)
                    if (audioCues[i] != null && !string.IsNullOrEmpty(audioCues[i].id)) cuesById[audioCues[i].id] = audioCues[i];
            if (characters != null)
                for (var i = 0; i < characters.Count; i++)
                {
                    var c = characters[i];
                    if (c == null || string.IsNullOrEmpty(c.id)) continue;
                    charactersById[c.id] = c;
                    if (c.labels != null)
                        for (var l = 0; l < c.labels.Count; l++)
                            if (!string.IsNullOrEmpty(c.labels[l])) charactersByLabel[c.labels[l]] = c;
                }
            if (scenes != null)
                for (var i = 0; i < scenes.Count; i++)
                    if (scenes[i] != null && !string.IsNullOrEmpty(scenes[i].id)) scenesById[scenes[i].id] = scenes[i];
            indexed = true;
        }

        private void EnsureIndexed() { if (!indexed) Reindex(); }

        public VNLocationV2 Location(string id) { EnsureIndexed(); return id != null && locationsById.TryGetValue(id, out var v) ? v : null; }
        public VNEffectV2 Effect(string id) { EnsureIndexed(); return id != null && effectsById.TryGetValue(id, out var v) ? v : null; }
        public VNAudioCueV2 AudioCue(string id) { EnsureIndexed(); return id != null && cuesById.TryGetValue(id, out var v) ? v : null; }
        public VNSceneRefV2 SceneRef(string id) { EnsureIndexed(); return id != null && scenesById.TryGetValue(id, out var v) ? v : null; }

        /// <summary>The character row behind a voice id or a speaker label; null when the file does not know them.</summary>
        public VNCharacterV2 Character(string idOrLabel)
        {
            EnsureIndexed();
            if (string.IsNullOrEmpty(idOrLabel)) return null;
            if (charactersById.TryGetValue(idOrLabel, out var byId)) return byId;
            if (charactersByLabel.TryGetValue(idOrLabel, out var byLabel)) return byLabel;
            return null;
        }

        /// <summary>Lowest engine format this act needs to play; 0 when the engine block is absent.</summary>
        public int MinFormat => engine != null ? engine.minFormat : 0;
    }

    /// <summary>engine { minFormat, optional[] }.</summary>
    [Serializable]
    public sealed class VNActEngineV2
    {
        public int minFormat;
        public List<string> optional;
    }

    /// <summary>source { name, versionLabel, sha256 } - provenance only, the runtime never reads it.</summary>
    [Serializable]
    public sealed class VNActSourceV2
    {
        public string name;
        public string versionLabel;
        public string sha256;
    }

    /// <summary>Glossary row with the extra termKey of format 2.</summary>
    [Serializable]
    public sealed class VNGlossaryEntryV2
    {
        public string id;
        public string term;
        public string definition;
        public string termKey;
    }

    /// <summary>locations[] row: one place of the act with its backdrop key and standing audio.</summary>
    [Serializable]
    public sealed class VNLocationV2
    {
        public string id;
        public string backdropKey;
        public List<string> ambience;
        public List<string> defaultFx;
    }

    /// <summary>effects[] row: a named staging effect. kind is a word (chroma, dim, flash, grain, ...).</summary>
    [Serializable]
    public sealed class VNEffectV2
    {
        public string id;
        public string kind;
        public float intensity = 0.5f;
        public string note;
    }

    /// <summary>audioCues[] row: the registry key every fx/sfx/ambience reference must resolve through.</summary>
    [Serializable]
    public sealed class VNAudioCueV2
    {
        public string id;
        public string bus;
        public string resource;
        public bool loop;
        public float defaultVolume = 1f;
        public string note;

        public VNAudioBus Bus => VNV2Parse.Bus(bus);
    }

    /// <summary>miniGames[] row.</summary>
    [Serializable]
    public sealed class VNMiniGameV2
    {
        public string id;
        public string kind;
        public string titleKey;
    }

    /// <summary>characters[] row: cast, slot, face rule and the reveal model of spec section 6.</summary>
    [Serializable]
    public sealed class VNCharacterV2
    {
        public string id;
        public string nameKey;
        public string voiceKey;
        public List<string> labels;
        /// <summary>Slot word ("Left", "None") or a number; the spec writes enumerables as words.</summary>
        public string slot;
        public string faceRule;
        public VNRevealV2 reveal;

        public PortraitSlot Slot => VNV2Parse.Slot(slot);

        /// <summary>por_{id}_{emotion} with the authored rule honoured; the spec default when the field is empty.</summary>
        public string FaceKey(string emotionId)
        {
            var rule = string.IsNullOrEmpty(faceRule) ? "por_{id}_{emotion}" : faceRule;
            var emo = string.IsNullOrEmpty(emotionId) ? "neutral" : emotionId;
            return rule.Replace("{id}", id ?? string.Empty).Replace("{emotion}", emo);
        }
    }

    /// <summary>reveal { before, after }.</summary>
    [Serializable]
    public sealed class VNRevealV2
    {
        public VNRevealBeforeV2 before;
        public VNRevealAfterV2 after;
    }

    /// <summary>reveal.before: what the plate and the stage show until after.match passes.</summary>
    [Serializable]
    public sealed class VNRevealBeforeV2
    {
        public string label;
        /// <summary>silhouette | none | placeholder | an explicit face key.</summary>
        public string face;
        public bool voiceHint;
    }

    /// <summary>reveal.after: the moment the character becomes canonical.</summary>
    [Serializable]
    public sealed class VNRevealAfterV2
    {
        /// <summary>nodeReached | flagSeen | chosen | sceneSeen.</summary>
        public string match;
        public string id;
    }

    /// <summary>scenes[] row of act.json: id, human title and the file that holds the branches.</summary>
    [Serializable]
    public sealed class VNSceneRefV2
    {
        public string id;
        public string title;
        public string file;
    }

    // ------------------------------------------------------------------ scene-*.json

    /// <summary>Root of one scene file.</summary>
    [Serializable]
    public sealed class VNSceneDataV2
    {
        public string id;
        public string title;
        public string location;
        public List<string> openingFx;
        public List<VNBranchV2> branches;
    }

    /// <summary>One branch block of a scene file.</summary>
    [Serializable]
    public sealed class VNBranchV2
    {
        public string id;
        public string title;
        public int sourceLine;
        public List<VNNodeV2> nodes;
    }

    /// <summary>One node of a scene file: everything the spec section 5 table allows.</summary>
    [Serializable]
    public sealed class VNNodeV2
    {
        public string id;
        /// <summary>Line | Remark | Narration | Menu | Conditional | MiniGame | ScreenText | End.</summary>
        public string kind;
        public string text;
        public string delivery;
        public VNSpeakerV2 speaker;
        public VNFaceV2 face;
        public string backdrop;
        public List<string> fx;
        public List<VNSfxV2> sfx;
        public VNTypeV2 type;
        public float hold;
        public string screenText;
        public List<string> stateWrites;
        public VNConditionV2 condition;
        /// <summary>JSON key is "goto"; the field is renamed by VNJsonV2.Normalize because goto is a C# keyword.</summary>
        public VNGotoV2 gotoV2;
        public List<VNOptionV2> options;
    }

    /// <summary>speaker object: the three independent answers of spec section 6 minus the face.</summary>
    [Serializable]
    public sealed class VNSpeakerV2
    {
        public string voice;
        public string labelKey;
        public string labelRaw;
        /// <summary>"auto" takes characters[].reveal; any other value overrides; empty means auto too.</summary>
        public string reveal;
        public string role;

        public bool UsesTableReveal => string.IsNullOrEmpty(reveal) || string.Equals(reveal, "auto", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>face object of a node.</summary>
    [Serializable]
    public sealed class VNFaceV2
    {
        public string emotion;
        /// <summary>auto | center | left | ... | a slot number as text.</summary>
        public string slot;
        /// <summary>set | inherit | hide-all | auto.</summary>
        public string mode;
        public string portrait;

        public string ModeLower => (mode ?? "set").Trim().ToLowerInvariant();
    }

    /// <summary>sfx[] element: one line sound with its trigger point.</summary>
    [Serializable]
    public sealed class VNSfxV2
    {
        /// <summary>start | char | end.</summary>
        public string at;
        /// <summary>Visible-character index used when at == char.</summary>
        public int index;
        /// <summary>Key into audioCues; a path is a build error (spec section 10).</summary>
        public string cue;
        public float volume = 1f;
        /// <summary>True = this entry stops the cue instead of starting it (the generator emits it for ambience beds).</summary>
        public bool stop;
    }

    /// <summary>type object: per-line pacing.</summary>
    [Serializable]
    public sealed class VNTypeV2
    {
        public float speed;
        public bool instantIfSet;
    }

    /// <summary>condition object of a Conditional node.</summary>
    [Serializable]
    public sealed class VNConditionV2
    {
        public string expr;
        public string raw;
        public string binding;
    }

    /// <summary>goto object of a node (renamed from the JSON key "goto" before parsing).</summary>
    [Serializable]
    public sealed class VNGotoV2
    {
        public string branch;
        public string menu;
        public string resume;
    }

    /// <summary>One menu option authored in a format-2 scene file.</summary>
    [Serializable]
    public sealed class VNOptionV2
    {
        public string id;
        public string label;
        /// <summary>Branch id inside the same scene file, or a full dotted branch id (the shape of spec section 4).</summary>
        public string branch;
        /// <summary>
        /// The generated act files write the target as a goto object here too, exactly like a node does; the JSON
        /// key is "goto" and the field is renamed by <see cref="VNJsonV2.NormalizeGoto"/> because goto is a
        /// C# keyword. When both are present goto.branch wins, since the two carry the same reference.
        /// </summary>
        public VNGotoV2 gotoV2;
        public bool returnsToMenu;
        /// <summary>
        /// Flow the option was authored or inferred to: advance, return, submenu, back (Docs/ACT_FORMAT_V2.md
        /// section 5). Absent on a file written before the marks existed, which the projector reads through the
        /// legacy bool instead of guessing.
        /// </summary>
        public string flow;
        /// <summary>Author bracket the flow came from: continue, question, optional, submenu, back. Empty when the question rule decided.</summary>
        public string marker;
        /// <summary>Tone badge key of the option, out of the closed VNChoiceSemantics set.</summary>
        public string badge;
        /// <summary>True on «назад»: the option closes this list and hands back the parent list.</summary>
        public bool backToParent;
        /// <summary>Declarations of what the engine writes when this option is taken (spec section 9).</summary>
        public List<string> stateWrites;

        /// <summary>Branch reference of the option, whichever of the two shapes the file used.</summary>
        public string BranchRef => gotoV2 != null && !string.IsNullOrEmpty(gotoV2.branch) ? gotoV2.branch : branch;

        /// <summary>A "menu" goto is the question form: the branch answers and hands the same menu back.</summary>
        public bool BackToMenu => returnsToMenu || (gotoV2 != null && !string.IsNullOrEmpty(gotoV2.menu));

        /// <summary>
        /// Flow of the option: what the file says, or the legacy bool when the file predates the author's marks.
        /// </summary>
        public string FlowOrLegacy => VNChoiceSemantics.FlowOrDefault(flow, BackToMenu);
    }

    // ------------------------------------------------------------------ word-to-enum parsers

    /// <summary>
    /// The spec writes every enumerable as a word, and JsonUtility reads enum fields only as numbers, so the
    /// model keeps the words and parses them here. Unknown words never throw: they answer the documented
    /// fallback and the caller logs it once (format law 5).
    /// </summary>
    public static class VNV2Parse
    {
        /// <summary>Spec section 5 kind words onto the closed VNNodeKind set. "End" maps to Narration plus the IsEnd payload flag.</summary>
        public static VNNodeKind Kind(string word, out bool isEnd)
        {
            isEnd = false;
            switch ((word ?? string.Empty).Trim())
            {
                case "Line": return VNNodeKind.Dialogue;
                case "Remark": return VNNodeKind.Remark;
                case "Narration": return VNNodeKind.Narration;
                case "Menu": return VNNodeKind.Menu;
                case "Conditional": return VNNodeKind.Conditional;
                case "MiniGame": return VNNodeKind.MiniGame;
                case "ScreenText": return VNNodeKind.ScreenText;
                case "InnerVoice": return VNNodeKind.InnerVoice;
                case "End": isEnd = true; return VNNodeKind.Narration;
                default: return VNNodeKind.Unknown;
            }
        }

        public static VNSpeakerRole Role(string word, VNSpeakerRole fallback)
        {
            switch ((word ?? string.Empty).Trim())
            {
                case "Character": return VNSpeakerRole.Character;
                case "Player": return VNSpeakerRole.Player;
                case "InnerVoice": return VNSpeakerRole.InnerVoice;
                case "Ambient": return VNSpeakerRole.Ambient;
                case "System": return VNSpeakerRole.System;
                default: return fallback;
            }
        }

        /// <summary>Bus word onto VNAudioBus; unknown answers Sfx (the safest one-shot bus).</summary>
        public static VNAudioBus Bus(string word)
        {
            switch ((word ?? string.Empty).Trim().ToLowerInvariant())
            {
                case "master": return VNAudioBus.Master;
                case "music": return VNAudioBus.Music;
                case "ambience": case "ambient": return VNAudioBus.Ambience;
                case "voice": return VNAudioBus.Voice;
                case "sfx": return VNAudioBus.Sfx;
                default: return VNAudioBus.Sfx;
            }
        }

        /// <summary>face.slot word or number; "auto" and unknown answers map onto None and the characters table decides.</summary>
        public static PortraitSlot Slot(string word)
        {
            switch ((word ?? string.Empty).Trim().ToLowerInvariant())
            {
                case "farleft": return PortraitSlot.FarLeft;
                case "left": return PortraitSlot.Left;
                case "center": return PortraitSlot.Center;
                case "right": return PortraitSlot.Right;
                case "farright": return PortraitSlot.FarRight;
                case "none": return PortraitSlot.None;
            }
            int n;
            if (int.TryParse((word ?? string.Empty).Trim(), out n)) return (PortraitSlot)ClampInt(n, 0, 5);
            return PortraitSlot.None;
        }

        /// <summary>sfx.at word: start | char | end.</summary>
        public static SfxAt At(string word)
        {
            switch ((word ?? string.Empty).Trim().ToLowerInvariant())
            {
                case "char": return SfxAt.Char;
                case "end": return SfxAt.End;
                default: return SfxAt.Start;
            }
        }

        public static int ClampInt(int value, int lo, int hi)
        {
            if (value < lo) return lo;
            return value > hi ? hi : value;
        }
    }

    /// <summary>Trigger point of one line sound effect.</summary>
    public enum SfxAt
    {
        Start = 0,
        Char = 1,
        End = 2
    }
}
