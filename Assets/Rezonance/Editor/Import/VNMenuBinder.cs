// REZONANCE VN EDITOR - menu option binder.
// Authored option -> branch targets live in Assets/Rezonance/Data/VNMenuBindings.json, keyed by option id and
// merged by the parser during ResolveMenus: the markdown stays the text truth, this file carries the editorial
// decision "where does this option actually lead" when the branch heading does not match the option label.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using Rezonance.VN.Core;

namespace Rezonance.VN.Import
{
    /// <summary>How a manual target was chosen.</summary>
    public enum VNMenuBindingMode
    {
        /// <summary>The target is a branch of the same scene as the menu.</summary>
        SameScene = 0,
        /// <summary>The target lives in another scene; the importer does not validate the narrative jump.</summary>
        CrossScene = 1
    }

    /// <summary>
    /// One authored option target. Two ways to say the same thing: the generated ids, which the importer writes
    /// after a successful pass, and the markdown wording (option label + branch title), which a hand written seed
    /// row can use before any id exists and which keeps working after a menu is renumbered.
    /// </summary>
    [Serializable]
    public sealed class VNMenuBinding
    {
        public string optionId;
        public string optionLabel;
        public string targetBranchId;
        public string targetTitle;
        public VNMenuBindingMode mode = VNMenuBindingMode.SameScene;
        /// <summary>When true the row wins before the title ladder, so an author can overrule a confident guess.</summary>
        public bool overrideLadder;
        /// <summary>
        /// The option is a question: its branch answers and the same menu comes back, instead of the scene moving
        /// on. Authored per option because the act text does not say which of two headings is only a question.
        /// </summary>
        public bool returnsToMenu;
        /// <summary>
        /// The author's flow for this option: advance, return, submenu, back; empty lets the source bracket and the
        /// question rule decide. It is the same decision a bracket in the markdown makes, recorded where the author
        /// works instead of where the words live - and it outranks the rule exactly like the bracket does.
        /// <see cref="returnsToMenu"/> stays as the mirror for readers that predate the four flows.
        /// </summary>
        public string flow;
        public string note;

        /// <summary>True when the row still carries a decision, whatever key it uses.</summary>
        public bool HasTarget
        {
            get { return !string.IsNullOrEmpty(targetBranchId) || !string.IsNullOrEmpty(targetTitle); }
        }
    }

    /// <summary>Serialized shape of the bindings file (JsonUtility cannot do dictionaries).</summary>
    [Serializable]
    public sealed class VNMenuBindingFile
    {
        public int formatVersion = 1;
        public string actId = "act1";
        public List<VNMenuBinding> bindings = new List<VNMenuBinding>();

        /// <summary>Finds a binding by option id; returns null when absent.</summary>
        public VNMenuBinding Find(string optionId)
        {
            if (string.IsNullOrEmpty(optionId)) return null;
            for (var i = 0; i < bindings.Count; i++)
                if (bindings[i] != null && bindings[i].optionId == optionId) return bindings[i];
            return null;
        }

        /// <summary>
        /// Finds a binding by the wording of the option instead of its generated id, so a row written by hand from
        /// the markdown keeps working when a menu is renumbered. Blank rows are skipped; the first match wins.
        /// wantOverride picks the override half (null = either, used when reporting).
        /// </summary>
        public VNMenuBinding FindByLabel(string optionLabel, bool? wantOverride)
        {
            if (string.IsNullOrEmpty(optionLabel)) return null;
            // Both sides lose the flow bracket before comparing: the importer quotes the words, the author may
            // paste the whole line.
            var wanted = VNMarkdownParser.NormalizePhrase(VNMarkdownParser.MarkerlessLabel(optionLabel));
            if (wanted.Length == 0) return null;
            for (var i = 0; i < bindings.Count; i++)
            {
                var binding = bindings[i];
                if (binding == null || !binding.HasTarget || string.IsNullOrEmpty(binding.optionLabel)) continue;
                if (wantOverride.HasValue && wantOverride.Value != binding.overrideLadder) continue;
                if (VNMarkdownParser.NormalizePhrase(VNMarkdownParser.MarkerlessLabel(binding.optionLabel)) == wanted) return binding;
            }
            return null;
        }

        public VNMenuBinding FindByLabel(string optionLabel)
        {
            return FindByLabel(optionLabel, null);
        }

        /// <summary>Returns the existing binding for the id or appends a fresh one.</summary>
        public VNMenuBinding GetOrAdd(string optionId)
        {
            var found = Find(optionId);
            if (found != null) return found;
            found = new VNMenuBinding { optionId = optionId };
            bindings.Add(found);
            return found;
        }

        /// <summary>
        /// Row the window should edit: the one keyed by this option id, else the hand written row that quotes the
        /// same option wording (and gets the id attached), else a new row carrying both keys.
        /// </summary>
        public VNMenuBinding GetOrAddFor(string optionId, string optionLabel)
        {
            var found = Find(optionId);
            if (found != null) return found;
            found = FindByLabel(optionLabel);
            if (found != null)
            {
                found.optionId = optionId;
                return found;
            }
            found = new VNMenuBinding { optionId = optionId, optionLabel = optionLabel };
            bindings.Add(found);
            return found;
        }

        public int NonEmpty
        {
            get
            {
                var n = 0;
                for (var i = 0; i < bindings.Count; i++)
                    if (bindings[i] != null && bindings[i].HasTarget) n++;
                return n;
            }
        }
    }

    /// <summary>What one seeding pass did.</summary>
    public sealed class VNMenuSeedResult
    {
        public int Options;
        public int Unresolved;
        public int Fuzzy;
        public int Authored;
        /// <summary>Options whose authored row matched by wording because the option id was not in the file.</summary>
        public int ByWording;
        public int NonEmptyRows;
        /// <summary>Authored rows that no option used this pass: wording that drifted or a deleted menu.</summary>
        public int UnusedRows;
        public int Stale;
        public readonly List<string> StaleIds = new List<string>();
        public readonly List<string> UnusedRowText = new List<string>();
    }

    /// <summary>Reads, seeds and saves the menu bindings.</summary>
    public static class VNMenuBinder
    {
        // ---------------------------------------------------------------- persistence

        /// <summary>Loads the bindings file, creating an empty result when it does not exist yet.</summary>
        public static VNMenuBindingFile LoadOrCreate(string path, string actId)
        {
            var full = VNImportSettings.ToAbsolute(path);
            if (File.Exists(full))
            {
                try
                {
                    var loaded = JsonUtility.FromJson<VNMenuBindingFile>(File.ReadAllText(full, Encoding.UTF8));
                    if (loaded != null && loaded.bindings != null)
                    {
                        if (!string.IsNullOrEmpty(actId)) loaded.actId = actId;
                        return loaded;
                    }
                }
                catch (Exception e)
                {
                    VNLog.Error("binder", "Menu bindings unreadable, starting from empty: " + e.Message);
                }
            }
            return new VNMenuBindingFile { actId = actId ?? "act1", bindings = new List<VNMenuBinding>() };
        }

        /// <summary>Writes the bindings file with a stable ordering (option id).</summary>
        public static void Save(string path, VNMenuBindingFile file)
        {
            if (file == null) return;
            file.bindings.Sort(delegate(VNMenuBinding a, VNMenuBinding b)
            {
                return string.CompareOrdinal(a.optionId ?? string.Empty, b.optionId ?? string.Empty);
            });
            var full = VNImportSettings.ToAbsolute(path);
            var folder = Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(folder) && !Directory.Exists(folder)) Directory.CreateDirectory(folder);
            File.WriteAllText(full, JsonUtility.ToJson(file, true), new UTF8Encoding(false));
        }

        // ---------------------------------------------------------------- auditing

        /// <summary>
        /// Counts the resolution state of every option and reports bindings whose option id disappeared in the
        /// source (a renumbered menu). Nothing here writes to the file: the draft is authored in the window.
        /// </summary>
        public static VNMenuSeedResult Audit(VNScriptData data, VNMenuBindingFile file)
        {
            var result = new VNMenuSeedResult();
            if (data == null) return result;

            var liveOptionIds = new HashSet<string>(StringComparer.Ordinal);
            var usedRows = new HashSet<VNMenuBinding>();
            if (data.scenes != null)
            {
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
                            if (node == null || node.options == null) continue;
                            for (var o = 0; o < node.options.Count; o++)
                            {
                                var option = node.options[o];
                                if (option == null || string.IsNullOrEmpty(option.id)) continue;
                                liveOptionIds.Add(option.id);
                                result.Options++;
                                if (!option.resolved)
                                {
                                    result.Unresolved++;
                                    continue;
                                }
                                var manual = option.matchMode != null &&
                                             option.matchMode.StartsWith("manual", StringComparison.Ordinal);
                                if (manual)
                                {
                                    result.Authored++;
                                    if (option.matchMode.EndsWith("label", StringComparison.Ordinal) ||
                                        option.matchMode.Contains("-label"))
                                    {
                                        result.ByWording++;
                                        var row = file == null ? null : file.FindByLabel(option.label);
                                        if (row != null) usedRows.Add(row);
                                    }
                                    else if (file != null)
                                    {
                                        var row = file.Find(option.id);
                                        if (row != null) usedRows.Add(row);
                                    }
                                }
                                else if (option.matchMode != null &&
                                         option.matchMode.StartsWith("fuzzy", StringComparison.Ordinal)) result.Fuzzy++;
                            }
                        }
                    }
                }
            }

            if (file != null)
            {
                for (var i = 0; i < file.bindings.Count; i++)
                {
                    var binding = file.bindings[i];
                    if (binding == null || !binding.HasTarget) continue;
                    result.NonEmptyRows++;
                    if (!string.IsNullOrEmpty(binding.optionId))
                    {
                        if (!liveOptionIds.Contains(binding.optionId) && !usedRows.Contains(binding))
                        {
                            result.Stale++;
                            if (result.StaleIds.Count < 40) result.StaleIds.Add(binding.optionId);
                        }
                        continue;
                    }
                    if (usedRows.Contains(binding)) continue;
                    result.UnusedRows++;
                    if (result.UnusedRowText.Count < 40)
                        result.UnusedRowText.Add(binding.optionLabel + " -> " + DescribeTarget(binding));
                }
            }
            return result;
        }

        /// <summary>What an authored row points at, preferring the id and falling back to the title.</summary>
        public static string DescribeTarget(VNMenuBinding binding)
        {
            if (binding == null) return string.Empty;
            if (!string.IsNullOrEmpty(binding.targetBranchId)) return binding.targetBranchId;
            return binding.targetTitle;
        }

        /// <summary>
        /// Branch whose title reads the same as the authored wording. The scene of the menu is searched first, so a
        /// seed row written from the markdown does not need to know the generated ids; the act is the fallback and a
        /// duplicated title across scenes is reported as ambiguous rather than guessed.
        /// </summary>
        public static VNBranchDef FindBranchByTitle(VNDataRegistry registry, VNSceneDef scene, string title,
                                                   out int candidateCount)
        {
            candidateCount = 0;
            if (registry == null || registry.Data == null || string.IsNullOrEmpty(title)) return null;
            var wanted = VNMarkdownParser.NormalizePhrase(title);
            if (wanted.Length == 0) return null;

            var inScene = 0;
            var sceneHit = FindTitle(scene, wanted, ref inScene);
            if (inScene > 1)
            {
                candidateCount = inScene;
                return null;
            }
            if (sceneHit != null)
            {
                candidateCount = inScene;
                return sceneHit;
            }

            var elsewhere = 0;
            VNBranchDef found = null;
            var scenes = registry.Scenes;
            if (scenes != null)
            {
                foreach (var other in scenes)
                {
                    if (other == null || other == scene) continue;
                    var hit = FindTitle(other, wanted, ref elsewhere);
                    if (found == null) found = hit;
                }
            }
            candidateCount = elsewhere;
            return elsewhere > 1 ? null : found;
        }

        /// <summary>First branch of one scene whose normalized title equals the wanted phrase; every equal heading is counted.</summary>
        static VNBranchDef FindTitle(VNSceneDef scene, string wanted, ref int candidates)
        {
            VNBranchDef first = null;
            if (scene == null || scene.branches == null) return null;
            for (var i = 0; i < scene.branches.Count; i++)
            {
                var branch = scene.branches[i];
                if (branch == null || VNMarkdownParser.NormalizePhrase(branch.title) != wanted) continue;
                candidates++;
                if (first == null) first = branch;
            }
            return first;
        }

        /// <summary>
        /// Writes the generated ids back into rows that matched by wording, so the next import takes the fast path
        /// and the file stays readable either way. Returns how many rows were upgraded.
        /// </summary>
        public static int Promote(VNScriptData data, VNMenuBindingFile file, VNDataRegistry registry)
        {
            if (data == null || file == null || data.scenes == null) return 0;
            var promoted = 0;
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
                        if (node == null || node.options == null) continue;
                        for (var o = 0; o < node.options.Count; o++)
                        {
                            var option = node.options[o];
                            if (option == null || !option.resolved) continue;
                            if (option.matchMode == null || !option.matchMode.Contains("-label")) continue;
                            var row = file.FindByLabel(option.label);
                            if (row == null || row.optionId == option.id) continue;
                            row.optionId = option.id;
                            row.optionLabel = option.label;
                            row.targetBranchId = option.targetBranchId;
                            VNBranchDef target;
                            if (registry != null && registry.TryGetBranch(option.targetBranchId, out target))
                                row.targetTitle = target.title;
                            row.mode = string.Equals(new VNNodeId(node.id).SceneId,
                                                     new VNNodeId(option.targetBranchId).SceneId,
                                                     StringComparison.Ordinal)
                                ? VNMenuBindingMode.SameScene : VNMenuBindingMode.CrossScene;
                            promoted++;
                        }
                    }
                }
            }
            return promoted;
        }

        // ---------------------------------------------------------------- suggestion

        /// <summary>
        /// Candidate branches for one option: every branch of its own scene, then the rest of the act. Titles are
        /// Russian source text, so the window prints them as-is and never transliterates them.
        /// </summary>
        public static List<VNBranchDef> Candidates(VNDataRegistry registry, string menuNodeId, int limit)
        {
            var list = new List<VNBranchDef>();
            if (registry == null || registry.Data == null || string.IsNullOrEmpty(menuNodeId)) return list;
            var sceneId = new VNNodeId(menuNodeId).SceneId;
            VNSceneDef own;
            if (registry.TryGetScene(sceneId, out own) && own.branches != null)
                for (var i = 0; i < own.branches.Count && list.Count < limit; i++)
                    if (own.branches[i] != null) list.Add(own.branches[i]);
            var scenes = registry.Scenes;
            if (scenes != null)
            {
                foreach (var scene in scenes)
                {
                    if (scene == null || scene == own || scene.branches == null) continue;
                    for (var i = 0; i < scene.branches.Count && list.Count < limit; i++)
                        if (scene.branches[i] != null) list.Add(scene.branches[i]);
                }
            }
            return list;
        }

        /// <summary>Scene id of a menu node, for the SameScene / CrossScene switch.</summary>
        public static string SceneOf(string menuNodeId)
        {
            return string.IsNullOrEmpty(menuNodeId) ? string.Empty : new VNNodeId(menuNodeId).SceneId;
        }

        public static string Num(int value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }
    }

    /// <summary>Editor window: unresolved or fuzzy options on the left, branch targets on the right.</summary>
    public class VNMenuBinderWindow : EditorWindow
    {
        sealed class Row
        {
            public VNSceneDef Scene;
            public VNNode Menu;
            public VNMenuOption Option;
            public int Line;
        }

        VNImportSettings settings;
        VNMenuBindingFile bindings;
        VNScriptData data;
        VNDataRegistry registry;
        readonly List<Row> rows = new List<Row>();
        readonly List<VNBranchDef> candidates = new List<VNBranchDef>();
        Vector2 scrollLeft;
        Vector2 scrollRight;
        int selected = -1;
        string filter = string.Empty;
        bool onlyProblematic = true;
        string status = "Nothing imported yet.";

        [MenuItem("Rezonance/Menu Binder")]
        public static void Open()
        {
            var window = GetWindow<VNMenuBinderWindow>("Menu Binder");
            window.minSize = new Vector2(820, 440);
            window.Reload();
        }

        void OnEnable()
        {
            Reload();
        }

        /// <summary>Rereads settings, the generated script data and the bindings file.</summary>
        public void Reload()
        {
            settings = VNImportSettings.LoadOrCreate();
            bindings = VNMenuBinder.LoadOrCreate(settings.MenuBindingsPath, settings.actId);
            rows.Clear();
            candidates.Clear();
            selected = -1;
            data = null;
            registry = null;

            var full = VNImportSettings.ToAbsolute(settings.DataJsonPath);
            if (File.Exists(full))
            {
                try
                {
                    data = JsonUtility.FromJson<VNScriptData>(File.ReadAllText(full, Encoding.UTF8));
                }
                catch (Exception e)
                {
                    status = "Generated JSON unreadable: " + e.Message;
                    return;
                }
            }

            if (data == null)
            {
                status = "No " + settings.DataJsonPath + " yet - run Rezonance/Import Act I (READABLE).";
                return;
            }

            registry = VNDataRegistry.Build(data);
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
                        if (node == null || node.kind != VNNodeKind.Menu || node.options == null) continue;
                        for (var o = 0; o < node.options.Count; o++)
                        {
                            var option = node.options[o];
                            if (option == null) continue;
                            rows.Add(new Row
                            {
                                Scene = scene,
                                Menu = node,
                                Option = option,
                                Line = node.sourceLine
                            });
                        }
                    }
                }
            }

            var audit = VNMenuBinder.Audit(data, bindings);
            status = VNMenuBinder.Num(rows.Count) + " options: " +
                     VNMenuBinder.Num(audit.Authored) + " authored, " +
                     VNMenuBinder.Num(audit.Fuzzy) + " fuzzy, " +
                     VNMenuBinder.Num(audit.Unresolved) + " unresolved. " +
                     VNMenuBinder.Num(bindings.NonEmpty) + " bindings, " +
                     VNMenuBinder.Num(audit.Stale) + " stale. " +
                     (audit.StaleIds.Count > 0 ? "First stale: " + audit.StaleIds[0] : string.Empty);
        }

        void OnGUI()
        {
            using (new EditorGUI.DisabledScope(true))
                EditorGUILayout.LabelField(status);

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Toggle(onlyProblematic, "Problematic only", EditorStyles.toolbarButton)) onlyProblematic = true;
            else onlyProblematic = false;
            filter = EditorGUILayout.TextField(filter, GUILayout.Width(220));
            if (GUILayout.Button("Reload", GUILayout.Width(70))) Reload();
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            DrawList();
            DrawEditor();
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Save bindings")) SaveBindings();
            if (GUILayout.Button("Reimport act")) VNMarkdownImporter.ImportAct1();
            EditorGUILayout.EndHorizontal();
        }

        void DrawList()
        {
            EditorGUILayout.BeginVertical(GUILayout.MinWidth(380), GUILayout.ExpandWidth(true));
            EditorGUILayout.LabelField("Menu options", EditorStyles.boldLabel);
            scrollLeft = EditorGUILayout.BeginScrollView(scrollLeft);
            for (var i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                var option = row.Option;
                var state = option.resolved
                    ? (option.matchMode != null && option.matchMode.StartsWith("manual", StringComparison.Ordinal) ? "A" :
                       (option.matchMode != null && option.matchMode.StartsWith("fuzzy", StringComparison.Ordinal) ? "F" : "T"))
                    : "U";
                if (onlyProblematic && state == "T") continue;
                if (!string.IsNullOrEmpty(filter))
                {
                    var hay = (option.label ?? string.Empty) + "|" + (row.Menu.id ?? string.Empty);
                    if (hay.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;
                }
                var text = state + "  L" + VNMenuBinder.Num(row.Line) + "  " + Shorten(option.label, 46) +
                           "\n      -> " + Shorten(option.targetBranchId, 40);
                if (GUILayout.Button(text, selected == i ? EditorStyles.miniButtonMid : EditorStyles.label))
                {
                    selected = i;
                    RebuildCandidates(row);
                }
            }
            EditorGUILayout.EndScrollView();
            EditorGUILayout.EndVertical();
        }

        void RebuildCandidates(Row row)
        {
            candidates.Clear();
            candidates.AddRange(VNMenuBinder.Candidates(registry, row.Menu.id, 400));
        }

        void DrawEditor()
        {
            EditorGUILayout.BeginVertical(GUILayout.MinWidth(400), GUILayout.ExpandWidth(true));
            EditorGUILayout.LabelField("Target", EditorStyles.boldLabel);

            if (selected < 0 || selected >= rows.Count)
            {
                EditorGUILayout.HelpBox("Pick an option on the left.", MessageType.Info);
                EditorGUILayout.EndVertical();
                return;
            }

            var row = rows[selected];
            scrollRight = EditorGUILayout.BeginScrollView(scrollRight);
            EditorGUILayout.LabelField("Scene", row.Scene.title + "  (" + row.Scene.id + ")", EditorStyles.wordWrappedMiniLabel);
            EditorGUILayout.LabelField("Menu node", row.Menu.id, EditorStyles.wordWrappedMiniLabel);
            EditorGUILayout.LabelField("Option", row.Option.label, EditorStyles.wordWrappedLabel);
            EditorGUILayout.LabelField("Current", (row.Option.resolved ? "resolved " : "unresolved ") +
                                                  row.Option.matchMode + " -> " + row.Option.targetBranchId,
                                        EditorStyles.wordWrappedMiniLabel);

            var binding = bindings.GetOrAddFor(row.Option.id, row.Option.label);
            binding.optionLabel = row.Option.label;
            var names = new string[candidates.Count + 2];
            names[0] = "(none - let the importer decide)";
            for (var i = 0; i < candidates.Count; i++)
                names[i + 1] = candidates[i].id + "  |  " + Shorten(candidates[i].title, 34);
            names[names.Length - 1] = "(id typed by hand)";

            var current = 0;
            for (var i = 0; i < candidates.Count; i++)
                if (candidates[i].id == binding.targetBranchId) { current = i + 1; break; }
            if (current == 0 && !string.IsNullOrEmpty(binding.targetBranchId)) current = names.Length - 1;

            var next = EditorGUILayout.Popup("Branch", current, names);
            if (next != current && next < names.Length - 1)
            {
                binding.targetBranchId = next <= 0 ? string.Empty : candidates[next - 1].id;
                binding.targetTitle = next <= 0 ? string.Empty : candidates[next - 1].title;
                GUIUtility.keyboardControl = 0;
            }

            var manualId = EditorGUILayout.TextField("Or branch id", binding.targetBranchId);
            if (manualId != binding.targetBranchId)
            {
                binding.targetBranchId = manualId;
                binding.targetTitle = string.Empty;
            }
            var ownScene = VNMenuBinder.SceneOf(row.Menu.id);
            var targetScene = string.IsNullOrEmpty(binding.targetBranchId)
                ? string.Empty : new VNNodeId(binding.targetBranchId).SceneId;
            if (!string.IsNullOrEmpty(targetScene) && targetScene != ownScene)
                EditorGUILayout.HelpBox("Target is in another scene (" + targetScene + ").", MessageType.Warning);
            binding.mode = !string.IsNullOrEmpty(targetScene) && targetScene != ownScene
                ? VNMenuBindingMode.CrossScene : VNMenuBindingMode.SameScene;
            binding.note = EditorGUILayout.TextField("Note", binding.note);
            var forced = EditorGUILayout.ToggleLeft(
                "Force this target (skip the title ladder)", binding.overrideLadder);
            if (forced != binding.overrideLadder)
            {
                binding.overrideLadder = forced;
                GUI.changed = true;
            }
            if (binding.overrideLadder && row.Option.resolved &&
                row.Option.matchMode != null && !row.Option.matchMode.Contains("override"))
                EditorGUILayout.HelpBox("The importer already resolves this option (" + row.Option.matchMode +
                                        "); the force only shows in the report after the next reimport.",
                                        MessageType.Info);

            if (GUILayout.Button("Accept the importer's suggestion"))
            {
                string mode;
                var suggestion = VNMarkdownParser.SuggestTarget(registry, row.Scene, row.Option.label, out mode);
                if (suggestion != null)
                {
                    binding.targetBranchId = suggestion.id;
                    binding.targetTitle = suggestion.title;
                }
            }
            if (GUILayout.Button("Clear this binding"))
            {
                binding.targetBranchId = string.Empty;
                binding.targetTitle = string.Empty;
                binding.note = string.Empty;
                binding.flow = string.Empty;
                binding.returnsToMenu = false;
            }

            // Where the option leads is the ladder's business; whether arriving there is a step, a question, a
            // sub-list or a way back is the author's. "Auto" is not a fifth answer - it means the source still
            // speaks for itself, and the bracket in the markdown outranks the question rule exactly like this
            // popup does.
            var flowKeys = new[] { string.Empty, "advance", "return", "submenu", "back" };
            var flowNames = new[]
            {
                "Auto - the bracket in the source, else the question rule",
                "advance - a step: the scene moves on",
                "return - a question: the answer hands this menu back",
                "submenu - opens another list, then comes back here",
                "back - closes this list and hands back the one it opened from"
            };
            var wanted = binding.flow ?? string.Empty;
            var currentFlow = 0;
            for (var i = 1; i < flowKeys.Length; i++) if (flowKeys[i] == wanted) { currentFlow = i; break; }
            EditorGUILayout.LabelField("The import reads", DescribeFlow(row.Option, binding),
                                      EditorStyles.wordWrappedMiniLabel);
            var pickedFlow = EditorGUILayout.Popup("Flow", currentFlow, flowNames);
            if (flowKeys[pickedFlow] != wanted)
            {
                binding.flow = flowKeys[pickedFlow];
                // Mirror for everything that still speaks the old bool, including the act files of the last round.
                binding.returnsToMenu = pickedFlow == 2;
                row.Option.flow = pickedFlow == 0 ? string.Empty : flowKeys[pickedFlow];
                row.Option.returnsToMenu = pickedFlow == 2 || pickedFlow == 3;
                row.Option.backToParent = pickedFlow == 4;
                GUI.changed = true;
            }
            if (row.Option.flow == "return" || row.Option.flow == "submenu")
                EditorGUILayout.HelpBox("The scene only moves on when an option that is not a question is chosen. " +
                                        "Mark the variant answer inside the target branch to change the reply on a repeat ask.",
                                        MessageType.Info);

            EditorGUILayout.EndScrollView();
            EditorGUILayout.EndVertical();
        }

        /// <summary>
        /// What the last import made of this option and who told it so - the author should never have to guess
        /// whether the menu came back because of a bracket, a tick, or the rule reading the wording.
        /// </summary>
        static string DescribeFlow(VNMenuOption option, VNMenuBinding binding)
        {
            var flow = string.IsNullOrEmpty(option.flow) ? "(no flow stored - reimport)" : option.flow;
            string by;
            if (!string.IsNullOrEmpty(option.marker)) by = "the bracket in the source";
            else if (binding != null && VNChoiceSemantics.FlowOfMarker(binding.flow).Length > 0) by = "this binding";
            else if (binding != null && binding.returnsToMenu) by = "an older question tick";
            else if (option.flow == "return") by = "the question rule";
            else by = "silence - a step forward";
            return "flow " + flow + "  |  badge " + (string.IsNullOrEmpty(option.badge) ? "(none)" : option.badge) +
                   "  |  decided by " + by;
        }

        void SaveBindings()
        {
            if (bindings == null || settings == null) return;
            VNMenuBinder.Save(settings.MenuBindingsPath, bindings);
            AssetDatabase.Refresh();
            status = "Bindings saved to " + settings.MenuBindingsPath + " - reimport to apply.";
        }

        static string Shorten(string s, int max)
        {
            if (string.IsNullOrEmpty(s)) return "(empty)";
            return s.Length <= max ? s : s.Substring(0, max) + "...";
        }
    }
}
