// REZONANCE VN ENGINE - staging row types shared by the overlay and speaker map assets.
// These are plain serializable data classes; the ScriptableObject owners live in their own files
// (VNStageOverlay.cs, VNSpeakerMap.cs) because Unity resolves an asset's script by file name.
// Owner: contract layer. Written by the importer as stubs, edited by humans.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Rezonance.VN.Core
{
    /// <summary>How a cue row matches a node.</summary>
    public enum VNMatchKind
    {
        /// <summary>Exact node id.</summary>
        Node = 0,
        /// <summary>Any node inside this branch id.</summary>
        Branch = 1,
        /// <summary>Any node inside this scene id (lowest priority, used for the location default).</summary>
        Scene = 2
    }

    /// <summary>Audio instruction stored in an overlay row.</summary>
    [Serializable]
    public sealed class VNAudioRow
    {
        public VNAudioBus bus = VNAudioBus.Music;
        public string cueId;
        public float fadeSeconds = 1f;
        public bool loop = true;
        public bool stop;
    }

    /// <summary>One staging rule. Priority: Node &gt; Branch &gt; Scene; first hit wins per field.</summary>
    [Serializable]
    public sealed class VNStageCueRow
    {
        public VNMatchKind match = VNMatchKind.Scene;
        /// <summary>Id to match against (node/branch/scene id).</summary>
        public string matchId;
        public string backdropKey;
        public VNFadeKind fade = VNFadeKind.CrossFade;
        public float fadeSeconds = 0.6f;
        public bool fadeSpecified;
        public List<PortraitRef> portraits = new List<PortraitRef>();
        public bool hideAllPortraits;
        public List<VNAudioRow> audio = new List<VNAudioRow>();
        public string screenText;
        public float holdSeconds;
        public float typingSpeed;
        public string miniGameId;
        public string note;
    }

    /// <summary>Row of the speaker map: raw source label to engine identity.</summary>
    [Serializable]
    public sealed class VNSpeakerRow
    {
        /// <summary>Label exactly as in the markdown, e.g. "IRENA".</summary>
        public string label;
        /// <summary>Stable ascii id, e.g. "irena". Empty for ambient voices without portraits.</summary>
        public string characterId;
        public VNSpeakerRole role = VNSpeakerRole.Ambient;
        public PortraitSlot defaultSlot = PortraitSlot.None;
        public string defaultEmotion = "neutral";
        /// <summary>Localization key for the name plate; defaults to "name." + label slug when empty.</summary>
        public string nameKey;
        public int lineCount;
    }
}
