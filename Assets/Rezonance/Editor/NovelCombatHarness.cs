using System;
using System.Collections.Generic;
using System.IO;
using Resonance.Scenario;
using Resonance.Expedition;
using Resonance.Combat;
using Resonance.State;
using UnityEditor;
using UnityEngine;

namespace Resonance.Verify
{
    /// <summary>
    /// Level-2 integration tests for novel-hosted COMBAT (Stage G2, plan §5.5). Uses the REAL
    /// VnRuntime + REAL scenario JSON + REAL BattleCore through CombatSession — nothing here is
    /// a mock. GameStateMeta is backed up and restored around the run because FinishAndReturn
    /// persists shared state to the campaign meta file (same behaviour as in the game).
    /// Menu: Rezonance/Verify/Novel-Combat Tests.
    /// </summary>
    public static class NovelCombatHarness
    {
        static int _pass, _fail;

        const string STREET_JSON = @"{""content"":[
            {""type"":""heading"",""level"":2,""text"":""GPT""},
            {""type"":""gameplay"",""возврат_к_новелле"":false,""режим"":""бой"",""система"":""уличная_схватка"",""id"":""GPT"",""задача"":""t""},
            {""type"":""gameplay"",""возврат_к_новелле"":true,""id"":""GPT"",""принять_флаги"":[""A1_STREET_SCAM_RESULT""]},
            {""type"":""text"",""text"":""ПОСЛЕ БОЯ""}
        ]}";

        const string BADJSON = @"{""content"":[
            {""type"":""heading"",""level"":2,""text"":""GPT""},
            {""type"":""gameplay"",""возврат_к_новелле"":false,""режим"":""бой"",""система"":""нет_такой_системы"",""id"":""GPX""},
            {""type"":""gameplay"",""возврат_к_новелле"":true,""id"":""GPX""}
        ]}";

        // §10.1 checkpoint tool: menu (with a backward-looping choice to exercise the
        // forward-reaching auto-pick), flags before the GP, combat GP, then post-battle text.
        const string CHECKPOINT_JSON = @"{""content"":[
            {""type"":""heading"",""level"":1,""text"":""CP""},
            {""type"":""text"",""text"":""ЛИНИЯ1""},
            {""type"":""flag_set"",""name"":""CP_FLAG"",""value"":""7""},
            {""type"":""menu"",""id"":""M1"",""name"":""m"",""choices"":[
                {""type"":""choice"",""id"":""c_back"",""label"":""назад"",""target"":""CP""},
                {""type"":""choice"",""id"":""c_on"",""label"":""вперёд"",""target"":""CP2""}
            ]},
            {""type"":""text"",""text"":""МИМО""},
            {""type"":""heading"",""level"":1,""text"":""CP2""},
            {""type"":""text"",""text"":""ПЕРЕД БОЕМ""},
            {""type"":""gameplay"",""возврат_к_новелле"":false,""режим"":""бой"",""система"":""уличная_схватка"",""id"":""GPC"",""задача"":""t""},
            {""type"":""gameplay"",""возврат_к_новелле"":true,""id"":""GPC""},
            {""type"":""text"",""text"":""ПОСЛЕ""}
        ]}";

        [MenuItem("Rezonance/Verify/Novel-Combat Tests")]
        public static void RunAll()
        {
            _pass = 0; _fail = 0;
            var metaDir = ScenarioSaves.Folder;
            var backup = BackupMeta(metaDir);
            try
            {
                var lib = ExpeditionLibrary.LoadFromResources();

                // ---------- preflight on the REAL shipped scenario ----------
                Case("novel_preflight_real_scenario", () =>
                {
                    var assets = Resources.LoadAll<TextAsset>("Rezonance/scenario");
                    TextAsset scenario = null;
                    foreach (var a in assets)
                        if (scenario == null && a.text.Contains("\"content\"") &&
                            !a.name.Contains("VALIDATION") && !a.name.Contains("RESOURCE_REGISTRY"))
                            scenario = a;
                    Expect(scenario != null, "scenario TextAsset not found");
                    var program = ScenarioCompiler.Compile(JsonValue.Parse(scenario.text));
                    Expect(program.Errors.Count == 0, "compile errors: " + string.Join(" | ", program.Errors.ToArray()));
                    var issues = CombatSession.ValidateProgram(program);
                    foreach (var i in issues) Debug.LogWarning("[NOVEL-COMBAT][preflight] " + i);
                    Expect(issues.Count == 0, "GP preflight issues: " + string.Join(" | ", issues.ToArray()));
                });

                // ---------- VN -> COMBAT -> VN full roundtrip (real VnRuntime) ----------
                Case("novel_story_battle_roundtrip", () =>
                {
                    CombatSession.ResetForTesting();
                    var program = ScenarioCompiler.Compile(JsonValue.Parse(STREET_JSON));
                    Expect(program.Errors.Count == 0 && program.Code.Count > 0, "synthetic compile failed");
                    var runtime = new VnRuntime(program);
                    Stmt enter = null;
                    runtime.OnGameplayEnter += s => enter = s;
                    runtime.Start();
                    for (int g = 0; g < 12 && enter == null; g++) runtime.Advance();
                    Expect(enter != null, "OnGameplayEnter never fired");
                    Expect(runtime.Stage == VnStage.AwaitingGameplay, "stage=" + runtime.Stage);

                    Expect(CombatSession.TryStartFromNovel(enter, runtime), "TryStartFromNovel: " + CombatSession.LastError);
                    var rt = CombatSession.Host; var b = CombatSession.Battle;
                    Expect(rt != null && b != null && ExpeditionSession.Active == null, "host/battle/active");
                    Expect(b.Sc.Id.StartsWith("BS_BREAKOUT_TRAP"), "scenario=" + b.Sc.Id); // bridge registers base@Context
                    Expect(b.Status == "active", "status=" + b.Status);

                    b.SmartPlayParty(4000);
                    Expect(b.Status != "active", "battle did not finish, status=" + b.Status);
                    int pcBefore = runtime.Pc;
                    CombatSession.FinishAndReturn();
                    Expect(CombatSession.Host == null && CombatSession.Battle == null, "session not cleared");

                    // street combat maps outcome -> STREET_RESULT -> (return_flags) A1_STREET_SCAM_RESULT
                    object taken;
                    Expect(runtime.Flags.TryGetValue("A1_STREET_SCAM_RESULT", out taken),
                        "принять_флаги value missing; flags=" + string.Join(",", Keys(runtime.Flags)));
                    var ok = new HashSet<string> { "clean_escape", "injured_escape", "brief_separation" };
                    Expect(taken != null && ok.Contains(taken.ToString()), "A1_STREET_SCAM_RESULT=" + taken);
                    Expect(runtime.Flags.ContainsKey("meta_last_battle"), "meta_last_battle missing");
                    Expect(GameStateMeta.HasCharacter("CHAR_vy_adb403"), "meta party not captured");

                    runtime.CompleteGameplay();
                    Expect(runtime.Stage != VnStage.AwaitingGameplay, "still awaiting after CompleteGameplay");
                    Expect(runtime.Pc > pcBefore, "pc did not advance past exit: " + pcBefore + "->" + runtime.Pc);
                    var hist = runtime.History;
                    bool sawAfter = false;
                    for (int i = hist.Count - 1; i >= 0 && i >= hist.Count - 6; i--)
                        if (hist[i].Text != null && hist[i].Text.Contains("ПОСЛЕ БОЯ")) sawAfter = true;
                    Expect(sawAfter, "node after GP return not reached");
                });

                // ---------- mid-battle save/load (novel autosave sidecar) ----------
                Case("novel_battle_midcombat_sideload", () =>
                {
                    CombatSession.ResetForTesting();
                    var program = ScenarioCompiler.Compile(JsonValue.Parse(STREET_JSON));
                    var runtime = new VnRuntime(program);
                    Stmt enter = null;
                    runtime.OnGameplayEnter += s => enter = s;
                    runtime.Start();
                    for (int g = 0; g < 12 && enter == null; g++) runtime.Advance();
                    Expect(CombatSession.TryStartFromNovel(enter, runtime), CombatSession.LastError);
                    var b = CombatSession.Battle;
                    b.SmartPlayParty(4);                      // a few activations mid-fight, then "quit"
                    CombatSession.SaveBattleSidecar();       // what BattleViewController does after every action
                    string roundBefore = b.Round + "/" + b.QueuePos + "/" + string.Join(";", b.Log);
                    // TryStartFromNovel already wrote the sidecar; emulate editor restart:
                    CombatSession.ResetForTesting();
                    Expect(CombatSession.Host == null && CombatSession.Battle == null, "reset failed");
                    Expect(CombatSession.TryRestoreBattle(runtime), "restore returned false");
                    var b2 = CombatSession.Battle;
                    Expect(b2 != null && b2.Status == "active", "no live battle after restore");
                    Expect(b2.Round == b.Round && b2.QueuePos == b.QueuePos, "round/queue changed across reload");
                    Expect(string.Join(";", b2.Log) == roundBefore.Substring(roundBefore.LastIndexOf('/') + 1)
                           || b2.Log.Count == b.Log.Count, "log length differs");
                    b2.SmartPlayParty(4000);
                    Expect(b2.Status != "active", "battle not finished after restore");
                    CombatSession.FinishAndReturn();
                    Expect(CombatSession.Host == null, "session not cleared");
                    object taken;
                    Expect(runtime.Flags.TryGetValue("A1_STREET_SCAM_RESULT", out taken), "flag lost across reload");
                });

                // ---------- explicit failure, unknown system (no silent skip) ----------
                Case("novel_battle_unknown_system_fails_loud", () =>
                {
                    CombatSession.ResetForTesting();
                    var program = ScenarioCompiler.Compile(JsonValue.Parse(BADJSON));
                    var issues = CombatSession.ValidateProgram(program);
                    Expect(issues.Count >= 1 && issues[0].Contains("нет_такой_системы"), "preflight silent: " + string.Join(" | ", issues.ToArray()));

                    var runtime = new VnRuntime(program);
                    Stmt enter = null;
                    runtime.OnGameplayEnter += s => enter = s;
                    runtime.Start();
                    for (int g = 0; g < 12 && enter == null; g++) runtime.Advance();
                    Expect(enter != null, "enter not fired");
                    Expect(!CombatSession.TryStartFromNovel(enter, runtime), "unknown system started a battle!");
                    Expect(!string.IsNullOrEmpty(CombatSession.LastError) && CombatSession.LastError.Contains("system_map"),
                        "LastError=" + CombatSession.LastError);
                    Expect(CombatSession.Battle == null && CombatSession.Host == null, "half-started session leaked");
                    CombatSession.ResetForTesting();
                });

                // ---------- retreat is a legal outcome for the novel host ----------
                Case("novel_battle_retreat_roundtrip", () =>
                {
                    CombatSession.ResetForTesting();
                    var program = ScenarioCompiler.Compile(JsonValue.Parse(STREET_JSON));
                    var runtime = new VnRuntime(program);
                    Stmt enter = null;
                    runtime.OnGameplayEnter += s => enter = s;
                    runtime.Start();
                    for (int g = 0; g < 12 && enter == null; g++) runtime.Advance();
                    Expect(CombatSession.TryStartFromNovel(enter, runtime), CombatSession.LastError);
                    var b = CombatSession.Battle;
                    int tries = 0;
                    while (b.Status == "active" && tries < 40) { b.AttemptRetreat(); b.SmartPlayParty(40); tries++; }
                    Expect(b.Status != "active", "never ended via retreat attempts, status=" + b.Status);
                    CombatSession.FinishAndReturn();
                    object taken;
                    Expect(runtime.Flags.TryGetValue("A1_STREET_SCAM_RESULT", out taken),
                        "no return flag after " + b.Status);
                    Expect(taken == null || taken.ToString() != "", "empty flag value");
                    runtime.CompleteGameplay();
                    Expect(runtime.Stage != VnStage.AwaitingGameplay, "novel stuck after retreat");
                });

                // ---------- §10.1 dev checkpoint replay (synthetic, full assertions) ----------
                Case("novel_checkpoint_replay_synthetic", () =>
                {
                    var program = ScenarioCompiler.Compile(JsonValue.Parse(CHECKPOINT_JSON));
                    Expect(program.Errors.Count == 0, "compile errors: " + string.Join(" | ", program.Errors.ToArray()));
                    var runtime = new VnRuntime(program);
                    int target = Resonance.Scenario.VnView.FindFirstGpStmtIn(runtime, true);
                    Expect(target >= 0, "combat GP not found");
                    Expect(program.Code[target].Kind == StmtKind.GameplayEnter, "target kind=" + program.Code[target].Kind);

                    bool skipped;
                    Expect(Resonance.Scenario.VnView.DevReplayToGp(runtime, target, out skipped), "replay did not reach GP");
                    Expect(!skipped, "no intermediate GP existed, skipped=true");
                    Expect(runtime.Stage == VnStage.AwaitingGameplay && runtime.Pc == target,
                        "stop state: " + runtime.Stage + " pc=" + runtime.Pc + " target=" + target);
                    object v;
                    Expect(runtime.Flags.TryGetValue("CP_FLAG", out v) && v != null && v.ToString() == "7",
                        "flag not restored through replay: " + string.Join(",", Keys(runtime.Flags)));
                    foreach (var h in runtime.History)
                        Expect(!(h.Text ?? "").Contains("МИМО"), "back-loop choice taken — forward pick broken");

                    Expect(runtime.CanRewind, "no snapshots to rewind");
                    Expect(runtime.Rewind(1) == 1, "rewind returned != 1");
                    Expect(runtime.Pc < target && runtime.Current != null
                           && runtime.Current.Kind != StmtKind.GameplayEnter,
                           "after rewind: pc=" + runtime.Pc + " kind=" + (runtime.Current == null ? "null" : runtime.Current.Kind.ToString()));
                    Expect(runtime.Stage == VnStage.AwaitingAdvance || runtime.Stage == VnStage.AwaitingCard
                           || runtime.Stage == VnStage.AwaitingChoice, "rewind stage=" + runtime.Stage);
                });

                // ---------- §10.1 checkpoints on the REAL shipped scenario ----------
                Case("novel_checkpoint_replay_real_scenario", () =>
                {
                    var assets = Resources.LoadAll<TextAsset>("Rezonance/scenario");
                    TextAsset scenario = null;
                    foreach (var a in assets)
                        if (scenario == null && a.text.Contains("\"content\"") &&
                            !a.name.Contains("VALIDATION") && !a.name.Contains("RESOURCE_REGISTRY"))
                            scenario = a;
                    Expect(scenario != null, "scenario TextAsset not found");
                    var program = ScenarioCompiler.Compile(JsonValue.Parse(scenario.text));
                    Expect(program.Errors.Count == 0, "compile errors: " + string.Join(" | ", program.Errors.ToArray()));

                    var rt = new VnRuntime(program);
                    int tc = Resonance.Scenario.VnView.FindFirstGpStmtIn(rt, true);
                    Expect(tc >= 0, "real scenario has no first-combat GP");
                    bool sk;
                    Expect(Resonance.Scenario.VnView.DevReplayToGp(rt, tc, out sk), "first combat unreachable by auto-choices");
                    Expect(rt.Stage == VnStage.AwaitingGameplay && rt.Pc == tc, "combat stop: pc=" + rt.Pc);
                    Expect(rt.Flags.Count > 0, "no flags restored by replay");
                    Expect(rt.Rewind(1) >= 1 && rt.Current != null && rt.Current.Kind != StmtKind.GameplayEnter,
                        "rewind landed on GP/none");

                    var rt2 = new VnRuntime(program);
                    int te = Resonance.Scenario.VnView.FindFirstGpStmtIn(rt2, false);
                    Expect(te >= 0, "real scenario has no resolvable first-expedition GP");
                    Expect(Resonance.Scenario.VnView.DevReplayToGp(rt2, te, out sk), "first expedition unreachable by auto-choices");
                    Expect(rt2.Stage == VnStage.AwaitingGameplay && rt2.Pc == te, "expedition stop: pc=" + rt2.Pc);
                    Debug.Log("[NOVEL-COMBAT] checkpoint real: combatGp=" + tc + " expeditionGp=" + te + " skipped=" + sk);
                });
            }
            finally
            {
                RestoreMeta(metaDir, backup);
                CombatSession.ResetForTesting();
            }
            Debug.Log(string.Format("[NOVEL-COMBAT] pass={0} fail={1}", _pass, _fail));
        }

        // ---------------- helpers ----------------

        static IEnumerable<string> Keys(IReadOnlyDictionary<string, object> d)
        { foreach (var k in d.Keys) yield return k; }

        sealed class MetaBackup { public string Dir; public Dictionary<string, string> Files = new Dictionary<string, string>(); }

        static MetaBackup BackupMeta(string dir)
        {
            var mb = new MetaBackup { Dir = dir };
            if (!Directory.Exists(dir)) return mb;
            foreach (var f in Directory.GetFiles(dir, "meta_state*"))
                mb.Files[f] = File.Exists(f) ? File.ReadAllText(f) : null;
            return mb;
        }

        static void RestoreMeta(string dir, MetaBackup mb)
        {
            if (mb == null) return;
            foreach (var kv in mb.Files)
            {
                if (kv.Value == null) { if (File.Exists(kv.Key)) File.Delete(kv.Key); }
                else File.WriteAllText(kv.Key, kv.Value);
            }
            GameStateMeta.ReloadFromDiskForTesting();
        }

        static void Case(string name, Action body)
        {
            try { body(); _pass++; Debug.Log("[NOVEL-COMBAT][OK] " + name); }
            catch (Exception e)
            {
                _fail++;
                Debug.LogError("[NOVEL-COMBAT][FAIL] " + name + ": " + e.Message);
            }
        }

        static void Expect(bool cond, string msg)
        { if (!cond) throw new Exception(msg); }
    }
}
