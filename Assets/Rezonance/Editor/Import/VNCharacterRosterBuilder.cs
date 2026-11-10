// REZONANCE VN EDITOR - character roster builder.
// Writes Assets/Rezonance/Data/VNCharacterRoster.asset from the two tables the project already keeps:
// the speaker map (who speaks, under which labels, in which slot) and the voice score (which string plays
// them). The asset it produces is the author's, not the tool's: an existing row keeps everything a person
// typed into its cells, and a re-run only adds labels a reimport discovered and fills rows for characters
// the table has never heard of. That is the same rule VNSpeakerMapGenerator follows for its rows, and for
// the same reason - the seeder has to be safe to run again after hand work.
//
// The report it prints is the part an author reads: for every character, how many of the sixteen emotion
// faces exist on disk, and which keys the engine will ask for when they do not. That is the art order, in
// the same words the runtime uses.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using Rezonance.VN.Bootstrap;
using Rezonance.VN.Core;
using Rezonance.VN.EditorTools;
using Rezonance.VN.Presentation;

namespace Rezonance.VN.Import
{
    /// <summary>Result of one roster pass, so the menu and the self tests can report the same numbers.</summary>
    public sealed class VNRosterBuildResult
    {
        public int Rows;
        public int NewRows;
        public int KeptRows;
        public int VoicesFromScore;
        public int CharactersWithoutVoice;
        public readonly List<string> Notes = new List<string>();

        public string Summary()
        {
            return Rows + " rows (" + NewRows + " new, " + KeptRows + " kept), " +
                   VoicesFromScore + " with a string, " + CharactersWithoutVoice + " silent";
        }
    }

    /// <summary>Builds and refreshes the cast table from the speaker map and the voice score.</summary>
    public static class VNCharacterRosterBuilder
    {
        /// <summary>Rezonance/Build Character Roster - create or top up the cast table and report on it.</summary>
        [MenuItem("Rezonance/Build Character Roster")]
        public static void MenuBuild()
        {
            var settings = VNImportSettings.LoadOrCreate();
            var map = AssetDatabase.LoadAssetAtPath<VNSpeakerMap>(settings.SpeakerMapPath);
            if (map == null)
            {
                Debug.LogError("VNCharacterRoster: no speaker map at " + settings.SpeakerMapPath +
                               " - run Rezonance/Import Act I Markdown first");
                return;
            }

            var roster = LoadOrCreate(settings.CharacterRosterPath);
            var result = Fill(roster, map);
            EditorUtility.SetDirty(roster);
            AssetDatabase.SaveAssets();

            var report = Report(roster, map, result);
            var path = WriteReport(settings, report);
            BindIntoBootScene(roster, result);

            VNCharacterRoster.Current = roster;
            Debug.Log("VNCharacterRoster: " + result.Summary() + "\n" +
                      (path.Length > 0 ? "report: " + path : "report not written") + "\n" +
                      string.Join("\n", result.Notes.ToArray()));
            Selection.activeObject = roster;
            EditorGUIUtility.PingObject(roster);
        }

        /// <summary>
        /// Rezonance/Report Cast Voices - what the engine will actually play for every row of the table, without
        /// entering Play mode. One row per character: the instrument the popup holds, the open string, the cue of
        /// the first note of a neutral line, whether the bank really has that clip, and whether the answer came
        /// from the table or from the code table underneath it. This is the answer to "I changed a voice and
        /// heard nothing": read the cue here first, then decide whether the change was inaudible or unfocused.
        /// </summary>
        [MenuItem("Rezonance/Report Cast Voices")]
        public static void MenuVoiceReport()
        {
            var settings = VNImportSettings.LoadOrCreate();
            var roster = AssetDatabase.LoadAssetAtPath<VNCharacterRoster>(settings.CharacterRosterPath);
            if (roster == null)
            {
                Debug.LogError("VNCharacterRoster: no cast table at " + settings.CharacterRosterPath +
                               " - run Rezonance/Build Character Roster first");
                return;
            }

            var previous = VNCharacterRoster.Current;
            VNCharacterRoster.Current = roster;
            roster.Reindex();
            var library = Rezonance.VN.Presentation.AssetLibrary.Shared;
            var sb = new StringBuilder();
            sb.Append("# REZONANCE - что движок играет для ростера\r\n\r\n");
            sb.Append("| персонаж | инструмент | струна | первая нота | клип есть | откуда ответ |\r\n");
            sb.Append("| --- | --- | --- | --- | --- | --- |\r\n");
            var silent = 0;
            var rows = roster.Characters;
            for (var i = 0; i < rows.Count; i++)
            {
                var c = rows[i];
                if (c == null || string.IsNullOrEmpty(c.id)) continue;
                var profile = VNVoiceScore.ProfileFor(c.id);
                var cue = profile == null
                              ? null
                              : VNVoiceScore.FirstCueOf(profile.Instrument, profile.RootMidi, "neutral");
                var has = !string.IsNullOrEmpty(cue) && library != null &&
                          library.HasAudio(Rezonance.VN.Core.VNAudioBus.Voice, cue);
                if (!has) silent++;
                sb.Append("| ").Append(c.id)
                  .Append(" | ").Append(c.InstrumentText())
                  .Append(" | ").Append(c.rootMidi.ToString(CultureInfo.InvariantCulture))
                  .Append(" | ").Append(string.IsNullOrEmpty(cue) ? "-" : cue)
                  .Append(" | ").Append(has ? "да" : "НЕТ")
                  .Append(" | ").Append(string.IsNullOrEmpty(c.InstrumentKey()) ? "код" : "ростер")
                  .Append(" |\r\n");
            }
            sb.Append("\r\nРеплики без клипа на первой ноте: ").Append(silent.ToString(CultureInfo.InvariantCulture))
              .Append(". Пустая клетка инструмента = ответ берётся из таблицы в VNVoiceScore.cs;\r\n");
            sb.Append("строка вне запечённого окна не молчит - партитура сжимает её в окно, и в таблице выше стоит ");
            sb.Append("тот клип, который движок попросит на самом деле.\r\n");
            sb.Append("\r\nПрефикс этой таблицы - `").Append(VNVoiceScore.Prefix)
              .Append("` (тот же префикс партитура даёт и в игре, а берёт она его из Настроек, поле «Тембр голосов»;\r\n");
            sb.Append("меню вне Play всегда печатает заводской `vo_`). Тот же номер ноты в другом тембре - это ");
            sb.Append("`vr_`-вариант той же струны, а не другой персонаж.\r\n");

            var full = VNImportSettings.ToAbsolute(settings.reportsFolder + "/vn_cast_voices.md");
            try
            {
                var dir = Path.GetDirectoryName(full);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(full, sb.ToString(), new UTF8Encoding(false));
                AssetDatabase.Refresh();
            }
            catch (Exception e)
            {
                Debug.LogWarning("Cast voices: report not written: " + e.Message);
            }
            VNCharacterRoster.Current = previous;
            Debug.Log("Cast voices: " + roster.Count + " rows, " + silent + " without a clip on the first note. " +
                      full);
        }

        /// <summary>Loads the roster asset, creating an empty one when the project has never had it.</summary>
        public static VNCharacterRoster LoadOrCreate(string assetPath)        {
            var roster = AssetDatabase.LoadAssetAtPath<VNCharacterRoster>(assetPath);
            if (roster != null) return roster;
            VNAssetRepair.ReplaceUnresolvedAsset(assetPath);
            VNImportSettings.EnsureFolder(VNImportSettings.ParentFolder(assetPath));
            roster = ScriptableObject.CreateInstance<VNCharacterRoster>();
            roster.name = "VNCharacterRoster";
            AssetDatabase.CreateAsset(roster, assetPath);
            return roster;
        }

        /// <summary>
        /// Adds a row for every character id the speaker map knows and tops up the rows that already exist.
        /// Never removes a row and never rewrites an authored cell: a designer's work outranks a re-run.
        /// </summary>
        public static VNRosterBuildResult Fill(VNCharacterRoster roster, VNSpeakerMap map)
        {
            var result = new VNRosterBuildResult();
            if (roster == null || map == null) return result;
            roster.Reindex();

            // One character can answer to several labels - "ГЛОРИЯ" and "Голория в дверях" - and the map is the
            // only place that knows they are the same person. The row's identity fields come from the label that
            // speaks most often, because that is the one the staging decision was made against.
            var byId = new Dictionary<string, List<VNSpeakerRow>>(StringComparer.Ordinal);
            var order = new List<string>();
            var rows = map.Rows;
            for (var i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                if (row == null) continue;
                // A line without a character id is not necessarily a line without a person: "Голос за стеклом"
                // and "Вы" speak for the Operator and the protagonist, and only the alias table of the voice
                // player knows it. Seeding those labels here is what lets the Inspector show a face for them.
                var id = !string.IsNullOrEmpty(row.characterId)
                             ? row.characterId
                             : VoiceBlipPlayer.AliasedVoice(row.label);
                if (string.IsNullOrEmpty(id)) continue;
                List<VNSpeakerRow> bucket;
                if (!byId.TryGetValue(id, out bucket))
                {
                    bucket = new List<VNSpeakerRow>();
                    byId[id] = bucket;
                    order.Add(id);
                }
                bucket.Add(row);
            }

            // Everyone the note bank already plays has to appear in the table, map rows or not: the Editor edits
            // the cast in one place, and a character that is missing there cannot be given a face at all.
            foreach (var scored in VNVoiceScore.ScoredVoices)
            {
                if (byId.ContainsKey(scored)) continue;
                order.Add(scored);
                byId[scored] = new List<VNSpeakerRow>();
                result.Notes.Add(scored + ": no speaker map row, seeded from the voice score");
            }
            order.Sort(StringComparer.Ordinal);

            for (var i = 0; i < order.Count; i++)
            {
                var id = order[i];
                var bucket = byId[id];
                var loudest = bucket.Count == 0 ? null : bucket[0];
                for (var j = 1; j < bucket.Count; j++)
                    if (bucket[j].lineCount > loudest.lineCount) loudest = bucket[j];

                var existing = roster.Find(id);
                if (existing == null)
                {
                    roster.Upsert(Row(id, bucket, loudest));
                    result.NewRows++;
                    continue;
                }
                KeptOrTopUp(existing, bucket, loudest, result);
            }

            roster.Reindex();
            result.Rows = roster.Count;
            for (var i = 0; i < roster.Characters.Count; i++)
            {
                var c = roster.Characters[i];
                if (c == null) continue;
                // An asset written while the instrument was a typed cell is moved onto the popup here, once,
                // so the next save leaves the free-text field empty and the row editable like every other.
                if (c.MaterialiseLegacyInstrument())
                    result.Notes.Add(c.id + ": instrument moved from the free-text cell onto the popup");
                if (!string.IsNullOrEmpty(c.InstrumentKey()) && c.rootMidi > 0) result.VoicesFromScore++;
                else result.CharactersWithoutVoice++;
            }
            return result;
        }

        /// <summary>Row for a character the table has never carried.</summary>
        static VNCharacterRoster.VNCharacter Row(string id, List<VNSpeakerRow> bucket, VNSpeakerRow loudest)
        {
            var c = new VNCharacterRoster.VNCharacter
            {
                id = id,
                role = loudest != null ? loudest.role : VNSpeakerRole.Character,
                slot = loudest != null ? loudest.defaultSlot : PortraitSlot.None,
                nameKey = loudest != null ? loudest.nameKey : null
            };
            for (var i = 0; i < bucket.Count; i++)
                if (bucket[i] != null && !string.IsNullOrEmpty(bucket[i].label) && !c.labels.Contains(bucket[i].label))
                    c.labels.Add(bucket[i].label);

            var profile = VNVoiceScore.ProfileFor(id);
            if (profile != null)
            {
                c.SetInstrument(profile.Instrument);
                c.rootMidi = profile.RootMidi;
            }
            return c;
        }

        /// <summary>Refreshes the parts of an authored row that come from elsewhere, leaving the cells alone.</summary>
        static void KeptOrTopUp(VNCharacterRoster.VNCharacter existing, List<VNSpeakerRow> bucket,
                                VNSpeakerRow loudest, VNRosterBuildResult result)
        {
            result.KeptRows++;
            for (var i = 0; i < bucket.Count; i++)
            {
                var label = bucket[i] == null ? null : bucket[i].label;
                if (string.IsNullOrEmpty(label) || existing.labels == null || existing.labels.Contains(label)) continue;
                existing.labels.Add(label);
                result.Notes.Add(existing.id + ": label '" + label + "' added from the speaker map");
            }
            // A voice an earlier pass left empty is filled the first time the score learns the character;
            // a voice somebody set by hand is theirs to keep, even when it disagrees with the code table.
            var profile = VNVoiceScore.ProfileFor(existing.id);
            if (profile != null && string.IsNullOrEmpty(existing.InstrumentKey()))
            {
                existing.SetInstrument(profile.Instrument);
                existing.rootMidi = profile.RootMidi;
                result.Notes.Add(existing.id + ": voice filled from the score (" + profile.Instrument + " " +
                                 profile.RootMidi.ToString(CultureInfo.InvariantCulture) + ")");
            }
        }

        /// <summary>Markdown for the Reports folder: what the table holds and what the art folder still lacks.</summary>
        public static string Report(VNCharacterRoster roster, VNSpeakerMap map, VNRosterBuildResult result)
        {
            var sb = new StringBuilder();
            sb.Append("# REZONANCE - cast roster").Append("\r\n\r\n");
            sb.Append("- run at (UTC): ")
              .Append(DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)).Append("\r\n");
            sb.Append("- ").Append(result == null ? "-" : result.Summary()).Append("\r\n");
            sb.Append("- faces on disk: ").Append(PortraitFiles().Count.ToString(CultureInfo.InvariantCulture))
              .Append(" of ").Append((roster == null ? 0 : roster.Count) * 16)
              .Append(" slots (16 emotions per character)").Append("\r\n\r\n");

            if (roster == null) { sb.Append("no roster asset\r\n"); return sb.ToString(); }
            sb.Append("| персонаж | струна | метка | реплик | портретов в плашке | аватаров в сцене |").Append("\r\n");
            sb.Append("|---|---|---|---|---|---|").Append("\r\n");

            var emotions = new List<string>(PortraitEmotionResolver.KnownEmotions);
            var files = PortraitFiles();
            for (var i = 0; i < roster.Count; i++)
            {
                var c = roster.Characters[i];
                if (c == null || string.IsNullOrEmpty(c.id)) continue;
                var lines = 0;
                var rows = map != null ? map.Rows : null;
                if (rows != null)
                    for (var j = 0; j < rows.Count; j++)
                    {
                        var speaker = rows[j];
                        if (speaker == null) continue;
                        // Counted through the row's own labels, not only through the map's id column: the
                        // Operator and the protagonist speak under labels the map leaves unattributed.
                        var mine = speaker.characterId == c.id ||
                                   (c.labels != null && !string.IsNullOrEmpty(speaker.label) &&
                                    c.labels.Contains(speaker.label));
                        if (mine) lines += speaker.lineCount;
                    }

                var drawn = 0;
                for (var e = 0; e < emotions.Count; e++)
                    if (files.Contains(VNCharacterRoster.DefaultKey(c.id, emotions[e]))) drawn++;

                var authored = 0;
                if (c.art != null)
                    for (var a = 0; a < c.art.Count; a++)
                        if (c.art[a] != null && !string.IsNullOrEmpty(c.art[a].chatKey)) authored++;

                var scene = 0;
                if (c.art != null)
                    for (var a = 0; a < c.art.Count; a++)
                        if (c.art[a] != null && !string.IsNullOrEmpty(c.art[a].sceneKey)) scene++;

                sb.Append("| ").Append(c.id)
                  .Append(" | ").Append(c.InstrumentText() + " " +
                                        c.rootMidi.ToString(CultureInfo.InvariantCulture))
                  .Append(" | ").Append(c.labels == null ? 0 : c.labels.Count)
                  .Append(" | ").Append(lines)
                  .Append(" | ").Append(drawn).Append('/').Append(emotions.Count)
                  .Append(" | ").Append(authored + scene)
                  .Append(" |\r\n");
            }

            sb.Append("\r\n## Чего нет\r\n\r\n");
            var missing = 0;
            for (var i = 0; i < roster.Count; i++)
            {
                var c = roster.Characters[i];
                if (c == null || string.IsNullOrEmpty(c.id)) continue;
                var absent = new List<string>();
                for (var e = 0; e < emotions.Count; e++)
                {
                    var key = VNCharacterRoster.DefaultKey(c.id, emotions[e]);
                    if (!files.Contains(key)) absent.Add(key);
                }
                if (absent.Count == 0) continue;
                missing++;
                sb.Append("- **").Append(c.id).Append("** - ").Append(absent.Count)
                  .Append(" лиц нет: ").Append(string.Join(", ", absent.ToArray())).Append("\r\n");
            }
            if (missing == 0) sb.Append("- всё нарисовано\r\n");
            return sb.ToString();
        }

        /// <summary>Names of the PNGs in the portrait Resources folder, without extensions.</summary>
        static HashSet<string> PortraitFiles()
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            // AssetLibrary keys are Resources-relative, so the folder on disk needs the Resources root in
            // front of it; without that the checklist would report every drawn face as missing.
            var folder = Path.Combine(Path.Combine(Application.dataPath, "Rezonance" + Path.DirectorySeparatorChar + "Resources"),
                                      AssetLibrary.PortraitFolder.Replace('/', Path.DirectorySeparatorChar));
            if (!Directory.Exists(folder)) return set;
            var pngs = Directory.GetFiles(folder, "*.png", SearchOption.AllDirectories);
            for (var i = 0; i < pngs.Length; i++) set.Add(Path.GetFileNameWithoutExtension(pngs[i]));
            return set;
        }

        static string WriteReport(VNImportSettings settings, string markdown)
        {
            try
            {
                var full = VNImportSettings.ToAbsolute(settings.reportsFolder + "/vn_roster_report.md");
                var dir = Path.GetDirectoryName(full);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(full, markdown, new UTF8Encoding(false));
                return full;
            }
            catch (Exception e)
            {
                Debug.LogWarning("VNCharacterRoster: report not written: " + e.Message);
                return string.Empty;
            }
        }

        /// <summary>
        /// Puts the roster into the boot scene's composition root, the only place the game reads it from.
        /// Skips quietly when the scene has not been built yet - the scene builder assigns it too, and forcing
        /// a scene creation from here would surprise somebody working in another scene.
        /// </summary>
        static void BindIntoBootScene(VNCharacterRoster roster, VNRosterBuildResult result)
        {
            if (roster == null) return;
            var scenePath = VNBootSceneBuilder.ScenePath;
            if (!File.Exists(VNImportSettings.ToAbsolute(scenePath)))
            {
                result.Notes.Add("boot scene not built - run Rezonance/Build VN_Boot Scene, it assigns the roster");
                return;
            }

            var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(
                scenePath, UnityEditor.SceneManagement.OpenSceneMode.Single);
            var roots = scene.GetRootGameObjects();
            GameBootstrap boot = null;
            for (var i = 0; i < roots.Length && boot == null; i++)
            {
                boot = roots[i].GetComponent<GameBootstrap>();
                var children = roots[i].GetComponentsInChildren<Transform>(true);
                for (var j = 0; j < children.Length && boot == null; j++)
                    boot = children[j].GetComponent<GameBootstrap>();
            }
            if (boot == null)
            {
                result.Notes.Add("no GameBootstrap in " + scenePath + " - the roster is not bound yet");
                return;
            }

            var so = new SerializedObject(boot);
            var property = so.FindProperty("characterRoster");
            if (property == null)
            {
                result.Notes.Add("GameBootstrap has no characterRoster field - recompile and run this menu again");
                return;
            }
            property.objectReferenceValue = roster;
            so.ApplyModifiedPropertiesWithoutUndo();
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
            var saved = UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene, scenePath);
            // Read the reference back instead of trusting the call: a scene that refuses to save - a dialog in
            // the way, a scene in another setup - would otherwise be reported as bound.
            var check = new SerializedObject(boot).FindProperty("characterRoster");
            if (saved && check != null && check.objectReferenceValue == roster)
                result.Notes.Add("bound in " + scenePath);
            else
                result.Notes.Add("the binding did not stick in " + scenePath + " (saved=" + saved +
                                 ") - run Rezonance/Build VN_Boot Scene, it assigns the roster too");
        }
    }
}
