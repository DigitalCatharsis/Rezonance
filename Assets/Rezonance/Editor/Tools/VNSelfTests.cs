// REZONANCE VN EDITOR - self tests.
// One menu item, one markdown report: Assets/Rezonance/Reports/vn_self_tests.md. No external test framework and
// no assembly definitions, so the harness runs in the predefined editor assembly against the same code the game
// uses. Every check is deterministic; nothing writes outside the Reports folder and the system temp folder.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Cysharp.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Rezonance.VN.Core;
using Rezonance.VN.Engine;
using Rezonance.VN.Import;
using Rezonance.VN.Presentation;
using Rezonance.VN.Services;
using Rezonance.VN.UI;

namespace Rezonance.VN.Tools
{
    /// <summary>Runs the engine-level checks and writes the report.</summary>
    public static class VNSelfTests
    {
        const string LogArea = "selftest";

        /// <summary>Rezonance/Run Self Tests - console summary plus the markdown report.</summary>
        [MenuItem("Rezonance/Run Self Tests")]
        public static void RunFromMenu()
        {
            var markdown = Run(out var passed, out var failed);
            var path = ReportPath();
            try
            {
                var folder = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(folder) && !Directory.Exists(folder)) Directory.CreateDirectory(folder);
                File.WriteAllText(path, markdown, new UTF8Encoding(false));
            }
            catch (Exception e)
            {
                VNLog.Error(LogArea, "Report not written to " + path + ": " + e.Message);
            }
            VNLog.Info(LogArea, passed + " checks passed, " + failed + " failed. Report: " + path);
            if (failed > 0) Debug.Log(markdown);
            EditorUtility.RevealInFinder(path);
        }

        static string ReportPath()
        {
            try { return VNImportSettings.ToAbsolute(VNImportSettings.LoadOrCreate().ReportPath.Replace("vn_import_report.md", "vn_self_tests.md")); }
            catch { return Path.Combine(Directory.GetCurrentDirectory(), "vn_self_tests.md"); }
        }

        /// <summary>Runs every suite and returns the markdown body.</summary>
        public static string Run(out int passed, out int failed)
        {
            var suites = new List<Suite>
            {
                Ids(), Conditions(), Flags(), StateRoundTrip(), Localization(), SyntheticAct(), RealSource(), MenuBindings(),
                MenuWordingBindings(), MenuContainsRanking(),
                ConditionBindings(), RepeatQuestion(), ChoiceSemantics(), ChoiceIcons(), ChoiceLayout(), Overlay(), Emotions(), MiniGames(), SaveSlots(), BacklogSearch(),
                VoiceScore(),
                VoiceTimbre(),
                Roster(),
                Independence(),
                UiLayout(),
                RevealAndClickTargets(), ReadingSurface(), ControlsReference(), QualityOfLife()
            };

            passed = failed = 0;
            var wasReal = VNVoiceScore.RealTimbre;
            var wasCurrent = VNCharacterRoster.Current;
            // A Play session can leave its mark on the runtime statics: with Enter Play Mode Options the boot does
            // not get a fresh domain, so the prefix it wrote from the player's settings and the cast table it
            // assigned both outlive the session. The suites below assert the documented defaults, so the run pins
            // them and puts the machine back afterwards - VNPlayModeReset does the same on leaving Play, and this
            // is the second lock on the same door.
            VNVoiceScore.RealTimbre = false;
            VNCharacterRoster.Current = null;
            VNVoiceScore.InvalidateRosterCache();

            var sb = new StringBuilder();
            sb.Append("# REZONANCE - engine self tests").Append("\r\n\r\n");
            sb.Append("- run at (UTC): ").Append(DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)).Append("\r\n");
            sb.Append("- unity: ").Append(Application.unityVersion).Append("\r\n\r\n");

            try
            {
                foreach (var suite in suites)
                {
                    passed += suite.Passed;
                    failed += suite.Failed;
                    sb.Append("## ").Append(suite.Name).Append(" - ")
                      .Append(suite.Failed == 0 ? "PASS (" : "FAIL (").Append(suite.Passed).Append(" ok, ")
                      .Append(suite.Failed).Append(" bad)").Append("\r\n\r\n");
                    foreach (var line in suite.Lines) sb.Append("- ").Append(line).Append("\r\n");
                    sb.Append("\r\n");
                    if (suite.Failed == 0)
                        VNLog.Info(LogArea, suite.Name + ": " + suite.Passed + " ok");
                    else
                        VNLog.Warn(LogArea, suite.Name + ": " + suite.Failed + " FAILED of " + (suite.Passed + suite.Failed));
                }
            }
            finally
            {
                VNVoiceScore.RealTimbre = wasReal;
                VNCharacterRoster.Current = wasCurrent;
                VNVoiceScore.InvalidateRosterCache();
            }

            sb.Append("## Totals\r\n\r\n- passed: ").Append(passed).Append("\r\n- failed: ").Append(failed).Append("\r\n");
            return sb.ToString();
        }

        // ------------------------------------------------------------------ suites

        static Suite Ids()
        {
            var s = new Suite("Ids and slugs");
            s.Check("slug of a Cyrillic title", VNSlug.Of("Белая комната") == "belaya-komnata", VNSlug.Of("Белая комната"));
            s.Check("slug keeps digits and hyphens", VNSlug.Of("Контур 3") == "kontur-3", VNSlug.Of("Контур 3"));
            // VNSlug.Of never returns an empty string: an id segment must survive, and pure punctuation
            // headings do exist in the source, so they fall back to "untitled" and get uniquified after it.
            s.Check("pure punctuation slug falls back", VNSlug.Of("!!!") == "untitled", "[" + VNSlug.Of("!!!") + "]");

            var id = new VNNodeId("act1.belaya-komnata.chto-vy-mne-vveli.d1");
            s.Check("scene part", id.SceneId == "act1.belaya-komnata", id.SceneId);
            s.Check("branch part", id.BranchId == "act1.belaya-komnata.chto-vy-mne-vveli", id.BranchId);
            s.Check("local part", id.Local == "d1", id.Local);
            var shortId = new VNNodeId("act1.only");
            s.Check("missing parts stay empty", shortId.Branch == string.Empty && shortId.Local == string.Empty, shortId.Full);
            return s;
        }

        static Suite Conditions()
        {
            var s = new Suite("Condition grammar");
            var src = new FakeSource();
            src.Seen.Add("act1.s.b.d2");
            src.Flags["hand"] = "torn";
            src.Flags["count"] = "3";
            src.Chosen["act1.s.b.m1"] = 2;

            var ev = new ConditionEvaluator();
            s.Check("empty expression is no gate", ev.Evaluate(string.Empty, src), "got false");
            s.Check("seen by node id", ev.Evaluate("seen(\"act1.s.b.d2\")", src), "got false");
            s.Check("seen of an unknown node", !ev.Evaluate("seen(\"nope\")", src), "got true");
            s.Check("flag text compare", ev.Evaluate("flag(\"hand\") == \"torn\"", src), "got false");
            s.Check("numeric compare", ev.Evaluate("flag(\"count\") >= 3", src), "got false");
            s.Check("negation", ev.Evaluate("!flag(\"missing\")", src), "got false");
            s.Check("conjunction", ev.Evaluate("seen(\"act1.s.b.d2\") && flag(\"count\") > 1", src), "got false");
            s.Check("disjunction", ev.Evaluate("!seen(\"act1.s.b.d2\") || flag(\"hand\") == \"torn\"", src), "got false");
            s.Check("parentheses", ev.Evaluate("(seen(\"x\") || flag(\"hand\")) && flag(\"count\") == 3", src), "got false");
            s.Check("bare identifier reads a flag", ev.Evaluate("hand == \"torn\"", src), "got false");
            s.Check("chosen index of a menu", ev.Evaluate("chosen(\"act1.s.b.m1\") == 2", src), "got false");
            s.Check("unknown name is an error", Fails(ev, "flag(\"nope\") == 5 && bogus(\"x\")", src), "no error reported");
            s.Check("broken syntax is an error", Fails(ev, "flag(\"hand\"", src), "no error reported");
            s.Check("null source is false, not a crash", FalseWith(ev, "flag(\"hand\")", null));
            return s;
        }

        static bool Fails(ConditionEvaluator ev, string expression, IConditionSource source)
        {
            ev.Evaluate(expression, source);
            return ev.LastHadError;
        }

        static bool FalseWith(ConditionEvaluator ev, string expression, IConditionSource source)
        {
            return !ev.Evaluate(expression, source);
        }

        static Suite Flags()
        {
            var s = new Suite("Flag ledger");
            var ledger = new FlagLedger();
            ledger.Set("count", 2L);
            s.Check("int round trip", ledger.GetInt("count") == 2, Num(ledger.GetInt("count")));
            s.Check("increment", ledger.Inc("count", 3L) == 5L && ledger.GetInt("count") == 5, Num(ledger.GetInt("count")));
            ledger.SetText("hand", "torn");
            s.Check("string value", ledger.GetString("hand") == "torn", ledger.GetString("hand"));
            s.Check("check is truthiness", ledger.Check("hand") && !ledger.Check("absent"));
            ledger.Set("flag.on", true);
            s.Check("bool value", ledger.GetBool("flag.on"));

            ledger.RecordChoice(new VNChoiceEntry { menuId = "m1", optionIndex = 1, optionId = "m1-o2", targetBranchId = "b2" });
            s.Check("chosen menu holds the index", ledger.GetInt("chosen.m1") == 1, Num(ledger.GetInt("chosen.m1")));
            s.Check("chosen option is a bool flag", ledger.GetInt("chosen.m1-o2") == 1, Num(ledger.GetInt("chosen.m1-o2")));
            s.Check("choice list grew", ledger.Choices.Count == 1, Num(ledger.Choices.Count));

            var copy = ledger.Clone();
            copy.Set("hand", 99L);
            s.Check("clone is independent", ledger.GetString("hand") == "torn", ledger.GetString("hand"));

            var entries = ledger.ToEntries();
            var other = new FlagLedger();
            other.FromEntries(entries);
            s.Check("entries round trip", other.GetInt("count") == 5 && other.GetString("hand") == "torn",
                    Num(other.GetInt("count")) + "/" + other.GetString("hand"));
            s.Check("entries are sorted", IsSorted(entries));
            return s;
        }

        static bool IsSorted(List<VNFlagEntry> entries)
        {
            for (var i = 1; i < entries.Count; i++)
                if (string.CompareOrdinal(entries[i - 1].name, entries[i].name) > 0) return false;
            return true;
        }

        static Suite StateRoundTrip()
        {
            var s = new Suite("Game state serialization");
            var state = new VNGameState
            {
                actId = "act1",
                sceneId = "act1.belaya-komnata",
                branchId = "act1.belaya-komnata.intro",
                nodeId = "act1.belaya-komnata.intro.d3",
                nodeIndexInBranch = 3,
                language = VNLanguage.En,
                playtimeSeconds = 12.5f
            };
            state.seenNodeIds.Add("act1.belaya-komnata.intro.d1");
            state.choices.Add(new VNChoiceEntry { menuId = "m1", optionIndex = 0, optionId = "m1-o1", targetBranchId = "b1" });
            var ledger = new FlagLedger();
            ledger.SetText("hand", "torn");
            ledger.Set("count", 7L);
            state.flags = ledger.ToEntries();

            var json = JsonUtility.ToJson(state);
            var back = JsonUtility.FromJson<VNGameState>(json);
            s.Check("scalars survive", back.nodeId == state.nodeId && back.language == VNLanguage.En &&
                      Mathf.Approximately(back.playtimeSeconds, 12.5f), back.nodeId + "/" + back.language);
            s.Check("seen list survives", back.seenNodeIds.Count == 1, Num(back.seenNodeIds.Count));
            s.Check("choices survive", back.choices.Count == 1 && back.choices[0].targetBranchId == "b1", back.choices.Count > 0 ? back.choices[0].targetBranchId : "none");
            var restored = new FlagLedger();
            restored.FromEntries(back.flags);
            s.Check("flags survive", restored.GetString("hand") == "torn" && restored.GetInt("count") == 7,
                    restored.GetString("hand") + "/" + Num(restored.GetInt("count")));
            return s;
        }

        static Suite Localization()
        {
            var s = new Suite("Localization tables");
            var rows = new Dictionary<string, string>(StringComparer.Ordinal);
            LocalizationService.ParseCsv("key,text,note\r\na,One,n1\r\nb,\"Two, with comma\",\"He said \"\"hi\"\"\"\r\n#c,ignored\r\n", rows);
            s.Check("plain row", rows.TryGetValue("a", out var a) && a == "One", a);
            s.Check("quoted comma stays one field", rows.TryGetValue("b", out var b) && b == "Two, with comma", b);
            s.Check("comment key ignored", !rows.ContainsKey("c"));
            var bom = new Dictionary<string, string>(StringComparer.Ordinal);
            LocalizationService.ParseCsv("\uFEFFkey,text,note\nx,y,\n", bom);
            s.Check("BOM header row is not stored as a translation", !bom.ContainsKey("key") && bom["x"] == "y",
                    Num(bom.Count) + " rows");

            var service = new LocalizationService(VNLanguage.Ru);
            service.LoadNodeTableFromCsv(VNLanguage.Ru, "act1.s.b.d1,Текст реплики,\r\nact1.s.b.d2,Вторая,\r\n");
            service.LoadNodeTableFromCsv(VNLanguage.En, "act1.s.b.d1,,\r\nact1.s.b.d2,Second line,\r\n");
            service.LoadInterfaceTableFromCsv(VNLanguage.Ru, "ui.game.save,Сохранить,\r\nui.game.load,Загрузить,\r\n");
            service.LoadInterfaceTableFromCsv(VNLanguage.En, "ui.game.save,Save,\r\n");

            s.Check("russian node text", service.Get("act1.s.b.d1") == "Текст реплики", service.Get("act1.s.b.d1"));
            s.Check("russian mode keeps the second row", service.Get("act1.s.b.d2") == "Вторая", service.Get("act1.s.b.d2"));
            service.SetLanguage(VNLanguage.En);
            s.Check("translated node switches", service.Get("act1.s.b.d2") == "Second line", service.Get("act1.s.b.d2"));
            s.Check("empty translation falls back to russian", service.Get("act1.s.b.d1") == "Текст реплики", service.Get("act1.s.b.d1"));
            s.Check("interface key is english", service.Get("ui.game.save") == "Save", service.Get("ui.game.save"));
            s.Check("interface key without an english row keeps russian", service.Get("ui.game.load") == "Загрузить", service.Get("ui.game.load"));
            s.Check("unknown key returns itself", service.Get("ui.does.not.exist") == "ui.does.not.exist", service.Get("ui.does.not.exist"));
            service.SetLanguage(VNLanguage.Ru);
            s.Check("switching back restores russian", service.Get("act1.s.b.d1") == "Текст реплики", service.Get("act1.s.b.d1"));

            // The ui tables carry format tokens ("Слот {0}"), so a screen that concatenates the value after the
            // translated row shows the token to the player - "Слот {0} 0". TF is the only legitimate renderer.
            var previousLocalizer = UIBuilder.Localizer;
            UIBuilder.Localizer = service;
            service.LoadInterfaceTableFromCsv(VNLanguage.Ru,
                "ui.game.save,Сохранить,\r\nui.save.slot,Слот {0},\r\nui.save.playtime,Время в игре: {0},\r\n");
            service.SetLanguage(VNLanguage.Ru);
            s.Check("placeholder row is filled", UIBuilder.TF("ui.save.slot", 3) == "Слот 3", UIBuilder.TF("ui.save.slot", 3));
            s.Check("placeholder mid-row is filled", UIBuilder.TF("ui.save.playtime", "0:10") == "Время в игре: 0:10",
                    UIBuilder.TF("ui.save.playtime", "0:10"));
            s.Check("row without a token survives its arguments", UIBuilder.TF("ui.game.save", 1) == "Сохранить",
                    UIBuilder.TF("ui.game.save", 1));
            UIBuilder.Localizer = previousLocalizer;

            service.SetLanguage(VNLanguage.En);
            return s;
        }

        static Suite SyntheticAct()
        {
            var s = new Suite("Parser on a synthetic act");
            var res = VNMarkdownParser.Parse(SyntheticSource, "act1", "memory:test.md");
            int scenes, branches, nodes, menus, conditionals, miniGames, screenTexts;
            res.Registry.GetCounts(out scenes, out branches, out nodes, out menus, out conditionals, out miniGames, out screenTexts);
            s.Check("one scene", scenes == 1, Num(scenes));
            // the intro branch that holds the menu plus the three headings
            s.Check("four branches", branches == 4, Num(branches));
            s.Check("one menu", menus == 1, Num(menus));
            s.Check("one conditional marker", conditionals == 1, Num(conditionals));
            s.Check("screen text node found", screenTexts >= 1, Num(screenTexts));

            var menu = FirstMenu(res);
            s.Check("menu has options", menu != null && menu.options.Count == 3, menu == null ? "no menu node" : Num(menu.options.Count));
            if (menu != null)
            {
                // The tokenizer drops the guillemets from an option label but not from a branch heading, so a quoted
                // pair only meets on the second rung of the ladder; the unquoted one is a byte for byte match.
                s.Check("quoted heading resolves on the normalized rung",
                        menu.options[0].resolved && menu.options[0].matchMode == "normalized", menu.options[0].matchMode);
                s.Check("plain heading resolves on the exact rung",
                        menu.options[1].resolved && menu.options[1].matchMode == "exact", menu.options[1].matchMode);
                s.Check("quoted option matches the quoted heading",
                        menu.options[0].targetBranchId == BranchIdByTitle(res, "«Переверните»"),
                        menu.options[0].targetBranchId + " vs " + BranchIdByTitle(res, "«Переверните»"));
                s.Check("unmatched option stays unresolved", !menu.options[2].resolved, menu.options[2].matchMode);
                s.Check("unresolved option is reported", HasCode(res, "MENU_UNRESOLVED"));
                s.Check("resume branch is written", menu.resumeBranchId == BranchIdByTitle(res, "Эпилог"), menu.resumeBranchId);
            }
            s.Check("scene slug is transliterated", res.Data.scenes[0].id == "act1.testovaya-stsena", res.Data.scenes[0].id);
            s.Check("conditional keeps a bind token", HasBindToken(res), "no BIND: marker in conditionExpr");
            s.Check("dialogue speaker is captured", HasSpeaker(res, "Голос"), "speaker missing");
            s.Check("no duplicate ids", CountCode(res, "DUP_ID") == 0, Num(CountCode(res, "DUP_ID")) + " duplicates");
            var again = VNMarkdownParser.Parse(SyntheticSource, "act1", "memory:test.md");
            s.Check("parsing is deterministic", JsonUtility.ToJson(res.Data) == JsonUtility.ToJson(again.Data), "second parse differs");
            return s;
        }

        const string SyntheticSource =
            "## Тестовая сцена\n" +
            "\n" +
            "Вступительный текст без говорящего.\n" +
            "\n" +
            "ГОЛОС: \"Первая реплика.\"\n" +
            "\n" +
            "[Замечание с `ТЕКСТ НА ЭКРАНЕ` внутри.]\n" +
            "\n" +
            "**Что делаете Вы:**\n" +
            "\n" +
            "- «Переверните»\n" +
            "- Сделайте вид, что ничего не было\n" +
            "- Улетите на луну\n" +
            "\n" +
            "---\n" +
            "\n" +
            "### «Переверните»\n" +
            "\n" +
            "*(Если Вы уже устали:)*\n" +
            "\n" +
            "Вы: \"Вставленная реплика.\"\n" +
            "\n" +
            "---\n" +
            "\n" +
            "### Сделайте вид, что ничего не было\n" +
            "\n" +
            "Вы: \"Тихая реплика.\"\n" +
            "\n" +
            "---\n" +
            "\n" +
            "### Эпилог\n" +
            "\n" +
            "Свет гаснет. Ни одна опция сюда не ведёт - сюда возвращается управление после меню.\n";

        /// <summary>
        /// A menuless act: one hop from its first line has to cross every branch head and end the act, which is
        /// what makes the save count of a hop comparable with the save count of stepping.
        /// </summary>
        const string HopSource =
            "## Прыжковая сцена\n" +
            "\n" +
            "Реплика вступления.\n" +
            "\n" +
            "---\n" +
            "\n" +
            "### Ветика вторая\n" +
            "\n" +
            "Реплика второй ветки.\n" +
            "\n" +
            "---\n" +
            "\n" +
            "### Ветика третья\n" +
            "\n" +
            "Реплика третьей ветки.\n" +
            "\n" +
            "---\n" +
            "\n" +
            "### Ветика четвёртая\n" +
            "\n" +
            "Реплика четвёртой ветки.\n";

        /// <summary>
        /// Branch of a parsed scene located by its markdown heading. Content written before the first "###"
        /// gets an implicit "(scene intro)" branch, so hard coded indexes break as soon as the sample moves.
        /// </summary>
        static string BranchIdByTitle(VNParseResult res, string title)
        {
            int candidates;
            var branch = VNMenuBinder.FindBranchByTitle(res.Registry, res.Data.scenes[0], title, out candidates);
            return branch == null
                ? "(no branch \"" + title + "\", " + Num(candidates) + " candidates)"
                : branch.id;
        }

        static VNNode FirstMenu(VNParseResult res)
        {
            for (var i = 0; i < res.AllNodes.Count; i++)
                if (res.AllNodes[i].kind == VNNodeKind.Menu) return res.AllNodes[i];
            return null;
        }

        static bool HasCode(VNParseResult res, string code)
        {
            return CountCode(res, code) > 0;
        }

        static int CountCode(VNParseResult res, string code)
        {
            var n = 0;
            for (var i = 0; i < res.Issues.Count; i++)
                if (res.Issues[i].Code == code) n++;
            return n;
        }

        static bool HasBindToken(VNParseResult res)
        {
            for (var i = 0; i < res.AllNodes.Count; i++)
            {
                var expr = res.AllNodes[i].conditionExpr;
                if (!string.IsNullOrEmpty(expr) && expr.StartsWith(VNMarkdownParser.BindToken, StringComparison.Ordinal)) return true;
            }
            return false;
        }

        static bool HasSpeaker(VNParseResult res, string needle)
        {
            for (var i = 0; i < res.AllNodes.Count; i++)
                if (res.AllNodes[i].speaker != null &&
                    res.AllNodes[i].speaker.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        static Suite RealSource()
        {
            var s = new Suite("Importer against the act file");
            string path;
            try { path = VNImportSettings.ToAbsolute(VNImportSettings.LoadOrCreate().sourcePath); }
            catch (Exception e) { s.Check("settings readable", false, e.Message); return s; }
            if (!File.Exists(path))
            {
                s.Check("source present (skipped)", true, path + " not found - run Rezonance/Import Act I first");
                return s;
            }

            var text = VNMarkdownImporter.DecodeUtf8(File.ReadAllBytes(path));
            var res = VNMarkdownParser.Parse(text, "act1", path);
            int scenes, branches, nodes, menus, conditionals, miniGames, screenTexts;
            res.Registry.GetCounts(out scenes, out branches, out nodes, out menus, out conditionals, out miniGames, out screenTexts);

            s.Check("scenes", scenes == VNExpectedCounts.Scenes, Num(scenes) + " vs " + Num(VNExpectedCounts.Scenes));
            s.Check("branches", branches == VNExpectedCounts.Branches, Num(branches) + " vs " + Num(VNExpectedCounts.Branches));
            s.Check("menus", menus == VNExpectedCounts.Menus, Num(menus) + " vs " + Num(VNExpectedCounts.Menus));
            s.Check("conditional markers", conditionals == VNExpectedCounts.Conditionals, Num(conditionals) + " vs " + Num(VNExpectedCounts.Conditionals));
            s.Check("mini games", miniGames == VNExpectedCounts.MiniGames, Num(miniGames) + " vs " + Num(VNExpectedCounts.MiniGames));
            s.Check("screen text lines", res.BacktickLines == VNExpectedCounts.BacktickLines, Num(res.BacktickLines) + " vs " + Num(VNExpectedCounts.BacktickLines));
            s.Check("unique ids", CountCode(res, "DUP_ID") == 0, Num(CountCode(res, "DUP_ID")) + " duplicates");
            s.Check("every node id parses back", IdsRoundTrip(res));
            s.Check("unresolved options are counted", true,
                    Num(CountCode(res, "MENU_UNRESOLVED")) + " unresolved, " + Num(res.FuzzyMatchedOptions) + " fuzzy, " +
                    Num(res.ManualMatchedOptions) + " manual of " + Num(res.MenuOptionLines) + " options");
            s.Check("parsing is deterministic", JsonUtility.ToJson(res.Data) == JsonUtility.ToJson(VNMarkdownParser.Parse(text, "act1", path).Data), "second parse differs");
            return s;
        }

        static bool IdsRoundTrip(VNParseResult res)
        {
            var bad = 0;
            string first = null;
            for (var i = 0; i < res.AllNodes.Count; i++)
            {
                var id = res.AllNodes[i].id;
                var parts = string.IsNullOrEmpty(id) ? new string[0] : id.Split('.');
                if (parts.Length < 4 || parts[0] != "act1" || parts[1].Length == 0 || parts[3].Length == 0)
                {
                    bad++;
                    first = first ?? id;
                }
            }
            if (bad != 0) { VNLog.Warn("selftest", "malformed node ids, first: " + first); }
            return bad == 0;
        }

        static Suite MenuBindings()
        {
            var s = new Suite("Menu option bindings");
            var res = VNMarkdownParser.Parse(SyntheticSource, "act1", "memory:test.md");
            var menu = FirstMenu(res);
            if (menu == null) { s.Check("synthetic menu exists", false, "no menu node"); return s; }

            var file = new VNMenuBindingFile { actId = "act1" };
            var manualTarget = BranchIdByTitle(res, "«Переверните»");
            file.GetOrAdd(menu.options[2].id).targetBranchId = manualTarget;

            var withBinding = VNMarkdownParser.Parse(SyntheticSource, "act1", "memory:test.md", file);
            var boundMenu = FirstMenu(withBinding);
            s.Check("authored target wins",
                    boundMenu.options[2].resolved && boundMenu.options[2].targetBranchId == manualTarget,
                    boundMenu.options[2].matchMode + " -> " + boundMenu.options[2].targetBranchId);
            s.Check("manual mode is reported", boundMenu.options[2].matchMode == "manual", boundMenu.options[2].matchMode);
            s.Check("manual count", withBinding.ManualMatchedOptions == 1, Num(withBinding.ManualMatchedOptions));

            var staleFile = new VNMenuBindingFile();
            staleFile.GetOrAdd(menu.options[2].id).targetBranchId = "act1.nope.gone";
            var staleRun = VNMarkdownParser.Parse(SyntheticSource, "act1", "memory:test.md", staleFile);
            s.Check("unknown target falls back and is reported", HasCode(staleRun, "MENU_BINDING_STALE"), "no stale issue");
            s.Check("fallback still resolves or reports unresolved",
                    FirstMenu(staleRun).options[2].resolved || HasCode(staleRun, "MENU_UNRESOLVED"));

            var temp = Path.Combine(Path.GetTempPath(), "rezonance_menu_bindings_" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                VNMenuBinder.Save(temp, file);
                var loaded = VNMenuBinder.LoadOrCreate(temp, "act1");
                s.Check("bindings file round trip", loaded.bindings.Count == 1 && loaded.bindings[0].targetBranchId == manualTarget,
                        Num(loaded.bindings.Count));
                var audit = VNMenuBinder.Audit(withBinding.Data, loaded);
                s.Check("audit counts options", audit.Options == 3, Num(audit.Options));
                s.Check("audit counts authored", audit.Authored == 1, Num(audit.Authored));
                s.Check("audit finds no stale rows", audit.Stale == 0, Num(audit.Stale));
            }
            finally
            {
                if (File.Exists(temp)) File.Delete(temp);
            }
            return s;
        }

        /// <summary>Rows keyed by the wording of the markdown rather than by generated ids.</summary>
        static Suite MenuWordingBindings()
        {
            var s = new Suite("Menu bindings by wording");
            var plain = VNMarkdownParser.Parse(SyntheticSource, "act1", "memory:test.md");
            var menu = FirstMenu(plain);
            if (menu == null) { s.Check("synthetic menu exists", false, "no menu node"); return s; }
            var authoredTarget = BranchIdByTitle(plain, "Сделайте вид, что ничего не было");
            s.Check("the third option is unresolvable without a row",
                    menu.options.Count == 3 && !menu.options[2].resolved, Num(menu.options.Count));

            var wordingFile = new VNMenuBindingFile { actId = "act1" };
            wordingFile.bindings.Add(new VNMenuBinding
            {
                optionLabel = "Улетите на луну",
                targetTitle = "Сделайте вид, что ничего не было"
            });
            var run = VNMarkdownParser.Parse(SyntheticSource, "act1", "memory:test.md", wordingFile);
            var bound = FirstMenu(run);
            s.Check("a row with no ids resolves the option", bound.options[2].resolved, bound.options[2].matchMode);
            s.Check("the wording match reports its mode", bound.options[2].matchMode == "manual-label", bound.options[2].matchMode);
            s.Check("the wording match takes the authored branch",
                    bound.options[2].targetBranchId == authoredTarget, bound.options[2].targetBranchId);
            s.Check("a row without ids is not counted stale",
                    VNMenuBinder.Audit(run.Data, wordingFile).Stale == 0, Num(VNMenuBinder.Audit(run.Data, wordingFile).Stale));
            s.Check("the audit sees the wording match",
                    VNMenuBinder.Audit(run.Data, wordingFile).ByWording == 1,
                    Num(VNMenuBinder.Audit(run.Data, wordingFile).ByWording));

            var promoted = VNMenuBinder.Promote(run.Data, wordingFile, run.Registry);
            s.Check("promote writes the ids back once", promoted == 1, Num(promoted));
            s.Check("the row now carries the option id",
                    wordingFile.Find(bound.options[2].id) != null, wordingFile.bindings[0].optionId);
            s.Check("the row now carries the branch id",
                    wordingFile.bindings[0].targetBranchId == authoredTarget, wordingFile.bindings[0].targetBranchId);
            var afterPromote = VNMarkdownParser.Parse(SyntheticSource, "act1", "memory:test.md", wordingFile);
            s.Check("after promote the fast path is used",
                    FirstMenu(afterPromote).options[2].matchMode == "manual",
                    FirstMenu(afterPromote).options[2].matchMode);

            var broken = new VNMenuBindingFile { actId = "act1" };
            broken.bindings.Add(new VNMenuBinding { optionLabel = "Улетите на луну", targetTitle = "Ветки с таким именем нет" });
            var brokenRun = VNMarkdownParser.Parse(SyntheticSource, "act1", "memory:test.md", broken);
            s.Check("a wording row with a missing heading is reported", HasCode(brokenRun, "MENU_BINDING_STALE"), "no stale issue");
            s.Check("and the option stays unresolved", !FirstMenu(brokenRun).options[2].resolved);

            var forced = new VNMenuBindingFile { actId = "act1" };
            forced.bindings.Add(new VNMenuBinding
            {
                optionLabel = "Переверните",
                targetTitle = "Сделайте вид, что ничего не было",
                overrideLadder = true
            });
            var forcedRun = VNMarkdownParser.Parse(SyntheticSource, "act1", "memory:test.md", forced);
            s.Check("an override row beats the title ladder",
                    FirstMenu(forcedRun).options[0].targetBranchId == authoredTarget,
                    FirstMenu(forcedRun).options[0].matchMode + " -> " + FirstMenu(forcedRun).options[0].targetBranchId);
            s.Check("the override mode is reported", FirstMenu(forcedRun).options[0].matchMode == "manual-override-label",
                    FirstMenu(forcedRun).options[0].matchMode);
            s.Check("an ordinary row cannot override the ladder",
                    FirstMenu(plain).options[0].matchMode == "normalized", FirstMenu(plain).options[0].matchMode);

            var twoScenes = new VNScriptData { actId = "act1" };
            var scene = new VNSceneDef { id = "act1.dup", title = "Дубль", branches = new List<VNBranchDef>() };
            scene.branches.Add(new VNBranchDef { id = "act1.dup.same", title = "Один и тот же заголовок" });
            scene.branches.Add(new VNBranchDef { id = "act1.dup.same-2", title = "Один и тот же заголовок" });
            twoScenes.scenes = new List<VNSceneDef> { scene };
            int count;
            var ambiguous = VNMenuBinder.FindBranchByTitle(VNDataRegistry.Build(twoScenes), scene,
                                                           "«Один и тот же заголовок»", out count);
            s.Check("a duplicated heading is ambiguous, not guessed", ambiguous == null && count == 2, Num(count));
            int missingCount;
            s.Check("an unknown heading yields nothing",
                    VNMenuBinder.FindBranchByTitle(VNDataRegistry.Build(twoScenes), scene, "Нет такой", out missingCount) == null &&
                    missingCount == 0, Num(missingCount));
            return s;
        }

        /// <summary>Two branch titles contain the same option label: the closest wording wins, not the first line.</summary>
        static Suite MenuContainsRanking()
        {
            var s = new Suite("Substring ranking");
            const string source =
                "## Квитанция за воздух\n" +
                "\n" +
                "### Приёмники и утюги\n" +
                "\n" +
                "Вы: \"Про мастерскую рядом.\"\n" +
                "\n" +
                "### Мастерские, где чинят приёмники и утюги\n" +
                "\n" +
                "ГОЛОС: \"Отдельный разговор.\"\n" +
                "\n" +
                "**Что делаете Вы:**\n" +
                "\n" +
                "- Ты знаешь мастерские, где чинят приёмники и утюги?\n";
            var res = VNMarkdownParser.Parse(source, "act1", "memory:contains.md");
            var menu = FirstMenu(res);
            if (menu == null || menu.options.Count == 0) { s.Check("menu parsed", false, "no menu"); return s; }
            var option = menu.options[0];
            var wanted = BranchIdByTitle(res, "Мастерские, где чинят приёмники и утюги");
            s.Check("the closest heading wins over the first one", option.targetBranchId == wanted,
                    option.matchMode + " -> " + option.targetBranchId);
            s.Check("the multi-match is visible in the mode", option.matchMode == "contains:2", option.matchMode);
            return s;
        }

        static Suite ConditionBindings()
        {
            var s = new Suite("Conditional bindings");
            var res = VNMarkdownParser.Parse(SyntheticSource, "act1", "memory:test.md");
            var marker = FindKind(res, VNNodeKind.Conditional);
            s.Check("marker exists", marker != null, "none");
            if (marker == null) return s;

            var file = new VNConditionBindingFile { actId = "act1" };
            file.GetOrAdd(marker.id).expression = "flag(\"hand\") == \"torn\"";
            var apply = VNConditionBinder.ApplyBindings(res.Data, file, true);
            s.Check("expression applied", apply.Bound == 1, Num(apply.Bound));
            s.Check("node carries the authored expression", marker.conditionExpr == "flag(\"hand\") == \"torn\"", marker.conditionExpr);

            var fresh = VNMarkdownParser.Parse(SyntheticSource, "act1", "memory:test.md");
            var defaults = VNConditionBinder.ApplyBindings(fresh.Data, new VNConditionBindingFile(), true);
            s.Check("unbound marker defaults to true", defaults.DefaultedTrue == 1, Num(defaults.DefaultedTrue));
            var strict = VNMarkdownParser.Parse(SyntheticSource, "act1", "memory:test.md");
            var noDefaults = VNConditionBinder.ApplyBindings(strict.Data, new VNConditionBindingFile(), false);
            s.Check("strict mode leaves it unbound", noDefaults.DefaultedTrue == 0 && noDefaults.UnboundIds.Count == 1,
                    Num(noDefaults.DefaultedTrue) + "/" + Num(noDefaults.UnboundIds.Count));

            var drafted = VNConditionBinder.GenerateExpression("Если Вы уже рвали руку:", null);
            s.Check("plain wording becomes a flag term", drafted.StartsWith("flag(\"", StringComparison.Ordinal), drafted);

            var negatedDraft = VNConditionBinder.GenerateExpression("Если Вы не рвали руку:", null);
            s.Check("negation flips the term but keeps one state name",
                    negatedDraft == "!flag(\"vy-rvali-ruku\")", negatedDraft);

            var quotedMenu = FirstMenu(res);
            var quotedDraft = VNConditionBinder.GenerateExpression("Если Вы выбрали «Переверните»:",
                delegate(string phrase, VNNode ctx) { return VNConditionBinder.FindOptionId(res.Registry, phrase, ctx); });
            var expectedQuote = quotedMenu == null ? string.Empty : "chosen(\"" + quotedMenu.options[0].id + "\")";
            s.Check("quoted wording resolves to a real option id", quotedDraft == expectedQuote, quotedDraft + " vs " + expectedQuote);

            var unresolvedDraft = VNConditionBinder.GenerateExpression("Если Вы выбрали «Ничего подобного»:",
                delegate(string phrase, VNNode ctx) { return VNConditionBinder.FindOptionId(res.Registry, phrase, ctx); });
            s.Check("a phrase with no option falls back to a flag term", unresolvedDraft.StartsWith("flag(\"", StringComparison.Ordinal), unresolvedDraft);
            return s;
        }

        static VNNode FindKind(VNParseResult res, VNNodeKind kind)
        {
            for (var i = 0; i < res.AllNodes.Count; i++)
                if (res.AllNodes[i].kind == kind) return res.AllNodes[i];
            return null;
        }

        static Suite Overlay()
        {
            var s = new Suite("Staging overlay merge");
            var overlay = ScriptableObject.CreateInstance<VNStageOverlay>();
            try
            {
                overlay.UpsertRow(new VNStageCueRow
                {
                    match = VNMatchKind.Scene,
                    matchId = "act1.test-scene",
                    backdropKey = "bg_room",
                    holdSeconds = 1.5f,
                    audio = new List<VNAudioRow> { new VNAudioRow { bus = VNAudioBus.Music, cueId = "mus_room", loop = true } }
                });
                overlay.UpsertRow(new VNStageCueRow
                {
                    match = VNMatchKind.Branch,
                    matchId = "act1.test-scene.turned",
                    backdropKey = "bg_room_close",
                    portraits = new List<PortraitRef> { new PortraitRef("irena", "calm", PortraitSlot.Left) }
                });
                overlay.UpsertRow(new VNStageCueRow
                {
                    match = VNMatchKind.Node,
                    matchId = "act1.test-scene.turned.d1",
                    hideAllPortraits = true,
                    audio = new List<VNAudioRow> { new VNAudioRow { bus = VNAudioBus.Ambience, cueId = "amb_hum", loop = false } }
                });

                var node = new VNNode { id = "act1.test-scene.turned.d1", kind = VNNodeKind.Dialogue };
                var cues = overlay.ForNode(node);
                s.Check("node row wins the backdrop", cues.backdropKey == "bg_room_close", cues.backdropKey);
                s.Check("scene row supplies what the branch omits", Mathf.Approximately(cues.holdSeconds, 1.5f), Num(cues.holdSeconds));
                s.Check("branch portraits are inherited", cues.portraits.Length == 1, Num(cues.portraits.Length));
                s.Check("node row can hide portraits", cues.hideAllPortraits);
                s.Check("audio merges across rows", cues.audio.Length == 2, Num(cues.audio.Length));
                s.Check("loop flag survives the merge", cues.audio[0].loop && !cues.audio[1].loop,
                       cues.audio[0].loop + "/" + cues.audio[1].loop);
                s.Check("unknown node gets empty cues", overlay.ForNode(new VNNode { id = "act1.other.branch.d9" }).audio.Length == 0);
                s.Check("null node never throws", overlay.ForNode(null) != null);

                var map = ScriptableObject.CreateInstance<VNSpeakerMap>();
                try
                {
                    map.UpsertRow(new VNSpeakerRow { label = "IRENA", characterId = "irena", role = VNSpeakerRole.Character, defaultSlot = PortraitSlot.Left, defaultEmotion = "neutral" });
                    var portrait = map.PortraitFor("IRENA", null);
                    s.Check("speaker map builds a portrait", portrait != null && portrait.Value.AssetKey == "por_irena_neutral",
                            portrait == null ? "null" : portrait.Value.AssetKey);
                    s.Check("unknown label is ambient", map.RoleOf("Someone else") == VNSpeakerRole.Ambient);
                    s.Check("name key defaults to the slug", map.NameKeyFor("IRENA") == "name.irena", map.NameKeyFor("IRENA"));

                    // The named cast is keyed by the transliterated label: ГЛОРИЯ is "gloriya", not "gloria", and
                    // a missed alias silently leaves a main character without a portrait or a name plate.
                    var gloria = VNSpeakerMapGenerator.BuildRow("ГЛОРИЯ", 493);
                    s.Check("Cyrillic spelling reaches the character id", gloria.characterId == "gloria",
                            VNSlug.Of("ГЛОРИЯ") + " -> " + (string.IsNullOrEmpty(gloria.characterId) ? "(no id)" : gloria.characterId));
                    s.Check("and the staged slot with it", gloria.defaultSlot == PortraitSlot.Center, gloria.defaultSlot.ToString());
                    var semyon = VNSpeakerMapGenerator.BuildRow("СЕМЁН", 16);
                    s.Check("the yo spelling keeps its id", semyon.characterId == "semen",
                            VNSlug.Of("СЕМЁН") + " -> " + (string.IsNullOrEmpty(semyon.characterId) ? "(no id)" : semyon.characterId));
                    var ambient = VNSpeakerMapGenerator.BuildRow("ПРОХОЖИЙ", 2);
                    s.Check("an unknown label stays a placeholder", string.IsNullOrEmpty(ambient.characterId) &&
                            ambient.role == VNSpeakerRole.Ambient, ambient.role.ToString());
                }
                finally { UnityEngine.Object.DestroyImmediate(map); }
            }
            finally { UnityEngine.Object.DestroyImmediate(overlay); }
            return s;
        }

        static Suite Emotions()
        {
            var s = new Suite("Delivery brief to portrait");
            var map = ScriptableObject.CreateInstance<VNSpeakerMap>();
            try
            {
                map.UpsertRow(new VNSpeakerRow { label = "ИРЕНА", characterId = "irena", role = VNSpeakerRole.Character, defaultSlot = PortraitSlot.Left, defaultEmotion = "neutral" });
                map.UpsertRow(new VNSpeakerRow { label = "МИНЕРВА", characterId = "minerva", role = VNSpeakerRole.Character, defaultSlot = PortraitSlot.None, defaultEmotion = "neutral" });
                map.UpsertRow(new VNSpeakerRow { label = "ПРОХОЖИЙ", characterId = string.Empty, role = VNSpeakerRole.Ambient, defaultSlot = PortraitSlot.None });
                map.Reindex();

                // Only these three plates are drawn; the probe stands in for the art folder so the test does not
                // depend on which placeholders happen to be generated in this checkout.
                var drawn = new HashSet<string>(StringComparer.Ordinal) { "por_irena_neutral", "por_irena_soft", "por_irena_angry" };
                var resolver = new PortraitEmotionResolver(map, null) { AssetProbe = key => drawn.Contains(key) };

                s.Check("a whisper is a soft face", resolver.FromDelivery("шёпотом") == "soft", resolver.FromDelivery("шёпотом"));
                s.Check("through the teeth is an angry face", resolver.FromDelivery("сквозь зубы") == "angry", resolver.FromDelivery("сквозь зубы"));

                var soft = resolver.ResolvePortrait("ИРЕНА", "шёпотом");
                s.Check("the brief reaches the portrait key", soft.HasValue && soft.Value.AssetKey == "por_irena_soft",
                        soft.HasValue ? soft.Value.AssetKey : "null");
                s.Check("and keeps the staged slot", soft.HasValue && soft.Value.slot == PortraitSlot.Left,
                        soft.HasValue ? soft.Value.slot.ToString() : "null");

                var tired = resolver.ResolvePortrait("ИРЕНА", "устало");
                s.Check("an undrawn emotion falls back to the authored one", tired.HasValue && tired.Value.AssetKey == "por_irena_neutral",
                        tired.HasValue ? tired.Value.AssetKey : "null");

                resolver.RegisterToken("с тоской", "tired");
                s.Check("an authored token reaches the emotion", resolver.FromDelivery("с тоской") == "tired",
                        resolver.FromDelivery("с тоской"));
                var mappedButUndrawn = resolver.ResolvePortrait("ИРЕНА", "с тоской");
                s.Check("and an undrawn emotion still needs art before it is used",
                        mappedButUndrawn.HasValue && mappedButUndrawn.Value.AssetKey == "por_irena_neutral",
                        mappedButUndrawn.HasValue ? mappedButUndrawn.Value.AssetKey : "null");
                drawn.Add("por_irena_tired");
                var drawnNow = resolver.ResolvePortrait("ИРЕНА", "с тоской");
                s.Check("the day the artist delivers the plate the brief wins again",
                        drawnNow.HasValue && drawnNow.Value.AssetKey == "por_irena_tired",
                        drawnNow.HasValue ? drawnNow.Value.AssetKey : "null");

                var overlay = resolver.ResolvePortrait("ИРЕНА", "шёпотом", "angry");
                s.Check("the staged emotion outranks the brief", overlay.HasValue && overlay.Value.AssetKey == "por_irena_angry",
                        overlay.HasValue ? overlay.Value.AssetKey : "null");

                var unknown = resolver.ResolvePortrait("ИРЕНА", "как будто извиняется");
                s.Check("a brief with no token keeps the default face", unknown.HasValue && unknown.Value.AssetKey == "por_irena_neutral",
                        unknown.HasValue ? unknown.Value.AssetKey : "null");

                s.Check("a voice without an identity gets no portrait",
                        !resolver.ResolvePortrait("ПРОХОЖИЙ", "шёпотом").HasValue);
                s.Check("a character with no slot stays unstyled until staging says otherwise",
                        !resolver.ResolvePortrait("МИНЕРВА", "шёпотом").HasValue);
                s.Check("a forced slot styles an unslotted character",
                        resolver.ResolvePortrait("МИНЕРВА", null, null, PortraitSlot.Right).HasValue);

                var node = new VNNode { id = "act1.scene.branch.d1", kind = VNNodeKind.Dialogue, speaker = "ИРЕНА", delivery = "шёпотом" };
                s.Check("the node overload reads speaker and brief", resolver.ResolveForNode(node) == "soft", resolver.ResolveForNode(node));
                s.Check("a node without a brief resolves to its default",
                        resolver.ResolveForNode(new VNNode { speaker = "ИРЕНА", kind = VNNodeKind.Dialogue }) == "neutral");
                s.Check("null node is neutral, not an exception", resolver.ResolveForNode(null) == PortraitEmotionResolver.DefaultEmotion);
            }
            finally { UnityEngine.Object.DestroyImmediate(map); }
            return s;
        }

        static Suite MiniGames()
        {
            var s = new Suite("Mini-game host declares what the script uses");
            var host = new MiniGameStubHost();
            try
            {
                s.Check("an unknown id is not available", !host.Has("mg_act1_scene_intro_1"));
                host.RegisterStub("mg_act1_scene_intro_1");
                host.RegisterStub("mg_act1_scene_turned_2");
                s.Check("a declared stub becomes available", host.Has("mg_act1_scene_intro_1"));
                s.Check("declared ids are listed sorted",
                        host.StubIds.Count == 2 && host.StubIds[0] == "mg_act1_scene_intro_1" && host.StubIds[1] == "mg_act1_scene_turned_2",
                        string.Join(", ", host.StubIds.ToArray()));
                s.Check("empty id is never available", !host.Has(string.Empty) && !host.Has(null));

                host.Register("mg_act1_real_3", (id, done) => done(true));
                s.Check("a real game is available too", host.Has("mg_act1_real_3"));
                host.Unregister("mg_act1_real_3");
                s.Check("dropping a real game makes it unknown again", !host.Has("mg_act1_real_3"));

                host.UnregisterStub("mg_act1_scene_intro_1");
                s.Check("dropping a stub declaration makes it unknown again", !host.Has("mg_act1_scene_intro_1"));

                host.ClearStubs();
                s.Check("clearing leaves the real registrations alone", host.StubIds.Count == 0 && !host.Has("mg_act1_scene_turned_2"));

                var completed = false;
                var answer = true;
                host.Launch(string.Empty, ok => { completed = true; answer = ok; });
                s.Check("an empty id completes at once with false", completed && !answer, completed + "/" + answer);
            }
            finally { host.Dispose(); }
            return s;
        }

        static Suite SaveSlots()
        {
            var s = new Suite("Save slot rules");
            s.Check("slot_0 and slot_11 are manual", SaveService.IsManualSlot("slot_0") && SaveService.IsManualSlot("slot_11"));
            s.Check("slot_12 is out of range", !SaveService.IsManualSlot("slot_12"));
            s.Check("autosave is a system slot", SaveService.IsSystemSlot(SaveService.AutosaveSlot) && SaveService.IsSystemSlot("autosave_2"));
            s.Check("quicksave is a system slot", SaveService.IsSystemSlot(SaveService.QuicksaveSlot));
            s.Check("manual is not system", !SaveService.IsSystemSlot("slot_3"));
            var service = new SaveService();
            var path = service.SlotPath("../../evil");
            s.Check("slot ids cannot escape the folder", !path.Contains(".."), path);
            s.Check("manual slot count", SaveService.ManualSlotCount == 12, Num(SaveService.ManualSlotCount));
            s.Check("autosave generations", SaveService.AutosaveGenerations == 3, Num(SaveService.AutosaveGenerations));
            s.Check("history ids rotate", service.AutosaveHistorySlotId(1) == "autosave_1" && service.AutosaveHistorySlotId(99) == "autosave_3",
                    service.AutosaveHistorySlotId(99));
            return s;
        }

        /// <summary>
        /// The backlog reader's two tools: finding one line again in a five-thousand node act, and quoting what
        /// was found. Both are pure functions of the history - no canvas, no runtime - because what they protect
        /// is the meaning of a query, and that has to hold whether the screen is open or not.
        /// </summary>
        static Suite BacklogSearch()
        {
            var s = new Suite("Backlog search and copy");
            var history = new List<VNBacklogEntry>
            {
                new VNBacklogEntry { nodeId = "n1", speakerName = "Оператор", text = "Не подходи к шлюзу." },
                new VNBacklogEntry { nodeId = "n2", speakerName = "Глория", text = "Шлюз держится на честном слове." },
                new VNBacklogEntry { nodeId = "n3", speakerName = null, text = "Три удара в металл." },
                new VNBacklogEntry { nodeId = "n4", speakerName = "Оператор", text = null },
                null
            };
            var into = new List<VNBacklogEntry>();

            s.Check("an empty query keeps every spoken line", BacklogScreen.Filter(history, "", into) == 4, Num(into.Count));
            s.Check("a null entry is skipped, not matched", !into.Contains(null));
            s.Check("the word is found inside the text", BacklogScreen.Filter(history, "шлюз", into) == 2, Num(into.Count));
            s.Check("the match ignores case", into[0].nodeId == "n1" && into[1].nodeId == "n2",
                    into[0].nodeId + "," + into[1].nodeId);
            s.Check("the speaker name answers to a query", BacklogScreen.Filter(history, "оператор", into) == 2, Num(into.Count));
            s.Check("a word nobody says matches nothing", BacklogScreen.Filter(history, "агата", into) == 0, Num(into.Count));
            s.Check("the filter refills the list it was given",
                    BacklogScreen.Filter(history, "металл", into) == 1 && into[0].nodeId == "n3", Num(into.Count));
            s.Check("no history is no matches", BacklogScreen.Filter(null, "шлюз", into) == 0 && into.Count == 0);
            s.Check("a missing list is not written to", BacklogScreen.Filter(history, "шлюз", null) == 0);
            s.Check("reading order survives the filter",
                    BacklogScreen.Filter(history, "о", into) > 1 && into[0].nodeId == "n1", into[0].nodeId);

            s.Check("an empty query matches every line", BacklogScreen.MatchesQuery(history[0], string.Empty));
            s.Check("a missing line matches nothing", !BacklogScreen.MatchesQuery(null, "шлюз"));
            s.Check("a textless line answers only to its speaker",
                    BacklogScreen.MatchesQuery(history[3], "оператор") && !BacklogScreen.MatchesQuery(history[3], "шлюз"));

            var all = BacklogScreen.PlainText(history, 0, history.Count);
            s.Check("copy puts one entry on each line", CountOf(all, '\n') == 2, all.Replace("\n", " / "));
            s.Check("copy prefixes the speaker", all.StartsWith("Оператор: ", StringComparison.Ordinal), all);
            s.Check("a narration line is copied without a colon", all.Contains("\nТри удара в металл."), all);
            s.Check("a line nobody spoke is not copied", !all.Contains("Оператор: \n") && !all.EndsWith("Оператор"), all);
            s.Check("an empty history copies nothing", BacklogScreen.PlainText(null, 0, 10).Length == 0);
            s.Check("a zero count copies nothing", BacklogScreen.PlainText(history, 0, 0).Length == 0);
            s.Check("a window past the end is clamped",
                    BacklogScreen.PlainText(history, 2, 100) == "Три удара в металл.", BacklogScreen.PlainText(history, 2, 100));
            s.Check("a negative start is clamped to the first line",
                    BacklogScreen.PlainText(history, -3, 1) == BacklogScreen.PlainText(history, 0, 1),
                    BacklogScreen.PlainText(history, -3, 1));

            s.Check("no query reads as an empty story",
                    BacklogScreen.EmptyStateKey("") == "ui.backlog.empty", BacklogScreen.EmptyStateKey(""));
            s.Check("a failed search reads as a failed search",
                    BacklogScreen.EmptyStateKey("агата") == "ui.glossary.empty", BacklogScreen.EmptyStateKey("агата"));
            return s;
        }

        /// <summary>
        /// The voice score: one string per character, one mode per emotion. Three things have to agree - the
        /// table, the arithmetic that turns a line into cues, and the clips the synth script baked - so this
        /// suite checks the vocabulary (the emotion rows must be exactly the sixteen portrait emotions), the
        /// maths, the files on disk and one played line end to end. A row nobody baked is a silent character,
        /// and nothing in the game would ever report that louder than a missing texture.
        /// </summary>
        static Suite VoiceScore()
        {
            var s = new Suite("Voice score");

            var dictionary = new List<string>(PortraitEmotionResolver.KnownEmotions);
            var rows = new List<string>(VNVoiceScore.Emotions);
            var unmoded = 0;
            for (var i = 0; i < dictionary.Count; i++)
                if (!VNVoiceScore.KnowsEmotion(dictionary[i])) unmoded++;
            s.Check("every portrait emotion has a mode", unmoded == 0, unmoded + " without a mode");
            var invented = 0;
            for (var i = 0; i < rows.Count; i++)
                if (!PortraitEmotionResolver.IsKnownEmotion(rows[i])) invented++;
            s.Check("the score invents no emotion of its own", invented == 0, invented + " extra rows");
            s.Check("sixteen emotions, sixteen rows", rows.Count == dictionary.Count,
                    rows.Count.ToString(CultureInfo.InvariantCulture) + "/" +
                    dictionary.Count.ToString(CultureInfo.InvariantCulture));

            int badArticulation = 0, flat = 0, leaping = 0;
            foreach (var e in rows)
            {
                var em = VNVoiceScore.EmotionFor(e);
                var knownArticulation = false;
                for (var i = 0; i < VNVoiceScore.Articulations.Length; i++)
                    if (VNVoiceScore.Articulations[i] == em.Articulation) knownArticulation = true;
                if (!knownArticulation) badArticulation++;
                if (em.Degrees.Length < 2) flat++;
                for (var i = 0; i < em.Degrees.Length; i++)
                    if (em.Degrees[i] < 0 || em.Degrees[i] > 24) leaping++;
            }
            s.Check("every mode names one of the three articulations", badArticulation == 0, badArticulation + " wrong");
            s.Check("every mode walks at least two steps", flat == 0, flat + " monotone rows");
            s.Check("no mode leaps further than two octaves", leaping == 0, leaping + " steps out of reach");

            int badInstrument = 0, outsideString = 0;
            foreach (var v in VNVoiceScore.Voices)
            {
                var p = VNVoiceScore.ProfileFor(v);
                if (p == null) { badInstrument++; continue; }
                var exists = false;
                for (var i = 0; i < VNVoiceScore.Instruments.Length; i++)
                    if (VNVoiceScore.Instruments[i] == p.Instrument) exists = true;
                if (!exists) badInstrument++;
                if (p.RootMidi < p.MinMidi || p.RootMidi > p.MaxMidi) outsideString++;
            }
            s.Check("every character plays an instrument that exists", badInstrument == 0, badInstrument + " wrong");
            s.Check("every open string sits inside its own baked range", outsideString == 0, outsideString + " outside");

            var op = VNVoiceScore.ProfileFor("operator");
            s.Check("the operator owns the open E of the bass",
                    op != null && op.Instrument == "bass" && op.RootMidi == 40,
                    op == null ? "no row" : op.Instrument + " " + op.RootMidi);
            var gloria = VNVoiceScore.ProfileFor("gloria");
            s.Check("gloria owns the open E of the ukulele, two octaves up",
                    gloria != null && gloria.Instrument == "ukulele" && gloria.RootMidi == 64,
                    gloria == null ? "no row" : gloria.Instrument + " " + gloria.RootMidi);

            s.Check("anger plays the same string lower",
                    VNVoiceScore.NoteFor(op, VNVoiceScore.EmotionFor("angry"), 0) == 35,
                    VNVoiceScore.NoteFor(op, VNVoiceScore.EmotionFor("angry"), 0).ToString(CultureInfo.InvariantCulture));
            s.Check("tenderness plays it higher",
                    VNVoiceScore.NoteFor(op, VNVoiceScore.EmotionFor("soft"), 0) == 47,
                    VNVoiceScore.NoteFor(op, VNVoiceScore.EmotionFor("soft"), 0).ToString(CultureInfo.InvariantCulture));
            var blank = VNVoiceScore.EmotionFor("blank");
            s.Check("a blank delivery has no intonation to lose",
                    VNVoiceScore.NoteFor(op, blank, 0) == VNVoiceScore.NoteFor(op, blank, 3) &&
                    VNVoiceScore.NoteFor(op, blank, 3) == VNVoiceScore.NoteFor(op, blank, 11),
                    "the mode wanders");
            var worried = VNVoiceScore.EmotionFor("worried");
            s.Check("a mark takes the cadence of the mode, not the next step",
                    VNVoiceScore.CadenceNoteFor(op, worried) == 47 && VNVoiceScore.NoteFor(op, worried, 5) == 41,
                    VNVoiceScore.CadenceNoteFor(op, worried).ToString(CultureInfo.InvariantCulture) + " vs " +
                    VNVoiceScore.NoteFor(op, worried, 5).ToString(CultureInfo.InvariantCulture));
            var narrow = new VNVoiceProfile("bass", 40, 40, 40);
            s.Check("a window too narrow clamps instead of going silent",
                    VNVoiceScore.NoteFor(narrow, worried, 1) == 40 &&
                    VNVoiceScore.CadenceNoteFor(narrow, VNVoiceScore.EmotionFor("surprised")) == 40,
                    "the note left the instrument");

            // Every name of the twenty-eight cards now has a string, so the silence case has to be a name
            // nobody drew up a row for - a passer-by, not one of the characters of Act I.
            s.Check("an unscored character is not given a note",
                    VNVoiceScore.CueFor("случайный прохожий", "neutral", 0) == null,
                    VNVoiceScore.CueFor("случайный прохожий", "neutral", 0));
            s.Check("an emotion the score does not know plays neutral",
                    VNVoiceScore.CueFor("gloria", "crying-in-her-sleep", 2) == VNVoiceScore.CueFor("gloria", "neutral", 2),
                    VNVoiceScore.CueFor("gloria", "crying-in-her-sleep", 2));
            s.Check("a cue names instrument, note and articulation",
                    VNVoiceScore.Cue("ukulele", 64, "plain") == "vo_ukulele_64_plain",
                    VNVoiceScore.Cue("ukulele", 64, "plain"));

            // The Inspector and the voice report read the engine through this one helper, so the helper has to
            // agree with the score the game plays - including the clamp a hand-typed root needs.
            var rowsAgree = 0;
            var firstRowMismatch = string.Empty;
            foreach (var key in VNVoiceScore.Voices)
            {
                var p = VNVoiceScore.ProfileFor(key);
                if (p == null) continue;
                var shown = VNVoiceScore.FirstCueOf(p.Instrument, p.RootMidi, "neutral");
                if (shown == VNVoiceScore.CueFor(key, "neutral", 0)) continue;
                rowsAgree++;
                if (firstRowMismatch.Length == 0) firstRowMismatch = key + ": " + shown;
            }
            s.Check("the readout shows the note the score will play", rowsAgree == 0, firstRowMismatch);
            var clampedCue = VNVoiceScore.FirstCueOf("ukulele", 333, "neutral");
            s.Check("the readout clamps a root outside the bank like the score does",
                    clampedCue == VNVoiceScore.Cue("ukulele", VNVoiceScore.BakedHigh("ukulele"),
                                                   VNVoiceScore.Plain), clampedCue);
            s.Check("an instrument with no bank has no readout either",
                    VNVoiceScore.FirstCueOf("piano", 60, "neutral") == null,
                    VNVoiceScore.FirstCueOf("piano", 60, "neutral"));

            var reachable = VNVoiceScore.ReachableCues();
            var seenCues = new HashSet<string>(StringComparer.Ordinal);
            var duplicates = 0;
            for (var i = 0; i < reachable.Count; i++)
                if (!seenCues.Add(reachable[i])) duplicates++;
            s.Check("the reachable bank is listed once per note", duplicates == 0, duplicates + " duplicates");
            var folder = Path.Combine(Path.Combine(Application.dataPath, "Rezonance"),
                                      "Resources/Rezonance/audio/voice");
            var unbaked = 0;
            var firstUnbaked = string.Empty;
            for (var i = 0; i < reachable.Count; i++)
            {
                if (File.Exists(Path.Combine(folder, reachable[i] + ".wav"))) continue;
                unbaked++;
                if (firstUnbaked.Length == 0) firstUnbaked = reachable[i];
            }
            s.Check("every note the score can ask for is baked as a clip",
                    unbaked == 0 && reachable.Count > 20,
                    unbaked + " missing, first " + firstUnbaked + " of " +
                    reachable.Count.ToString(CultureInfo.InvariantCulture));

            // The pool of the Voice bus is a contract with the bank, not a detail: a note is plucked every
            // MinGapSeconds and a mellow clip rings for its whole length, so several strings sound at once.
            // Measuring the real files is the only way to catch a retune that lengthened the ring.
            var longestMs = 0.0;
            var longestCue = string.Empty;
            for (var i = 0; i < reachable.Count; i++)
            {
                var ms = WavDurationMs(Path.Combine(folder, reachable[i] + ".wav"));
                if (ms <= longestMs) continue;
                longestMs = ms;
                longestCue = reachable[i];
            }
            var ringing = (int)(longestMs / (VoiceBlipPlayer.MinGapSeconds * 1000.0)) + 1;
            s.Check("the voice bus has a slot for every string that can ring at once",
                    longestMs > 0.0 && AudioDirector.VoicePoolSize >= ringing,
                    ringing + " strings at once, pool " + AudioDirector.VoicePoolSize.ToString(CultureInfo.InvariantCulture) +
                    ", longest " + longestCue);

            var heard = new FakeAudio();
            var line = PlayLine(heard, "Оператор", "Я не буду тебя ждать, Ирена.", "angry");
            s.Check("a spoken line plucks a run of notes, not one beep",
                    line.PlayedCount >= 8 && line.PlayedCount <= 16,
                    line.PlayedCount.ToString(CultureInfo.InvariantCulture));
            var offMode = 0;
            for (var i = 0; i < heard.Played.Count; i++)
                if (!heard.Played[i].EndsWith("_sharp", StringComparison.Ordinal)) offMode++;
            s.Check("the whole line stays in the mode and the string it started on", offMode == 0,
                    offMode + " cues outside angry");
            s.Check("the line never leaves the operator's instrument",
                    heard.Played.Count > 0 && heard.Played[0].IndexOf("vo_bass_", StringComparison.Ordinal) >= 0,
                    heard.Played.Count == 0 ? "silence" : heard.Played[0]);

            var cadence = new FakeAudio();
            // Four visible characters, so the second and the fourth sound: the mark has to be the fourth.
            var stop = PlayLine(cadence, "Оператор", "Абв.", "worried");
            s.Check("the full stop of a line is the cadence of its mode",
                    stop.LastCue == VNVoiceScore.CadenceCueFor("operator", "worried") &&
                    cadence.Played.Count == 2,
                    stop.LastCue + " / " + cadence.Played.Count.ToString(CultureInfo.InvariantCulture) + " notes");

            var crowd = new FakeAudio();
            // Liora owns a harp string now, so the silent case is a speaker the cast table never listed.
            var silentLine = PlayLine(crowd, "Кто-то из посетителей", "Это вовсе не про меня, вовсе.", "neutral");
            s.Check("a character nobody scored stays silent", silentLine.PlayedCount == 0 && crowd.Played.Count == 0,
                    silentLine.PlayedCount.ToString(CultureInfo.InvariantCulture));

            var everyVoice = 0;
            var scoredVoices = 0;
            foreach (var key in VNVoiceScore.Voices)
            {
                scoredVoices++;
                if (VNVoiceScore.CueFor(key, "neutral", 0) == null) everyVoice++;
            }
            s.Check("nobody in the cast is left without a note",
                    everyVoice == 0 && scoredVoices >= 31,
                    everyVoice.ToString(CultureInfo.InvariantCulture) + " voiceless of " +
                    scoredVoices.ToString(CultureInfo.InvariantCulture));

            // The palette is a rule, not an impression: eight families, each with at least one character
            // holding its code window, so that VNVoiceScore.BakedLow/BakedHigh - which are read out of this
            // table and nothing else - never answer zero for a family the cast table names.
            var familyWithRow = 0;
            var familyWithoutRow = string.Empty;
            for (var i = 0; i < VNVoiceScore.Instruments.Length; i++)
            {
                var key = VNVoiceScore.Instruments[i];
                int lo, hi;
                VNVoiceScore.InstrumentRange(key, out lo, out hi);
                if (hi >= lo) { familyWithRow++; continue; }
                if (familyWithoutRow.Length == 0) familyWithoutRow = key;
            }
            s.Check("every family of the palette has at least one string in the code table",
                    familyWithRow == VNVoiceScore.Instruments.Length && familyWithRow >= 8,
                    familyWithRow + " of " + VNVoiceScore.Instruments.Length + ", first empty " + familyWithoutRow);

            // Two characters hear as the same voice when the first pluck of their line resolves to one and the
            // same clip: same family, and - after the clamp of the baked window, which is what makes
            // ukulele/200 and ukulele/95 one string - the same note. The raw numbers in the cells are not the
            // answer, so this compares the cues the engine would actually ask for, cast table included.
            var ownNote = new Dictionary<string, string>(StringComparer.Ordinal);
            var collisions = 0;
            var firstCollision = string.Empty;
            foreach (var key in VNVoiceScore.Voices)
            {
                var p = VNVoiceScore.ProfileFor(key);
                if (p == null) continue;
                var cue = VNVoiceScore.FirstCueOf(p.Instrument, p.RootMidi, "neutral");
                if (cue == null) continue;
                string other;
                if (!ownNote.TryGetValue(cue, out other)) { ownNote[cue] = key; continue; }
                collisions++;
                if (firstCollision.Length == 0) firstCollision = other + " = " + key + " (" + cue + ")";
            }
            s.Check("every voice in the score owns its own first note",
                    collisions == 0 && ownNote.Count >= 31,
                    collisions + " collisions, " + ownNote.Count + " distinct, first " + firstCollision);

            // The same promise read from the other side: the cast table on disk, with the hand-edited rows the
            // Editor typed (Глория on ukulele/200, Ирена on bass/55), gives every character it lists a note no
            // other character of the cast owns.
            var diskHeard = new Dictionary<string, string>(StringComparer.Ordinal);
            var diskCollisions = 0;
            var diskFirst = string.Empty;
            // "On disk" means the asset, not whatever the boot happened to pin: in an edit-mode run there is no
            // live instance at all, and a check that quietly reads zero rows would pass for the wrong reason.
            var roster = VNCharacterRoster.Current != null
                            ? VNCharacterRoster.Current
                            : AssetDatabase.LoadAssetAtPath<VNCharacterRoster>(
                                "Assets/Rezonance/Data/VNCharacterRoster.asset");
            if (roster != null)
            {
                // The row's own cells, not VNCharacterRoster.TryVoice: that helper resolves through the static
                // Current, which an edit-mode run has none of, and the check would then read zero rows and call
                // it agreement.
                foreach (var c in roster.VoiceRows())
                {
                    var cue = VNVoiceScore.FirstCueOf(c.InstrumentKey(), c.rootMidi, "neutral");
                    if (cue == null) continue;
                    string other;
                    if (!diskHeard.TryGetValue(cue, out other)) { diskHeard[cue] = c.id; continue; }
                    diskCollisions++;
                    if (diskFirst.Length == 0) diskFirst = other + " = " + c.id + " (" + cue + ")";
                }
            }
            s.Check("the roster on disk gives every character their own string",
                    diskCollisions == 0 && diskHeard.Count >= 14,
                    diskCollisions + " collisions across " + diskHeard.Count + " rows, first " + diskFirst);

            var narration = new FakeAudio();
            var spoken = PlayLine(narration, null, "Дверь не выдержала первой.", "neutral");
            s.Check("narration has no voice to give it", spoken.PlayedCount == 0,
                    spoken.PlayedCount.ToString(CultureInfo.InvariantCulture));

            var switched = new FakeAudio();
            var off = PlayLine(switched, "Оператор", "Я не буду тебя ждать.", "angry");
            var before = off.PlayedCount;
            off.Enabled = false;
            off.Begin("Оператор", VNSpeakerRole.Character, "Я не буду тебя ждать.", "angry");
            for (var i = 1; i <= 20; i++) off.OnCharacter(i);
            s.Check("the switch stops the score without rewiring the engine",
                    before > 0 && off.PlayedCount == before,
                    off.PlayedCount.ToString(CultureInfo.InvariantCulture) + " of " +
                    before.ToString(CultureInfo.InvariantCulture));

            var frozen = new VoiceBlipPlayer(new FakeAudio(), null, null) { NoteProbe = cue => true };
            frozen.Clock = () => 0f;
            frozen.Begin("Оператор", VNSpeakerRole.Character, "А Б В Г Д.", "neutral");
            for (var i = 1; i <= 12; i++) frozen.OnCharacter(i);
            s.Check("a clock that never moves is not allowed to strobe", frozen.PlayedCount == 1,
                    frozen.PlayedCount.ToString(CultureInfo.InvariantCulture));

            var spaces = new VoiceBlipPlayer(new FakeAudio(), null, null) { NoteProbe = cue => true };
            spaces.Clock = () => 1f;
            spaces.Begin("Оператор", VNSpeakerRole.Character, "     ", "neutral");
            for (var i = 1; i <= 5; i++) spaces.OnCharacter(i);
            s.Check("whitespace never sounds", spaces.PlayedCount == 0,
                    spaces.PlayedCount.ToString(CultureInfo.InvariantCulture));
            return s;
        }

        /// <summary>One played line, on a clock that always moves and a bank that always exists.</summary>
        static VoiceBlipPlayer PlayLine(FakeAudio into, string label, string text, string emotion)
        {
            var player = new VoiceBlipPlayer(into, null, null);
            player.NoteProbe = cue => true;
            var clock = 0f;
            player.Clock = () => (clock += 0.2f);
            player.Begin(label, label == null ? VNSpeakerRole.Unknown : VNSpeakerRole.Character, text, emotion);
            for (var i = 1; i <= text.Length; i++) player.OnCharacter(i);
            player.End();
            return player;
        }

        /// <summary>
        /// Length in milliseconds of a WAV, read from its own header. The bank is the only place the ring
        /// time of a note is written down, so the pooling check measures the files instead of trusting a
        /// comment in the synth.
        /// </summary>
        static double WavDurationMs(string file)
        {
            try
            {
                var b = File.ReadAllBytes(file);
                if (b.Length < 46) return 0.0;
                var sampleRate = b[24] | (b[25] << 8) | (b[26] << 16) | (b[27] << 24);
                var bits = b[34] | (b[35] << 8);
                long dataBytes = 0;
                var at = 12;
                while (at + 8 <= b.Length)
                {
                    var size = b[at + 4] | (b[at + 5] << 8) | (b[at + 6] << 16) | (b[at + 7] << 24);
                    if (b[at] == (byte)'d' && b[at + 1] == (byte)'a' && b[at + 2] == (byte)'t' && b[at + 3] == (byte)'a')
                    {
                        dataBytes = size;
                        break;
                    }
                    if (size < 0) break;
                    at += 8 + size + (size & 1);
                }
                if (dataBytes <= 0 || sampleRate <= 0 || bits <= 0) return 0.0;
                var frames = dataBytes * 8 / bits;
                return frames * 1000.0 / sampleRate;
            }
            catch (Exception)
            {
                return 0.0;
            }
        }

        /// <summary>How many times a character appears in a string.</summary>
        static int CountOf(string text, char value)
        {
            var n = 0;
            if (text == null) return n;
            for (var i = 0; i < text.Length; i++) if (text[i] == value) n++;
            return n;
        }

        /// <summary>
        /// The cast table. One row per person holding two different jobs - the face in the name plate and the
        /// figure standing in the room - plus the string they speak with. Every check has a "no table" side too,
        /// because the asset is optional by design: a reader that cannot find a cell falls back to the naming
        /// rule, so filling the Inspector in can only ever add something.
        /// </summary>
        static Suite Roster()
        {
            var s = new Suite("Character roster");
            var previous = VNCharacterRoster.Current;
            var roster = ScriptableObject.CreateInstance<VNCharacterRoster>();
            var texture = new Texture2D(4, 4);
            var face = Sprite.Create(texture, new Rect(0f, 0f, 4f, 4f), Vector2.zero);
            GameObject canvasGo = null;
            GameObject borrowedCanvas = null;

            try
            {
                // ------------------------------------------------------------------ the table on its own
                VNCharacterRoster.Current = null;
                var bare = VNCharacterRoster.ChatKeysFor("ИРЕНА", "angry");
                s.Check("without the table the plate uses the naming rule",
                        bare.Count == 2 && bare[0] == "por_irena_angry" && bare[1] == "por_irena_neutral",
                        string.Join(", ", bare));
                s.Check("a line nobody speaks has no face to ask for",
                        VNCharacterRoster.ChatKeysFor(string.Empty, "angry").Count == 0, "keys offered");
                s.Check("without the table the stage keeps the overlay's own key",
                        VNCharacterRoster.SceneOverrideFor("ИРЕНА", "angry") == null,
                        VNCharacterRoster.SceneOverrideFor("ИРЕНА", "angry"));

                var irena = new VNCharacterRoster.VNCharacter
                { id = "irena", voiceInstrument = VNInstrument.Nylon, rootMidi = 64 };
                irena.labels.Add("ИРЕНА");
                irena.art.Add(new VNCharacterRoster.VNEmotionArt { emotion = "angry", chatKey = "por_irena_gnev" });
                irena.art.Add(new VNCharacterRoster.VNEmotionArt { emotion = "sad", sceneKey = "por_irena_pechat_standing" });
                roster.Upsert(irena);
                roster.Upsert(new VNCharacterRoster.VNCharacter { id = "remen", voiceInstrument = VNInstrument.Bass });
                var mistyped = new VNCharacterRoster.VNCharacter { id = "operator", rootMidi = 60 };
                mistyped.SetInstrument("piano");
                roster.Upsert(mistyped);
                roster.Upsert(new VNCharacterRoster.VNCharacter { id = "nika" });
                var stranger = new VNCharacterRoster.VNCharacter
                { id = "anonka", voiceInstrument = VNInstrument.Ukulele, rootMidi = 60 };
                stranger.labels.Add("НЕЗНАКОМКА");
                roster.Upsert(stranger);
                VNCharacterRoster.Current = roster;

                s.Check("a row answers to its label, to its slug and to its id",
                        roster.FindByLabel("ИРЕНА") == roster.Find("irena") &&
                        roster.FindByLabel("NEZNAKOMKA") == roster.Find("anonka") &&
                        roster.FindByLabel("neznakomka") == roster.Find("anonka") &&
                        roster.Find("nika") != null, "lookups disagree");
                s.Check("a name the cast does not list is nobody", roster.FindByLabel("Лиора") == null, "a row answered");

                var authored = VNCharacterRoster.ChatKeysFor("ИРЕНА", "angry");
                s.Check("the authored chat face is the first try",
                        authored.Count >= 2 && authored[0] == "por_irena_gnev", string.Join(", ", authored));
                s.Check("the naming rule stays behind it as the second try",
                        authored.Count >= 2 && authored[1] == "por_irena_angry", string.Join(", ", authored));
                var borrowed = VNCharacterRoster.ChatKeysFor("irena", "tense");
                s.Check("an emotion nobody drew borrows the neutral face",
                        borrowed[0] == "por_irena_tense" && borrowed[borrowed.Count - 1] == "por_irena_neutral",
                        string.Join(", ", borrowed));
                s.Check("the chat list never repeats a key",
                        CountOf(string.Join(",", authored), ',') == authored.Count - 1, string.Join(", ", authored));

                s.Check("an empty scene cell defers to the staging overlay",
                        VNCharacterRoster.SceneOverrideFor("irena", "angry") == null,
                        VNCharacterRoster.SceneOverrideFor("irena", "angry"));
                s.Check("an authored scene cell wins over the staging key",
                        VNCharacterRoster.SceneOverrideFor("ИРЕНА", "sad") == "por_irena_pechat_standing",
                        VNCharacterRoster.SceneOverrideFor("ИРЕНА", "sad"));
                s.Check("a row without art rows asks for nothing",
                        VNCharacterRoster.SceneOverrideFor("nika", "sad") == null, "a key answered");

                // ------------------------------------------------------------------ the table and the voice
                var voiceOfIrena = VNVoiceScore.ProfileFor("irena");
                s.Check("the table says who speaks with what string",
                        voiceOfIrena != null && voiceOfIrena.Instrument == "nylon" && voiceOfIrena.RootMidi == 64,
                        voiceOfIrena == null ? "no profile" : voiceOfIrena.Instrument + " " + voiceOfIrena.RootMidi);
                string halfInstrument;
                s.Check("a half-authored voice row is not a voice",
                        !VNCharacterRoster.TryVoice("remen", out halfInstrument, out _) &&
                        VNVoiceScore.ProfileFor("remen") == null, halfInstrument);
                var firstTry = VNVoiceScore.ProfileFor("operator");
                var secondTry = VNVoiceScore.ProfileFor("operator");
                s.Check("an instrument that was never baked leaves the code table in charge",
                        firstTry != null && firstTry.Instrument == "bass" && secondTry != null &&
                        secondTry.Instrument == "bass",
                        (firstTry == null ? "none" : firstTry.Instrument) + " then " +
                        (secondTry == null ? "none" : secondTry.Instrument));
                var strangerCue = VNVoiceScore.CueFor("НЕЗНАКОМКА", "neutral", 0);
                s.Check("a row the code table never lists still gets a string",
                        strangerCue != null && strangerCue.StartsWith("vo_ukulele_", StringComparison.Ordinal),
                        strangerCue);

                // ------------------------------------------------------------------ the wiring the player hears
                // The cast table reaches the game through the boot scene: VNContent tries the scene reference, then a
                // Resources copy, then falls back to the naming rules. A table nobody references is a table the
                // player never hears, and every Inspector edit on it stays invisible - which is how "I changed the
                // voice and heard nothing" would come back even with the clamp and the cache in perfect order.
                var importSettings = VNImportSettings.LoadOrCreate();
                var rosterGuid = AssetDatabase.AssetPathToGUID(importSettings.CharacterRosterPath);
                var wiredBy = string.Empty;
                var buildScenes = EditorBuildSettings.scenes;
                for (var i = 0; i < buildScenes.Length; i++)
                {
                    if (!buildScenes[i].enabled) continue;
                    var sceneText = string.Empty;
                    try
                    {
                        sceneText = File.ReadAllText(VNImportSettings.ToAbsolute(buildScenes[i].path));
                    }
                    catch (Exception) { continue; }
                    if (rosterGuid.Length < 32) continue;
                    if (sceneText.IndexOf("characterRoster: {fileID: 11400000, guid: " + rosterGuid,
                                          StringComparison.Ordinal) < 0) continue;
                    wiredBy = buildScenes[i].path;
                    break;
                }
                s.Check("an enabled scene hands the cast table to the game", wiredBy.Length > 0,
                        wiredBy.Length > 0
                            ? importSettings.CharacterRosterPath + " <- " + wiredBy
                            : importSettings.CharacterRosterPath + " is referenced by none of " +
                              buildScenes.Length.ToString(CultureInfo.InvariantCulture) + " build scenes");

                // ---------------------------------------------------------------- an edit made in the Inspector
                // The bug these three hold shut: the cast table is one asset instance, so changing a row does not
                // change any reference the score could compare. A profile remembered by the voice key alone kept
                // playing the old instrument after the author had already moved the popup, and the edit stayed
                // inaudible until a restart. The remembered answer now carries the row text it came from.
                var beforeEdit = VNVoiceScore.CueFor("irena", "neutral", 0);
                irena.voiceInstrument = VNInstrument.Ukulele;
                irena.rootMidi = 71;
                var afterEdit = VNVoiceScore.CueFor("irena", "neutral", 0);
                s.Check("a row edited in place is heard without a restart",
                        beforeEdit != null && beforeEdit.StartsWith("vo_nylon_", StringComparison.Ordinal) &&
                        afterEdit != null && afterEdit.StartsWith("vo_ukulele_71_", StringComparison.Ordinal),
                        beforeEdit + " then " + afterEdit);
                irena.voiceInstrument = VNInstrument.Nylon;
                irena.rootMidi = 64;
                s.Check("putting the row back puts the voice back too",
                        VNVoiceScore.CueFor("irena", "neutral", 0) == beforeEdit,
                        VNVoiceScore.CueFor("irena", "neutral", 0));
                var mistypedRow = roster.Find("operator");
                s.Check("an instrument name the bank does not have is kept, not guessed",
                        mistypedRow != null && mistypedRow.InstrumentKey() == "piano" &&
                        VNVoiceScore.ProfileFor("operator").Instrument == "bass",
                        mistypedRow == null ? "no row" : mistypedRow.InstrumentText());

                // ------------------------------------------------------------------ the popup and the bake list
                var bakeList = new List<string>(VNVoiceScore.Instruments);
                var popupKeys = new List<string>(VNInstruments.Keys());
                var unsynced = 0;
                for (var i = 0; i < bakeList.Count; i++)
                    if (!popupKeys.Contains(bakeList[i])) unsynced++;
                for (var i = 0; i < popupKeys.Count; i++)
                    if (!bakeList.Contains(popupKeys[i])) unsynced++;
                s.Check("the popup lists exactly the instruments the bank is baked for", unsynced == 0,
                        popupKeys.Count + " choices, " + bakeList.Count + " baked");
                var legacyRow = new VNCharacterRoster.VNCharacter { rootMidi = 64 };
                legacyRow.SetInstrument("ukulele");
                legacyRow.SetInstrument("bass");
                var unknownRow = new VNCharacterRoster.VNCharacter { rootMidi = 60 };
                unknownRow.SetInstrument("piano");
                s.Check("a written instrument lands on the popup or is left where it was",
                        legacyRow.voiceInstrument == VNInstrument.Bass &&
                        unknownRow.voiceInstrument == VNInstrument.Unset && unknownRow.InstrumentKey() == "piano",
                        legacyRow.InstrumentText() + ", " + unknownRow.InstrumentText());
                var beforeMove = unknownRow.MaterialiseLegacyInstrument();
                s.Check("a name the bank has no clips for stays in the free-text cell",
                        !beforeMove && unknownRow.InstrumentKey() == "piano", unknownRow.InstrumentText());
                // A row of an asset written while the instrument was a typed cell: the free-text field is the
                // only thing on disk, so it has to be read as a voice and be movable onto the popup by hand.
                var legacyOnly = new VNCharacterRoster.VNCharacter { rootMidi = 52 };
                typeof(VNCharacterRoster.VNCharacter)
                    .GetField("instrument", System.Reflection.BindingFlags.Instance |
                                            System.Reflection.BindingFlags.NonPublic)
                    .SetValue(legacyOnly, "nylon");
                s.Check("an asset written before the popup is still read and can be moved onto it",
                        legacyOnly.InstrumentKey() == "nylon" && legacyOnly.MaterialiseLegacyInstrument() &&
                        legacyOnly.voiceInstrument == VNInstrument.Nylon, legacyOnly.InstrumentText());
                var voiceless = PlayLine(new FakeAudio(), "НЕЗНАКОМКА", "Я здесь впервые.", "neutral");
                s.Check("the player plucks the note of a table-only character", voiceless.PlayedCount > 0,
                        voiceless.PlayedCount.ToString(CultureInfo.InvariantCulture));

                var unlisted = 0;
                foreach (var key in VNVoiceScore.ScoredVoices)
                    if (!VNVoiceScore.HasVoice(key)) unlisted++;
                s.Check("no name the score already knew is lost by the table", unlisted == 0, unlisted + " lost");
                var inList = false;
                foreach (var key in VNVoiceScore.Voices)
                    if (key == "anonka") inList = true;
                s.Check("the voice list reports the rows as well as the code table", inList, "anonka missing");

                // ------------------------------------------------------------------ the plate and its face
                canvasGo = new GameObject("selftest_roster", typeof(RectTransform), typeof(Canvas));
                var canvas = canvasGo.GetComponent<RectTransform>();
                canvas.sizeDelta = new Vector2(1920f, 1080f);
                // Mounting the HUD asks UIBuilder for its canvas; whatever the editor already had is left alone,
                // and only a canvas this suite brought into the world is taken back out of it.
                var canvasBefore = GameObject.Find(UIBuilder.CanvasName);
                var screen = DialogueScreen.Mount(canvas);
                if (canvasBefore == null) borrowedCanvas = GameObject.Find(UIBuilder.CanvasName);

                s.Check("the plate reserves a corner for the face",
                        DialogueScreen.SpeakerNameLeftInset >= DialogueScreen.SpeakerChipInset + DialogueScreen.SpeakerChipSize &&
                        DialogueScreen.PlateWidth > DialogueScreen.SpeakerNameLeftInset + 120f,
                        Num(DialogueScreen.SpeakerNameLeftInset) + " inset, " + Num(DialogueScreen.PlateWidth) + " plate");
                var chip = DeepFind(screen.gameObject, "SpeakerFace");
                var chipImage = chip == null ? null : chip.GetComponent<Image>();
                var plate = DeepFind(screen.gameObject, "SpeakerPlate");
                s.Check("the face lives inside the name plate, so hiding the UI hides it too",
                        chipImage != null && plate != null && chip.IsChildOf(plate),
                        chip == null ? "no chip" : "under " + chip.parent.name);

                string askedLabel = null, askedEmotion = null;
                screen.SpeakerFaceProvider = (label, emotion) =>
                {
                    askedLabel = label;
                    askedEmotion = emotion;
                    return label == "ИРЕНА" ? face : null;
                };

                var spoken = new VNNode { id = "act1.s.b.d1", kind = VNNodeKind.Dialogue, speaker = "ИРЕНА", role = VNSpeakerRole.Character, text = "Стой." };
                screen.Render(new VNRenderContext { node = spoken, text = spoken.text, role = spoken.role, speakerEmotion = "angry", mode = VNRunMode.Manual });
                s.Check("a face is asked for with the label and the emotion of the line",
                        askedLabel == "ИРЕНА" && askedEmotion == "angry", "[" + askedLabel + "] [" + askedEmotion + "]");
                s.Check("the face the presentation answers with is what the corner shows",
                        chipImage.sprite == face && chip.gameObject.activeSelf, "corner empty");

                // Both live in the same plate, so their world rects are directly comparable: the name is what a
                // player reads, and a face that eats into it is a bug that no constant in the file would catch.
                var nameRt = DeepFind(plate.gameObject, "SpeakerName") as RectTransform;
                if (plate != null) LayoutRebuilder.ForceRebuildLayoutImmediate(plate as RectTransform);
                s.Check("the name never crosses the face",
                        nameRt != null && !RectsOverlap(nameRt, chip as RectTransform), "they share pixels");

                var other = new VNNode { id = "act1.s.b.d2", kind = VNNodeKind.Dialogue, speaker = "Оператор", role = VNSpeakerRole.Character, text = "Принято." };
                screen.Render(new VNRenderContext { node = other, text = other.text, role = other.role, speakerEmotion = "cold", mode = VNRunMode.Manual });
                s.Check("a speaker with no face drawn gets an empty corner, not a box",
                        !chip.gameObject.activeSelf && chipImage.sprite == null, "a sprite stayed");

                var narration = new VNNode { id = "act1.s.b.d3", kind = VNNodeKind.Narration, speaker = null, role = VNSpeakerRole.Unknown, text = "Дверь не выдержала первой." };
                screen.Render(new VNRenderContext { node = narration, text = narration.text, role = narration.role, mode = VNRunMode.Manual });
                s.Check("narration shows no face", !chip.gameObject.activeSelf, "the corner stayed lit");

                var providerThrew = new VNNode { id = "act1.s.b.d4", kind = VNNodeKind.Dialogue, speaker = "ИРЕНА", role = VNSpeakerRole.Character, text = "Стой." };
                screen.SpeakerFaceProvider = (label, emotion) => { throw new InvalidOperationException("no library"); };
                screen.Render(new VNRenderContext { node = providerThrew, text = providerThrew.text, role = providerThrew.role, speakerEmotion = "angry", mode = VNRunMode.Manual });
                s.Check("a provider that throws is not allowed to break the frame",
                        !chip.gameObject.activeSelf, "the render did not survive");
            }
            catch (Exception e)
            {
                s.Check("the roster suite runs to the end", false, e.GetType().Name + ": " + e.Message);
            }
            finally
            {
                VNCharacterRoster.Current = previous;
                if (canvasGo != null) UnityEngine.Object.DestroyImmediate(canvasGo);
                if (borrowedCanvas != null) UnityEngine.Object.DestroyImmediate(borrowedCanvas);
                if (face != null) UnityEngine.Object.DestroyImmediate(face);
                UnityEngine.Object.DestroyImmediate(texture);
                UnityEngine.Object.DestroyImmediate(roster);
            }
            return s;
        }

        /// <summary>First descendant of a subtree with this exact object name, searched including inactive ones.</summary>
        static Transform DeepFind(GameObject root, string name)
        {
            if (root == null || string.IsNullOrEmpty(name)) return null;
            var all = root.GetComponentsInChildren<Transform>(true);
            for (var i = 0; i < all.Length; i++)
                if (all[i] != null && all[i].name == name) return all[i];
            return null;
        }

        /// <summary>
        /// The project has to carry its own inputs. It used to read the act straight off the author's desk folder,
        /// which quietly made that folder part of the build: move the project and the importer has nothing to read.
        /// Now the source lives in Source/, the staging document in Docs/ and the offline contour in Tools/, so this
        /// suite watches the two ways that can rot - a path that walks out of the project, and a contour script that
        /// names the project by absolute path and stops working the moment it moves.
        /// </summary>
        static Suite Independence()
        {
            var s = new Suite("Project independence");
            VNImportSettings settings;
            try { settings = VNImportSettings.LoadOrCreate(); }
            catch (Exception e) { s.Check("settings readable", false, e.Message); return s; }

            var hits = VNSourceSync.CodeFindings();
            s.Check("no source file names a user folder", hits.Count == 0,
                    hits.Count == 0 ? "clean" : hits.Count + " hit(s): " + string.Join(" || ", hits.ToArray()));

            var root = VNImportSettings.ProjectRoot;
            s.Check("the project root is the folder that holds Assets",
                    root.Length > 0 && VNImportSettings.ToAbsolute("Assets").Replace('\\', '/').StartsWith(root, StringComparison.Ordinal),
                    root);
            var probe = VNImportSettings.ToAbsolute("Source/act.md").Replace('\\', '/');
            s.Check("a path outside Assets resolves inside the project", probe == root + "/Source/act.md", probe);
            s.Check("a rooted or empty path is never inside the project",
                    !VNImportSettings.IsInsideProject("Z:/Anywhere/act.md") && !VNImportSettings.IsInsideProject(string.Empty),
                    "Z:/ and empty both answered inside");
            s.Check("an in-project path round trips",
                    VNImportSettings.ToProjectRelative(root + "/Source/act.md") == "Source/act.md",
                    VNImportSettings.ToProjectRelative(root + "/Source/act.md"));

            s.Check("the importer reads the copy the project carries",
                    !string.IsNullOrEmpty(settings.sourcePath) && !Path.IsPathRooted(settings.sourcePath) &&
                    VNImportSettings.IsInsideProject(settings.sourcePath), settings.sourcePath);

            var inputs = new[]
            {
                new KeyValuePair<string, string>(VNImportSettings.DefaultSourcePath, "act source"),
                new KeyValuePair<string, string>("Docs/Resonance_ACT_1_UNITY_V1.json", "staging document"),
                new KeyValuePair<string, string>("Docs/_smoke_emotion_expect.tsv", "smoke expectations"),
                new KeyValuePair<string, string>("Tools/paths.cjs", "contour root"),
            };
            for (var i = 0; i < inputs.Length; i++)
                s.Check("the project carries its " + inputs[i].Value,
                        File.Exists(VNImportSettings.ToAbsolute(inputs[i].Key)), inputs[i].Key);

            s.Check("the contour addresses the project from its own folder", !ContourHardcodesProject(),
                    ContourHardcodesProject() ? "a Tools/*.cjs still names the project by absolute path" : "no absolute project path in Tools/");

            // The sample pack is the bake's input. It used to live on the author's desk only, which meant a fresh
            // clone could bake the synthesised bank but never the recorded one - and 27 MB of mp3 outside Assets/
            // is cheap enough to carry. The engine still never reads this folder; only the voice lab does.
            var pack = settings.SamplePackAbsolute();
            s.Check("the voice lab finds a pack inside the project",
                    pack.Length > 0 && VNImportSettings.IsInsideProject(pack) && Directory.Exists(pack),
                    pack.Length == 0 ? "no pack folder resolved" : pack);
            var missingFamilies = MissingPackFamilies(pack);
            s.Check("the pack holds every family the score names", missingFamilies == 0,
                    missingFamilies + " family folder(s) missing in " + pack);
            var packFiles = pack.Length > 0 && Directory.Exists(pack)
                ? Directory.GetFiles(pack, "*.mp3", SearchOption.AllDirectories).Length : 0;
            s.Check("the pack is a pack, not a placeholder folder", packFiles >= 900,
                    packFiles + " mp3 under " + VNImportSettings.DefaultSamplePackPath);

            // Reading only: the desk copy is compared by hash and never written to, so a test run cannot damage the text.
            var deskSha = VNSourceSync.Sha256OrNull(VNSourceSync.DeskSourcePath(settings));
            var localSha = VNSourceSync.Sha256OrNull(VNImportSettings.ToAbsolute(settings.sourcePath));
            s.Check("the desk copy and the project copy are in step", deskSha.Length == 0 || deskSha == localSha,
                    deskSha.Length == 0
                        ? "no authoring folder on this machine - nothing to compare"
                        : "desk " + Sha(deskSha) + " vs project " + Sha(localSha));

            var built = VNSourceSync.ImportedSha(settings);
            s.Check("the built act was imported from the copy in the project",
                    built.Length == 0 || built == localSha,
                    "act1.json built from " + (built.Length == 0 ? "nothing yet" : Sha(built)) +
                    ", Source/ holds " + (localSha.Length == 0 ? "no file" : Sha(localSha)) +
                    (built.Length > 0 && built != localSha ? " - run Rezonance/Import Act I Markdown" : string.Empty));
            return s;
        }

        /// <summary>True when a contour script still names this project by absolute path instead of its own folder.</summary>
        static bool ContourHardcodesProject()
        {
            var tools = VNImportSettings.ToAbsolute("Tools");
            if (!Directory.Exists(tools)) return false;
            var files = Directory.GetFiles(tools, "*.cjs", SearchOption.AllDirectories);
            for (var i = 0; i < files.Length; i++)
            {
                string text;
                try { text = File.ReadAllText(files[i]); }
                catch { continue; }
                if (text.IndexOf("E:/Study", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    text.IndexOf("E:\\Study", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }
            return false;
        }

        /// <summary>
        /// How many families of the score have no folder in the pack. Matched the way the bake matches them -
        /// lower case, dash and space the same - because the pack spells "double bass" on disk and "double-bass"
        /// in the names of the takes inside it.
        /// </summary>
        static int MissingPackFamilies(string packRoot)
        {
            if (string.IsNullOrEmpty(packRoot) || !Directory.Exists(packRoot)) return VNVoiceScore.RealFamilies.Length;
            var dirs = Directory.GetDirectories(packRoot);
            for (var i = 0; i < dirs.Length; i++) dirs[i] = PackSpelling(Path.GetFileName(dirs[i]));
            var missing = 0;
            for (var f = 0; f < VNVoiceScore.RealFamilies.Length; f++)
            {
                var parts = VNVoiceScore.RealFamilies[f].Split(':');
                if (parts.Length != 2 || string.IsNullOrEmpty(parts[1])) continue;
                var want = PackSpelling(parts[1]);
                var found = false;
                for (var d = 0; d < dirs.Length; d++) if (dirs[d] == want) { found = true; break; }
                if (!found) missing++;
            }
            return missing;
        }

        static string PackSpelling(string value)
        {
            var sb = new StringBuilder(value.Length);
            for (var i = 0; i < value.Length; i++)
            {
                var c = char.ToLowerInvariant(value[i]);
                sb.Append(c == '-' ? ' ' : c);
            }
            return sb.ToString();
        }

        static string Sha(string sha)
        {
            return string.IsNullOrEmpty(sha) ? "-" : sha.Substring(0, Math.Min(12, sha.Length));
        }

        /// <summary>
        /// The timbre switch. One setting picks one of two banks that hold the same notes under different file
        /// names, and the whole point of the second bank is that a reader can hear it. Every failure mode of that
        /// idea is a check here: a switch that renames the note and not only the folder, a bank nobody baked, a
        /// bank Unity never imported, and - the one that made the recordings inaudible for a whole round of
        /// listening - a "real" bank that is byte for byte the synthesised one.
        /// </summary>
        static Suite VoiceTimbre()
        {
            var s = new Suite("Voice timbre");
            var wasReal = VNVoiceScore.RealTimbre;
            var folder = Path.Combine(Path.Combine(Application.dataPath, "Rezonance"),
                                      "Resources/Rezonance/audio/voice");
            var assetFolder = "Assets/Rezonance/Resources/Rezonance/audio/voice";
            try
            {
                s.Check("a settings file that says nothing means the synthesised bank",
                        new VNSettings().voiceTimbre == 0,
                        new VNSettings().voiceTimbre.ToString(CultureInfo.InvariantCulture));

                VNVoiceScore.RealTimbre = false;
                var synthPrefix = VNVoiceScore.Prefix;
                var synthCues = VNVoiceScore.ReachableCues();
                VNVoiceScore.RealTimbre = true;
                var realPrefix = VNVoiceScore.Prefix;
                // What the engine asks for with the switch on: the recordings for the families the pack holds,
                // the synthesised string for the ones it does not. The same notes either way, never more.
                var realCues = VNVoiceScore.ReachableCues();
                // The same score forced into the recorded bank: what a bake of the pack owes the project.
                var forcedReal = VNVoiceScore.ReachableCues(VNVoiceScore.RealCuePrefix);
                var recordedInstruments = VNVoiceScore.RealInstruments();
                var recorded = new HashSet<string>(StringComparer.Ordinal);
                for (var i = 0; i < recordedInstruments.Count; i++) recorded.Add(recordedInstruments[i]);
                var forcedRecorded = 0;
                var firstForcedWrong = string.Empty;
                for (var i = 0; i < forcedReal.Count; i++)
                {
                    var instrument = forcedReal[i].Substring(VNVoiceScore.RealCuePrefix.Length)
                                                 .Split('_')[0];
                    if (!recorded.Contains(instrument)) continue;
                    forcedRecorded++;
                    if (File.Exists(Path.Combine(folder, forcedReal[i] + ".wav"))) continue;
                    if (firstForcedWrong.Length == 0) firstForcedWrong = forcedReal[i];
                }

                s.Check("the switch changes only the prefix of the cue",
                        synthPrefix == VNVoiceScore.CuePrefix && realPrefix == VNVoiceScore.RealCuePrefix,
                        synthPrefix + " / " + realPrefix);
                s.Check("both banks hold the same number of notes",
                        synthCues.Count == realCues.Count && synthCues.Count > 20,
                        synthCues.Count.ToString(CultureInfo.InvariantCulture) + " vs " +
                        realCues.Count.ToString(CultureInfo.InvariantCulture));
                s.Check("the pack holds a part of the palette and owes the rest to the synth",
                        recorded.Count >= 3 && VNVoiceScore.SynthesisedFamilies.Length >= 5 &&
                        forcedRecorded > 0 && string.IsNullOrEmpty(firstForcedWrong),
                        recorded.Count + " recorded, " + VNVoiceScore.SynthesisedFamilies.Length +
                        " synthesised, " + forcedRecorded + " cues owed, first hole " + firstForcedWrong);

                // The silence this whole table exists to prevent: a switched timbre must not answer vr_cello_*
                // for a family nobody recorded, because the clip does not exist and the character would stop
                // talking in the middle of a line. One field in the settings, five families of the cast.
                var wrongPrefix = 0;
                var firstWrongPrefix = string.Empty;
                var missingFallback = 0;
                var firstMissingFallback = string.Empty;
                foreach (var key in VNVoiceScore.Voices)
                {
                    var p = VNVoiceScore.ProfileFor(key);
                    if (p == null) continue;
                    var cue = VNVoiceScore.CueFor(key, "neutral", 0);
                    if (string.IsNullOrEmpty(cue)) continue;
                    var want = string.IsNullOrEmpty(VNVoiceScore.FamilyFor(p.Instrument))
                                   ? VNVoiceScore.CuePrefix : VNVoiceScore.RealCuePrefix;
                    if (!cue.StartsWith(want, StringComparison.Ordinal))
                    {
                        wrongPrefix++;
                        if (firstWrongPrefix.Length == 0) firstWrongPrefix = key + " asks " + cue;
                        continue;
                    }
                    if (want == VNVoiceScore.CuePrefix) continue;
                    if (File.Exists(Path.Combine(folder, cue + ".wav"))) continue;
                    missingFallback++;
                    if (firstMissingFallback.Length == 0) firstMissingFallback = cue;
                }
                s.Check("a family the pack does not hold keeps playing from the synthesised bank",
                        wrongPrefix == 0, wrongPrefix + " ask a bank that does not exist, first " + firstWrongPrefix);
                s.Check("every cue the switched engine asks for is on disk",
                        missingFallback == 0, missingFallback + " absent, first " + firstMissingFallback);

                var realSet = new HashSet<string>(realCues, StringComparer.Ordinal);
                var renamed = 0;
                var firstRenamed = string.Empty;
                for (var i = 0; i < synthCues.Count; i++)
                {
                    if (!synthCues[i].StartsWith(VNVoiceScore.CuePrefix, StringComparison.Ordinal)) { renamed++; continue; }
                    var instrument = synthCues[i].Substring(VNVoiceScore.CuePrefix.Length).Split('_')[0];
                    // A family the pack does not hold has no recording to answer with, and asking for one is the
                    // fallback the switch is not supposed to make: the note stays in vo_* by design.
                    if (!recorded.Contains(instrument)) continue;
                    var want = VNVoiceScore.RealCuePrefix +
                               synthCues[i].Substring(VNVoiceScore.CuePrefix.Length);
                    if (realSet.Contains(want)) continue;
                    renamed++;
                    if (firstRenamed.Length == 0) firstRenamed = want;
                }
                s.Check("a recording answers to the note the score asked for", renamed == 0,
                        renamed + " off, first " + firstRenamed);

                var moved = 0;
                var firstMoved = string.Empty;
                var keys = new List<string>(VNVoiceScore.Voices);
                VNVoiceScore.RealTimbre = false;
                var before = new Dictionary<string, string>(StringComparer.Ordinal);
                for (var i = 0; i < keys.Count; i++)
                {
                    var p = VNVoiceScore.ProfileFor(keys[i]);
                    before[keys[i]] = p == null ? string.Empty : p.Instrument + "/" +
                        p.RootMidi.ToString(CultureInfo.InvariantCulture);
                }
                VNVoiceScore.RealTimbre = true;
                for (var i = 0; i < keys.Count; i++)
                {
                    var p = VNVoiceScore.ProfileFor(keys[i]);
                    var now = p == null ? string.Empty : p.Instrument + "/" +
                              p.RootMidi.ToString(CultureInfo.InvariantCulture);
                    if (now == before[keys[i]]) continue;
                    moved++;
                    if (firstMoved.Length == 0) firstMoved = keys[i] + ": " + before[keys[i]] + " -> " + now;
                }
                s.Check("the switch does not move a character to another string", moved == 0,
                        moved + " rows moved, first " + firstMoved);

                int synthMissing = 0, realMissing = 0;
                var firstMissing = string.Empty;
                for (var i = 0; i < synthCues.Count; i++)
                    if (!File.Exists(Path.Combine(folder, synthCues[i] + ".wav"))) synthMissing++;
                for (var i = 0; i < realCues.Count; i++)
                {
                    if (File.Exists(Path.Combine(folder, realCues[i] + ".wav"))) continue;
                    realMissing++;
                    if (firstMissing.Length == 0) firstMissing = realCues[i];
                }
                s.Check("every note the score can ask for is baked in the synthesised bank", synthMissing == 0,
                        synthMissing + " missing");
                // Not "the recorded bank holds every cue of the forced list" - the engine never asks for those,
                // and the check above already proved it does not. This is the question a player can hear: with
                // the switch on, does every cue the score produces exist as a file.
                s.Check("the switched score never asks for a clip that is not on disk", realMissing == 0,
                        realMissing + " missing, first " + firstMissing);

                // The failure that hid the recordings: a bake that fell back to the synth file for most notes
                // writes a "real" bank the player cannot tell from the old one. A handful of copies is the
                // documented fallback for a note the pack does not hold; a tenth of the bank is a broken bake.
                // Only the recorded families count here, so the denominator is the bank the bake owns.
                var identical = 0;
                var recordedBank = 0;
                var firstCopied = string.Empty;
                for (var i = 0; i < synthCues.Count; i++)
                {
                    var instrument = synthCues[i].Substring(VNVoiceScore.CuePrefix.Length).Split('_')[0];
                    if (!recorded.Contains(instrument)) continue;
                    var want = VNVoiceScore.RealCuePrefix +
                               synthCues[i].Substring(VNVoiceScore.CuePrefix.Length);
                    if (!realSet.Contains(want)) continue;
                    recordedBank++;
                    if (!SameBytes(Path.Combine(folder, synthCues[i] + ".wav"),
                                   Path.Combine(folder, want + ".wav"))) continue;
                    identical++;
                    if (firstCopied.Length == 0) firstCopied = synthCues[i];
                }
                s.Check("the recorded bank is a recording, not a copy of the synth",
                        identical * 10 < recordedBank,
                        identical + " of " + recordedBank.ToString(CultureInfo.InvariantCulture) +
                        " byte-identical, first " + firstCopied);

                var sampled = 0;
                var notImported = 0;
                var firstUnimported = string.Empty;
                for (var i = 0; i < realCues.Count; i++)
                {
                    // The recordings are what this check is about; a synthesised cue playing a family the pack
                    // does not hold is imported or not for a different reason entirely.
                    if (!realCues[i].StartsWith(VNVoiceScore.RealCuePrefix, StringComparison.Ordinal)) continue;
                    if (i % 29 != 0 && i != realCues.Count - 1) continue;
                    sampled++;
                    var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(assetFolder + "/" + realCues[i] + ".wav");
                    if (clip != null && clip.samples > 0 && clip.channels == 1) continue;
                    notImported++;
                    if (firstUnimported.Length == 0)
                        firstUnimported = realCues[i] + (clip == null ? " (no asset)" : " (channels " +
                            clip.channels.ToString(CultureInfo.InvariantCulture) + ")");
                }
                s.Check("Unity has imported the recordings it is asked to play",
                        notImported == 0 && sampled >= 8,
                        notImported + " of " + sampled.ToString(CultureInfo.InvariantCulture) +
                        " unusable, first " + firstUnimported);

                // Every family has to be in exactly one of the two tables. A family in neither would be asked
                // for as vr_* the moment somebody recorded it and added it to Instruments without a word to
                // the switch; a family in both would claim recordings it plays from the synth.
                var unmapped = 0;
                var firstUnmapped = string.Empty;
                for (var i = 0; i < VNVoiceScore.Instruments.Length; i++)
                {
                    var instrument = VNVoiceScore.Instruments[i];
                    var hasReal = !string.IsNullOrEmpty(VNVoiceScore.FamilyFor(instrument));
                    // Exactly one of the two tables: recorded and not synthesised, or synthesised and not recorded.
                    if (hasReal != VNVoiceScore.IsSynthesised(instrument)) continue;
                    unmapped++;
                    if (firstUnmapped.Length == 0)
                        firstUnmapped = instrument + (hasReal ? " recorded and declared synthesised"
                                                              : " neither recorded nor declared synthesised");
                }
                s.Check("every family is either recorded by the pack or declared synthesised", unmapped == 0,
                        unmapped + " misfiled, first " + firstUnmapped);

                var ghostRows = 0;
                foreach (var row in VNVoiceScore.RealFamilies)
                {
                    var instrument = row.Split(':')[0];
                    if (VNVoiceScore.SeenInstrument(instrument)) continue;
                    ghostRows++;
                }
                s.Check("the family table names no instrument the score does not have", ghostRows == 0,
                        ghostRows + " rows of nothing");

                var ghostSynth = 0;
                var firstGhostSynth = string.Empty;
                for (var i = 0; i < VNVoiceScore.SynthesisedFamilies.Length; i++)
                {
                    var instrument = VNVoiceScore.SynthesisedFamilies[i];
                    if (VNVoiceScore.SeenInstrument(instrument)) continue;
                    ghostSynth++;
                    if (firstGhostSynth.Length == 0) firstGhostSynth = instrument;
                }
                s.Check("the synthesised declaration names no instrument the score does not have",
                        ghostSynth == 0, ghostSynth + " rows of nothing, first " + firstGhostSynth);

                // The number typed in the cell is not the note that sounds: outside the baked window the score
                // clamps to its edge. This is the whole answer to "I set a random string and heard no change",
                // and the duplicate check below compares by the clamped cue for the same reason.
                var atTop = VNVoiceScore.FirstCueOf("ukulele", 200, "neutral");
                var onEdge = VNVoiceScore.FirstCueOf("ukulele", 95, "neutral");
                var belowFloor = VNVoiceScore.FirstCueOf("ukulele", 10, "neutral");
                s.Check("a string outside the baked window is heard at its edge",
                        atTop == onEdge &&
                        atTop.EndsWith("_95_plain", StringComparison.Ordinal) &&
                        belowFloor.EndsWith("_52_plain", StringComparison.Ordinal),
                        "200 -> " + atTop + ", 95 -> " + onEdge + ", 10 -> " + belowFloor);

                // The second way a voice edit reads as "nothing changed": the row was saved, but onto the
                // instrument and the string another character already owns. Two people, one voice.
                var codeTwins = 0;
                var firstCodeTwin = string.Empty;
                var codeVoices = new Dictionary<string, string>(StringComparer.Ordinal);
                for (var i = 0; i < keys.Count; i++)
                {
                    var p = VNVoiceScore.ProfileFor(keys[i]);
                    if (p == null) continue;
                    var voice = p.Instrument + "/" + p.RootMidi.ToString(CultureInfo.InvariantCulture);
                    string other;
                    if (codeVoices.TryGetValue(voice, out other))
                    {
                        codeTwins++;
                        if (firstCodeTwin.Length == 0) firstCodeTwin = other + " and " + keys[i];
                        continue;
                    }
                    codeVoices[voice] = keys[i];
                }
                s.Check("the code table gives every character their own string", codeTwins == 0,
                        codeTwins + " pairs, first " + firstCodeTwin);

                var authored = AssetDatabase.LoadAssetAtPath<VNCharacterRoster>(
                    "Assets/Rezonance/Data/VNCharacterRoster.asset");
                var rosterTwins = 0;
                var firstRosterTwin = string.Empty;
                if (authored != null)
                {
                    var saved = new Dictionary<string, string>(StringComparer.Ordinal);
                    for (var i = 0; i < authored.Count; i++)
                    {
                        var c = authored.Characters[i];
                        if (c == null || string.IsNullOrEmpty(c.InstrumentKey())) continue;
                        // Compared by the clip the engine actually asks for, not by the number typed in the
                        // cell: a string outside the baked window is clamped to its edge, so ukulele 95 and
                        // ukulele 200 are one and the same voice, and a check on the raw number would call
                        // them two different people.
                        var heard = VNVoiceScore.FirstCueOf(c.InstrumentKey(), c.rootMidi, "neutral");
                        var voice = string.IsNullOrEmpty(heard)
                                        ? c.InstrumentKey() + "/" + c.rootMidi.ToString(CultureInfo.InvariantCulture)
                                        : heard;
                        string other;
                        if (saved.TryGetValue(voice, out other))
                        {
                            rosterTwins++;
                            if (firstRosterTwin.Length == 0) firstRosterTwin = other + " and " + c.id;
                            continue;
                        }
                        saved[voice] = c.id;
                    }
                }
                s.Check("the roster on disk gives every character their own string",
                        authored != null && rosterTwins == 0,
                        authored == null ? "no roster asset" : rosterTwins + " pairs, first " + firstRosterTwin);
            }
            finally
            {
                VNVoiceScore.RealTimbre = wasReal;
                VNVoiceScore.InvalidateRosterCache();
            }
            return s;
        }

        /// <summary>True when two files hold the same bytes; a cheap length check first, because most pairs differ there.</summary>
        static bool SameBytes(string a, string b)
        {
            try
            {
                var fa = new FileInfo(a);
                var fb = new FileInfo(b);
                if (!fa.Exists || !fb.Exists || fa.Length != fb.Length) return false;
                var ba = File.ReadAllBytes(a);
                var bb = File.ReadAllBytes(b);
                if (ba.Length != bb.Length) return false;
                for (var i = 0; i < ba.Length; i++) if (ba[i] != bb[i]) return false;
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }
        /// <summary>
        /// Layout contracts of the generated UI. Every element this project builds is created stretched, so it
        /// carries no size of its own and depends on the layout group reading its LayoutElement. A group that
        /// leaves the height uncontrolled collapses whole menus to blank space, and AddComponent of a second
        /// LayoutGroup answers null rather than throwing - both regressions are silent on screen, so they are
        /// checked here instead.
        /// </summary>
        static Suite UiLayout()
        {
            var s = new Suite("UI layout contracts");
            var canvasGo = new GameObject("selftest_canvas", typeof(RectTransform), typeof(Canvas));
            try
            {
                var canvas = canvasGo.GetComponent<RectTransform>();
                canvas.sizeDelta = new Vector2(1920f, 1080f);

                var columnGo = new GameObject("Column", typeof(RectTransform));
                var column = columnGo.transform as RectTransform;
                column.SetParent(canvas, false);
                column.sizeDelta = new Vector2(560f, 520f);
                var menuGroup = UIBuilder.SetLayoutVertical(column, 14f, 0f, false);
                s.Check("the menu group controls both axes",
                        menuGroup.childControlWidth && menuGroup.childControlHeight,
                        menuGroup.childControlWidth + "/" + menuGroup.childControlHeight);

                var button = UIBuilder.CreateButton("ui.selftest.row", column, null);
                LayoutRebuilder.ForceRebuildLayoutImmediate(column);
                var rect = button.GetComponent<RectTransform>().rect;
                s.Check("a menu row gets a touch-sized height", rect.height >= UIBuilder.MinTouchSize,
                        Num(rect.width) + "x" + Num(rect.height));
                s.Check("a menu row keeps the column width", rect.width > 100f, Num(rect.width));

                var label = button.GetComponentInChildren<TMPro.TextMeshProUGUI>();
                s.Check("the caption fills the row it lives in", label != null && label.rectTransform.rect.height > 1f,
                        label == null ? "no caption" : Num(label.rectTransform.rect.height));

                var list = UIBuilder.CreateScrollList("selftest_scroll", canvas, out var content);
                var grid = UIBuilder.SetLayoutGrid(content, new Vector2(480f, 210f), new Vector2(16f, 16f), 2);
                s.Check("a card wall replaces the list layout group", grid != null,
                        grid == null ? "SetLayoutGrid answered null" : "ok");
                var groups = content.GetComponents<UnityEngine.UI.LayoutGroup>();
                s.Check("one GameObject carries one layout group", groups.Length == 1, Num(groups.Length));
                var card = UIBuilder.CreateLiteralButton("card", content, null);
                LayoutRebuilder.ForceRebuildLayoutImmediate(content);
                s.Check("a grid cell is sized", card.GetComponent<RectTransform>().rect.height >= 200f,
                        Num(card.GetComponent<RectTransform>().rect.height));
                s.Check("the scroll list still sizes its content", list != null && content.GetComponent<ContentSizeFitter>() != null);

                // Why both control flags have to stay on: a layout group re-anchors its children to the centre,
                // which discards the stretch a created rect lives on. An axis the group refuses to control is
                // then left at sizeDelta zero - the element is built, filled and invisible.
                var looseGo = new GameObject("Loose", typeof(RectTransform));
                var loose = looseGo.transform as RectTransform;
                loose.SetParent(canvas, false);
                loose.sizeDelta = new Vector2(1300f, 400f);
                var looseGroup = loose.gameObject.AddComponent<VerticalLayoutGroup>();
                looseGroup.childControlWidth = false;
                looseGroup.childControlHeight = true;
                var cell = UIBuilder.CreateNineSlicePanel("Option_1", loose, Color.white);
                var cellLe = cell.gameObject.AddComponent<LayoutElement>();
                cellLe.preferredWidth = 1240f;
                cellLe.minHeight = 64f;
                LayoutRebuilder.ForceRebuildLayoutImmediate(loose);
                var cellRt = cell.rectTransform;
                s.Check("an uncontrolled axis collapses a stretched child to nothing",
                        cellRt.rect.width < 1f && cellRt.rect.height >= 64f,
                        Num(cellRt.rect.width) + "x" + Num(cellRt.rect.height));

                // The Slider component sits on the inner "Slider" rect, not on the row, so searching the row
                // from the component finds nothing and every settings read-out stays blank. The builder has to
                // hand the label back.
                TMPro.TextMeshProUGUI readOut;
                var slider = UIBuilder.CreateSlider("ui.settings.master", column, out readOut, null);
                s.Check("a slider row hands back its read-out label",
                        readOut != null && readOut.transform.name == "Value" &&
                        slider != null && readOut.transform.parent == slider.transform.parent,
                        readOut == null ? "null" : readOut.transform.name + " under " +
                        (slider == null ? "?" : slider.transform.parent.name));

                // The HUD strip used to be measured once, at boot, against whatever the editor window happened
                // to be - and on a portrait canvas the ten chips kept their 1920 widths, so menu, help and
                // "hide interface" hung off the left edge. These are the numbers the re-fit runs on.
                var wide = DialogueScreen.HudChipWidthFor(1920f);
                s.Check("a 16:9 canvas keeps the designed HUD chip",
                        Mathf.Abs(wide - DialogueScreen.HudChipWidth) < 0.01f, Num(wide));
                var portrait = DialogueScreen.HudChipWidthFor(947.16f);
                s.Check("a portrait canvas shrinks the HUD chips",
                        portrait < DialogueScreen.HudChipWidth - 0.01f, Num(portrait));
                s.Check("the shrunk HUD strip fits the portrait canvas",
                        DialogueScreen.HudStripWidth(portrait) <= 947.16f - 48f + 0.5f,
                        Num(DialogueScreen.HudStripWidth(portrait)) + " of " + Num(947.16f - 48f));
                var tiny = DialogueScreen.HudChipWidthFor(500f);
                s.Check("a HUD chip never goes below the touch floor",
                        Mathf.Abs(tiny - DialogueScreen.HudChipMinWidth) < 0.01f, Num(tiny));
                s.Check("a canvas that has not measured yet keeps the designed chip",
                        Mathf.Abs(DialogueScreen.HudChipWidthFor(0f) - DialogueScreen.HudChipWidth) < 0.01f);

                // EnsureEventSystem used to hand EventSystem.current to the scene object in Edit mode, where the
                // registry that setter checks itself against is still empty (it is filled in OnEnable) - so every
                // editor pass over the UI logged "Failed setting EventSystem.current to unknown EventSystem".
                // The reuse is play-mode only now; what has to stay true either way is the count: one EventSystem,
                // and a test run never leaves a second one in the scene.
                var eventsBefore = UnityEngine.Object.FindObjectsOfType<UnityEngine.EventSystems.EventSystem>(true).Length;
                UIBuilder.EnsureEventSystem();
                var eventsAfter = UnityEngine.Object.FindObjectsOfType<UnityEngine.EventSystems.EventSystem>(true);
                s.Check("the event system is reused, never duplicated",
                        eventsAfter.Length == 1 && eventsAfter.Length >= eventsBefore,
                        Num(eventsBefore) + " before, " + Num(eventsAfter.Length) + " after");
                for (var e = eventsBefore; e < eventsAfter.Length; e++)
                    if (eventsAfter[e] != null) UnityEngine.Object.DestroyImmediate(eventsAfter[e].gameObject);

                // CanvasWidthInUnits has to answer the number the layout is really working in. Unity's
                // ScaleWithScreenSize interpolates the two screen ratios logarithmically, so at match 0.5 the
                // scale is the geometric mean of them, not the arithmetic one. Measured live on the game canvas:
                // a 500x838 Game view with a 1920x1080 scaler at match 0.5 reports Canvas.scaleFactor 0.4495 =
                // sqrt(0.2604 * 0.7759), while the arithmetic mean the helper used to take answers 0.5182 -
                // thirteen percent too small a canvas, so every strip fitted to it sat in the wrong place.
                // A canvas built in edit mode still has a zero rect (it is only computed when a frame renders
                // one), so the formula is pinned here rather than diffed against a rect that does not exist yet.
                var scalerGo = new GameObject("selftest_scaler", typeof(RectTransform), typeof(Canvas));
                try
                {
                    var scaler = scalerGo.AddComponent<UnityEngine.UI.CanvasScaler>();
                    scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
                    scaler.referenceResolution = new Vector2(1920f, 1080f);
                    scaler.screenMatchMode = UnityEngine.UI.CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
                    scaler.matchWidthOrHeight = 0.5f;
                    var expectedScale = Mathf.Sqrt((UnityEngine.Screen.width / 1920f) * (UnityEngine.Screen.height / 1080f));
                    var expectedUnits = UnityEngine.Screen.width / expectedScale;
                    var measuredUnits = UIBuilder.CanvasWidthInUnits(scalerGo.transform as RectTransform);
                    s.Check("the canvas width helper follows the scaler's geometric match",
                            Mathf.Abs(measuredUnits - expectedUnits) <= 1f,
                            Num(measuredUnits) + " vs " + Num(expectedUnits) +
                            " at " + UnityEngine.Screen.width + "x" + UnityEngine.Screen.height);
                    scaler.matchWidthOrHeight = 0f;
                    s.Check("at match zero the helper answers the reference width",
                            Mathf.Abs(UIBuilder.CanvasWidthInUnits(scalerGo.transform as RectTransform) - 1920f) <= 1f,
                            Num(UIBuilder.CanvasWidthInUnits(scalerGo.transform as RectTransform)));
                    scaler.matchWidthOrHeight = 1f;
                    // match one means "fit the height": the scale is Screen.height/1080, so the width in units
                    // is the screen width over that ratio.
                    s.Check("at match one the helper fits the height",
                            Mathf.Abs(UIBuilder.CanvasWidthInUnits(scalerGo.transform as RectTransform) -
                                      UnityEngine.Screen.width * 1080f / UnityEngine.Screen.height) <= 2f,
                            Num(UIBuilder.CanvasWidthInUnits(scalerGo.transform as RectTransform)) + " for " +
                            UnityEngine.Screen.width + "x" + UnityEngine.Screen.height);
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(scalerGo);
                }
            }
            catch (Exception e)
            {
                s.Check("ui layout suite survived", false, e.GetType().Name + ": " + e.Message);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(canvasGo);
            }
            return s;
        }

        /// <summary>
        /// Bug 2 and bug 1 from the editor's play report. A reveal that is not wired to a label paints the whole
        /// line and then asks for a second click to finish an animation nobody can see; a transparent scroll
        /// viewport laid over a button eats the click aimed at it, so the button looks dead. Both are contracts,
        /// so they are measured - on the reveal window, on the panel geometry and on the screen stack - instead
        /// of being watched for in a screenshot.
        /// </summary>
        static Suite RevealAndClickTargets()
        {
            var s = new Suite("Reveal and click targets");
            var canvasGo = new GameObject("selftest_reveal", typeof(RectTransform), typeof(Canvas));
            var cts = new System.Threading.CancellationTokenSource();
            GameObject routerGo = null;
            try
            {
                var canvas = canvasGo.GetComponent<RectTransform>();
                canvas.sizeDelta = new Vector2(1920f, 1080f);

                var line = "The first click of a line may only finish its reveal, never the line itself.";
                var lineGo = new GameObject("selftest_line", typeof(RectTransform));
                var lineRt = lineGo.transform as RectTransform;
                lineRt.SetParent(canvas, false);
                lineRt.sizeDelta = new Vector2(1200f, 200f);
                var label = lineGo.AddComponent<TMPro.TextMeshProUGUI>();

                // Only the head of Play is synchronous - everything after the first await needs a player loop,
                // which an editor-mode suite does not pump. That head is exactly what decides whether the
                // player sees text grow or the finished sentence, so this is the part under test.
                Typewriter.Play(line, label, 42f, 0.4f, 1f, 0, cts.Token, null).Forget();
                s.Check("a reveal starts with nothing on screen", label.maxVisibleCharacters == 0,
                        Num(label.maxVisibleCharacters) + "/" + Num(line.Length));
                s.Check("a reveal writes the line it is about to hide",
                        string.Equals(label.text, line, StringComparison.Ordinal),
                        label == null ? "null" : label.text);

                // The dialogue view paints the whole line before the engine starts the reveal; the cap has to
                // survive that, otherwise the finished sentence is what the player reads.
                label.maxVisibleCharacters = line.Length;
                Typewriter.Play(line, label, 42f, 0.4f, 1f, 0, cts.Token, null).Forget();
                s.Check("a line already on screen is re-capped, not left whole",
                        label.maxVisibleCharacters == 0, Num(label.maxVisibleCharacters));

                Typewriter.Finish(label, line);
                s.Check("finishing shows every character", label.maxVisibleCharacters == line.Length,
                        Num(label.maxVisibleCharacters) + "/" + Num(line.Length));

                // A longer line following a shorter one must not stop at the previous length: the reveal window
                // is a property of the label, not of the text put into it, which is why PaintLine() sets it.
                var longer = line + " And this second half would be cut off by the old window.";
                label.text = longer;
                s.Check("an old reveal window still caps a new, longer line",
                        label.maxVisibleCharacters < longer.Length,
                        Num(label.maxVisibleCharacters) + "/" + Num(longer.Length));

                // The controls screen: the close button is the only way out that a mouse player finds, and the
                // scroll viewport is transparent, so their overlap is invisible until the button stops working.
                var help = HelpScreen.Mount(canvas);
                var scroll = help != null ? help.GetComponentInChildren<ScrollRect>(true) : null;
                Button close = null;
                if (help != null)
                {
                    // UIBuilder sanitizes the localization key into the object name, and the dim's dismissal
                    // handler is a Button too, so the panel's own close button is picked by that name.
                    var buttons = help.GetComponentsInChildren<Button>(true);
                    for (var i = 0; i < buttons.Length; i++)
                        if (buttons[i].name.IndexOf("ui_common_close", StringComparison.Ordinal) >= 0) close = buttons[i];
                }
                s.Check("the controls screen has a close button and a scroll list", close != null && scroll != null,
                        (close == null ? "no button " : "") + (scroll == null ? "no scroll" : "ok"));
                if (close != null && scroll != null)
                {
                    LayoutRebuilder.ForceRebuildLayoutImmediate(close.transform.parent as RectTransform);
                    s.Check("the close button is the last sibling of the panel",
                            close.transform.GetSiblingIndex() == close.transform.parent.childCount - 1,
                            Num(close.transform.GetSiblingIndex()) + "/" + Num(close.transform.parent.childCount));
                    s.Check("the scroll viewport does not cover the close button",
                            !RectsOverlap(close.GetComponent<RectTransform>(), scroll.viewport),
                            Num(close.GetComponent<RectTransform>().rect.y) + "/" +
                            Num(scroll.viewport.rect.yMax));
                }

                // A screen that is pushed while it still sits under the top used to be stacked a second time,
                // and closing the visible copy only uncovered the hidden one: the panel never went away.
                routerGo = new GameObject("selftest_router");
                var router = routerGo.AddComponent<UiRouter>();
                router.PollEscapeKey = false;
                var first = new FakeScreen("first");
                var second = new FakeScreen("second");
                router.Push(first);
                router.Push(second);
                router.Push(first);
                router.Push(second);
                s.Check("a screen pushed twice is stacked once", CountScreens(router.Stack, second) == 1,
                        Num(router.Depth));
                router.Push(first);
                router.Pop();
                s.Check("one close takes the screen away",
                        !ReferenceEquals(router.Top, first) && first.Hidden >= 1 &&
                        CountScreens(router.Stack, first) == 0,
                        "top=" + (router.Top == null ? "none" : router.Top.ScreenId) + " depth=" + Num(router.Depth));
            }
            catch (Exception e)
            {
                s.Check("reveal and click suite survived", false, e.GetType().Name + ": " + e.Message);
            }
            finally
            {
                cts.Cancel();
                cts.Dispose();
                // Destroy, not Destroy: a deferred Object.Destroy is a no-op outside play mode, and a router left
                // at the root of the scene survives the test run - fifteen of them survived into the boot scene.
                if (routerGo != null) UnityEngine.Object.DestroyImmediate(routerGo);
                UnityEngine.Object.DestroyImmediate(canvasGo);
            }
            return s;
        }

        /// <summary>
        /// Round 09.11, items 1, 2, 5 and 6 of the editor's play report. The paragraph must not move when the
        /// next line is longer, a long paragraph must stay on the screen instead of running past the box, the
        /// instant-text mode has to be a named control rather than the bottom of a slider, keys must not fire
        /// while the player is typing into a search field, and a search field must survive being dragged -
        /// TMP_InputField reads its viewport without a null check there, so an unwired one throws.
        /// </summary>
        static Suite ReadingSurface()
        {
            var s = new Suite("Reading surface");
            var canvasGo = new GameObject("selftest_reading", typeof(RectTransform), typeof(Canvas));
            try
            {
                var canvas = canvasGo.GetComponent<RectTransform>();
                canvas.sizeDelta = new Vector2(1920f, 1080f);

                // 1 + 2. The first line of a paragraph is the reading position. Whatever follows it must not
                // drag it up, and whatever is too long for the band must shrink instead of leaving the screen.
                var bodyGo = new GameObject("body", typeof(RectTransform));
                var bodyRt = bodyGo.transform as RectTransform;
                bodyRt.SetParent(canvas, false);
                bodyRt.sizeDelta = new Vector2(1480f, DialogueScreen.TextBandTop - DialogueScreen.TextBandBottom);
                var body = bodyGo.AddComponent<TMPro.TextMeshProUGUI>();
                body.font = UIBuilder.Font;
                body.enableAutoSizing = true;
                body.fontSizeMin = UiStyle.DialogueFontSizeFitMin;
                body.fontSizeMax = UiStyle.DialogueFontSize;
                body.lineSpacing = 8f;
                body.margin = new Vector4(70f, 12f, 70f, 12f);
                body.alignment = TMPro.TextAlignmentOptions.TopLeft;
                body.overflowMode = TMPro.TextOverflowModes.Overflow;

                var one = "Пахнет озоном и нагретым пластиком.";
                var three = one + " Свет приходит не сразу: загораются четыре панели из шести, и никто не спешит.";
                var topOne = FirstLineTop(body, one);
                var topThree = FirstLineTop(body, three);
                s.Check("the first line of a wrapped paragraph keeps its place",
                        !float.IsNaN(topOne.x) && !float.IsNaN(topThree.x) &&
                        Mathf.Abs(topOne.y - topThree.y) < 0.5f,
                        Num(topOne.y) + " vs " + Num(topThree.y));
                s.Check("a wrapped paragraph adds its lines below",
                        LineCount(body, one) < LineCount(body, three),
                        Num(LineCount(body, one)) + "/" + Num(LineCount(body, three)));

                // Six lines are what the band holds at the reference size, so Act I's longest ordinary line has
                // to stay at full size; the handful of paragraphs longer than that buy their place with a
                // smaller glyph instead of with characters nobody can read. The samples are the real lengths:
                // 470 px is Глория's longest paragraph in the act, 1249 is the longest paragraph of all.
                s.Check("an ordinary line is not shrunk",
                        Mathf.Abs(FittedSize(body, three) - UiStyle.DialogueFontSize) < 0.6f,
                        Num(FittedSize(body, three)));
                var longest = LongSample(1249);
                var deepest = FittedSize(body, longest);
                var bandContent = bodyRt.rect.height - body.margin.y - body.margin.w;
                var span = UsedHeight(body, longest);
                s.Check("the longest paragraph of the act shrinks instead of leaving the box",
                        deepest < UiStyle.DialogueFontSize - 0.5f && span <= bandContent + 2f,
                        Num(deepest) + " px, " + Num(span) + " of " + Num(bandContent));
                s.Check("shrinking stops above the readable floor",
                        deepest >= UiStyle.DialogueFontSizeFitMin, Num(deepest));

                // 3. the box, the hint and the choices tile stack cannot overlap the reading band
                s.Check("the body band starts under the speaker plate",
                        DialogueScreen.TextBandTop <=
                        DialogueScreen.PanelBottom + DialogueScreen.PanelHeight - DialogueScreen.PlateBandHeight,
                        Num(DialogueScreen.TextBandTop) + " vs " +
                        Num(DialogueScreen.PanelBottom + DialogueScreen.PanelHeight - DialogueScreen.PlateBandHeight));
                s.Check("the choices list starts above the hint over the reading panel",
                        ChoiceScreen.ListBottom >=
                        DialogueScreen.PanelBottom + DialogueScreen.PanelHeight + DialogueScreen.HintGap + 40f,
                        Num(ChoiceScreen.ListBottom));
                s.Check("the mode chip shares the plate band, not the text band",
                        392f >= DialogueScreen.TextBandTop, "chip bottom 392 vs band top " +
                        Num(DialogueScreen.TextBandTop));

                // 4. an instant-text switch a player can find by its caption, wired to the setting the engine reads
                var settings = SettingsScreen.Mount(canvas);
                var wanted = UIBuilder.T(SettingsScreen.InstantTextKey);
                var foundToggle = FindToggle(settings != null ? settings.gameObject : null, wanted);
                s.Check("the settings panel names the instant-text switch", foundToggle != null,
                        "caption [" + wanted + "], toggles " +
                        Num(settings == null ? 0 : settings.GetComponentsInChildren<Toggle>(true).Length));
                s.Check("the instant-text caption exists in the tables",
                        !string.IsNullOrEmpty(wanted) && wanted != SettingsScreen.InstantTextKey ||
                        UIBuilder.Localizer == null, "[" + wanted + "]");

                // 5. keys are typing while a text field owns the keyboard
                var survivors = new List<string>();
                foreach (VNCommand c in Enum.GetValues(typeof(VNCommand)))
                    if (VNInput.CommandSurvivesTextEntry(c)) survivors.Add(c.ToString());
                s.Check("only leaving the panel and releasing skip survive a text field",
                        survivors.Count == 3 && survivors.Contains("OpenMenu") &&
                        survivors.Contains("CloseMenu") && survivors.Contains("SkipHoldEnd"),
                        string.Join(",", survivors.ToArray()));

                // 6. TMP_InputField.MouseDragOutsideRect dereferences textViewport without a guard
                var backlog = BacklogScreen.Mount(canvas);
                var glossary = GlossaryScreen.Mount(canvas);
                var missing = CountFieldsWithoutViewport(backlog != null ? backlog.gameObject : null) +
                              CountFieldsWithoutViewport(glossary != null ? glossary.gameObject : null);
                var fields = (backlog != null ? backlog.gameObject.GetComponentsInChildren<TMPro.TMP_InputField>(true).Length : 0) +
                             (glossary != null ? glossary.gameObject.GetComponentsInChildren<TMPro.TMP_InputField>(true).Length : 0);
                s.Check("every search field has a text viewport to drag inside",
                        fields > 0 && missing == 0, Num(fields) + " fields, " + Num(missing) + " without one");
            }
            catch (Exception e)
            {
                s.Check("reading surface suite survived", false, e.GetType().Name + ": " + e.Message);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(canvasGo);
            }
            return s;
        }

        /// <summary>
        /// World position of the top-left corner of the first glyph. Players do not read struct fields: this is
        /// the point their eye lands on, so it is the point the reading-position test compares.
        /// </summary>
        static Vector3 FirstLineTop(TMPro.TMP_Text label, string text)
        {
            label.text = text;
            label.ForceMeshUpdate();
            var info = label.textInfo;
            if (info == null || info.characterCount < 1) return new Vector3(float.NaN, float.NaN, float.NaN);
            var c = info.characterInfo[0];
            if (!c.isVisible) return new Vector3(float.NaN, float.NaN, float.NaN);
            return label.rectTransform.TransformPoint(c.topLeft);
        }

        static int LineCount(TMPro.TMP_Text label, string text)
        {
            label.text = text;
            label.ForceMeshUpdate();
            var info = label.textInfo;
            return info == null ? 0 : info.lineCount;
        }

        static float FittedSize(TMPro.TMP_Text label, string text)
        {
            label.text = text;
            label.ForceMeshUpdate();
            return label.fontSize;
        }

        /// <summary>A Cyrillic paragraph of the asked length, built from real sentence rhythm.</summary>
        static string LongSample(int length)
        {
            var sentence = "Пахнет озоном и нагретым пластиком. Свет приходит не сразу: загораются четыре панели из шести. ";
            var sb = new StringBuilder();
            while (sb.Length < length) sb.Append(sentence);
            return sb.ToString(0, length);
        }

        /// <summary>
        /// Height the laid-out glyphs actually take, from the mesh rather than from a preferred-value estimate:
        /// auto-sizing changes what the estimate would return, and what has to be proven is where the last
        /// descender of the paragraph really lands.
        /// </summary>
        static float UsedHeight(TMPro.TMP_Text label, string text)
        {
            label.text = text;
            label.ForceMeshUpdate();
            var info = label.textInfo;
            if (info == null || info.characterCount < 1) return float.NaN;
            var min = float.PositiveInfinity;
            var max = float.NegativeInfinity;
            for (var c = 0; c < info.characterCount; c++)
            {
                var ci = info.characterInfo[c];
                if (!ci.isVisible) continue;
                if (ci.bottomRight.y < min) min = ci.bottomRight.y;
                if (ci.topLeft.y > max) max = ci.topLeft.y;
            }
            return float.IsNegativeInfinity(min) || float.IsPositiveInfinity(max) ? float.NaN : max - min;
        }

        /// <summary>The toggle in this subtree whose caption reads as the wanted label.</summary>
        static Toggle FindToggle(GameObject root, string wanted)
        {
            if (root == null || string.IsNullOrEmpty(wanted)) return null;
            var toggles = root.GetComponentsInChildren<Toggle>(true);
            for (var i = 0; i < toggles.Length; i++)
            {
                var label = toggles[i].GetComponentInChildren<TMPro.TMP_Text>(true);
                if (label != null && string.Equals(label.text, wanted, StringComparison.Ordinal)) return toggles[i];
            }
            return null;
        }

        static int CountFieldsWithoutViewport(GameObject root)
        {
            if (root == null) return 0;
            var n = 0;
            var fields = root.GetComponentsInChildren<TMPro.TMP_InputField>(true);
            for (var i = 0; i < fields.Length; i++) if (fields[i].textViewport == null) n++;
            return n;
        }

        /// <summary>True when two rects share any pixel, measured in the space their canvas draws in.</summary>
        static bool RectsOverlap(RectTransform a, RectTransform b)
        {
            if (a == null || b == null) return false;
            var ca = new Vector3[4];
            var cb = new Vector3[4];
            a.GetWorldCorners(ca);
            b.GetWorldCorners(cb);
            var ax0 = Mathf.Min(ca[0].x, ca[2].x);
            var ax1 = Mathf.Max(ca[0].x, ca[2].x);
            var ay0 = Mathf.Min(ca[0].y, ca[2].y);
            var ay1 = Mathf.Max(ca[0].y, ca[2].y);
            var bx0 = Mathf.Min(cb[0].x, cb[2].x);
            var bx1 = Mathf.Max(cb[0].x, cb[2].x);
            var by0 = Mathf.Min(cb[0].y, cb[2].y);
            var by1 = Mathf.Max(cb[0].y, cb[2].y);
            return ax0 < bx1 && bx0 < ax1 && ay0 < by1 && by0 < ay1;
        }

        static int CountScreens(IReadOnlyList<IVNScreen> stack, IVNScreen screen)
        {
            var n = 0;
            for (var i = 0; i < stack.Count; i++)
                if (ReferenceEquals(stack[i], screen)) n++;
            return n;
        }

        /// <summary>
        /// QoL-1: the binding table is the only description of the controls, so every surface that explains them
        /// (key strip, controls screen, pause badges) reads it, and VNInput is the only place that implements it.
        /// These checks close the loop: a key that the engine answers to must appear in the table, and a table row
        /// must name a ui.* key that actually exists in the localization tables.
        /// </summary>
        static Suite ControlsReference()
        {
            var s = new Suite("Controls reference");

            var sections = VNControlsTable.Sections;
            s.Check("four sections", sections.Length == 4, Num(sections.Length));

            var rows = new List<VNControlRow>();
            for (var i = 0; i < sections.Length; i++)
            {
                s.Check("section " + (i + 1) + " has a title", sections[i] != null && !string.IsNullOrEmpty(sections[i].titleKey));
                if (sections[i] == null || sections[i].rows == null) continue;
                for (var r = 0; r < sections[i].rows.Length; r++) rows.Add(sections[i].rows[r]);
            }
            s.Check("rows collected", rows.Count >= 15, Num(rows.Count));

            // The strip is what the player sees all the time; a typo in StripKeys silently shortens it.
            var strip = VNControlsTable.StripRows();
            s.Check("every strip key resolves to a row", strip.Count == 7, Num(strip.Count));

            // Canonical ui.* keys, read straight from the table generator so nothing is hard coded here.
            var known = new HashSet<string>(StringComparer.Ordinal);
            foreach (var e in VNLocalizationTables.BuildEntries(null, null))
                if (e != null && !string.IsNullOrEmpty(e.Key)) known.Add(e.Key);
            s.Check("canonical interface keys collected", known.Count >= 80, Num(known.Count));

            var missing = new List<string>();
            for (var i = 0; i < sections.Length; i++)
            {
                if (sections[i] == null) continue;
                if (sections[i].titleKey != null && !known.Contains(sections[i].titleKey)) missing.Add(sections[i].titleKey);
                var list = sections[i].rows;
                if (list == null) continue;
                for (var r = 0; r < list.Length; r++)
                {
                    if (list[r].labelKey != null && !known.Contains(list[r].labelKey)) missing.Add(list[r].labelKey);
                    if (!string.IsNullOrEmpty(list[r].noteKey) && !known.Contains(list[r].noteKey)) missing.Add(list[r].noteKey);
                }
            }
            s.Check("every table row names a documented key", missing.Count == 0, Join(missing, 8));

            s.Check("literal key text passes through", VNControlsTable.KeyText("Esc") == "Esc", VNControlsTable.KeyText("Esc"));
            // A ui.* key is only expected to come back unchanged when nothing can translate it. Run from the menu
            // while a session is alive, UIBuilder.Localizer is bound and the same call returns the word the player
            // reads, so the old unconditional comparison went red for a reason that was not a mistake - and a red
            // line that means nothing is a red line nobody looks at.
            var spaceKey = VNControlsTable.KeySpace;
            var spaceText = VNControlsTable.KeyText(spaceKey);
            var localizerBound = UIBuilder.Localizer != null;
            s.Check("localizable key text asks the localizer",
                    localizerBound ? !string.IsNullOrEmpty(spaceText) && spaceText != spaceKey : spaceText == spaceKey,
                    localizerBound ? "a live session answers with the translation: " + spaceText
                                   : "no localizer bound, so the key itself is the fallback");

            // The engine's own key map, read through reflection: this is the list the player is told about.
            var input = new VNInput();
            try
            {
                var map = KeyMap(input);
                s.Check("input has a key map", map != null && map.Count >= 12, map == null ? "reflection failed" : Num(map.Count));
                if (map != null)
                {
                    s.Check("Shift is a hold, not a latch", Has(map, Key.LeftShift, VNCommand.SkipHoldStart) && Has(map, Key.RightShift, VNCommand.SkipHoldStart), Describe(map, Key.LeftShift));
                    s.Check("Backspace hops to the next choice", Has(map, Key.Backspace, VNCommand.SkipToChoice), Describe(map, Key.Backspace));
                    s.Check("dot hides the interface", Has(map, Key.Period, VNCommand.HideUi), Describe(map, Key.Period));
                    s.Check("slash opens the controls screen", Has(map, Key.Slash, VNCommand.OpenHelp), Describe(map, Key.Slash));
                    s.Check("escape and tab open the menu", Has(map, Key.Escape, VNCommand.OpenMenu) && Has(map, Key.Tab, VNCommand.OpenMenu), Describe(map, Key.Tab));
                    s.Check("F5 and F9 are the quick slots", Has(map, Key.F5, VNCommand.QuickSave) && Has(map, Key.F9, VNCommand.QuickLoad), Describe(map, Key.F9));
                    s.Check("H, J and F1 open their screens",
                            Has(map, Key.H, VNCommand.OpenBacklog) && Has(map, Key.J, VNCommand.OpenGlossary) && Has(map, Key.F1, VNCommand.OpenSettings),
                            Describe(map, Key.F1));
                    s.Check("Ctrl and F are auto and fast",
                            Has(map, Key.LeftCtrl, VNCommand.ToggleAuto) && Has(map, Key.F, VNCommand.ToggleFast), Describe(map, Key.F));

                    var noRow = new List<string>();
                    foreach (var pair in map)
                        if (VNControlsTable.FindByCommand(pair.Value) == null) noRow.Add(pair.Key + "=" + pair.Value);
                    s.Check("every bound command is documented", noRow.Count == 0, Join(noRow, 8));

                    // The table names the physical key, the same way "dot" does two rows above: "?" is what the
                    // slash prints with Shift on one layout and a comma on another, so it was never a key anyone
                    // could press without a modifier the engine does not listen for.
                    var helpRow = VNControlsTable.FindByCommand(VNCommand.OpenHelp);
                    s.Check("the help row names the bound key", helpRow != null && helpRow.key == "/",
                            helpRow == null ? "no row" : helpRow.key);
                    s.Check("the menu row shows escape", VNControlsTable.FindByCommand(VNCommand.OpenMenu) != null &&
                                                    VNControlsTable.FindByCommand(VNCommand.OpenMenu).key == "Esc",
                            VNControlsTable.FindByCommand(VNCommand.OpenMenu) == null ? "no row" : VNControlsTable.FindByCommand(VNCommand.OpenMenu).key);
                }
            }
            finally
            {
                input.Dispose();
            }
            return s;
        }

        static System.Collections.Generic.Dictionary<Key, VNCommand> KeyMap(VNInput input)
        {
            var field = typeof(VNInput).GetField("keyCommands",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            return field == null ? null : field.GetValue(input) as System.Collections.Generic.Dictionary<Key, VNCommand>;
        }

        static bool Has(Dictionary<Key, VNCommand> map, Key key, VNCommand expected)
        {
            VNCommand actual;
            return map.TryGetValue(key, out actual) && actual == expected;
        }

        static string Describe(Dictionary<Key, VNCommand> map, Key key)
        {
            VNCommand actual;
            return map.TryGetValue(key, out actual) ? key + " = " + actual : key + " unbound";
        }

        static string Join(List<string> values, int limit)
        {
            var sb = new StringBuilder();
            for (var i = 0; i < values.Count && i < limit; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append(values[i]);
            }
            if (values.Count > limit) sb.Append(", ... (").Append(Num(values.Count)).Append(" total)");
            return sb.ToString();
        }

        /// <summary>
        /// QoL-3 against the synthetic act, with text speed set to zero so every node resolves synchronously:
        /// UniTask continuations never run in an edit-mode test, so the checks cover the decisions the engine makes,
        /// not the pacing that the play-mode smoke pass covers.
        /// </summary>
        static Suite QualityOfLife()
        {
            var s = new Suite("Quality of life (skip, hop, toasts)");
            var res = VNMarkdownParser.Parse(SyntheticSource, "act1", "memory:test.md");

            // 1. Hold skip: press walks on, release hands the mode back - to the mode the player was in, not to Manual.
            using (var h = new Headless(res.Registry))
            {
                h.Runtime.StartAct();
                h.Runtime.SetMode(VNRunMode.Fast);
                var before = h.Runtime.CurrentNode;
                h.Input.Raise(VNCommand.SkipHoldStart);
                s.Check("hold enters skip", h.Runtime.Mode == VNRunMode.SkipUnseen && h.Runtime.SkipHeld,
                        h.Runtime.Mode + "/" + h.Runtime.SkipHeld);
                s.Check("hold walks off the current line", h.Runtime.CurrentNode != before, before == null ? "none" : before.id);
                s.Check("skip stops on a screen the player owns",
                        h.Runtime.ChoicePending || h.Runtime.CurrentNode.kind == VNNodeKind.ScreenText || h.Runtime.CurrentNode.kind == VNNodeKind.MiniGame,
                        h.Runtime.CurrentNode.kind + " " + h.Runtime.CurrentNode.id);
                h.Input.Raise(VNCommand.SkipHoldEnd);
                s.Check("release returns the previous mode", h.Runtime.Mode == VNRunMode.Fast && !h.Runtime.SkipHeld,
                        h.Runtime.Mode.ToString());
            }

            // 2. A press swallowed by a modal must not leave the story running on its own when the key comes up.
            using (var h = new Headless(res.Registry))
            {
                h.Runtime.StartAct();
                h.Input.CaptureUiOnly = true;
                h.Input.Raise(VNCommand.SkipHoldStart);
                s.Check("modal swallows the skip press", h.Runtime.Mode != VNRunMode.SkipUnseen, h.Runtime.Mode.ToString());
                h.Input.CaptureUiOnly = false;
                h.Input.Raise(VNCommand.SkipHoldEnd);
                s.Check("and the release leaves nothing stuck", h.Runtime.Mode == VNRunMode.Manual && !h.Runtime.SkipHeld,
                        h.Runtime.Mode + "/" + h.Runtime.SkipHeld);
            }

            // 3. Read-only skip: with skipAlsoUnread off, a hold crosses no line the player has not seen.
            var readOnly = new VNSettings { textSpeedCps = 0f, skipAlsoUnread = false };
            using (var h = new Headless(res.Registry, readOnly))
            {
                h.Runtime.StartAct();
                var seen = h.Runtime.SeenCount;
                h.Input.Raise(VNCommand.SkipHoldStart);
                s.Check("read-only skip stays on new content", !h.Runtime.ChoicePending && h.Runtime.SeenCount - seen <= 1,
                        Num(h.Runtime.SeenCount - seen) + " seen, pending " + h.Runtime.ChoicePending);
                h.Input.Raise(VNCommand.SkipHoldEnd);
            }

            // 4. Hop to the next choice: where it stops, that a second press is harmless, and what it saves.
            string stopId;
            using (var h = new Headless(res.Registry))
            {
                h.Runtime.StartAct();
                h.Runtime.SkipToNextChoice();
                stopId = h.Runtime.CurrentNode != null ? h.Runtime.CurrentNode.id : null;
                s.Check("hop stops on a menu or a title card",
                        stopId != null && (h.Runtime.ChoicePending || h.Runtime.CurrentNode.kind == VNNodeKind.ScreenText),
                        h.Runtime.CurrentNode == null ? "none" : h.Runtime.CurrentNode.kind + " " + stopId);
            }

            using (var h = new Headless(res.Registry))
            {
                h.Runtime.StartAct();
                h.Runtime.SkipToNextChoice();
                var atCard = h.Runtime.CurrentNode;
                h.Runtime.SkipToNextChoice();
                s.Check("a second hop walks on from a title card", h.Runtime.CurrentNode != atCard && h.Runtime.ChoicePending,
                        h.Runtime.CurrentNode == null ? "none" : h.Runtime.CurrentNode.kind + " " + h.Runtime.CurrentNode.id);
                var atMenu = h.Runtime.CurrentNode;
                h.Runtime.SkipToNextChoice();
                s.Check("a pending choice is not walked through", h.Runtime.CurrentNode == atMenu && h.Runtime.ChoicePending,
                        h.Runtime.CurrentNode == null ? "none" : h.Runtime.CurrentNode.id);
                h.Runtime.Choose(1);
                s.Check("the menu can still be answered after a hop", !h.Runtime.ChoicePending && h.Runtime.CurrentNode != atMenu,
                        h.Runtime.CurrentNode == null ? "none" : h.Runtime.CurrentNode.id);
            }

            using (var h = new Headless(res.Registry))
            {
                h.Runtime.StartAct();
                var steps = 0;
                while (steps++ < 12 && (h.Runtime.CurrentNode == null || h.Runtime.CurrentNode.id != stopId))
                {
                    if (h.Runtime.ChoicePending) break;
                    h.Runtime.Advance();
                    if (h.Runtime.AtEndOfAct) break;
                }
                s.Check("stepping reaches the same node as the hop", h.Runtime.CurrentNode != null && h.Runtime.CurrentNode.id == stopId,
                        (h.Runtime.CurrentNode == null ? "none" : h.Runtime.CurrentNode.id) + " vs " + stopId);
            }

            // The hop is judged on the saves it leaves behind. This fixture has no menu at all, so one press
            // crosses every branch head of the act: it has to write the landing point once, while stepping over
            // the same ground marks each head it passes.
            var hopRes = VNMarkdownParser.Parse(HopSource, "act1", "memory:hop.md");
            int hopSaves;
            int stepSaves;
            using (var h = new Headless(hopRes.Registry))
            {
                h.Runtime.StartAct();
                var from = h.Save.Writes;
                h.Runtime.SkipToNextChoice();
                hopSaves = h.Save.Writes - from;
                s.Check("one hop walked the act to its end", h.Runtime.AtEndOfAct,
                        h.Runtime.CurrentNode == null ? "none" : h.Runtime.CurrentNode.id);
            }
            using (var h = new Headless(hopRes.Registry))
            {
                h.Runtime.StartAct();
                var from = h.Save.Writes;
                var guard = 0;
                while (!h.Runtime.AtEndOfAct && guard++ < 40) h.Runtime.Advance();
                stepSaves = h.Save.Writes - from;
                s.Check("stepping does reach the end too", h.Runtime.AtEndOfAct, "guard " + Num(guard));
            }
            s.Check("a hop writes one save, not one per branch head", hopSaves == 1, Num(hopSaves));
            s.Check("stepping over the same ground writes more", stepSaves > hopSaves, Num(stepSaves) + " vs " + Num(hopSaves));

            // 5. Mode commands the HUD chips send.
            using (var h = new Headless(res.Registry))
            {
                h.Runtime.StartAct();
                h.Input.Raise(VNCommand.ToggleAuto);
                s.Check("chip auto toggles the mode", h.Runtime.Mode == VNRunMode.Auto, h.Runtime.Mode.ToString());
                h.Input.Raise(VNCommand.ToggleAuto);
                h.Input.Raise(VNCommand.ToggleSkip);
                s.Check("chip skip latches", h.Runtime.Mode == VNRunMode.SkipUnseen, h.Runtime.Mode.ToString());
                h.Input.Raise(VNCommand.ToggleSkip);
                s.Check("chip skip releases", h.Runtime.Mode == VNRunMode.Manual, h.Runtime.Mode.ToString());
                s.Check("the view saw every mode change", h.View.Modes.Count >= 4, Num(h.View.Modes.Count));
            }

            // 6. Quick slots tell the player what happened, in keys the tables can translate.
            using (var h = new Headless(res.Registry))
            {
                h.Runtime.StartAct();
                h.Runtime.QuickSave();
                s.Check("quicksave reports success", h.View.Notifies.Contains("ui.toast.saved"), Join(h.View.Notifies, 4));
                h.Save.FailNextSave = true;
                h.Runtime.QuickSave();
                s.Check("a failed quicksave says so", h.View.Notifies.Contains("ui.toast.save_failed"), Join(h.View.Notifies, 4));
                h.Save.FailNextSave = false;
                h.Save.Slots.Clear();
                h.Runtime.QuickLoad();
                s.Check("loading an empty slot says so", h.View.Notifies.Contains("ui.toast.load_failed"), Join(h.View.Notifies, 4));
                h.Runtime.QuickSave();
                h.Runtime.Advance();
                var expected = h.Runtime.CurrentNode != null ? h.Runtime.CurrentNode.id : null;
                h.Runtime.QuickLoad();
                s.Check("quickload restores the position",
                        h.Runtime.CurrentNode != null && h.Runtime.CurrentNode.id != expected,
                        (h.Runtime.CurrentNode == null ? "none" : h.Runtime.CurrentNode.id) + " was " + expected);
                s.Check("quickload reports success", h.View.Notifies.Contains("ui.toast.loaded"), Join(h.View.Notifies, 4));
            }

            // 7. The settings the QoL pass added have to survive a hand-edited file.
            var tiny = SettingsStore.Sanitize(new VNSettings { textScale = 0.01f });
            var huge = SettingsStore.Sanitize(new VNSettings { textScale = 9f });
            s.Check("text scale clamps to the readable band",
                    Math.Abs(tiny.textScale - 0.8f) < 0.001f && Math.Abs(huge.textScale - 1.15f) < 0.001f,
                    Num(tiny.textScale) + " / " + Num(huge.textScale));
            var defaults = SettingsStore.CreateDefaults();
            s.Check("key hints are on by default", defaults.showKeyHints, "off means a new player sees no bindings");
            s.Check("skip crosses unread lines by default", defaults.skipAlsoUnread, "off is the read-only mode the player can choose");
            s.Check("default text scale is neutral", Math.Abs(defaults.textScale - 1f) < 0.001f, Num(defaults.textScale));

            // 8. Every ui.* literal the code asks for has to exist, or the screen shows the key itself.
            var unknown = UndocumentedUiKeys(out int scanned);
            s.Check("the scan found the interface calls", scanned >= 60, Num(scanned));
            s.Check("no code asks for an undocumented key", unknown.Count == 0, Join(unknown, 10));

            // 9. A language switch has to rewrite the line already on screen and the lines remembered behind it.
            //    Changing only the chrome is the half-translation a bilingual player notices first.
            using (var h = new Headless(res.Registry))
            {
                var loc = new FakeLocalizer();
                h.Deps.Localizer = loc;
                h.Runtime.StartAct();
                var node = h.Runtime.CurrentNode;
                s.Check("the act opens in the first language", node != null && loc.Language == VNLanguage.Ru, loc.Language.ToString());
                var before = LastBacklogText(h.Runtime);
                var rendersBefore = h.View.Renders;
                loc.SetLanguage(VNLanguage.En);
                h.Runtime.Relocalize();
                s.Check("the line on screen follows the language",
                        h.View.LastLineText == node.id + " en" && h.View.LineTextUpdates == 1,
                        h.View.LastLineText + " after " + Num(h.View.LineTextUpdates) + " updates");
                s.Check("it was swapped in place, not re-rendered", h.View.Renders == rendersBefore,
                        Num(h.View.Renders - rendersBefore) + " extra renders");
                var after = LastBacklogText(h.Runtime);
                s.Check("the last remembered line changed", before == node.id + " ru" && after == node.id + " en",
                        before + " -> " + after);
                var stale = 0;
                var entries = h.Runtime.Backlog;
                for (var i = 0; i < entries.Count; i++)
                    if (entries[i] == null || !entries[i].text.EndsWith(" en", StringComparison.Ordinal)) stale++;
                s.Check("no remembered line stayed in the old language", stale == 0, Num(stale) + " of " + Num(entries.Count));
            }

            // A switch while the typewriter is still revealing must not leave one word in two alphabets.
            using (var h = new Headless(res.Registry, new VNSettings { textSpeedCps = 30f }))
            {
                var loc = new FakeLocalizer();
                h.Deps.Localizer = loc;
                h.Runtime.StartAct();
                s.Check("the line is still being revealed", h.Runtime.IsTyping, "typing " + h.Runtime.IsTyping);
                loc.SetLanguage(VNLanguage.En);
                h.Runtime.Relocalize();
                s.Check("the switch finishes it instead of mixing languages",
                        !h.Runtime.IsTyping && h.View.LineTextUpdates == 0,
                        Num(h.View.LineTextUpdates) + " in-place updates, typing " + h.Runtime.IsTyping);
            }

            // The title screen is not a modal, so nothing freezes the machine while it is up: leaving an act has
            // to stop it by hand, or an Auto count that was already running walks the story behind the logo.
            using (var h = new Headless(res.Registry))
            {
                h.Runtime.StartAct();
                h.Runtime.SetMode(VNRunMode.Auto);
                h.Runtime.SkipToNextChoice();
                h.Runtime.Halt();
                var lastMode = h.View.Modes.Count > 0 ? h.View.Modes[h.View.Modes.Count - 1] : h.Runtime.Mode;
                s.Check("leaving the session hands the pace back to manual",
                        h.Runtime.Mode == VNRunMode.Manual && !h.Runtime.SkipHeld && lastMode == VNRunMode.Manual,
                        h.Runtime.Mode + "/" + h.Runtime.SkipHeld + "/" + lastMode);
                s.Check("and drops the hop that was in flight", !h.Runtime.IsTyping, "typing " + h.Runtime.IsTyping);
            }

            // Keys are stopped under a panel by VNInput; the option tiles answer to the mouse straight through
            // ChoiceScreen, so the machine itself has to refuse the click.
            using (var h = new Headless(res.Registry))
            {
                h.Runtime.StartAct();
                var steps = 0;
                while (!h.Runtime.ChoicePending && steps++ < 400) h.Runtime.Advance();
                s.Check("the walk reached a question", h.Runtime.ChoicePending, Num(steps) + " steps");
                var at = h.Runtime.CurrentNode;
                h.Input.CaptureUiOnly = true;
                h.Runtime.Choose(0);
                s.Check("a panel stops the mouse path as well as the keys",
                        h.Runtime.ChoicePending && h.Runtime.CurrentNode == at,
                        h.Runtime.CurrentNode == null ? "none" : h.Runtime.CurrentNode.id);
                h.Input.CaptureUiOnly = false;
                h.Runtime.Choose(0);
                s.Check("and lifting it answers the question",
                        !h.Runtime.ChoicePending && h.Runtime.CurrentNode != at,
                        h.Runtime.ChoicePending ? "still pending" : "same node");
            }
            return s;
        }

        /// <summary>
        /// Item 4 of the Editor's list: a question asked twice has to be answered differently. The mechanic is a
        /// conditional variant inside the branch the option leads to, gated on the counter the engine writes every
        /// time it enters that branch - so the suite walks the same branch twice and compares what was on screen.
        /// </summary>
        static Suite RepeatQuestion()
        {
            var s = new Suite("Repeat question gives another reply");

            s.Check("the wording is recognised as a repeat",
                    VNConditionBinder.IsRevisitWording("Если Вы уже спрашивали её про рывок:"), "read as a world fact");
            s.Check("a plain world fact is not", !VNConditionBinder.IsRevisitWording("Если Вы отобрали у неё ключ:"),
                    "read as a repeat");
            s.Check("the term counts entries into one branch",
                    VNConditionBinder.RevisitTerm("act1.s.b") == "flag(\"visit.act1.s.b\") > 1", VNConditionBinder.RevisitTerm("act1.s.b"));
            s.Check("a marker without a branch gets no term", VNConditionBinder.RevisitTerm(string.Empty).Length == 0,
                    "[" + VNConditionBinder.RevisitTerm(string.Empty) + "]");

            var res = VNMarkdownParser.Parse(RepeatSource, "act1", "memory:repeat.md");
            var branchId = BranchIdByTitle(res, "Спросить про рывок");
            s.Check("the answer branch exists", branchId.StartsWith("act1.", StringComparison.Ordinal), branchId);

            var marker = FindKind(res, VNNodeKind.Conditional);
            s.Check("the variant marker parsed", marker != null, "none");
            if (marker == null || branchId.StartsWith("(")) return s;

            var term = VNConditionBinder.RevisitTerm(branchId);
            s.Check("the marker reports the branch it gates", VNConditionBinder.BranchOf(marker) == branchId,
                    VNConditionBinder.BranchOf(marker) + " vs " + branchId);

            var variant = FindNodeWithText(res, SecondReply);
            s.Check("the line after the marker is its own node", variant != null, "no node carrying \"" + SecondReply + "\"");

            var file = new VNConditionBindingFile { actId = "act1" };
            file.GetOrAdd(marker.id).expression = term;
            var apply = VNConditionBinder.ApplyBindings(res.Data, file, false);
            s.Check("the expression binds", apply.Bound == 1, Num(apply.Bound));
            s.Check("the gated line inherits the marker expression",
                    variant != null && variant.conditionExpr == term, variant == null ? "no node" : variant.conditionExpr);

            // First visit: the counter is written on entry, so "more than once" is still false and only the
            // authored answer plays. Second visit: the same walk shows the variant instead of the silence.
            List<string> firstPass;
            List<string> secondPass;
            using (var h = new Headless(res.Registry))
            {
                firstPass = WalkBranch(h, branchId);
                secondPass = WalkBranch(h, branchId);
                s.Check("the first ask answers once", HasText(firstPass, FirstReply) && !HasText(firstPass, SecondReply),
                        Join(firstPass, 3));
                s.Check("the second ask changes the reply", HasText(secondPass, FirstReply) && HasText(secondPass, SecondReply),
                        Join(secondPass, 3));
                var counter = "flag(\"" + VNDefaults.VisitFlagPrefix + branchId + "\")";
                var reachedTwo = new ConditionEvaluator().Evaluate(counter + " == 2", h.Runtime);
                s.Check("the counter the term reads really exists", reachedTwo, counter + " answered false after two entries");
            }

            // Item 3: the same act has to tell a question apart from a step. The flag is authored per option in the
            // Menu Binder; here it is set on the parsed data, and the walk shows where the engine goes afterwards.
            var qRes = VNMarkdownParser.Parse(MenuQuestionSource, "act1", "memory:question.md");
            var menu = FirstMenu(qRes);
            s.Check("the question menu parsed", menu != null && menu.options != null && menu.options.Count == 2,
                    menu == null ? "no menu" : menu.options == null ? "null options" : Num(menu.options.Count));
            if (menu == null || menu.options == null || menu.options.Count < 2) return s;

            var asked = menu.options[0];
            var acted = menu.options[1];
            s.Check("both options found their branch", asked.resolved && acted.resolved,
                    asked.matchMode + " / " + acted.matchMode);

            // The authored row is what survives a reimport: the flag has to come out of the bindings file, not only
            // out of hand-written data.
            var qBindings = new VNMenuBindingFile { actId = "act1" };
            qBindings.GetOrAdd(asked.id).returnsToMenu = true;
            var reRead = VNMarkdownParser.Parse(MenuQuestionSource, "act1", "memory:question.md", qBindings);
            var reReadMenu = FirstMenu(reRead);
            s.Check("the flag is read from the bindings file",
                    reReadMenu != null && reReadMenu.options[0].returnsToMenu, "lost on the second parse");
            s.Check("a question-shaped label reads as a question", VNMarkdownParser.LooksLikeQuestion(asked.label),
                    asked.label);
            s.Check("an action label is not", !VNMarkdownParser.LooksLikeQuestion(acted.label), acted.label);
            // The rule is no longer report-only: what it reads, it does. Asked without any authoring, this option
            // now comes back out of the parser as a question, which is exactly the Editor's standing instruction.
            s.Check("and the question rule really hands the menu back", asked.returnsToMenu && asked.flow == "return",
                    asked.flow ?? "(none)");
            s.Check("the plain answer of the pair still steps", !acted.returnsToMenu && acted.flow == "advance",
                    acted.flow ?? "(none)");
            s.Check("the rule's decisions are listed for the report", qRes.RuleReturned.Contains(asked.id),
                    Num(qRes.RuleReturned.Count));
            s.Check("an authored tick is not counted as the rule", !reRead.RuleReturned.Contains(reReadMenu.options[0].id),
                    "the binding was credited to the machine");

            asked.returnsToMenu = true;
            using (var h = new Headless(qRes.Registry))
            {
                h.Runtime.StartAct();
                s.Check("the scene stops on the menu", h.Runtime.ChoicePending,
                        h.Runtime.CurrentNode == null ? "none" : h.Runtime.CurrentNode.id);

                h.Runtime.Choose(0);
                var guard = 0;
                while (!h.Runtime.ChoicePending && !h.Runtime.AtEndOfAct && guard++ < 8) h.Runtime.Advance();
                s.Check("asking brings the same menu back", h.Runtime.ChoicePending && h.Runtime.CurrentNode == menu,
                        h.Runtime.CurrentNode == null ? "none" : h.Runtime.CurrentNode.id);
                s.Check("asking does not spend the next beat", !HasBacklogText(h.Runtime, EpilogueLine),
                        "the scene moved on behind the answer");

                h.Runtime.Choose(0);
                guard = 0;
                while (!h.Runtime.ChoicePending && !h.Runtime.AtEndOfAct && guard++ < 8) h.Runtime.Advance();
                s.Check("asking twice stacks one return, not two", h.Runtime.ChoicePending && h.Runtime.CurrentNode == menu,
                        h.Runtime.CurrentNode == null ? "none" : h.Runtime.CurrentNode.id);

                h.Runtime.Choose(1);
                guard = 0;
                while (!h.Runtime.ChoicePending && !h.Runtime.AtEndOfAct && guard++ < 12) h.Runtime.Advance();
                s.Check("an action moves the scene on", HasBacklogText(h.Runtime, EpilogueLine),
                        "the ending never played");
                s.Check("the menu never comes back after the scene moved", !h.Runtime.ChoicePending && h.Runtime.AtEndOfAct,
                        "pending " + h.Runtime.ChoicePending + ", ended " + h.Runtime.AtEndOfAct);
            }
            return s;
        }

        // ------------------------------------------------------------------ choice semantics

        /// <summary>
        /// What an option does to the flow is decided in one order and nowhere else: the author's bracket in the
        /// source, then the Menu Binder, then the Editor's question rule, then silence. The brackets are metadata
        /// and never reach the player; the badge comes from the same closed dictionary the icons draw from.
        /// </summary>
        static Suite ChoiceSemantics()
        {
            var s = new Suite("Choice semantics (brackets, flows, badges)");

            var res = VNMarkdownParser.Parse(MarkerSource, "act1", "memory:markers.md");
            var menu = FirstMenu(res);
            s.Check("the bracketed menu parsed", menu != null && menu.options != null && menu.options.Count == 8,
                    menu == null ? "no menu" : menu.options == null ? "null options" : Num(menu.options.Count));
            if (menu == null || menu.options == null || menu.options.Count < 8) return s;
            var o = menu.options;

            // 1. the bracket is cut off the words the player reads, and the case of the letter does not matter.
            s.Check("the bracket is metadata, not wording", o[0].label == "Что вы мне ввели?" && o[0].marker == "return",
                    o[0].label);
            s.Check("a capital letter does not hide a marker", o[1].label == "Забрать сканер." && o[1].flow == "return",
                    o[1].label + " / " + (o[1].flow ?? "(none)"));
            s.Check("the cut label is what the ladder matched", o[0].resolved && o[1].resolved,
                    o[0].matchMode + " / " + o[1].matchMode);

            // 2. the author can silence the rule on one option, and the report has to say so.
            s.Check("(продолжить) on a question is a step", !o[3].returnsToMenu && o[3].flow == "advance",
                    o[3].flow ?? "(none)");
            s.Check("that override is listed for the author", res.QuestionButAdvance.Contains(o[3].id),
                    Num(res.QuestionButAdvance.Count));
            s.Check("a marked step is not counted as the rule's guess", !res.RuleReturned.Contains(o[3].id),
                    "the bracket was credited to the machine");

            // 3. a word outside the vocabulary is never swallowed.
            s.Check("an unknown bracket stays on screen", o[4].label.EndsWith("(подождать)", StringComparison.Ordinal) &&
                    string.IsNullOrEmpty(o[4].marker), o[4].label);
            s.Check("an unknown bracket is reported", HasCode(res, "CHOICE_MARKER_UNKNOWN") &&
                    res.UnknownMarkerWords.Contains("подождать"), Num(res.UnknownMarkerWords.Count));

            // 4. the way back is not a route: it owes the ladder nothing and it closes the list.
            s.Check("(назад) closes this list", o[5].backToParent && o[5].flow == "back", o[5].flow ?? "(none)");
            s.Check("a back option is not an unresolved route", o[5].resolved && o[5].matchMode == "exit" &&
                    string.IsNullOrEmpty(o[5].targetBranchId), o[5].matchMode + " -> " + o[5].targetBranchId);
            s.Check("and the ladder reported nothing", CountCode(res, "MENU_UNRESOLVED") == 0,
                    Num(CountCode(res, "MENU_UNRESOLVED")) + " option(s) left without a branch");

            // 5. the question rule: what it reads, it does - and says so in the report.
            s.Check("a bare question hands the menu back", o[6].flow == "return" && o[6].returnsToMenu,
                    o[6].flow ?? "(none)");
            s.Check("a bare statement stays a step", o[7].flow == "advance" && !o[7].returnsToMenu, o[7].flow ?? "(none)");
            s.Check("the rule signed for both of them", res.RuleReturned.Contains(o[6].id) &&
                    res.RuleReturned.Contains(o[4].id) && !res.RuleReturned.Contains(o[7].id),
                    Num(res.RuleReturned.Count));
            s.Check("the author signed for the rest", res.MarkedOptions == 5 && res.BackOptions == 1,
                    Num(res.MarkedOptions) + " / " + Num(res.BackOptions));

            // 6. every option carries a badge the icon table can actually draw.
            var badgeless = string.Empty;
            for (var i = 0; i < o.Count; i++)
                if (!VNChoiceSemantics.IsToneBadge(o[i].badge)) { badgeless = o[i].id + " = " + (o[i].badge ?? "(null)"); break; }
            s.Check("every option carries a drawable badge", badgeless.Length == 0, badgeless);
            s.Check("a question reads as a question", o[6].badge == "speech", o[6].badge ?? "(null)");
            s.Check("hands-on is hands-on", o[1].badge == "hand", o[1].badge ?? "(null)");

            // 7. the tiers underneath: the switch, the inherited tick, and the binder overruling the rule.
            var ruleOff = FirstMenu(VNMarkdownParser.Parse(MarkerSource, "act1", "memory:markers.md", null, false)).options;
            s.Check("with the rule off a question steps", ruleOff[6].flow == "advance" && ruleOff[4].flow == "advance",
                    ruleOff[6].flow ?? "(none)");
            s.Check("a bracket survives the rule being off", ruleOff[0].flow == "return" && ruleOff[3].flow == "advance",
                    ruleOff[0].flow ?? "(none)");

            var tick = new VNMenuBindingFile { actId = "act1" };
            tick.GetOrAdd(o[7].id).returnsToMenu = true;
            var inherited = FirstMenu(VNMarkdownParser.Parse(MarkerSource, "act1", "memory:markers.md", tick, false)).options;
            s.Check("an older question tick still returns with the rule off", inherited[7].flow == "return" &&
                    inherited[7].returnsToMenu, inherited[7].flow ?? "(none)");

            var binder = new VNMenuBindingFile { actId = "act1" };
            binder.GetOrAdd(o[6].id).flow = "advance";
            binder.GetOrAdd(o[0].id).flow = "advance";
            var over = FirstMenu(VNMarkdownParser.Parse(MarkerSource, "act1", "memory:markers.md", binder));
            s.Check("the binder overrules the rule", over.options[6].flow == "advance", over.options[6].flow ?? "(none)");
            s.Check("but not the author's bracket", over.options[0].flow == "return", over.options[0].flow ?? "(none)");

            // 8. an act written before any of this existed still answers, through the bool it stored.
            s.Check("a stored act answers through the legacy bool",
                    VNChoiceSemantics.FlowOrDefault(null, true) == "return" &&
                    VNChoiceSemantics.FlowOrDefault(string.Empty, false) == "advance", "FlowOrDefault drifted");
            s.Check("the corner mark follows the flow", VNChoiceSemantics.CornerOf("submenu", false) == "submenu" &&
                    VNChoiceSemantics.CornerOf("advance", false) == string.Empty &&
                    VNChoiceSemantics.CornerOf(string.Empty, true) == "return", "corner table");

            // 9. the walk the whole feature exists for: a sub-list, an answer, and the way back.
            var nested = VNMarkdownParser.Parse(SubmenuSource, "act1", "memory:nested.md");
            var outer = FirstMenu(nested);
            s.Check("the outer menu parsed with a sub-list", outer != null && outer.options.Count == 2 &&
                    outer.options[0].flow == "submenu" && outer.options[0].returnsToMenu,
                    outer == null ? "no menu" : Num(outer.options.Count));
            if (outer == null || outer.options == null || outer.options.Count < 2) return s;

            using (var h = new Headless(nested.Registry))
            {
                h.Runtime.StartAct();
                s.Check("the scene stops on the outer list", h.Runtime.ChoicePending && h.Runtime.CurrentNode == outer,
                        h.Runtime.CurrentNode == null ? "none" : h.Runtime.CurrentNode.id);

                h.Runtime.Choose(0);
                var guard = 0;
                while (!h.Runtime.ChoicePending && !h.Runtime.AtEndOfAct && guard++ < 8) h.Runtime.Advance();
                var inner = h.Runtime.CurrentNode;
                s.Check("the sub-list opened", h.Runtime.ChoicePending && inner != null && !ReferenceEquals(inner, outer),
                    inner == null ? "none" : inner.id);
                if (inner == null || inner.options == null || inner.options.Count < 2) return s;
                var backId = string.Empty;
                for (var i = 0; i < inner.options.Count; i++)
                    if (inner.options[i].backToParent) backId = inner.options[i].id;
                s.Check("the sub-list carries exactly one way back",
                        CountBack(inner) == 1 && backId.Length > 0, Num(CountBack(inner)));
                // The tiles are drawn from the enabled list the engine hands the view, so that list is the only
                // honest place to ask whether the way back is offered or greyed out.
                s.Check("every option of the sub-list reaches the player live",
                        ReferenceEquals(h.View.LastChoicesMenu, inner) &&
                        h.View.LastChoicesEnabled.Count == inner.options.Count &&
                        !h.View.LastChoicesEnabled.Contains(false),
                        h.View.LastChoicesEnabled.Count + " flag(s) for " + Num(inner.options.Count) + " option(s)");

                h.Runtime.Choose(0);
                guard = 0;
                while (!h.Runtime.ChoicePending && !h.Runtime.AtEndOfAct && guard++ < 8) h.Runtime.Advance();
                s.Check("an inner question hands the inner list back",
                        h.Runtime.ChoicePending && ReferenceEquals(h.Runtime.CurrentNode, inner),
                        h.Runtime.CurrentNode == null ? "none" : h.Runtime.CurrentNode.id);

                h.Runtime.Choose(1);
                guard = 0;
                while (!h.Runtime.ChoicePending && !h.Runtime.AtEndOfAct && guard++ < 8) h.Runtime.Advance();
                s.Check("back closes the sub-list and lands on the outer one",
                        h.Runtime.ChoicePending && ReferenceEquals(h.Runtime.CurrentNode, outer),
                        h.Runtime.CurrentNode == null ? "none" : h.Runtime.CurrentNode.id);
                s.Check("backing out spends the entry it was given, it does not stack another",
                        h.Runtime.ResumeBranchId == null, "resume is " + (h.Runtime.ResumeBranchId ?? "(none)"));
                s.Check("an answer is a decision, backing out is not",
                        TookOption(h.Runtime, inner.options[0].id) && !TookOption(h.Runtime, backId),
                        "the ledger counts the way back as a choice");
                s.Check("and the answer the player read stayed in the journal",
                        HasBacklogText(h.Runtime, SubmenuAnswer), "the answer never reached the backlog");
            }
            return s;
        }

        /// <summary>Options of one menu that only close it.</summary>
        static int CountBack(VNNode menu)
        {
            var n = 0;
            if (menu == null || menu.options == null) return 0;
            for (var i = 0; i < menu.options.Count; i++)
                if (menu.options[i] != null && menu.options[i].backToParent) n++;
            return n;
        }

        /// <summary>True when the decision ledger carries this option id.</summary>
        static bool TookOption(VNRuntime runtime, string optionId)
        {
            var choices = runtime != null && runtime.Flags != null ? runtime.Flags.Choices : null;
            if (choices == null || string.IsNullOrEmpty(optionId)) return false;
            for (var i = 0; i < choices.Count; i++)
                if (choices[i] != null && choices[i].optionId == optionId) return true;
            return false;
        }

        // ------------------------------------------------------------------ choice icons

        /// <summary>Keys a player could never be shown: a flow without a mark, a language, an old guess.</summary>
        static readonly string[] UndrawableKeys = { "advance", "question", "vopros", "flirt", "hint", "check", "arrow", "none" };

        /// <summary>
        /// The glyph pass of round 11.11. Every key the closed vocabulary names has to draw, has to draw
        /// something that is neither an empty plate nor a filled one, and has to land in the tile without
        /// covering the words. The art pass comes later; until it does, this is all a menu has to be read by.
        /// </summary>
        static Suite ChoiceIcons()
        {
            var s = new Suite("Choice icons (prototype glyphs)");

            var keys = new List<string>();
            for (var i = 0; i < VNChoiceSemantics.ToneBadges.Length; i++) keys.Add(VNChoiceSemantics.ToneBadges[i]);
            for (var i = 0; i < VNChoiceSemantics.CornerMarks.Length; i++) keys.Add(VNChoiceSemantics.CornerMarks[i]);

            // 1. the drawing table covers the vocabulary, and each key answers through its own door.
            var missing = string.Empty;
            var sprites = new Dictionary<string, Sprite>(StringComparer.Ordinal);
            for (var i = 0; i < keys.Count; i++)
            {
                var k = keys[i];
                if (!UiIcons.Draws(k)) { missing += k + " "; continue; }
                var sp = VNChoiceSemantics.IsToneBadge(k) ? UiIcons.Tone(k) : UiIcons.Corner(k);
                if (sp == null) { missing += k + "(null) "; continue; }
                sprites[k] = sp;
            }
            s.Check("every badge and every mark the vocabulary names is drawn",
                    missing.Length == 0 && sprites.Count == keys.Count,
                    missing + Num(sprites.Count) + " of " + Num(keys.Count));

            // 2. a routine that quietly draws nothing is worse than no icon: the slot reads as a promise kept.
            var blank = string.Empty;
            var oversized = string.Empty;
            var wrongPlate = string.Empty;
            foreach (var kv in sprites)
            {
                var t = kv.Value.texture;
                if (t == null || t.width != UiIcons.PixelSize || t.height != UiIcons.PixelSize)
                {
                    wrongPlate += kv.Key + " ";
                    continue;
                }
                var ink = InkPercent(kv.Value);
                if (ink < 1) blank += kv.Key + " " + Num(ink) + "%, ";
                else if (ink > 95) oversized += kv.Key + " " + Num(ink) + "%, ";
            }
            s.Check("every glyph is rasterised on the square drawing grid", wrongPlate.Length == 0,
                    wrongPlate + Num(UiIcons.PixelSize) + " px");
            s.Check("no glyph paints an empty plate", blank.Length == 0, blank);
            s.Check("no glyph paints a filled plate", oversized.Length == 0, oversized);

            // 3. one plate per key: a menu of ten rows must not build ten hearts.
            s.Check("a key is rasterised once and shared after that",
                    ReferenceEquals(UiIcons.Tone("heart"), UiIcons.Tone("heart")) &&
                    ReferenceEquals(UiIcons.Corner("return"), UiIcons.Corner("return")), "two plates for one glyph");

            // 4. the closed set is closed: an unknown key leaves the tile clean instead of promising wrongly.
            var leak = string.Empty;
            for (var i = 0; i < UndrawableKeys.Length; i++)
            {
                var k = UndrawableKeys[i];
                if (UiIcons.Draws(k) || UiIcons.Tone(k) != null || UiIcons.Corner(k) != null) leak += k + " ";
            }
            s.Check("a key outside the vocabulary draws nothing", leak.Length == 0, leak);
            s.Check("an empty key draws nothing", UiIcons.Tone(null) == null && UiIcons.Tone(string.Empty) == null &&
                    UiIcons.Corner(null) == null && UiIcons.Corner(string.Empty) == null && !UiIcons.Draws(null) &&
                    !UiIcons.Draws(string.Empty), "an empty key painted something");

            // 5. an act imported before the flow keys existed still gets its mark, through the legacy bool.
            s.Check("the legacy bool reaches the same corner",
                    UiIcons.CornerOf(null, true) == UiIcons.Corner("return") &&
                    UiIcons.CornerOf(string.Empty, false) == null &&
                    UiIcons.CornerOf("submenu", false) == UiIcons.Corner("submenu"), "CornerOf drifted");

            // 6. the live tile: what the option says and what the row draws must be one and the same object.
            var menu = FirstMenu(VNMarkdownParser.Parse(MarkerSource, "act1", "memory:icons.md"));
            if (menu == null || menu.options == null || menu.options.Count < 8)
            {
                s.Check("the bracketed menu parsed", false, menu == null ? "no menu" : "too few options");
                return s;
            }

            var canvasGo = new GameObject("selftest_icons", typeof(RectTransform), typeof(Canvas));
            ChoiceScreen screen = null;
            try
            {
                var canvas = canvasGo.GetComponent<RectTransform>();
                canvas.sizeDelta = new Vector2(1920f, 1080f);
                screen = ChoiceScreen.Mount(canvas);
                screen.Show(menu, null, null);

                var tones = ImagesNamed(screen.transform, "Tone");
                var corners = ImagesNamed(screen.transform, "Corner");
                var captions = RectsNamed(screen.transform, "Label");
                s.Check("the list built one glyph pair per option",
                        screen.IsOpen && screen.Count == menu.options.Count && tones.Count == screen.Count &&
                        corners.Count == screen.Count && captions.Count == screen.Count,
                        Num(tones.Count) + " + " + Num(corners.Count) + " for " + Num(screen.Count) + " rows");
                if (tones.Count != screen.Count || corners.Count != screen.Count || captions.Count != screen.Count)
                    return s;

                var wrongTile = string.Empty;
                for (var i = 0; i < screen.Count && i < menu.options.Count; i++)
                {
                    var o = menu.options[i];
                    var wantTone = UiIcons.Tone(o.badge);
                    var wantCorner = UiIcons.CornerOf(o.flow, o.returnsToMenu);
                    if (tones[i].sprite != wantTone || tones[i].enabled != (wantTone != null))
                        wrongTile += o.id + " tone ";
                    if (corners[i].sprite != wantCorner || corners[i].enabled != (wantCorner != null))
                        wrongTile += o.id + " corner ";
                }
                s.Check("every tile draws what its own option says", wrongTile.Length == 0, wrongTile);

                s.Check("a question offers the list again", corners[0].sprite == UiIcons.Corner("return") &&
                        corners[0].enabled, corners[0].sprite == null ? "(none)" : corners[0].sprite.name);
                s.Check("a step forward carries no mark and shows no slot",
                        corners[2].sprite == null && !corners[2].enabled, corners[2].sprite == null ? "clean" : corners[2].sprite.name);
                s.Check("the way back looks like the way back",
                        corners[5].sprite == UiIcons.Corner("back") && corners[5].enabled,
                        corners[5].sprite == null ? "(none)" : corners[5].sprite.name);

                // 7. the glyphs may not sit on the words the player is reading.
                var cell = tones[0].rectTransform.parent as RectTransform;
                var cellR = LocalRect(cell, cell);
                var toneR = LocalRect(tones[0].rectTransform, cell);
                var cornerR = LocalRect(corners[0].rectTransform, cell);
                var labelR = LocalRect(captions[0], cell);
                s.Check("the row is wide enough for the layout to mean anything", cellR.width > 600f,
                        Num((int)cellR.width) + " px");
                s.Check("the badge sits left of the caption, not on it", toneR.xMax <= labelR.xMin + 0.6f,
                        Num((int)toneR.xMax) + " against " + Num((int)labelR.xMin));
                s.Check("the mark sits right of the caption", labelR.xMax <= cornerR.xMin + 0.6f,
                        Num((int)labelR.xMax) + " against " + Num((int)cornerR.xMin));
                s.Check("the caption keeps most of the row", labelR.width > 0.5f * cellR.width, Num((int)labelR.width));
                s.Check("both glyphs live inside the row",
                        toneR.xMin >= cellR.xMin - 0.5f && cornerR.xMax <= cellR.xMax + 0.5f,
                        Num((int)toneR.xMin) + " .. " + Num((int)cornerR.xMax));
            }
            catch (Exception e)
            {
                s.Check("the mounted list survived", false, e.GetType().Name + ": " + e.Message);
            }
            finally
            {
                if (screen != null) UnityEngine.Object.DestroyImmediate(screen.gameObject);
                UnityEngine.Object.DestroyImmediate(canvasGo);
            }
            return s;
        }

        /// <summary>
        /// Task 99. The editor's screenshot showed a menu of eight answers painted straight through the HUD strip
        /// and off the top of the screen. The cause was arithmetic, not taste: the list grew upward from a fixed
        /// floor of 506 and had no ceiling at all, while eight comfortable rows need 596 px and the reference
        /// screen leaves 426 above that floor. Three things changed - the reading box lends its spare height while
        /// a question is up, the band is now bounded by the HUD strip and scrolls when the rows no longer fit, and
        /// the focused row is dragged back into sight. This suite pins all three, because none of them is visible
        /// to a check that only counts nodes.
        /// </summary>
        static Suite ChoiceLayout()
        {
            var s = new Suite("Choice layout");

            // 1. the arithmetic first, with no canvas in the way. On the reference screen the band runs from the
            //    shrunken box (262) to just under the HUD strip (1080 - 156), which is 662 px of room.
            var floor = DialogueScreen.PanelBottom + DialogueScreen.ModalPanelMinHeight + DialogueScreen.HintGap +
                        DialogueScreen.ChoicesHintHeight + DialogueScreen.ChoicesHintGap;
            var room = UiStyle.ReferenceHeight - ChoiceScreen.HudReserved - floor;
            s.Check("a bounded band is what the reference screen actually has",
                    floor == 262f && Mathf.Abs(room - 662f) <= 1f,
                    Num(floor) + " .. " + Num(UiStyle.ReferenceHeight - ChoiceScreen.HudReserved) +
                    " = " + Num((int)room));

            var eight = ChoiceScreen.RowFit(8, room);
            s.Check("eight answers keep the comfortable row and stay inside the band",
                    Mathf.Abs(eight.x - UiStyle.ButtonHeight) < 0.5f && 8f * eight.x + 7f * eight.y <= room + 0.5f,
                    Num(eight.x) + " px, " + Num((int)(8f * eight.x + 7f * eight.y)) + " of " + Num((int)room));
            // The widest menu Act I really has. At the old floor of 506 ten rows needed 746 px in 426.
            var ten = ChoiceScreen.RowFit(10, room);
            s.Check("ten answers fit once the box has lent its height",
                    ten.x >= UIBuilder.MinTouchSize - 0.01f && ten.x < UiStyle.ButtonHeight &&
                    10f * ten.x + 9f * ten.y <= room + 0.5f,
                    Num(ten.x) + " px, " + Num((int)(10f * ten.x + 9f * ten.y)) + " of " + Num((int)room));
            var many = ChoiceScreen.RowFit(30, room);
            s.Check("a row never goes under the touch floor - such a list scrolls instead",
                    Mathf.Abs(many.x - UIBuilder.MinTouchSize) < 0.01f && 30f * many.x + 29f * many.y > room,
                    Num(many.x) + " px needs " + Num((int)(30f * many.x + 29f * many.y)));

            // 2. the live stack: the box gives, the list takes, and every row lands between the two edges.
            //    A self-test canvas has no Game view to agree with, so the scaler is pinned to match one - "fit the
            //    height" - which makes the canvas exactly 1080 units tall whatever window the editor happens to have.
            var canvasGo = new GameObject("selftest_choice_layout", typeof(RectTransform), typeof(Canvas));
            ChoiceScreen screen = null;
            DialogueScreen dialogue = null;
            GameObject borrowedCanvas = null;
            try
            {
                var canvas = canvasGo.GetComponent<RectTransform>();
                canvas.sizeDelta = new Vector2(1920f, 1080f);
                var scaler = canvasGo.AddComponent<UnityEngine.UI.CanvasScaler>();
                scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(UiStyle.ReferenceWidth, UiStyle.ReferenceHeight);
                scaler.screenMatchMode = UnityEngine.UI.CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
                scaler.matchWidthOrHeight = 1f;

                // Mounting the HUD asks UIBuilder for its canvas; only a canvas this suite brought into the world
                // is taken back out of it again.
                var canvasBefore = GameObject.Find(UIBuilder.CanvasName);
                dialogue = DialogueScreen.Mount(canvas);
                screen = ChoiceScreen.Mount(canvas);
                if (canvasBefore == null) borrowedCanvas = GameObject.Find(UIBuilder.CanvasName);

                var hookCalls = new List<string>();
                screen.ModalHook = on =>
                {
                    hookCalls.Add(on ? "open" : "close");
                    if (dialogue != null) dialogue.SetChoiceMode(on);
                };
                // Bound exactly the way GameBootstrap binds them: the hook lets the box shrink, and the box hands
                // its new top edge back to the list through Dialogue.Choices.
                dialogue.Choices = screen;
                screen.SetChooser(index => { });

                var line = new VNNode
                {
                    id = "act1.menu.layout", kind = VNNodeKind.Menu, speaker = "IRENA",
                    role = VNSpeakerRole.Character, text = "Что делаете Вы?",
                    menuPrompt = "Что делаете Вы?"
                };
                line.options = MenuOptions(10);
                dialogue.Render(new VNRenderContext
                {
                    node = line, text = line.text, role = line.role, mode = VNRunMode.Manual
                });
                var wholePanel = PanelHeightOf(dialogue);
                screen.Show(line, null, null);
                var lentPanel = PanelHeightOf(dialogue);

                s.Check("the same seam the bootstrap binds is the one the screens use",
                        hookCalls.Count == 1 && hookCalls[0] == "open", string.Join(",", hookCalls.ToArray()));
                s.Check("a question makes the reading box give up its spare height",
                        wholePanel == DialogueScreen.PanelHeight && lentPanel < wholePanel &&
                        Mathf.Abs(lentPanel - DialogueScreen.ModalPanelMinHeight) <= 1f,
                        Num(wholePanel) + " -> " + Num(lentPanel));
                s.Check("the list starts where the box leaves off",
                        Mathf.Abs(screen.BandBottom - dialogue.ChoiceListBottom) <= 1f &&
                        screen.BandBottom < ChoiceScreen.ListBottom,
                        Num(screen.BandBottom) + " against " + Num(dialogue.ChoiceListBottom));
                s.Check("the band stops under the HUD strip, whatever the window",
                        Mathf.Abs(screen.BandTop - (UiStyle.ReferenceHeight - ChoiceScreen.HudReserved)) <= 1f,
                        Num(screen.BandTop));

                var content = screen.Content;
                var outside = string.Empty;
                var thin = string.Empty;
                var rootRt = screen.transform as RectTransform;
                if (content == null || content.childCount != 10)
                {
                    s.Check("ten rows built", false, content == null ? "no content" : Num(content.childCount));
                    return s;
                }
                for (var i = 0; i < content.childCount; i++)
                {
                    var row = content.GetChild(i) as RectTransform;
                    if (row == null || !row.gameObject.activeSelf) { outside += "row" + i + " missing "; continue; }
                    var r = LocalRect(row, rootRt);
                    // Root space has its origin in the middle of the canvas; the band's edges are measured from
                    // its bottom edge, so half the canvas height is the offset between the two.
                    var lo = screen.BandBottom - rootRt.rect.height * 0.5f;
                    var hi = screen.BandTop - rootRt.rect.height * 0.5f;
                    if (r.yMin < lo - 1f || r.yMax > hi + 1f) outside += "row" + (i + 1) + " ";
                    if (r.height < UIBuilder.MinTouchSize - 0.5f) thin += "row" + (i + 1) + " ";
                }
                s.Check("every one of the ten rows lies inside the band", outside.Length == 0, outside);
                s.Check("no row is thinner than a finger", thin.Length == 0, thin);

                // 3. the box takes its height back the moment an answer is taken.
                screen.Hide();
                var backPanel = PanelHeightOf(dialogue);
                s.Check("closing hands the height back and fires the hook once more",
                        hookCalls.Count == 2 && hookCalls[1] == "close" &&
                        Mathf.Abs(backPanel - DialogueScreen.PanelHeight) <= 1f,
                        Num(backPanel) + ", " + string.Join(",", hookCalls.ToArray()));

                // 4. past the capacity the list scrolls instead of climbing out of the screen, and the focus is
                //    dragged back into sight - otherwise the arrow keys choose a row nobody can see.
                var longMenu = new VNNode
                {
                    id = "act1.menu.long", kind = VNNodeKind.Menu, text = "Что делаете Вы?",
                    menuPrompt = "Что делаете Вы?"
                };
                longMenu.options = MenuOptions(30);
                screen.Show(longMenu, null, null);
                var view = screen.Scroll != null ? screen.Scroll.viewport : null;
                var tall = screen.Content != null && view != null &&
                           screen.Content.rect.height > view.rect.height + 1f;
                s.Check("thirty rows overflow the band instead of the screen", tall,
                        screen.Content == null || view == null
                            ? "no scroll list"
                            : Num(screen.Content.rect.height) + " in " + Num(view.rect.height));
                if (tall)
                {
                    screen.SetFocus(29);
                    var lastRow = screen.Content.GetChild(29) as RectTransform;
                    var inView = LocalRect(lastRow, view);
                    s.Check("the focused last row is dragged into sight",
                            lastRow != null && inView.yMin >= view.rect.yMin - 1f &&
                            inView.yMax <= view.rect.yMax + 1f,
                            Num(inView.yMin) + " .. " + Num(inView.yMax) + " in " +
                            Num(view.rect.yMin) + " .. " + Num(view.rect.yMax));
                    s.Check("the list really moved: the first row is now out of sight above",
                            LocalRect(screen.Content.GetChild(0) as RectTransform, view).yMin > view.rect.yMax - 1f,
                            Num(LocalRect(screen.Content.GetChild(0) as RectTransform, view).yMin));
                }
                screen.Hide();
            }
            catch (Exception e)
            {
                s.Check("the bounded list survived", false, e.GetType().Name + ": " + e.Message);
            }
            finally
            {
                if (screen != null) UnityEngine.Object.DestroyImmediate(screen.gameObject);
                if (dialogue != null) UnityEngine.Object.DestroyImmediate(dialogue.gameObject);
                if (borrowedCanvas != null) UnityEngine.Object.DestroyImmediate(borrowedCanvas);
                UnityEngine.Object.DestroyImmediate(canvasGo);
            }
            return s;
        }

        /// <summary>Height of the reading box as it is anchored right now, in canvas units.</summary>
        static float PanelHeightOf(DialogueScreen screen)
        {
            if (screen == null) return -1f;
            var found = screen.transform.Find("DialoguePanel");
            var rt = found as RectTransform;
            return rt == null ? -1f : rt.rect.height;
        }

        /// <summary>A menu of <paramref name="count"/> ordinary options - the shape the list has to lay out.</summary>
        static List<VNMenuOption> MenuOptions(int count)
        {
            var options = new List<VNMenuOption>();
            for (var i = 0; i < count; i++)
                options.Add(new VNMenuOption
                {
                    id = "opt" + (i + 1),
                    label = "Вариант " + (i + 1) + ": достаточно длинная строка, чтобы проверка высоты строки была честной.",
                    targetBranchId = "b" + (i + 1),
                    resolved = true,
                    flow = "return",
                    badge = "speech"
                });
            return options;
        }

        /// <summary>How much of its plate a glyph paints, in percent. Zero means the routine drew nothing.</summary>
        static int InkPercent(Sprite sprite)
        {
            var tex = sprite != null ? sprite.texture : null;
            if (tex == null) return -1;
            var px = tex.GetPixels32();
            var ink = 0;
            for (var i = 0; i < px.Length; i++) if (px[i].a > 8) ink++;
            return (int)Math.Round(100.0 * ink / px.Length);
        }

        /// <summary>Glyph slots in creation order - the tiles are built lazily, so the count is a fact to check.</summary>
        static List<Image> ImagesNamed(Component root, string name)
        {
            var list = new List<Image>();
            var all = root.GetComponentsInChildren<Image>(true);
            for (var i = 0; i < all.Length; i++)
                if (all[i] != null && all[i].name == name) list.Add(all[i]);
            return list;
        }

        /// <summary>The same for any child rect, captions included.</summary>
        static List<RectTransform> RectsNamed(Component root, string name)
        {
            var list = new List<RectTransform>();
            var all = root.GetComponentsInChildren<RectTransform>(true);
            for (var i = 0; i < all.Length; i++)
                if (all[i] != null && all[i].name == name) list.Add(all[i]);
            return list;
        }

        /// <summary>Bounding box of one rect measured in another rect's local space.</summary>
        static Rect LocalRect(RectTransform self, RectTransform space)
        {
            if (self == null || space == null) return new Rect(0f, 0f, -1f, -1f);
            var corners = new Vector3[4];
            self.GetWorldCorners(corners);
            var min = new Vector2(float.MaxValue, float.MaxValue);
            var max = new Vector2(float.MinValue, float.MinValue);
            for (var i = 0; i < 4; i++)
            {
                var p = space.InverseTransformPoint(corners[i]);
                min = Vector2.Min(min, new Vector2(p.x, p.y));
                max = Vector2.Max(max, new Vector2(p.x, p.y));
            }
            return new Rect(min.x, min.y, max.x - min.x, max.y - min.y);
        }

        const string MarkerSource =
            "## Сцена со скобками\n" +
            "\n" +
            "**Что делаете Вы:**\n" +
            "\n" +
            "- Что вы мне ввели? (вопрос)\n" +
            "- Забрать сканер. (Опционально)\n" +
            "- Идти в восточный сектор. (продолжить)\n" +
            "- Это что-то тебе говорит? (продолжить)\n" +
            "- Спросить ещё раз (подождать)\n" +
            "- Назад (назад)\n" +
            "- Про срок?\n" +
            "- Промолчать\n" +
            "\n" +
            "---\n" +
            "\n" +
            "### Что вы мне ввели\n" +
            "\n" +
            "Ирена: \"Седативное.\"\n" +
            "\n" +
            "---\n" +
            "\n" +
            "### Забрать сканер\n" +
            "\n" +
            "Ирена: \"Сканер у тебя.\"\n" +
            "\n" +
            "---\n" +
            "\n" +
            "### Идти в восточный сектор\n" +
            "\n" +
            "Ирена: \"Восточный сектор.\"\n" +
            "\n" +
            "---\n" +
            "\n" +
            "### Это что-то тебе говорит\n" +
            "\n" +
            "Ирена: \"Нет.\"\n" +
            "\n" +
            "---\n" +
            "\n" +
            "### Спросить ещё раз\n" +
            "\n" +
            "Ирена: \"Я уже ответила.\"\n" +
            "\n" +
            "---\n" +
            "\n" +
            "### Про срок\n" +
            "\n" +
            "Ирена: \"Четыре часа.\"\n" +
            "\n" +
            "---\n" +
            "\n" +
            "### Промолчать\n" +
            "\n" +
            "Ирена: \"Ты промолчал.\"\n" +
            "\n" +
            "---\n" +
            "\n" +
            "### Эпилог\n" +
            "\n" +
            "Свет гаснет. Ни одна опция не ведёт сюда - это следующий бит сцены.\n";

        const string SubmenuAnswer = "Четыре часа";

        const string SubmenuSource =
            "## Сцена с подменю\n" +
            "\n" +
            "**Что делаете Вы:**\n" +
            "\n" +
            "- Спросить про рывок (подменю)\n" +
            "- Промолчать (продолжить)\n" +
            "\n" +
            "---\n" +
            "\n" +
            "### Спросить про рывок\n" +
            "\n" +
            "**Что делаете Вы:**\n" +
            "\n" +
            "- Про срок (вопрос)\n" +
            "- Назад (назад)\n" +
            "\n" +
            "---\n" +
            "\n" +
            "### Про срок\n" +
            "\n" +
            "Ирена: \"" + SubmenuAnswer + ", не больше.\"\n" +
            "\n" +
            "---\n" +
            "\n" +
            "### Промолчать\n" +
            "\n" +
            "Ирена: \"Ты промолчал.\"\n" +
            "\n" +
            "---\n" +
            "\n" +
            "### Эпилог\n" +
            "\n" +
            "Свет гаснет. Ни одна опция не ведёт сюда - это следующий бит сцены.\n";

        const string EpilogueLine = "Свет гаснет";

        const string MenuQuestionSource =
            "## Сцена с вопросом\n" +
            "\n" +
            "**Что делаете Вы:**\n" +
            "\n" +
            "- Спросить про рывок\n" +
            "- Промолчать\n" +
            "\n" +
            "---\n" +
            "\n" +
            "### Спросить про рывок\n" +
            "\n" +
            "Ирена: \"Ответ на вопрос.\"\n" +
            "\n" +
            "---\n" +
            "\n" +
            "### Промолчать\n" +
            "\n" +
            "Ирена: \"Ты промолчал.\"\n" +
            "\n" +
            "---\n" +
            "\n" +
            "### Эпилог\n" +
            "\n" +
            "Свет гаснет. Ни одна опция не ведёт сюда - это следующий бит сцены.\n";

        const string FirstReply = "Первый ответ";
        const string SecondReply = "Второй ответ";

        const string RepeatSource =
            "## Повторная сцена\n" +
            "\n" +
            "Ирена: \"Что ж, слушай.\"\n" +
            "\n" +
            "---\n" +
            "\n" +
            "### Спросить про рывок\n" +
            "\n" +
            "Ирена: \"Первый ответ подробно.\"\n" +
            "\n" +
            "*(Если Вы уже спрашивали её про рывок:)*\n" +
            "\n" +
            "Ирена: \"Второй ответ, короче.\"\n";

        /// <summary>Every line the engine puts on screen while it stays inside one branch, from its first entry.</summary>
        static List<string> WalkBranch(Headless h, string branchId)
        {
            var lines = new List<string>();
            h.Runtime.StartBranch(branchId);
            var guard = 0;
            while (!h.Runtime.AtEndOfAct && guard++ < 12)
            {
                var branch = h.Runtime.CurrentBranch;
                if (branch == null || branch.id != branchId) break;
                var text = h.Runtime.CurrentText;
                if (!string.IsNullOrEmpty(text)) lines.Add(text);
                if (h.Runtime.IsTyping) h.Runtime.CompleteTyping();
                h.Runtime.Advance();
            }
            return lines;
        }

        static VNNode FindNodeWithText(VNParseResult res, string needle)
        {
            for (var i = 0; i < res.AllNodes.Count; i++)
            {
                var text = res.AllNodes[i].text;
                if (text != null && text.IndexOf(needle, StringComparison.Ordinal) >= 0) return res.AllNodes[i];
            }
            return null;
        }

        static bool HasText(List<string> lines, string needle)
        {
            if (lines == null) return false;
            for (var i = 0; i < lines.Count; i++)
                if (lines[i] != null && lines[i].IndexOf(needle, StringComparison.Ordinal) >= 0) return true;
            return false;
        }

        /// <summary>Text of the most recent backlog entry, or null when nothing was remembered yet.</summary>
        static string LastBacklogText(VNRuntime runtime)
        {
            var entries = runtime != null ? runtime.Backlog : null;
            if (entries == null || entries.Count == 0) return null;
            var last = entries[entries.Count - 1];
            return last == null ? null : last.text;
        }

        /// <summary>Whether any remembered line carries the needle - what the backlog holds, not just what is on screen.</summary>
        static bool HasBacklogText(VNRuntime runtime, string needle)
        {
            var entries = runtime != null ? runtime.Backlog : null;
            if (entries == null || needle == null) return false;
            for (var i = 0; i < entries.Count; i++)
            {
                var text = entries[i] == null ? null : entries[i].text;
                if (text != null && text.IndexOf(needle, StringComparison.Ordinal) >= 0) return true;
            }
            return false;
        }

        /// <summary>ui.* literals in the runtime sources that the generated tables do not carry.</summary>
        static List<string> UndocumentedUiKeys(out int scanned)
        {
            scanned = 0;
            var found = new List<string>();
            var known = new HashSet<string>(StringComparer.Ordinal);
            foreach (var e in VNLocalizationTables.BuildEntries(null, null))
                if (e != null && !string.IsNullOrEmpty(e.Key)) known.Add(e.Key);

            var pattern = new System.Text.RegularExpressions.Regex("\"(ui\\.[A-Za-z0-9_]+(?:\\.[A-Za-z0-9_]+)*)\"");
            string root;
            try { root = Path.Combine(Application.dataPath, "Rezonance", "Runtime"); }
            catch (Exception e)
            {
                found.Add("no data path: " + e.Message);
                return found;
            }
            if (!Directory.Exists(root))
            {
                found.Add("missing folder " + root);
                return found;
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var file in Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories))
            {
                foreach (System.Text.RegularExpressions.Match m in pattern.Matches(File.ReadAllText(file)))
                {
                    var key = m.Groups[1].Value;
                    scanned++;
                    if (known.Contains(key) || !seen.Add(key)) continue;
                    found.Add(Path.GetFileName(file) + ": " + key);
                }
            }
            return found;
        }

        /// <summary>Runtime with fake collaborators, so the engine can be driven without a scene.</summary>
        sealed class Headless : IDisposable
        {
            public readonly VNRuntime Runtime;
            public readonly VNRuntimeDependencies Deps;
            public readonly FakeView View = new FakeView();
            public readonly FakeSave Save = new FakeSave();
            public readonly FakeInput Input = new FakeInput();
            public readonly FakeSettings Settings;

            public Headless(VNDataRegistry registry, VNSettings settings = null)
            {
                Settings = new FakeSettings(settings ?? new VNSettings { textSpeedCps = 0f });
                Deps = new VNRuntimeDependencies
                {
                    Registry = registry,
                    Settings = Settings,
                    Save = Save,
                    View = View,
                    Input = Input,
                    LogArea = "selftest"
                };
                Runtime = new VNRuntime(Deps);
            }

            public void Dispose()
            {
                Runtime.Dispose();
                Input.Dispose();
            }
        }

        /// <summary>View that only remembers what the engine asked it to show.</summary>
        sealed class FakeView : IVNRuntimeView
        {
            public readonly List<string> Notifies = new List<string>();
            public readonly List<VNRunMode> Modes = new List<VNRunMode>();
            public int Renders;
            public int ChoicesShown;
            public int LineTextUpdates;
            public string LastLineText;
            /// <summary>Menu and per-option availability of the last ShowChoices: what the tiles would really draw.</summary>
            public VNNode LastChoicesMenu;
            public readonly List<bool> LastChoicesEnabled = new List<bool>();

            public void Render(VNRenderContext context) { Renders++; }

            public void UpdateLineText(string text)
            {
                LineTextUpdates++;
                LastLineText = text;
            }

            public void ShowChoices(VNNode menuNode, IReadOnlyList<string> localizedLabels, IReadOnlyList<bool> enabledFlags)
            {
                ChoicesShown++;
                LastChoicesMenu = menuNode;
                LastChoicesEnabled.Clear();
                if (enabledFlags != null) LastChoicesEnabled.AddRange(enabledFlags);
            }

            public void HideChoices() { }

            public void SetRunMode(VNRunMode mode) { Modes.Add(mode); }

            public void NotifyTypingFinished() { }

            public void NotifyBusy(bool busy) { }

            public void Notify(string localizationKey)
            {
                if (!string.IsNullOrEmpty(localizationKey)) Notifies.Add(localizationKey);
            }
        }

        /// <summary>
        /// Two-language localizer with nothing on disk: every key answers "&lt;key&gt; ru" or "&lt;key&gt; en",
        /// so a language switch is testable without depending on which act lines have been translated yet.
        /// </summary>
        sealed class FakeLocalizer : ILocalizer
        {
            public event Action<VNLanguage> LanguageChanged;

            public FakeLocalizer(VNLanguage language = VNLanguage.Ru) { Language = language; }

            public VNLanguage Language { get; private set; }

            public string Get(string key) => key + " " + (Language == VNLanguage.En ? "en" : "ru");

            public bool TryGet(string key, out string text)
            {
                if (string.IsNullOrEmpty(key))
                {
                    text = null;
                    return false;
                }
                text = Get(key);
                return true;
            }

            public string SpeakerDisplayName(string speakerLabel) => speakerLabel + " " + (Language == VNLanguage.En ? "en" : "ru");

            public void SetLanguage(VNLanguage language)
            {
                if (language == Language) return;
                Language = language;
                var handler = LanguageChanged;
                if (handler != null) handler(language);
            }

            public int MissingInCurrentLanguage => 0;

            public int TotalKeys => 0;
        }

        /// <summary>Settings source that never touches the disk.</summary>
        sealed class FakeSettings : ISettingsStore        {
            public event Action<VNSettings> Changed;

            public FakeSettings(VNSettings settings)
            {
                Current = settings ?? new VNSettings();
            }

            public VNSettings Current { get; private set; }

            public void Apply(VNSettings settings)
            {
                Current = settings ?? Current;
                Changed?.Invoke(Current);
            }

            public void Save() { }

            public void Load() { }

            public void ResetToDefaults() { Apply(new VNSettings()); }
        }

        /// <summary>In-memory slots with a write counter, because the hop is judged on how little it saves.</summary>
        sealed class FakeSave : ISaveService
        {
            public readonly Dictionary<string, VNGameState> Slots = new Dictionary<string, VNGameState>(StringComparer.Ordinal);
            public int Writes;
            public bool FailNextSave;

            public string AutosaveSlotId => "autosave";

            public string QuicksaveSlotId => "quicksave";

            public void Initialize() { }

            public IReadOnlyList<SaveSlotInfo> ListSlots() => new List<SaveSlotInfo>();

            public IReadOnlyList<SaveSlotInfo> ListSlots(bool includeAutosaveHistory) => ListSlots();

            public bool Save(string slotId, VNGameState state)
            {
                Writes++;
                if (FailNextSave) return false;
                if (slotId != null) Slots[slotId] = state;
                return true;
            }

            public bool TryLoad(string slotId, out VNGameState state)
            {
                state = null;
                return slotId != null && Slots.TryGetValue(slotId, out state);
            }

            public bool Exists(string slotId) => slotId != null && Slots.ContainsKey(slotId);

            public bool Delete(string slotId) => slotId != null && Slots.Remove(slotId);

            public SaveSlotInfo Describe(string slotId) => null;
        }

        /// <summary>
        /// Input that hands the runtime exactly what it is given: suppression is VNInput's job and is checked
        /// separately, so a test of the runtime guard needs the command to arrive even under a modal.
        /// </summary>
        sealed class FakeInput : IVNInput
        {
            public event Action<VNCommand> Command;
            // IVNInput demands all three events; the runtime under test only ever listens to Command, so the
            // other two backing fields are assigned in Dispose and never read. The compiler calls that a dead
            // field, which it is not - it is part of the contract being faked.
#pragma warning disable CS0414
            public event Action<int> ChoiceSelected;
            public event Action<Vector2> PointerDelta;
#pragma warning restore CS0414

            public bool CaptureUiOnly { get; set; }

            public int ChoiceCount { get; set; }

            public bool IsEnabled { get; private set; }

            public void Enable() { IsEnabled = true; }

            public void Disable() { IsEnabled = false; }

            public void Dispose()
            {
                Command = null;
                ChoiceSelected = null;
                PointerDelta = null;
            }

            public void Raise(VNCommand command) { Command?.Invoke(command); }
        }

        // ------------------------------------------------------------------ helpers

        static string Num(long value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }

        static string Num(float value)
        {
            return value.ToString("0.###", CultureInfo.InvariantCulture);
        }

        /// <summary>Hand written condition source so the grammar tests need no runtime.</summary>
        sealed class FakeSource : IConditionSource
        {
            public readonly HashSet<string> Seen = new HashSet<string>(StringComparer.Ordinal);
            public readonly Dictionary<string, string> Flags = new Dictionary<string, string>(StringComparer.Ordinal);
            public readonly Dictionary<string, int> Chosen = new Dictionary<string, int>(StringComparer.Ordinal);

            public bool IsSeen(string nodeId) => nodeId != null && Seen.Contains(nodeId);

            public bool TryFlag(string name, out VNConditionValue value)
            {
                value = default;
                if (name == null || !Flags.TryGetValue(name, out var raw)) return false;
                if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
                {
                    value = VNConditionValue.From(number);
                    return true;
                }
                value = VNConditionValue.FromText(raw);
                return true;
            }

            public int ChosenIndex(string menuId)
            {
                return menuId != null && Chosen.TryGetValue(menuId, out var index) ? index : -1;
            }

            public bool WasChosen(string menuId) => ChosenIndex(menuId) >= 0;
        }

        /// <summary>Screen stub for router checks: it only counts the shows and hides it is given.</summary>
        sealed class FakeScreen : IVNScreen
        {
            public FakeScreen(string id)
            {
                ScreenId = id;
            }

            public string ScreenId { get; }
            public bool IsModal => true;
            public int Shown;
            public int Hidden;

            public void OnScreenShown(object payload) { Shown++; }
            public void OnScreenHidden() { Hidden++; }
        }

        /// <summary>Audio director that only remembers what it was asked to play.</summary>
        sealed class FakeAudio : IAudioDirector
        {
            public readonly List<string> Played = new List<string>();

            public void Play(VNAudioBus bus, string cueId, float fadeSeconds, bool loop)
            {
                Played.Add(bus + ":" + cueId);
            }

            public void Stop(VNAudioBus bus, float fadeSeconds) { }
            public void SetBusVolume(VNAudioBus bus, float volume01) { }
            public float GetBusVolume(VNAudioBus bus) { return 1f; }
        }

        /// <summary>One named group of checks with a running tally.</summary>
        sealed class Suite
        {
            public readonly string Name;
            public int Passed;
            public int Failed;
            public readonly List<string> Lines = new List<string>();

            public Suite(string name)
            {
                Name = name;
            }

            public void Check(string what, bool ok)
            {
                Check(what, ok, string.Empty);
            }

            public void Check(string what, bool ok, string detail)
            {
                if (ok) Passed++;
                else Failed++;
                Lines.Add((ok ? "ok   " : "FAIL ") + what + (string.IsNullOrEmpty(detail) ? string.Empty : " [" + detail + "]"));
            }
        }
    }
}
