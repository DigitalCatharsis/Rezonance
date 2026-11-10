// REZONANCE VN ENGINE - content loading for the composition root.
// The importer writes generated artifacts into Resources (script data, localization tables, art);
// the staging overlay and the speaker map are hand authored under Assets/Rezonance/Data and are
// normally referenced by the boot scene. This class resolves all of it and never throws: whatever
// is missing becomes a logged note plus an empty object, so the game still boots and shows what is absent.
using System;
using System.Collections.Generic;
using UnityEngine;
using Rezonance.VN.Core;

namespace Rezonance.VN.Bootstrap
{
    /// <summary>Generated script data plus the hand authored staging layers, resolved once at boot.</summary>
    public sealed class VNContent
    {
        /// <summary>Resources subfolder of the importer output (ARCHITECTURE.md 4.1).</summary>
        public const string DataResourceFolder = "Rezonance/data";

        /// <summary>Resource name of the staging overlay when it is not referenced by the scene.</summary>
        public const string OverlayResourceName = "VNStageOverlay";

        /// <summary>Resource name of the speaker map when it is not referenced by the scene.</summary>
        public const string SpeakerMapResourceName = "VNSpeakerMap";

        /// <summary>Resource name of the cast table when it is not referenced by the scene.</summary>
        public const string RosterResourceName = "VNCharacterRoster";

        /// <summary>Indexed act, ready for the runtime and the glossary screen.</summary>
        public VNDataRegistry Registry { get; private set; }

        /// <summary>Raw deserialized script; kept for reports and the import fingerprint check.</summary>
        public VNScriptData ScriptData { get; private set; }

        /// <summary>Staging cues (backgrounds, portraits, audio) for nodes, branches and scenes.</summary>
        public VNStageOverlay Overlay { get; private set; }

        /// <summary>Speaker label to character/role/slot mapping.</summary>
        public VNSpeakerMap SpeakerMap { get; private set; }

        /// <summary>
        /// Hand authored cast table: faces, voices and labels of the named characters. Optional by design -
        /// every reader of it falls back to the naming rules when a row or a cell is missing, and to the code
        /// tables when the whole asset is.
        /// </summary>
        public VNCharacterRoster Roster { get; private set; }

        /// <summary>Act id the content was loaded for.</summary>
        public string ActId { get; private set; }

        /// <summary>True when the script data JSON was found and parsed.</summary>
        public bool HasScript => Registry != null && Registry.Scenes.Count > 0;

        /// <summary>Human readable notes about fallbacks; written to the boot log and the debug overlay.</summary>
        public string Notes { get; private set; }

        /// <summary>Loading progress for the boot splash: 0 before, 1 after Load.</summary>
        public float Progress { get; private set; }

        /// <summary>
        /// Reads the generated JSON, the overlay, the speaker map and the cast table.
        /// overlayFromScene / speakerMapFromScene / rosterFromScene are the serialized scene references; when
        /// they are null a Resources copy is tried, and only then an empty instance is created.
        /// </summary>
        public static VNContent Load(string actId, VNStageOverlay overlayFromScene, VNSpeakerMap speakerMapFromScene,
                                     VNCharacterRoster rosterFromScene = null)
        {
            var content = new VNContent();
            var notes = new List<string>(6);
            content.ActId = string.IsNullOrEmpty(actId) ? "act1" : actId;

            content.ScriptData = LoadScriptData(content.ActId, notes);
            content.Registry = VNDataRegistry.Build(content.ScriptData);
            content.Progress = 0.6f;

            content.Overlay = ResolveOverlay(overlayFromScene, notes);
            content.SpeakerMap = ResolveSpeakerMap(speakerMapFromScene, notes);
            content.Roster = ResolveRoster(rosterFromScene, notes);
            VNCharacterRoster.Current = content.Roster;
            content.Progress = 1f;

            content.Notes = string.Join(" | ", notes);
            VNLog.Info("Content", "loaded act '" + content.ActId + "': " + content.Summary());
            if (content.Notes.Length > 0) VNLog.Warn("Content", "fallbacks: " + content.Notes);
            return content;
        }

        /// <summary>Counter line for logs and the debug overlay: scenes, branches, nodes, menus, conditions, mini-games.</summary>
        public string Summary()
        {
            if (Registry == null) return "no registry";
            int scenes, branches, nodes, menus, conditions, miniGames, screenTexts;
            Registry.GetCounts(out scenes, out branches, out nodes, out menus, out conditions, out miniGames, out screenTexts);
            return scenes + " scenes, " + branches + " branches, " + nodes + " nodes, " + menus + " menus, "
                   + conditions + " conditionals, " + miniGames + " mini-games, " + screenTexts + " screen texts";
        }

        private static VNScriptData LoadScriptData(string actId, List<string> notes)
        {
            var path = DataResourceFolder + "/" + actId;
            var asset = Resources.Load<TextAsset>(path);
            if (asset == null)
            {
                notes.Add("script data Resources/" + path + ".json is missing - run Rezonance/Import Act I Markdown");
                return null;
            }

            try
            {
                var data = JsonUtility.FromJson<VNScriptData>(asset.text);
                if (data == null)
                {
                    notes.Add("Resources/" + path + " parsed to null");
                    return null;
                }
                if (data.formatVersion > VNDataFormat.Version)
                    notes.Add("data format " + data.formatVersion + " is newer than engine " + VNDataFormat.Version);
                if (!string.IsNullOrEmpty(data.sourcePath))
                    VNLog.Info("Content", "source: " + data.sourcePath + " sha " + ShortHash(data.sourceSha));
                return data;
            }
            catch (Exception e)
            {
                notes.Add("Resources/" + path + " is not valid JSON: " + e.Message);
                return null;
            }
        }

        private static VNStageOverlay ResolveOverlay(VNStageOverlay fromScene, List<string> notes)
        {
            if (fromScene != null)
            {
                fromScene.Reindex();
                return fromScene;
            }

            var inResources = Resources.Load<VNStageOverlay>(DataResourceFolder + "/" + OverlayResourceName);
            if (inResources != null)
            {
                inResources.Reindex();
                return inResources;
            }

            notes.Add("no VNStageOverlay assigned - backgrounds and portraits will stay default");
            var empty = ScriptableObject.CreateInstance<VNStageOverlay>();
            empty.name = "VNStageOverlay_Empty";
            empty.Reindex();
            return empty;
        }

        private static VNSpeakerMap ResolveSpeakerMap(VNSpeakerMap fromScene, List<string> notes)
        {
            if (fromScene != null)
            {
                fromScene.Reindex();
                return fromScene;
            }

            var inResources = Resources.Load<VNSpeakerMap>(DataResourceFolder + "/" + SpeakerMapResourceName);
            if (inResources != null)
            {
                inResources.Reindex();
                return inResources;
            }

            notes.Add("no VNSpeakerMap assigned - every speaker falls back to ambient role");
            var empty = ScriptableObject.CreateInstance<VNSpeakerMap>();
            empty.name = "VNSpeakerMap_Empty";
            empty.Reindex();
            return empty;
        }

        /// <summary>
        /// Cast table, scene reference first and Resources copy second. Unlike the other two hand authored
        /// assets it has no empty instance behind it: a missing roster is the state a project is in before
        /// anybody writes one down, and every reader already answers from the naming rules and the code tables
        /// in that case. Rezonance/Build Character Roster makes the asset.
        /// </summary>
        private static VNCharacterRoster ResolveRoster(VNCharacterRoster fromScene, List<string> notes)
        {
            if (fromScene != null)
            {
                fromScene.Reindex();
                return fromScene;
            }

            var inResources = Resources.Load<VNCharacterRoster>(DataResourceFolder + "/" + RosterResourceName);
            if (inResources != null)
            {
                inResources.Reindex();
                return inResources;
            }

            notes.Add("no VNCharacterRoster assigned - faces and voices fall back to the naming rules " +
                      "(Rezonance/Build Character Roster writes the table)");
            return null;
        }

        private static string ShortHash(string sha)
        {
            return string.IsNullOrEmpty(sha) ? "-" : (sha.Length <= 8 ? sha : sha.Substring(0, 8));
        }
    }
}
