// REZONANCE VN EDITOR - speaker map seeder.
// Seeds VNSpeakerMap.asset from the labels actually found in the script. Existing rows are never
// rewritten: only lineCount is refreshed in place, so hand-authored slots and ids survive a reimport.
// The known-character table is keyed by ascii slug, not by the Cyrillic label, so a source file
// re-saved without a BOM cannot silently break the identity of a character.
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Rezonance.VN.Core;

namespace Rezonance.VN.Import
{
    /// <summary>Result of one seeding pass, consumed by the validation report.</summary>
    public sealed class VNSpeakerSeedResult
    {
        public int NewRows;
        public int RefreshedRows;
        /// <summary>Existing rows that had no identity and got one from the known-cast table.</summary>
        public int RepairedRows;
        public readonly List<string> NewLabels = new List<string>();
        public readonly List<string> OrphanLabels = new List<string>();
    }

    /// <summary>Builds and refreshes the label -> character / role / slot map.</summary>
    public static class VNSpeakerMapGenerator
    {
        sealed class Known
        {
            public string[] Slugs;
            public string CharacterId;
            public VNSpeakerRole Role;
            public PortraitSlot Slot;

            public Known(string slug, string characterId, VNSpeakerRole role, PortraitSlot slot)
                : this(new string[] { slug }, characterId, role, slot)
            {
            }

            /// <summary>
            /// Several slugs per character: VNSlug transliterates, so the Russian name and its latinised spelling
            /// differ (ГЛОРИЯ is "gloriya", not "gloria") and both have to reach the same character id.
            /// </summary>
            public Known(string[] slugs, string characterId, VNSpeakerRole role, PortraitSlot slot)
            {
                Slugs = slugs;
                CharacterId = characterId;
                Role = role;
                Slot = slot;
            }

            public bool Matches(string slug)
            {
                if (Slugs == null) return false;
                for (var i = 0; i < Slugs.Length; i++)
                    if (Slugs[i] == slug) return true;
                return false;
            }
        }

        /// <summary>
        /// Named cast. The key is the VNSlug of the Cyrillic label (so "liberti" is the label LIBERTI), the id is
        /// the ascii character id of ARCHITECTURE.md section 8, the slot follows the staging decision:
        /// IRENA Left, GLORIA Center, AGATA Right, LIBERTI FarLeft, TEREN FarRight, everyone else None.
        /// </summary>
        static readonly Known[] KnownLabels =
        {
            new Known("irena", "irena", VNSpeakerRole.Character, PortraitSlot.Left),
            new Known(new string[] { "gloriya", "gloria" }, "gloria", VNSpeakerRole.Character, PortraitSlot.Center),
            new Known("agata", "agata", VNSpeakerRole.Character, PortraitSlot.Right),
            new Known("liberti", "liberty", VNSpeakerRole.Character, PortraitSlot.FarLeft),
            new Known("teren", "teren", VNSpeakerRole.Character, PortraitSlot.FarRight),
            new Known("minerva", "minerva", VNSpeakerRole.Character, PortraitSlot.None),
            new Known("nika", "nika", VNSpeakerRole.Character, PortraitSlot.None),
            new Known("ruta", "ruta", VNSpeakerRole.Character, PortraitSlot.None),
            new Known("barmen", "bartender", VNSpeakerRole.Character, PortraitSlot.None),
            new Known("salvator", "salvator", VNSpeakerRole.Character, PortraitSlot.None),
            new Known("liora", "liora", VNSpeakerRole.Character, PortraitSlot.None),
            new Known(new string[] { "semen", "semyon" }, "semen", VNSpeakerRole.Character, PortraitSlot.None),
            // Рем - новый именованный персонаж Акта I: человек за матовым стеклом в «Камере, из которой никто
            // не вышел», который потом догоняет группу и говорит так, будто Ирена и Глория его не видят. Он
            // персонаж, а не фон, но место на сцене решает постановщик: пока слота нет, у него именная плашка
            // без портрета - как у Минервы и Ника.
            new Known("rem", "rem", VNSpeakerRole.Character, PortraitSlot.None),
            new Known("vy", string.Empty, VNSpeakerRole.Player, PortraitSlot.None)
        };

        /// <summary>Machine voices: name plate only, no portrait, system styling.</summary>
        static readonly HashSet<string> SystemSlugs = new HashSet<string>(StringComparer.Ordinal)
        {
            "ekran", "terminal", "ekran-peredatchika", "arhivnaya-stroka",
            "golos-sistemy", "golos-iz-terminala", "golos-sluzhby", "golos-vedushchey",
            "zhenskiy-golos", "zhenskiy-golos-iz-dinamika"
        };

        /// <summary>Slug of the player label ("Vy"), used to keep player roles stable.</summary>
        public const string PlayerSlug = "vy";

        /// <summary>Loads the map asset or creates a fresh one at the given project path.</summary>
        public static VNSpeakerMap LoadOrCreate(string assetPath)
        {
            var map = AssetDatabase.LoadAssetAtPath<VNSpeakerMap>(assetPath);
            if (map != null) return map;
            VNAssetRepair.ReplaceUnresolvedAsset(assetPath);
            map = ScriptableObject.CreateInstance<VNSpeakerMap>();
            map.name = "VNSpeakerMap";
            AssetDatabase.CreateAsset(map, assetPath);
            return map;
        }

        /// <summary>Seeds missing rows, refreshes the counters, lists rows the script no longer uses.</summary>
        public static VNSpeakerSeedResult Seed(VNSpeakerMap map, VNParseResult res)
        {
            var result = new VNSpeakerSeedResult();
            if (map == null || res == null) return result;

            for (var i = 0; i < res.SpeakerOrder.Count; i++)
            {
                var label = res.SpeakerOrder[i];
                var count = res.SpeakerCounts[label];
                VNSpeakerRow existing;
                if (map.TryGet(label, out existing))
                {
                    if (existing.lineCount != count) existing.lineCount = count;
                    // A row an author has touched keeps its values: only a row that still carries no identity at
                    // all is treated as the placeholder it was. The known-cast table has since learned the label
                    // (ГЛОРИЯ transliterates to "gloriya", not "gloria"), so the id, role and slot are filled in
                    // here instead of waiting for someone to notice that a 493 line character has no portrait.
                    if (ApplyKnown(existing)) result.RepairedRows++;
                    result.RefreshedRows++;
                    continue;
                }
                var row = BuildRow(label, count);
                map.UpsertRow(row);
                result.NewRows++;
                result.NewLabels.Add(label + " -> " +
                    (string.IsNullOrEmpty(row.characterId) ? "(no id)" : row.characterId) + " / " +
                    row.role + " / " + row.defaultSlot);
            }

            map.Reindex();
            var rows = map.Rows;
            for (var i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                if (row == null || string.IsNullOrEmpty(row.label)) continue;
                int count;
                if (!res.SpeakerCounts.TryGetValue(row.label, out count))
                {
                    count = 0;
                    result.OrphanLabels.Add(row.label);
                }
                if (row.lineCount != count) row.lineCount = count;
            }

            EditorUtility.SetDirty(map);
            return result;
        }

        /// <summary>Builds a row for a label that is not in the map yet.</summary>
        public static VNSpeakerRow BuildRow(string label, int lineCount)
        {
            var slug = VNSlug.Of(label ?? string.Empty);
            var row = new VNSpeakerRow
            {
                label = label,
                role = VNSpeakerRole.Ambient,
                characterId = string.Empty,
                defaultSlot = PortraitSlot.None,
                defaultEmotion = "neutral",
                nameKey = VNImportNaming.NameKey(label),
                lineCount = lineCount
            };

            for (var i = 0; i < KnownLabels.Length; i++)
            {
                if (!KnownLabels[i].Matches(slug)) continue;
                row.characterId = KnownLabels[i].CharacterId;
                row.role = KnownLabels[i].Role;
                row.defaultSlot = KnownLabels[i].Slot;
                return row;
            }

            if (SystemSlugs.Contains(slug)) row.role = VNSpeakerRole.System;
            return row;
        }

        /// <summary>
        /// Fills a row that is still an untouched placeholder from the known-cast table.
        /// Returns true when the row changed; authored ids, roles and slots are never overwritten.
        /// </summary>
        public static bool ApplyKnown(VNSpeakerRow row)
        {
            if (row == null || !string.IsNullOrEmpty(row.characterId) || row.role != VNSpeakerRole.Ambient)
                return false;
            var before = row.role;
            var slug = VNSlug.Of(row.label ?? string.Empty);
            for (var i = 0; i < KnownLabels.Length; i++)
            {
                if (!KnownLabels[i].Matches(slug)) continue;
                row.characterId = KnownLabels[i].CharacterId;
                row.role = KnownLabels[i].Role;
                row.defaultSlot = KnownLabels[i].Slot;
                return true;
            }
            if (!SystemSlugs.Contains(slug)) return false;
            row.role = VNSpeakerRole.System;
            return row.role != before;
        }

        /// <summary>
        /// Stamps the role of every node from the map, keeping inner-voice nodes as InnerVoice and player
        /// lines as Player. Run after seeding so the JSON carries the resolved roles.
        /// </summary>
        public static int ApplyRolesToNodes(VNScriptData data, VNSpeakerMap map)
        {
            if (data == null || map == null || data.scenes == null) return 0;
            var stamped = 0;
            for (var s = 0; s < data.scenes.Count; s++)
            {
                var scene = data.scenes[s];
                if (scene == null || scene.branches == null) continue;
                for (var b = 0; b < scene.branches.Count; b++)
                {
                    var branch = scene.branches[b];
                    if (branch == null || branch.nodes == null) continue;
                    for (var n = 0; n < branch.nodes.Count; n++)
                    {
                        var node = branch.nodes[n];
                        if (node == null || string.IsNullOrEmpty(node.speaker)) continue;
                        if (node.kind == VNNodeKind.InnerVoice)
                        {
                            node.role = VNSpeakerRole.InnerVoice;
                            stamped++;
                            continue;
                        }
                        if (VNSlug.Of(node.speaker) == PlayerSlug) node.role = VNSpeakerRole.Player;
                        else node.role = map.RoleOf(node.speaker);
                        stamped++;
                    }
                }
            }
            return stamped;
        }

        /// <summary>Labels that carry a portrait slot - used by the report and the placeholder tool.</summary>
        public static List<string> LabelsWithPortrait(VNSpeakerMap map)
        {
            var list = new List<string>();
            if (map == null) return list;
            var rows = map.Rows;
            for (var i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                if (row == null || string.IsNullOrEmpty(row.characterId)) continue;
                if (row.defaultSlot == PortraitSlot.None) continue;
                list.Add(row.label);
            }
            list.Sort(StringComparer.Ordinal);
            return list;
        }

        /// <summary>
        /// Portrait keys the placeholder tool must provide: one per character that has an id at all, whether or
        /// not the staging decision gives it a screen slot. A named character without an asset is a surprise at
        /// integration time; a named character that simply stands off screen is not.
        /// </summary>
        public static List<string> PortraitKeysForPlaceholders(VNSpeakerMap map, string prefix)
        {
            var keys = new List<string>();
            if (map == null) return keys;
            var rows = map.Rows;
            for (var i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                if (row == null || string.IsNullOrEmpty(row.characterId)) continue;
                keys.Add(VNImportNaming.PortraitKey(row.characterId, row.defaultEmotion, prefix));
            }
            keys.Sort((a, b) => string.CompareOrdinal(a, b));
            return keys;
        }
    }
}
