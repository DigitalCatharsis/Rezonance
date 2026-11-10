// REZONANCE VN EDITOR - conditional binder.
// Bindings live in Assets/Rezonance/Data/VNConditionBindings.json keyed by node id and are merged into the
// script data by the importer on every reimport: this file is the ONLY place where a condition expression
// is authored, the generated JSON is never edited by hand.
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
    /// <summary>One authored expression.</summary>
    [Serializable]
    public sealed class VNConditionBinding
    {
        public string nodeId;
        public string expression;
        public string note;
    }

    /// <summary>Serialized shape of the bindings file (JsonUtility cannot do dictionaries).</summary>
    [Serializable]
    public sealed class VNConditionBindingFile
    {
        public int formatVersion = 1;
        public string actId = "act1";
        public List<VNConditionBinding> bindings = new List<VNConditionBinding>();

        /// <summary>Finds a binding by node id; returns null when absent.</summary>
        public VNConditionBinding Find(string nodeId)
        {
            if (string.IsNullOrEmpty(nodeId)) return null;
            for (var i = 0; i < bindings.Count; i++)
                if (bindings[i] != null && bindings[i].nodeId == nodeId) return bindings[i];
            return null;
        }

        /// <summary>Returns the existing binding for the id or appends a fresh one.</summary>
        public VNConditionBinding GetOrAdd(string nodeId)
        {
            if (string.IsNullOrEmpty(nodeId)) return null;
            var found = Find(nodeId);
            if (found != null) return found;
            found = new VNConditionBinding { nodeId = nodeId };
            bindings.Add(found);
            return found;
        }
    }

    /// <summary>Outcome of one merge pass, reported by the importer.</summary>
    public sealed class VNConditionApplyResult
    {
        public int Markers;
        public int Bound;
        /// <summary>Conditional markers left without an authored expression and therefore opened.</summary>
        public int DefaultedTrue;
        /// <summary>Every node that carried the bind token, markers included: a marker and the lines it gates
        /// share one token, so this number is larger than the marker count and must not be read as one.</summary>
        public int DefaultedNodes;
        public readonly List<string> UnboundIds = new List<string>();
    }

    /// <summary>Reads, applies and authors the condition bindings.</summary>
    public static class VNConditionBinder
    {
        const string BindToken = VNMarkdownParser.BindToken;

        // Source wording is matched through escapes so the heuristics survive a BOM-less re-save of the file.
        static readonly string[] DropWords =
        {
            "\u0435\u0441\u043B\u0438",                                      // "yesli"  = if
            "\u043A\u043E\u0433\u0434\u0430",                                 // "kogda"  = when
            "\u043F\u043E\u0441\u043B\u0435"                                  // "posle"  = after
        };

        static readonly string[] NegationWords =
        {
            "\u043D\u0435",                                                  // "ne"     = not
            "\u043D\u0435\u0442",                                            // "net"    = none
            "\u0431\u0435\u0437"                                             // "bez"    = without
        };

        static readonly string OrWord = "\u0438\u043B\u0438";                // "ili"    = or

        // Wording that talks about the player having been here before. The runtime counts entries into each branch
        // (visit.<branchId>), so these markers are answerable without inventing a world-state name - see RevisitTerm.
        // Matched on the normalized (lowercase, letters only) phrase, so every form is listed lowercase.
        static readonly string[] RevisitWords =
        {
            "\u0443\u0436\u0435",                                            // "uzhe"        = already
            "\u0441\u043d\u043e\u0432\u0430",                                // "snova"       = again
            "\u043e\u043f\u044f\u0442\u044c",                                 // "opyat'"      = again
            "\u043f\u043e\u0432\u0442\u043e\u0440\u043d\u043e",               // "povtorno"   = a second time
            "\u0435\u0449\u0451 \u0440\u0430\u0437",                          // "eshchyo raz" = once more
            "\u0435\u0449\u0435 \u0440\u0430\u0437",                           // "eshche raz"  = once more (yo as e)
            "\u0432\u0442\u043e\u0440\u043e\u0439 \u0440\u0430\u0437"          // "vtoroy raz"  = for the second time
        };

        const char QuoteOpen = '\u00AB';
        const char QuoteClose = '\u00BB';

        // ---------------------------------------------------------------- persistence

        /// <summary>Loads the bindings file, creating an empty result when it does not exist yet.</summary>
        public static VNConditionBindingFile LoadOrCreate(string path, string actId)
        {
            var full = VNImportSettings.ToAbsolute(path);
            if (File.Exists(full))
            {
                try
                {
                    var loaded = JsonUtility.FromJson<VNConditionBindingFile>(File.ReadAllText(full, Encoding.UTF8));
                    if (loaded != null && loaded.bindings != null)
                    {
                        if (!string.IsNullOrEmpty(actId)) loaded.actId = actId;
                        return loaded;
                    }
                }
                catch (Exception e)
                {
                    VNLog.Error("binder", "Bindings file unreadable, starting from empty: " + e.Message);
                }
            }
            return new VNConditionBindingFile { actId = actId ?? "act1", bindings = new List<VNConditionBinding>() };
        }

        /// <summary>Writes the bindings file with a stable ordering (node id, ordinal).</summary>
        public static void Save(string path, VNConditionBindingFile file)
        {
            if (file == null) return;
            file.bindings.Sort(delegate(VNConditionBinding a, VNConditionBinding b)
            {
                return string.CompareOrdinal(a.nodeId ?? string.Empty, b.nodeId ?? string.Empty);
            });
            var full = VNImportSettings.ToAbsolute(path);
            var folder = Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(folder) && !Directory.Exists(folder)) Directory.CreateDirectory(folder);
            File.WriteAllText(full, JsonUtility.ToJson(file, true), new UTF8Encoding(false));
        }

        // ---------------------------------------------------------------- merge

        /// <summary>
        /// Replaces the BIND: tokens left by the parser with the authored expressions. Nodes of a conditional
        /// insertion inherit the expression of their marker. Unbound nodes get "true" when the settings allow
        /// it (so nothing is silently skipped) or an empty expression otherwise.
        /// </summary>
        public static VNConditionApplyResult ApplyBindings(VNScriptData data, VNConditionBindingFile file, bool unboundDefaultTrue)
        {
            var result = new VNConditionApplyResult();
            if (data == null || data.scenes == null) return result;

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
                        if (node == null || string.IsNullOrEmpty(node.conditionExpr)) continue;
                        if (node.kind == VNNodeKind.Conditional) result.Markers++;
                        // A value without the token was written by hand in the overlay style: it stays.
                        if (!node.conditionExpr.StartsWith(BindToken, StringComparison.Ordinal)) continue;

                        var markerId = node.conditionExpr.Substring(BindToken.Length);
                        var expression = string.Empty;
                        if (file != null)
                        {
                            var binding = file.Find(markerId);
                            if (binding != null) expression = (binding.expression ?? string.Empty).Trim();
                        }
                        if (expression.Length == 0)
                        {
                            if (unboundDefaultTrue)
                            {
                                expression = "true";
                                result.DefaultedNodes++;
                                if (node.kind == VNNodeKind.Conditional) result.DefaultedTrue++;
                            }
                            if (node.kind == VNNodeKind.Conditional) result.UnboundIds.Add(node.id);
                        }
                        else if (node.kind == VNNodeKind.Conditional)
                        {
                            result.Bound++;
                        }
                        node.conditionExpr = expression;
                    }
                }
            }
            return result;
        }

        // ---------------------------------------------------------------- suggestion

        /// <summary>
        /// Looks up the generated option id of the menu option whose label is the quoted phrase, so a draft can
        /// write chosen("act1.scene.branch.menu1-o2") - the only form the engine can read. Null when no option
        /// matches. Implemented by the binder window, which owns the registry and the node context.
        /// </summary>
        public delegate string OptionIdResolver(string phrase, VNNode contextNode);

        /// <summary>Draft with no menu context: quoted phrases fall back to flag("slug") terms.</summary>
        public static string GenerateExpression(string conditionRaw)
        {
            return GenerateExpression(conditionRaw, null);
        }

        /// <summary>
        /// Deterministic first draft from the source wording: quoted phrases become chosen("option id") when the
        /// resolver finds the option (otherwise flag("slug")), anything else becomes flag("slug"),
        /// " or " splits into a disjunction.
        /// </summary>
        public static string GenerateExpression(string conditionRaw, OptionIdResolver resolver)
        {
            if (string.IsNullOrEmpty(conditionRaw)) return string.Empty;
            var text = conditionRaw.Trim();
            while (text.Length > 0 && (text[text.Length - 1] == ':' || text[text.Length - 1] == ';'))
                text = text.Substring(0, text.Length - 1).Trim();

            var quoted = ExtractQuoted(text);
            if (quoted.Count > 0)
            {
                var sb = new StringBuilder();
                for (var i = 0; i < quoted.Count; i++)
                {
                    if (i > 0) sb.Append(" || ");
                    var optionId = resolver == null ? null : resolver(quoted[i], null);
                    if (!string.IsNullOrEmpty(optionId)) sb.Append("chosen(\"").Append(optionId).Append("\")");
                    else sb.Append("flag(\"").Append(VNSlug.Of(quoted[i])).Append("\")");
                }
                return sb.ToString();
            }

            var normalized = VNMarkdownParser.NormalizePhrase(text);
            for (var i = 0; i < DropWords.Length; i++)
            {
                var drop = VNMarkdownParser.NormalizePhrase(DropWords[i]);
                if (drop.Length > 0 && normalized.StartsWith(drop, StringComparison.Ordinal))
                {
                    normalized = normalized.Substring(drop.Length).Trim();
                    break;
                }
            }

            var alternatives = SplitWords(normalized, OrWord);
            if (alternatives.Count > 1)
            {
                var sb = new StringBuilder();
                for (var i = 0; i < alternatives.Count; i++)
                {
                    if (i > 0) sb.Append(" || ");
                    sb.Append(FlagTerm(alternatives[i]));
                }
                return sb.ToString();
            }
            return FlagTerm(normalized);
        }

        /// <summary>
        /// Generated option id of the menu option whose label matches the phrase. Search order: the scene of the
        /// context node, then the whole act; exact normalized phrase first, then slug, then substring. Returns
        /// null when nothing matches, so the draft falls back to a flag term the author has to name.
        /// </summary>
        public static string FindOptionId(VNDataRegistry registry, string phrase, VNNode contextNode)
        {
            if (registry == null || string.IsNullOrEmpty(phrase)) return null;
            var normalized = VNMarkdownParser.NormalizePhrase(phrase);
            if (normalized.Length == 0) return null;
            var slug = VNSlug.Of(phrase);
            var ownScene = contextNode == null ? string.Empty : new VNNodeId(contextNode.id).SceneId;

            var scenes = registry.Scenes;
            if (scenes == null) return null;

            for (var pass = 0; pass < 3; pass++)
            {
                // pass 0 exact inside the node's own scene, pass 1 exact anywhere, pass 2 loose anywhere.
                var ownSceneOnly = pass == 0;
                var loose = pass == 2;
                if (ownSceneOnly && ownScene.Length == 0) continue;
                foreach (var scene in scenes)
                {
                    if (scene == null || scene.branches == null) continue;
                    if (ownSceneOnly && scene.id != ownScene) continue;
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
                                if (option == null || string.IsNullOrEmpty(option.id)) continue;
                                var label = VNMarkdownParser.NormalizePhrase(option.label);
                                if (label.Length == 0) continue;
                                if (loose)
                                {
                                    if (label.IndexOf(normalized, StringComparison.Ordinal) >= 0 ||
                                        normalized.IndexOf(label, StringComparison.Ordinal) >= 0) return option.id;
                                    if (VNSlug.Of(option.label) == slug) return option.id;
                                }
                                else if (label == normalized) return option.id;
                            }
                        }
                    }
                }
            }
            return null;
        }

        /// <summary>
        /// True when the wording is about asking / doing something again rather than about a fact of the world.
        /// These markers are the ones a reader of the act expects to change the reply, and they are answerable
        /// today because the runtime counts every entry into the branch the marker sits in.
        /// </summary>
        public static bool IsRevisitWording(string conditionRaw)
        {
            if (string.IsNullOrEmpty(conditionRaw)) return false;
            var normalized = VNMarkdownParser.NormalizePhrase(conditionRaw);
            if (normalized.Length == 0) return false;
            for (var i = 0; i < RevisitWords.Length; i++)
                if (normalized.IndexOf(RevisitWords[i], StringComparison.Ordinal) >= 0) return true;
            return false;
        }

        /// <summary>
        /// "This branch has been entered before" as an expression: the second visit reads 2, so the variant line
        /// appears exactly when the player repeats the question. Empty branch id gives an empty term, never a
        /// broken expression.
        /// </summary>
        public static string RevisitTerm(string branchId)
        {
            if (string.IsNullOrEmpty(branchId)) return string.Empty;
            return "flag(\"" + Rezonance.VN.Engine.VNDefaults.VisitFlagPrefix + branchId + "\") > 1";
        }

        /// <summary>
        /// Branch of a marker node, taken from its id: the thing a repeated question re-enters.
        /// </summary>
        public static string BranchOf(VNNode node)
        {
            return node == null ? string.Empty : new VNNodeId(node.id).BranchId;
        }

        // ---------------------------------------------------------------- seeding

        /// <summary>One marker inspected by SeedLiveDrafts, kept so the state sheet can group the findings.</summary>
        public sealed class VNConditionDraft
        {
            public string MarkerId = string.Empty;
            public string SceneId = string.Empty;
            public int Line;
            public string Wording = string.Empty;
            public string Draft = string.Empty;
            /// <summary>True when the draft only asks about recorded choices, so the engine can answer it today.</summary>
            public bool Live;
            /// <summary>Wording says "already / again": the player repeating the question, not a fact of the world.</summary>
            public bool Revisit;
            /// <summary>Paste-ready "this branch was entered before" term; empty when the marker has no branch to count.</summary>
            public string RevisitDraft = string.Empty;
            /// <summary>flag("...") names the draft invented from the wording; nothing sets them yet.</summary>
            public readonly List<string> FlagNames = new List<string>();
            public readonly List<bool> FlagNegations = new List<bool>();
        }

        /// <summary>Counters and rows of one DraftBindings pass.</summary>
        public sealed class VNConditionSeedResult
        {
            public int Markers;
            /// <summary>Markers that got a suggestion in their note (an already authored expression is never touched).</summary>
            public int Drafted;
            /// <summary>Markers the author already wrote an expression for.</summary>
            public int AlreadyBound;
            /// <summary>Markers whose draft still contains flag("..."): nothing sets those flags yet, so binding
            /// them would hide the gated lines. They stay unbound (default "true") until the author names them.</summary>
            public readonly List<VNConditionDraft> NeedsAuthoring = new List<VNConditionDraft>();
            public readonly List<VNConditionDraft> LiveDrafts = new List<VNConditionDraft>();
            /// <summary>Markers whose wording means "the player asks / does this again": the runtime already counts
            /// branch entries, so one paste of the visit term makes the repeat answer with a different line.</summary>
            public readonly List<VNConditionDraft> Revisits = new List<VNConditionDraft>();

            public string Summary()
            {
                var sb = new StringBuilder();
                sb.Append(Markers).Append(" markers, ").Append(Drafted).Append(" suggestions drafted, ")
                  .Append(LiveDrafts.Count).Append(" of them answerable from recorded choices alone, ")
                  .Append(Revisits.Count).Append(" repeat-question markers with a ready visit term, ")
                  .Append(AlreadyBound).Append(" already authored, ")
                  .Append(DistinctFlagCount()).Append(" distinct state names to name.");
                return sb.ToString();
            }

            /// <summary>Distinct flag names across every draft that still needs authoring.</summary>
            public int DistinctFlagCount()
            {
                var names = new HashSet<string>(StringComparer.Ordinal);
                for (var i = 0; i < NeedsAuthoring.Count; i++)
                    for (var f = 0; f < NeedsAuthoring[i].FlagNames.Count; f++) names.Add(NeedsAuthoring[i].FlagNames[f]);
                return names.Count;
            }
        }

        /// <summary>
        /// Writes a suggested expression into the note of every conditional marker and leaves the expressions alone.
        /// Nothing is bound here on purpose: a draft is a machine reading of the Russian wording, and the source uses
        /// conjunctions the generator flattens to "||" ("after A, B or C - and after D"), so pasting it unreviewed
        /// would open or hide authored lines. Rezonance/Condition Binder shows the note next to the wording; the
        /// author pastes it into the expression field once it reads right.
        /// </summary>
        public static VNConditionSeedResult DraftBindings(VNImportSettings settings)
        {
            var result = new VNConditionSeedResult();
            if (settings == null) return result;

            var data = LoadGeneratedData(settings);
            if (data == null)
            {
                VNLog.Error("binder", "DraftBindings: no generated JSON at " + settings.DataJsonPath + " - import the act first");
                return result;
            }

            var registry = VNDataRegistry.Build(data);
            var file = LoadOrCreate(settings.ConditionBindingsPath, settings.actId);
            var resolver = new OptionIdResolver(delegate(string phrase, VNNode context)
            {
                return FindOptionId(registry, phrase, context);
            });

            foreach (var node in EnumerateMarkers(data))
            {
                result.Markers++;
                var draftRow = Describe(node, resolver);
                if (draftRow == null) continue;

                if (draftRow.Live) result.LiveDrafts.Add(draftRow);
                else result.NeedsAuthoring.Add(draftRow);
                if (draftRow.Revisit) result.Revisits.Add(draftRow);

                var binding = file.GetOrAdd(draftRow.MarkerId);
                if (binding == null) continue;
                if (!string.IsNullOrEmpty(binding.expression))
                {
                    result.AlreadyBound++;
                    continue;
                }

                binding.note = draftRow.Live
                    ? "draft, only recorded choices: " + draftRow.Draft
                    : "draft, invented flag names - nothing sets them: " + draftRow.Draft;
                if (draftRow.Revisit && draftRow.RevisitDraft.Length > 0)
                    binding.note += " | repeat question, ready term: " + draftRow.RevisitDraft;
                result.Drafted++;
            }

            Save(settings.ConditionBindingsPath, file);
            return result;
        }

        /// <summary>Draft of one marker plus the verdict the engine can already answer it or not.</summary>
        static VNConditionDraft Describe(VNNode node, OptionIdResolver resolver)
        {
            var row = new VNConditionDraft
            {
                MarkerId = node.id,
                SceneId = new VNNodeId(node.id).SceneId,
                Line = node.sourceLine,
                Wording = node.conditionRaw ?? string.Empty
            };
            row.Draft = GenerateExpression(node.conditionRaw, resolver);
            if (string.IsNullOrEmpty(row.Draft)) return null;
            row.Revisit = IsRevisitWording(node.conditionRaw);
            row.RevisitDraft = RevisitTerm(BranchOf(node));
            row.Live = row.Draft.IndexOf("flag(", StringComparison.Ordinal) < 0;
            CollectFlags(row.Draft, row.FlagNames, row.FlagNegations);
            return row;
        }

        /// <summary>Splits flag("name") terms out of an expression, keeping the leading negation.</summary>
        static void CollectFlags(string expression, List<string> names, List<bool> negations)
        {
            if (string.IsNullOrEmpty(expression)) return;
            var at = 0;
            while (true)
            {
                var found = expression.IndexOf("flag(", at, StringComparison.Ordinal);
                if (found < 0) return;
                var negated = found > 0 && expression[found - 1] == '!';
                var openQuote = expression.IndexOf('"', found);
                if (openQuote < 0) return;
                var closeQuote = expression.IndexOf('"', openQuote + 1);
                if (closeQuote < 0) return;
                var name = expression.Substring(openQuote + 1, closeQuote - openQuote - 1);
                if (name.Length > 0)
                {
                    names.Add(name);
                    negations.Add(negated);
                }
                at = closeQuote + 1;
            }
        }

        /// <summary>Path of the state sheet written next to the import report.</summary>
        public static string StateSheetPath(VNImportSettings settings)
        {
            return settings == null ? "vn_condition_state.md" : settings.reportsFolder + "/vn_condition_state.md";
        }

        /// <summary>
        /// Markdown for the author: every state fact the conditional markers of the act depend on, how often it is
        /// used and which wording asked for it. The engine cannot invent these names - only the author can say which
        /// of them are real game state, so the sheet is the worklist, not the answer.
        /// </summary>
        public static string WriteStateSheet(VNImportSettings settings, VNConditionSeedResult result)
        {
            var sb = new StringBuilder();
            sb.Append("# REZONANCE - state facts the conditionals depend on").Append("\r\n\r\n");
            sb.Append("- generated: ").Append(DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)).Append(" UTC\r\n");
            if (settings != null) sb.Append("- bindings file: `").Append(settings.ConditionBindingsPath).Append("`\r\n");
            if (result != null)
            {
                sb.Append("- markers: ").Append(result.Markers).Append("\r\n");
                sb.Append("- answerable from recorded choices alone: ").Append(result.LiveDrafts.Count).Append("\r\n");
                sb.Append("- markers that need an authored state name: ").Append(result.NeedsAuthoring.Count).Append("\r\n");
                sb.Append("- distinct state names behind them: ").Append(result.DistinctFlagCount()).Append("\r\n");
                sb.Append("- suggestions written into the note field: ").Append(result.Drafted)
                  .Append(" (expressions of already authored rows were left alone: ").Append(result.AlreadyBound).Append(")\r\n");
            }
            sb.Append("\r\n> Nothing is bound by this sheet. An unbound marker is currently opened (the import setting").Append("\r\n");
            sb.Append("> `unboundConditionalsDefaultTrue`), so no authored line is lost while you decide - binding a").Append("\r\n");
            sb.Append("> name that nothing sets is what would hide them. Every suggestion sits in the `note` field of").Append("\r\n");
            sb.Append("> its row in `VNConditionBindings.json`, shown by Rezonance/Condition Binder.").Append("\r\n\r\n");

            if (result == null) return sb.ToString();

            sb.Append("## 1. Markers the engine could answer today").Append("\r\n\r\n");
            sb.Append("> Their wording only asks whether an option was pressed, which the runtime records by itself.").Append("\r\n");
            sb.Append("> Still check the conjunctions: the generator turns \"after A, B or C - and after D\" into A || B || C.").Append("\r\n\r\n");
            if (result.LiveDrafts.Count == 0) sb.Append("- none: every marker talks about world state, not about a pressed option\r\n");
            for (var i = 0; i < result.LiveDrafts.Count; i++)
            {
                var row = result.LiveDrafts[i];
                sb.Append("- L").Append(row.Line).Append(" `").Append(row.SceneId).Append("` \"").Append(row.Wording)
                  .Append("\" -> `").Append(row.Draft).Append("`\r\n");
            }

            sb.Append("\r\n## 2. Repeat questions - a ready term, nothing to invent").Append("\r\n\r\n");
            sb.Append("> Wording that says \"you already asked / did this again\" is not a fact about the world: the player").Append("\r\n");
            sb.Append("> pressed the same option a second time. The runtime counts every entry into the branch the marker").Append("\r\n");
            sb.Append("> sits in (`visit.<branchId>`, written before its first line is judged), so the term below opens the").Append("\r\n");
            sb.Append("> variant on the second visit and keeps the first answer alone on the first one. Paste it into Rezonance/").Append("\r\n");
            sb.Append("> Condition Binder only where the marker really does live inside the repeated question's branch -").Append("\r\n");
            sb.Append("> a marker in some later scene needs `seen(\"<node id of the earlier line>\")` instead, which works the").Append("\r\n");
            sb.Append("> same way and is listed by its own wording.").Append("\r\n\r\n");
            if (result.Revisits.Count == 0) sb.Append("- none: no marker wording says \"already\", \"again\", \"once more\"\r\n");
            for (var i = 0; i < result.Revisits.Count; i++)
            {
                var row = result.Revisits[i];
                sb.Append("- L").Append(row.Line).Append(" `").Append(row.SceneId).Append("\" \"").Append(Shorten(row.Wording, 70))
                  .Append("\" -> `").Append(row.RevisitDraft.Length > 0 ? row.RevisitDraft : "(no branch id)")
                  .Append("` | drafted reading: `").Append(row.Draft).Append("`\r\n");
            }

            sb.Append("\r\n## 3. Distinct state names\r\n\r\n");
            sb.Append("| state name | uses | also negated | wordings that asked for it |\r\n");
            sb.Append("| --- | ---: | ---: | --- |\r\n");

            var order = new List<VNConditionDraft>(result.NeedsAuthoring);
            order.Sort(delegate(VNConditionDraft a, VNConditionDraft b)
            {
                if (a.Line != b.Line) return a.Line.CompareTo(b.Line);
                return string.CompareOrdinal(a.MarkerId, b.MarkerId);
            });

            var names = GroupByName(order);
            for (var i = 0; i < names.Count; i++)
            {
                var group = names[i];
                sb.Append("| `").Append(group.Key).Append("` | ").Append(group.Uses).Append(" | ")
                  .Append(group.Negated > 0 ? "yes" : "-").Append(" | ").Append(GroupText(group)).Append(" |\r\n");
            }

            sb.Append("\r\n## 4. Every marker needing authoring, in document order\r\n\r\n");
            sb.Append("| line | scene | source wording | drafted expression | id |\r\n");
            sb.Append("| --- | --- | --- | --- | --- |\r\n");
            for (var i = 0; i < order.Count; i++)
            {
                var row = order[i];
                sb.Append("| ").Append(row.Line).Append(" | ").Append(EscapeCell(row.SceneId)).Append(" | ")
                  .Append(EscapeCell(Shorten(row.Wording, 90))).Append(" | `").Append(row.Draft).Append("` | ")
                  .Append(row.MarkerId).Append(" |\r\n");
            }

            sb.Append("\r\n## 5. What closes this list\r\n\r\n");
            sb.Append("- decide which names are real game state (an item the party carries, a promise, a wound) and\r\n");
            sb.Append("  which are only the author's shorthand for \"the player picked this option earlier\"\r\n");
            sb.Append("- for the shorthand ones, name the option and they become `chosen(\"option id\")`, which works today\r\n");
            sb.Append("- for a repeated question use the term from section 2: `flag(\"visit.<branch id>\") > 1` is written by\r\n");
            sb.Append("  the engine itself on every entry into that branch, no authoring anywhere else needed\r\n");
            sb.Append("- for anything a line of dialogue states about the world, the engine still has no writer: only menu\r\n");
            sb.Append("  choices, seen nodes and branch entries are recorded, so those names stay the author's to define\r\n");
            sb.Append("- write the expression in Rezonance/Condition Binder (or into the JSON above) and reimport\r\n");

            var full = VNImportSettings.ToAbsolute(StateSheetPath(settings));
            var folder = Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(folder) && !Directory.Exists(folder)) Directory.CreateDirectory(folder);
            File.WriteAllText(full, sb.ToString(), new UTF8Encoding(false));
            return full;
        }

        sealed class FlagGroup
        {
            public string Key;
            public int Uses;
            public int Negated;
            public readonly List<string> Wordings = new List<string>();
        }

        /// <summary>Flag name groups, sorted by ordinal name so the sheet is byte-stable.</summary>
        static List<FlagGroup> GroupByName(List<VNConditionDraft> rows)
        {
            var map = new Dictionary<string, FlagGroup>(StringComparer.Ordinal);
            for (var i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                for (var f = 0; f < row.FlagNames.Count; f++)
                {
                    var key = row.FlagNames[f];
                    FlagGroup group;
                    if (!map.TryGetValue(key, out group))
                    {
                        group = new FlagGroup { Key = key };
                        map[key] = group;
                    }
                    group.Uses++;
                    if (row.FlagNegations[f]) group.Negated++;
                    var wording = Shorten(row.Wording, 60);
                    if (wording.Length > 0 && !group.Wordings.Contains(wording)) group.Wordings.Add(wording);
                }
            }
            var list = new List<FlagGroup>(map.Values);
            list.Sort(delegate(FlagGroup a, FlagGroup b)
            {
                var c = string.CompareOrdinal(a.Key, b.Key);
                return c != 0 ? c : string.CompareOrdinal(a.Wordings.Count == 0 ? string.Empty : a.Wordings[0],
                                                          b.Wordings.Count == 0 ? string.Empty : b.Wordings[0]);
            });
            return list;
        }

        static string GroupText(FlagGroup group)
        {
            if (group.Wordings.Count == 0) return "-";
            var shown = group.Wordings.Count > 3 ? group.Wordings.Count - 3 : 0;
            var sb = new StringBuilder();
            var limit = group.Wordings.Count - shown;
            for (var i = 0; i < limit; i++)
            {
                if (i > 0) sb.Append("; ");
                sb.Append(EscapeCell(group.Wordings[i]));
            }
            if (shown > 0) sb.Append("; (+").Append(shown).Append(" more)");
            return sb.ToString();
        }

        static string EscapeCell(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            return s.Replace("|", "\\|");
        }

        /// <summary>Every Conditional node of the generated data, in document order.</summary>
        public static IEnumerable<VNNode> EnumerateMarkers(VNScriptData data)
        {
            if (data == null || data.scenes == null) yield break;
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
                        if (node != null && node.kind == VNNodeKind.Conditional) yield return node;
                    }
                }
            }
        }

        /// <summary>Reads the generated script JSON; null when the import has not run yet.</summary>
        public static VNScriptData LoadGeneratedData(VNImportSettings settings)
        {
            if (settings == null) return null;
            var full = VNImportSettings.ToAbsolute(settings.DataJsonPath);
            if (!File.Exists(full)) return null;
            try
            {
                return JsonUtility.FromJson<VNScriptData>(File.ReadAllText(full, Encoding.UTF8));
            }
            catch (Exception e)
            {
                VNLog.Error("binder", "Generated JSON unreadable: " + e.Message);
                return null;
            }
        }

        static string Shorten(string s, int max)
        {
            if (string.IsNullOrEmpty(s)) return "(empty)";
            return s.Length <= max ? s : s.Substring(0, max) + "...";
        }

        /// <summary>Rezonance/Tools/Draft Condition Suggestions - notes for every marker, nothing bound.</summary>
        [MenuItem("Rezonance/Tools/Draft Condition Suggestions")]
        public static void MenuDraftSuggestions()
        {
            var settings = VNImportSettings.LoadOrCreate();
            var result = DraftBindings(settings);
            var sheet = WriteStateSheet(settings, result);
            VNLog.Info("binder", result.Summary() + "\r\nState sheet: " + sheet +
                               "\r\nCommit an expression in Rezonance/Condition Binder, then reimport: " +
                               "Rezonance/Import Act I (READABLE)");
            AssetDatabase.Refresh();
        }

        static string FlagTerm(string phrase)
        {
            var trimmed = phrase == null ? string.Empty : phrase.Trim();
            if (trimmed.Length == 0) return "false";

            // Negation is a word of its own in Russian ("не рвали", "копии нет"), so it is matched token by token:
            // a substring test would read the "не" inside "нет" as a separate particle and drop neither.
            var parts = trimmed.Split(' ');
            var kept = new StringBuilder();
            var negated = false;
            for (var i = 0; i < parts.Length; i++)
            {
                var isNegation = false;
                for (var n = 0; n < NegationWords.Length; n++)
                {
                    if (parts[i] != NegationWords[n]) continue;
                    isNegation = true;
                    negated = true;
                }
                if (isNegation) continue;
                if (kept.Length > 0) kept.Append(' ');
                kept.Append(parts[i]);
            }

            // The name describes the fact, not its absence, so "if you tore the arm" and "if you did not tear the
            // arm" end up as one state used both ways instead of two names the author has to keep in sync.
            var slug = VNSlug.Of(kept.ToString());
            return negated ? "!flag(\"" + slug + "\")" : "flag(\"" + slug + "\")";
        }

        static List<string> ExtractQuoted(string text)
        {
            var list = new List<string>();
            var start = -1;
            for (var i = 0; i < text.Length; i++)
            {
                if (text[i] == QuoteOpen) { start = i; continue; }
                if (text[i] != QuoteClose || start < 0) continue;
                var inner = text.Substring(start + 1, i - start - 1).Trim();
                if (inner.Length > 0) list.Add(inner);
                start = -1;
            }
            return list;
        }

        static List<string> SplitWords(string text, string separator)
        {
            var list = new List<string>();
            if (string.IsNullOrEmpty(text)) return list;
            var parts = text.Split(' ');
            var sb = new StringBuilder();
            for (var i = 0; i < parts.Length; i++)
            {
                if (parts[i] == separator && sb.Length > 0)
                {
                    list.Add(sb.ToString().Trim());
                    sb.Length = 0;
                    continue;
                }
                if (sb.Length > 0) sb.Append(' ');
                sb.Append(parts[i]);
            }
            if (sb.Length > 0) list.Add(sb.ToString().Trim());
            return list;
        }
    }

    /// <summary>Editor window: every Conditional node on the left, its expression on the right.</summary>
    public class VNConditionBinderWindow : EditorWindow
    {
        VNImportSettings settings;
        VNConditionBindingFile bindings;
        VNScriptData data;
        VNDataRegistry registry;
        readonly List<VNNode> markers = new List<VNNode>();
        readonly List<string> insertionIds = new List<string>();
        Vector2 scrollLeft;
        Vector2 scrollRight;
        int selected = -1;
        string search = string.Empty;
        string status = "Nothing imported yet.";

        [MenuItem("Rezonance/Condition Binder")]
        public static void Open()
        {
            var window = GetWindow<VNConditionBinderWindow>("Condition Binder");
            window.minSize = new Vector2(760, 420);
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
            data = LoadData(settings);
            registry = data == null ? null : VNDataRegistry.Build(data);
            bindings = VNConditionBinder.LoadOrCreate(settings.ConditionBindingsPath, settings.actId);
            markers.Clear();
            insertionIds.Clear();
            selected = -1;

            if (data != null && data.scenes != null)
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
                            if (node == null) continue;
                            if (node.kind == VNNodeKind.Conditional) markers.Add(node);
                            else if (!string.IsNullOrEmpty(node.conditionRaw)) insertionIds.Add(node.id);
                        }
                    }
                }
            }

            status = markers.Count + " markers, " + insertionIds.Count + " inserted nodes, " +
                     (bindings != null ? bindings.bindings.Count : 0) + " bindings. Data: " +
                     (data == null ? "missing - run Rezonance/Import Act I" : settings.DataJsonPath);
        }

        static VNScriptData LoadData(VNImportSettings settings)
        {
            return VNConditionBinder.LoadGeneratedData(settings);
        }

        void OnGUI()
        {
            using (new EditorGUI.DisabledScope(true))
                EditorGUILayout.LabelField(status);

            EditorGUILayout.BeginHorizontal();
            DrawMarkerList();
            DrawEditor();
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Reload")) Reload();
            if (GUILayout.Button("Generate for all empty")) GenerateAllEmpty();
            if (GUILayout.Button("Save bindings")) SaveBindings();
            if (GUILayout.Button("Reimport act")) VNMarkdownImporter.ImportAct1();
            EditorGUILayout.EndHorizontal();
        }

        void DrawMarkerList()
        {
            EditorGUILayout.BeginVertical(GUILayout.MinWidth(340), GUILayout.ExpandWidth(true));
            EditorGUILayout.LabelField("Conditional nodes", EditorStyles.boldLabel);
            search = EditorGUILayout.TextField("Filter", search);
            scrollLeft = EditorGUILayout.BeginScrollView(scrollLeft);
            for (var i = 0; i < markers.Count; i++)
            {
                var node = markers[i];
                if (!string.IsNullOrEmpty(search))
                {
                    var raw = node.conditionRaw ?? string.Empty;
                    if (raw.IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0 &&
                        node.id.IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0) continue;
                }
                var binding = bindings != null ? bindings.Find(node.id) : null;
                var bound = binding != null && !string.IsNullOrEmpty(binding.expression);
                var text = (bound ? "* " : "  ") + "L" + node.sourceLine.ToString(CultureInfo.InvariantCulture) +
                           "  " + Shorten(node.conditionRaw, 54) + "\n      " + node.id;
                if (GUILayout.Button(text, selected == i ? EditorStyles.miniButtonMid : EditorStyles.label))
                    selected = i;
            }
            EditorGUILayout.EndScrollView();
            EditorGUILayout.EndVertical();
        }

        void DrawEditor()
        {
            EditorGUILayout.BeginVertical(GUILayout.MinWidth(360), GUILayout.ExpandWidth(true));
            EditorGUILayout.LabelField("Expression", EditorStyles.boldLabel);
            scrollRight = EditorGUILayout.BeginScrollView(scrollRight);

            if (selected < 0 || selected >= markers.Count)
            {
                EditorGUILayout.HelpBox("Pick a marker on the left.", MessageType.Info);
            }
            else if (bindings == null)
            {
                EditorGUILayout.HelpBox("No data yet.", MessageType.Warning);
            }
            else
            {
                var node = markers[selected];
                var binding = bindings.GetOrAdd(node.id);
                if (binding != null)
                {
                    EditorGUILayout.LabelField("Node", node.id, EditorStyles.wordWrappedMiniLabel);
                    EditorGUILayout.LabelField("Branch", new VNNodeId(node.id).BranchId, EditorStyles.wordWrappedMiniLabel);
                    EditorGUILayout.LabelField("Source line", node.sourceLine.ToString(CultureInfo.InvariantCulture));
                    EditorGUILayout.LabelField("Condition text", node.conditionRaw, EditorStyles.wordWrappedLabel);

                    EditorGUILayout.BeginHorizontal();
                    binding.expression = EditorGUILayout.TextField("Expression", binding.expression);
                    if (GUILayout.Button("Generate", GUILayout.Width(80)))
                        binding.expression = Draft(node);
                    if (GUILayout.Button("Clear", GUILayout.Width(50)))
                        binding.expression = string.Empty;
                    EditorGUILayout.EndHorizontal();

                    binding.note = EditorGUILayout.TextField("Note", binding.note);
                    if (GUILayout.Button("Copy expression to the next marker with the same wording"))
                        CopyForwardFrom(selected);
                }
            }

            EditorGUILayout.EndScrollView();
            EditorGUILayout.EndVertical();
        }

        /// <summary>Copies the expression of the selected marker to the next marker sharing the same wording.</summary>
        void CopyForwardFrom(int index)
        {
            if (bindings == null || index < 0 || index >= markers.Count) return;
            var source = markers[index];
            var binding = bindings.GetOrAdd(source.id);
            if (binding == null || string.IsNullOrEmpty(binding.expression)) return;
            for (var i = index + 1; i < markers.Count; i++)
            {
                if (markers[i].conditionRaw != source.conditionRaw) continue;
                var next = bindings.GetOrAdd(markers[i].id);
                if (next == null) continue;
                next.expression = binding.expression;
                selected = i;
                return;
            }
        }

        /// <summary>Draft for one marker, resolved against the generated option ids of this act.</summary>
        string Draft(VNNode node)
        {
            return VNConditionBinder.GenerateExpression(node.conditionRaw,
                delegate(string phrase, VNNode context)
                {
                    return VNConditionBinder.FindOptionId(registry, phrase, node);
                });
        }

        void GenerateAllEmpty()
        {
            if (bindings == null) return;
            var made = 0;
            for (var i = 0; i < markers.Count; i++)
            {
                var node = markers[i];
                var binding = bindings.GetOrAdd(node.id);
                if (binding == null || !string.IsNullOrEmpty(binding.expression)) continue;
                binding.expression = Draft(node);
                made++;
            }
            status = "Drafted " + made + " expressions. Save bindings, then reimport.";
        }

        void SaveBindings()
        {
            if (bindings == null || settings == null) return;
            VNConditionBinder.Save(settings.ConditionBindingsPath, bindings);
            AssetDatabase.Refresh();
            status = "Bindings saved to " + settings.ConditionBindingsPath;
        }

        static string Shorten(string s, int max)
        {
            if (string.IsNullOrEmpty(s)) return "(empty)";
            return s.Length <= max ? s : s.Substring(0, max) + "...";
        }
    }
}
