using System;
using System.Collections.Generic;
using Resonance.Expedition;
using UnityEditor;
using UnityEngine;

namespace Resonance.Verify
{
    /// <summary>
    /// Formal unit/regression harness for the expedition engine. Runs entirely in the
    /// editor (no play mode): the engine is pure C# over Resources data.
    /// Menu: Rezonance/Verify/Expedition Tests. Each case logs "EXPTEST PASS/FAIL <name>".
    /// Sequences mirror the live-verified smoke tests (seeds 424242 combat/playthrough).
    /// </summary>
    public static class ExpeditionTestHarness
    {
        static int _pass, _fail;

        [MenuItem("Rezonance/Verify/Expedition Tests")]
        public static void RunAll()
        {
            _pass = 0; _fail = 0;
            var lib = ExpeditionLibrary.LoadFromResources();

            Case("library_load_clean", () =>
            {
                Expect(lib.LoadErrors.Count == 0, "LoadErrors=" + lib.LoadErrors.Count + ": " + Join(lib.LoadErrors));
                Expect(lib.Items.Count == 26, "items=" + lib.Items.Count); // +3 Глория-устройства (§12): shrapnel/smoke/trap
                Expect(lib.Rooms.Count == 13, "rooms=" + lib.Rooms.Count);
                Expect(lib.Events.Count == 39, "events=" + lib.Events.Count);
                Expect(lib.Expeditions.Count == 2, "expeditions=" + lib.Expeditions.Count);
                Expect(lib.Combats.Count == 7, "combats=" + lib.Combats.Count); // +COMBAT_ACT1_CORRIDOR (Stage G2)
                Expect(lib.Quests.Count == 4, "quests=" + lib.Quests.Count);
            });

            Case("validator_negative", () =>
            {
                var bad = new ExpeditionLibrary();
                var broken = new ExpeditionConfig();
                broken.Id = "EXP_TEST_BROKEN";
                var fn = new FixedNodeDef { Id = "NODE_X", RoomId = "ROOM_DOES_NOT_EXIST" };
                broken.FixedNodes.Add(fn);
                bad.Expeditions[broken.Id] = broken;
                var m = typeof(ExpeditionLibrary).GetMethod("ValidateReferences",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                m.Invoke(bad, null);
                Expect(bad.LoadErrors.Count > 0, "expected REF error, got 0");
            });

            Case("generator_determinism_50_seeds", () =>
            {
                var cfg = lib.Expeditions["EXP_FARM_APPROACH"];
                for (int s = 0; s < 50; s++)
                {
                    var a = Nodes(new ExpeditionRuntime(lib, cfg, 1000UL + (ulong)s, null));
                    var b = Nodes(new ExpeditionRuntime(lib, cfg, 1000UL + (ulong)s, null));
                    Expect(a.Length == b.Length, "seed " + s + " length");
                    for (int i = 0; i < a.Length; i++) Expect(a[i] == b[i], "seed " + s + " node " + i);
                }
            });

            Case("generator_200_seeds_valid", () =>
            {
                int bad = 0;
                for (int s = 0; s < 200; s++)
                {
                    try
                    {
                        var rt = new ExpeditionRuntime(lib, lib.Expeditions["EXP_FARM_APPROACH"], 7000UL + (ulong)s, null);
                        if (rt.Nodes.Count < 3) bad++;
                    }
                    catch (Exception) { bad++; }
                }
                Expect(bad == 0, "bad=" + bad + "/200");
            });

            Case("full_playthrough_result_full", () =>
            {
                var cfg = lib.Expeditions["EXP_FARM_APPROACH"];
                var rt = new ExpeditionRuntime(lib, cfg, 424242UL, new Dictionary<string, object>());
                Outcome oc;
                rt.TryMove("NODE_EXP_FARM_GATE", out oc);
                var go = rt.BestAt("контакт");
                var r1 = rt.ChooseEncounterOption("talk", go != null ? go.Id : null);
                Expect(r1 != null, "talk option null");
                rt.TryMove("NODE_EXP_FARM_YARD", out oc);
                rt.SearchRoom(go != null ? go.Id : rt.Party[0].Id);
                rt.TryMove("NODE_EXP_FARM_TRACE", out oc);
                var rr = rt.BestAt("наблюдательность");
                var r4 = rt.ChooseEventOption("read", rr != null ? rr.Id : null);
                Expect(r4 != null, "read choice null");
                Expect(rt.Clues.Count >= 2, "clues=" + rt.Clues.Count);
                rt.TryMove("NODE_EXP_FARM_EXFIL", out oc);
                var ra = rt.BestAt("ловкость");
                rt.ChooseEventOption("quiet", ra != null ? ra.Id : null);
                rt.RequestEvacuate();
                Expect(rt.Stage == ExpStage.Completed, "stage=" + rt.Stage);
                Expect(rt.NovelReturnFlags.ContainsKey("EXP_FARM_APPROACH_RESULT"), "no RESULT flag");
                string res = rt.NovelReturnFlags["EXP_FARM_APPROACH_RESULT"];
                Expect(res == "full", "RESULT=" + res);
            });

            Case("combat_victory_and_flags", () =>
            {
                var rt = new ExpeditionRuntime(lib, lib.Expeditions["EXP_FARM_APPROACH"], 424242UL, new Dictionary<string, object>());
                var req = new CombatRequest
                {
                    Definition = lib.Combats["COMBAT_FARM_GATE"],
                    ReturnTo = "expedition",
                    ContextId = "HARNESS"
                };
                rt.StartCombat(req, new Outcome());
                var ci = rt.GetOrCreateCombat();
                int guard = 0;
                while (ci.Status == "active" && guard++ < 40)
                {
                    CombatUnit attacker = null, target = null;
                    foreach (var u in ci.Party) if (!u.Down) { attacker = u; break; }
                    foreach (var u in ci.Enemies) if (!u.Down) { target = u; break; }
                    if (attacker == null || target == null) break;
                    ci.PlayerAttack(attacker.Id, target.Id);
                }
                Expect(ci.Status != "active", "combat not finished, round=" + ci.Round);
                var fin = rt.CombatFinished(ci.Status, null);
                Expect(fin != null, "CombatFinished null");
                Expect(rt.Stage != ExpStage.Combat, "stage stuck in Combat");
            });

            Case("time_limit_no_longer_fails_run", () =>
            {
                // user decision 07.12: expeditions have no hard time limit; the old
                // budget (EXP_FARM_APPROACH: limited/30) must NOT fail the run anymore.
                var rt = new ExpeditionRuntime(lib, lib.Expeditions["EXP_FARM_APPROACH"], 99UL, null);
                rt.AdvanceTime(40);
                Expect(rt.TimeUnits >= 40, "counter lost: " + rt.TimeUnits);
                Expect(rt.Stage != ExpStage.Failed, "stage=" + rt.Stage + " — time must not fail runs");
            });

            Case("save_roundtrip", () =>
            {
                var rt = new ExpeditionRuntime(lib, lib.Expeditions["EXP_FARM_APPROACH"], 55UL, null);
                Outcome oc;
                rt.TryMove("NODE_EXP_FARM_GATE", out oc);
                string json = rt.ExportState();
                var rt2 = ExpeditionRuntime.ImportState(lib, json);
                Expect(rt2 != null, "import null");
                Expect(rt2.CurrentNodeId == rt.CurrentNodeId, "node " + rt2.CurrentNodeId + " vs " + rt.CurrentNodeId);
                Expect(rt2.TimeUnits == rt.TimeUnits, "time " + rt2.TimeUnits + " vs " + rt.TimeUnits);
            });

            Case("novel_hook_resolution", () =>
            {
                var st = new Resonance.Scenario.Stmt();
                typeof(Resonance.Scenario.Stmt).GetField("GameMode").SetValue(st, "приключение");
                typeof(Resonance.Scenario.Stmt).GetField("GameSystem").SetValue(st, "городская_экспедиция");
                string cfgId;
                bool ok = ExpeditionSession.TryResolveNovelHook(st, out cfgId);
                Expect(ok && cfgId == "EXP_FARM_APPROACH", "ok=" + ok + " cfg=" + cfgId);
            });

            Case("session_facade_and_contracts", () =>
            {
                ExpeditionSession.ResetForTesting();
                var s1 = ExpeditionSession.StartFromMenu("EXP_FARM_APPROACH", null, 999UL);
                Expect(s1 != null, "start null");
                ExpeditionSession.Autosave();
                var s2 = ExpeditionSession.Resume(-1);
                Expect(s2 != null, "resume null");
                ExpeditionSession.FinishToNovel(null, true);
                Expect(ExpeditionSession.Active == null, "still active after finish");
            });

            // ---------------- stage 2: shared state + save resilience ----------------

            Case("meta_carry_over_between_expeditions", () =>
            {
                ExpeditionSession.ResetForTesting();
                Resonance.State.GameStateMeta.DeleteFilesForTesting();
                var rt = ExpeditionSession.StartFromMenu("EXP_FARM_APPROACH", null, 7777UL);
                Expect(rt != null && rt.Party.Count > 0, "party empty");
                var ch = rt.Party[0];
                ch.Hp = 5; ch.WoundLevel = "severe";
                rt.AddItem("ITEM_BANDAGE", 3, silent: true);
                ExpeditionSession.FinishToNovel(null, true);
                var mc = Resonance.State.GameStateMeta.Character(ch.Id);
                Expect(mc.Hp == 5, "meta hp=" + mc.Hp);
                Expect(mc.WoundLevel == "severe", "meta wound=" + mc.WoundLevel);
                int stashBandages = 0;
                Resonance.State.GameStateMeta.Stash.TryGetValue("ITEM_BANDAGE", out stashBandages);
                Expect(stashBandages >= 3, "stash=" + stashBandages);
                // second expedition must start wounded, not healed, and carry the stash
                var rt2 = ExpeditionSession.StartFromMenu("EXP_FARM_APPROACH", null, 8888UL);
                var ch2 = rt2.Party.Find(c => c.Id == ch.Id);
                Expect(ch2 != null, "char missing in run 2");
                Expect(ch2.Hp <= 5 && ch2.Hp >= 1, "carry hp=" + ch2.Hp);
                bool severe = false;
                foreach (var s in ch2.Statuses) if (s.StatusId == "STATUS_WOUND_SEVERE") severe = true;
                Expect(severe, "severe status not carried");
                int cnt = 0;
                foreach (var s in rt2.Inventory) if (s.ItemId == "ITEM_BANDAGE") cnt += s.Count;
                Expect(cnt >= 3, "run2 bandages=" + cnt);
                ExpeditionSession.FinishToNovel(null, true);
                Resonance.State.GameStateMeta.DeleteFilesForTesting();
            });

            Case("meta_file_roundtrip_and_fallback", () =>
            {
                ExpeditionSession.ResetForTesting();
                Resonance.State.GameStateMeta.DeleteFilesForTesting();
                Resonance.State.GameStateMeta.SetStoryVar("probe_key", "probe_val");
                var mc = new Resonance.State.MetaCharacter { Id = "probe_char", Hp = 12, HpMax = 20, WoundLevel = "light" };
                Resonance.State.GameStateMeta.SetCharacter(mc);
                Resonance.State.GameStateMeta.AddToStash("ITEM_ROPE", 2);
                Resonance.State.GameStateMeta.Save();
                // mutate memory, then reload from disk — the file must win
                Resonance.State.GameStateMeta.SetStoryVar("probe_key", "changed");
                Resonance.State.GameStateMeta.ReloadFromDiskForTesting();
                Expect(Resonance.State.GameStateMeta.StoryVar("probe_key") == "probe_val", "storyVar lost");
                Expect(Resonance.State.GameStateMeta.Character("probe_char").Hp == 12, "hp lost");
                int ropes = 0;
                Resonance.State.GameStateMeta.Stash.TryGetValue("ITEM_ROPE", out ropes);
                Expect(ropes == 2, "ropes=" + ropes);
                Resonance.State.GameStateMeta.DeleteFilesForTesting();
                Resonance.State.GameStateMeta.ResetForTesting();
            });

            Case("save_v1_compat_and_bak_recovery", () =>
            {
                ExpeditionSession.ResetForTesting();
                var lib = ExpeditionSession.Library;
                var rt = new ExpeditionRuntime(lib, lib.Expeditions["EXP_FARM_APPROACH"], 4242UL, null);
                Outcome oc;
                rt.TryMove("NODE_EXP_FARM_GATE", out oc);
                ExpeditionSaves.Save(5, rt);
                string dir = System.IO.Path.Combine(UnityEngine.Application.persistentDataPath, "Rezonance", "saves");
                string f5 = System.IO.Path.Combine(dir, "exp_slot_5.json");
                Expect(System.IO.File.Exists(f5), "save file missing");
                // a v1-shaped file (version:1) must still load — the format was additive
                string txt = System.IO.File.ReadAllText(f5).Replace("\"version\":2", "\"version\":1");
                System.IO.File.WriteAllText(f5, txt);
                var rtV1 = ExpeditionSaves.TryLoad(5, lib);
                Expect(rtV1 != null && rtV1.CurrentNodeId == rt.CurrentNodeId, "v1 load failed");
                // corrupt the primary, the .bak from the second save generation must recover
                ExpeditionSaves.Save(5, rt);
                ExpeditionSaves.Save(5, rt);
                Expect(System.IO.File.Exists(f5 + ".bak"), "bak not written");
                System.IO.File.WriteAllText(f5, "{ this is not json");
                var rtBak = ExpeditionSaves.TryLoad(5, lib);
                Expect(rtBak != null && rtBak.CurrentNodeId == rt.CurrentNodeId, "bak recovery failed");
                ExpeditionSaves.Delete(5);
            });

            // ---------------- stage 3: directed routes (spec §3.2, 07-12) ----------------

            Case("routes_directed_no_dead_ends_100_seeds", () =>
            {
                var cfg = lib.Expeditions["EXP_FARM_APPROACH"];
                for (int s = 0; s < 100; s++)
                {
                    var rt = new ExpeditionRuntime(lib, cfg, 30000UL + (ulong)s, null);
                    var byId = new Dictionary<string, ExpNode>();
                    foreach (var n in rt.Nodes) byId[n.Id] = n;
                    foreach (var n in rt.Nodes)
                        foreach (var e in n.Edges)
                        {
                            ExpNode other;
                            Expect(byId.TryGetValue(e.To, out other), "seed " + s + " dangling edge " + n.Id + "->" + e.To);
                            Expect(!string.IsNullOrEmpty(e.LinkId), "seed " + s + " edge without LinkId " + n.Id + "->" + e.To);
                            Expect(!e.IsBack, "seed " + s + " auto-mirrored back edge " + n.Id + "->" + e.To +
                                " (spec §3.2: back edges only where the author drew them)");
                            var back = other.EdgeTo(n.Id);
                            if (back != null)
                                Expect(back.LinkId == e.LinkId, "seed " + s + " author pair LinkId mismatch " + n.Id + "<->" + e.To);
                        }
                    // no dead ends: every non-final node has an outgoing edge, and the end is
                    // reachable forward from the start (generator: start == Nodes[0])
                    var start = rt.Nodes[0];
                    var end = rt.Nodes.Find(n => n.Id == rt.EndNodeId);
                    Expect(start != null && end != null, "seed " + s + " missing start/end");
                    foreach (var n in rt.Nodes)
                        if (n.Id != rt.EndNodeId)
                            Expect(n.Edges.Count > 0, "seed " + s + " dead end at " + n.Id);
                    var seen = new HashSet<string>();
                    var q = new Queue<string>();
                    q.Enqueue(start.Id);
                    while (q.Count > 0)
                    {
                        string id = q.Dequeue();
                        if (!seen.Add(id)) continue;
                        foreach (var e in byId[id].Edges) q.Enqueue(e.To);
                    }
                    Expect(seen.Contains(end.Id), "seed " + s + " final node unreachable forward");
                }
            });

            Case("no_unauthoured_backtrack_block_unlock", () =>
            {
                var rt = new ExpeditionRuntime(lib, lib.Expeditions["EXP_FARM_SWEEP"], 4242UL, new Dictionary<string, object>());
                string a = rt.CurrentNodeId;
                var start = rt.Nodes.Find(n => n.Id == a);
                Expect(start != null && start.Edges.Count > 0, "start has no edges");
                string b = start.Edges[0].To;
                Outcome oc;
                Expect(rt.TryMove(b, out oc), "move a->b");
                Expect(rt.CurrentNodeId == b, "not at b, at " + rt.CurrentNodeId);
                if (rt.Stage == ExpStage.Event)
                {
                    var ch = rt.EventChoices();
                    Expect(ch != null && ch.Count > 0, "event stage with no choices");
                    rt.ChooseEventOption(ch[0].Def.Id, rt.Party[0].Id);
                }
                var nodeB = rt.Nodes.Find(n => n.Id == b);
                Expect(nodeB != null, "node b vanished");
                var backEdge = nodeB.EdgeTo(a);
                // spec §3.2: without an authored return edge the way back is simply refused
                bool movedBack = rt.TryMove(a, out oc);
                Expect(movedBack == (backEdge != null),
                    "backtrack b->a result contradicts edge authoring: backEdge=" + (backEdge != null) + " nowAt=" + rt.CurrentNodeId);
                if (backEdge != null)
                {
                    Expect(rt.CurrentNodeId == a, "authored backtrack did not land at a");
                    Expect(rt.TryMove(b, out oc), "re-enter b after authored backtrack failed");
                }
                Expect(rt.CurrentNodeId == b, "not parked at b, at " + rt.CurrentNodeId);
                nodeB = rt.Nodes.Find(n => n.Id == b);
                Expect(nodeB.Room != null && nodeB.Room.Entered, "room state lost on revisit");
                // route_block seals the physical road in both directions when both halves exist
                rt.ApplyEffects(new List<Effect> { new Effect { Kind = "route_block", Target = a + ">" + b, TextRu = "тест", TextEn = "test" } },
                    new Outcome(), null, null, nodeB);
                Expect(start.EdgeTo(b).Blocked, "forward edge not blocked");
                if (backEdge != null) Expect(nodeB.EdgeTo(a).Blocked, "authored reverse half not blocked");
                Expect(rt.TryMove(a, out oc) == false, "move over blocked/absent route allowed");
                // route_unlock restores the road both ways
                rt.ApplyEffects(new List<Effect> { new Effect { Kind = "route_unlock", Target = a + ">" + b } },
                    new Outcome(), null, null, nodeB);
                Expect(!start.EdgeTo(b).Blocked, "unlock left the forward half blocked");
                Expect(nodeB.EdgeTo(a) == null || !nodeB.EdgeTo(a).Blocked, "unlock left the reverse half blocked");
                if (nodeB.EdgeTo(a) != null) Expect(rt.TryMove(a, out oc), "authored move after unlock failed");
            });

            Case("route_graph_survives_save", () =>
            {
                var rt = new ExpeditionRuntime(lib, lib.Expeditions["EXP_FARM_SWEEP"], 4243UL, null);
                string a = rt.CurrentNodeId;
                string b = rt.Nodes.Find(n => n.Id == a).Edges[0].To;
                string linkId = rt.Nodes.Find(n => n.Id == a).Edges[0].LinkId;
                bool hadBack = rt.Nodes.Find(n => n.Id == b) != null && rt.Nodes.Find(n => n.Id == b).EdgeTo(a) != null;
                Outcome oc;
                rt.TryMove(b, out oc);
                var rt2 = ExpeditionRuntime.ImportState(lib, rt.ExportState());
                Expect(rt2 != null, "import null");
                var a2 = rt2.Nodes.Find(n => n.Id == a);
                var b2 = rt2.Nodes.Find(n => n.Id == b);
                Expect(a2 != null && b2 != null, "nodes lost through save roundtrip");
                Expect(a2.EdgeTo(b) != null && a2.EdgeTo(b).LinkId == linkId, "forward edge/LinkId lost through save roundtrip");
                Expect((b2.EdgeTo(a) != null) == hadBack, "directedness changed through save roundtrip");
            });

            Case("one_shot_interaction_no_reward_duplication", () =>
            {
                ExpeditionSession.ResetForTesting();
                var l = ExpeditionSession.Library;
                var rt = new ExpeditionRuntime(l, l.Expeditions["EXP_FARM_SWEEP"], 4242UL, null);
                var n = rt.Current;
                Expect(n != null && n.Room != null && n.Room.Objects.Count > 0, "start room has no objects");
                var obj = n.Room.Objects[0];
                var fake = new InteractionDef
                {
                    Id = "TEST_ONESHOT", Type = "search", NameRu = "тест", NameEn = "test", Repeatable = false,
                    NoCheckEffects = new List<Effect> { new Effect { Kind = "item_add", Id = "ITEM_ROPE", Count = 1 } },
                };
                obj.Def.Interactions.Add(fake);
                int ropes0 = rt.CountItem("ITEM_ROPE");
                rt.DoInteraction(obj.InstanceId, "TEST_ONESHOT", rt.Party[0].Id);
                int ropes1 = rt.CountItem("ITEM_ROPE");
                var list = rt.Interactions(obj.InstanceId, rt.Party[0].Id);
                bool enabledAfter = false;
                foreach (var x in list) if (x.Def.Id == "TEST_ONESHOT" && x.Enabled) enabledAfter = true;
                rt.DoInteraction(obj.InstanceId, "TEST_ONESHOT", rt.Party[0].Id);
                int ropes2 = rt.CountItem("ITEM_ROPE");
                obj.Def.Interactions.Remove(fake);
                Expect(ropes1 == ropes0 + 1, "first use gave +" + (ropes1 - ropes0));
                Expect(ropes2 == ropes1, "one-shot repeated: +" + (ropes2 - ropes1));
                Expect(!enabledAfter, "one-shot still enabled in list");
            });

            Case("interaction_state_transitions_per_result", () =>
            {
                ExpeditionSession.ResetForTesting();
                var l = ExpeditionSession.Library;
                var rt = new ExpeditionRuntime(l, l.Expeditions["EXP_FARM_SWEEP"], 4242UL, null);
                var n = rt.Current; var obj = n.Room.Objects[0];
                var fake = new InteractionDef
                {
                    Id = "TEST_STATE", Type = "use", NameRu = "тест", NameEn = "test", Repeatable = true,
                    NewObjectState = "on", StateOnFailure = "broken",
                    Check = new CheckDef { Stat = "сила", Difficulty = 100 },   // cannot pass
                };
                obj.Def.Interactions.Add(fake);
                var oc = rt.DoInteraction(obj.InstanceId, "TEST_STATE", rt.Party[0].Id);
                Expect(oc != null && oc.Check != null && !oc.Check.Success, "check did not fail");
                Expect(obj.State == "broken", "fail transition missing, state=" + obj.State);
                fake.Check.Difficulty = -100;                                     // cannot fail
                rt.DoInteraction(obj.InstanceId, "TEST_STATE", rt.Party[0].Id);
                Expect(obj.State == "on", "success transition missing, state=" + obj.State);
                obj.Def.Interactions.Remove(fake);
            });

            Case("check_opposed_multistage_roller", () =>
            {
                var rt = new ExpeditionRuntime(lib, lib.Expeditions["EXP_FARM_SWEEP"], 4242UL, null);
                var ch = rt.Party[0];
                ch.BaseStats["сила"] = 100; ch.BaseStats["воля"] = 0;
                // opposed: +100 vs a 0-voля rival can never lose
                var opp = new CheckDef { Stat = "сила", Opposed = "character:" + ch.Id, OpposedStat = "воля", Difficulty = 0 };
                var r1 = rt.ResolveCheckPublic(opp, ch, null, rt.Current);
                Expect(r1.Success && r1.OpponentTotal > 0, "opposed failed, total=" + r1.Total + " opp=" + r1.OpponentTotal);
                // multi-stage: trivial target, all 4 stages must register as successes
                var ms = new CheckDef { Stat = "сила", Difficulty = -10, Stages = 4 };
                var r2 = rt.ResolveCheckPublic(ms, ch, null, rt.Current);
                Expect(r2.Successes == 4 && r2.Success, "multistage successes=" + r2.Successes);
                // impossible multi-stage: no success, no partial
                ch.BaseStats["сила"] = 0;   // with +100 the d6 could legally clear difficulty 100
                var ms2 = new CheckDef { Stat = "сила", Difficulty = 100, Stages = 3 };
                var r3 = rt.ResolveCheckPublic(ms2, ch, null, rt.Current);
                Expect(!r3.Success && !r3.Partial && r3.Successes == 0, "impossible multistage leaked");
                // roller=best_party picks a capable actor even when none was requested
                var rb = new CheckDef { Stat = "ловкость", Difficulty = -10, Roller = "best_party" };
                var r4 = rt.ResolveCheckPublic(rb, null, null, rt.Current);
                Expect(r4.Success && !string.IsNullOrEmpty(r4.ActorId), "roller best_party ignored");
            });

            Case("background_trigger_fires", () =>
            {
                var l2 = ExpeditionLibrary.LoadFromResources();
                var bg = new EventDef
                {
                    Id = "EVT_TEST_BG", Trigger = "background", Category = "ambience",
                    Weight = 100, RepeatPolicy = "once",
                    AutoEffects = new List<Effect> { new Effect { Kind = "flag", Target = "bg_fired", Value = "true" } },
                };
                l2.Events[bg.Id] = bg;
                var rt = new ExpeditionRuntime(l2, l2.Expeditions["EXP_FARM_SWEEP"], 4242UL, null);
                bool fired = false;
                for (int i = 0; i < 12 && rt.Stage == ExpStage.Active; i++)
                {
                    rt.AdvanceTime(12);
                    if (rt.Stage == ExpStage.Event) { fired = true; break; }
                }
                Expect(fired, "background event never fired in 12 ticks");
                bool queued = false;
                foreach (var n in rt.Nodes)
                    foreach (var q in n.QueuedEvents)
                        if (q.EventId == "EVT_TEST_BG") queued = true;
                Expect(queued, "background not delivered as an instance");
                // once-policy: no second copy after the first is pending
                rt.Stage = ExpStage.Active;
                for (int i = 0; i < 6; i++) rt.AdvanceTime(12);
                int copies = 0;
                foreach (var n in rt.Nodes)
                    foreach (var q in n.QueuedEvents)
                        if (q.EventId == "EVT_TEST_BG") copies++;
                Expect(copies == 1, "once-policy background copies=" + copies);
            });

            Case("repeat_event_rearms_on_revisit", () =>
            {
                ExpeditionSession.ResetForTesting();
                var rt = new ExpeditionRuntime(lib, lib.Expeditions["EXP_FARM_SWEEP"], 4242UL, null);
                var nA = rt.Current;
                var rep = new EventDef
                {
                    Id = "EVT_TEST_REP", Trigger = "auto_enter", Category = "ambience", RepeatPolicy = "unlimited",
                    AutoEffects = new List<Effect> { new Effect { Kind = "resource", Target = "rep_token", Amount = 1 } },
                };
                nA.Event = new ExpEventInstance { EventId = rep.Id, Def = rep, Resolved = true, ResolvedAtTurn = 0 };
                string b = nA.Edges[0].To;
                bool rearmed = false;
                Outcome oc;
                for (int i = 0; i < 8 && !rearmed; i++)
                {
                    if (rt.Stage != ExpStage.Active) break;
                    if (!rt.TryMove(b, out oc)) break;
                    if (rt.Stage == ExpStage.Event)
                    {
                        var chs = rt.EventChoices();
                        if (chs != null && chs.Count > 0) rt.ChooseEventOption(chs[0].Def.Id, rt.Party[0].Id);
                        else rt.Stage = ExpStage.Active;
                    }
                    // spec §3.2: going back is not free — the probe opens the return road
                    // exactly the way an author event would (route_unlock).
                    rt.ApplyEffects(new List<Effect> { new Effect { Kind = "route_unlock", Target = b + ">" + nA.Id } },
                        new Outcome(), null, null, rt.Current);
                    if (!rt.TryMove(nA.Id, out oc)) break;
                    object tok;
                    if (rt.Flags.TryGetValue("rep_token", out tok)) rearmed = true;
                }
                Expect(rearmed, "unlimited event never re-armed on revisit");
            });

            Case("stranded_route_block_resolves_run", () =>
            {
                var rt = new ExpeditionRuntime(lib, lib.Expeditions["EXP_FARM_APPROACH"], 424242UL, new Dictionary<string, object>());
                Outcome oc;
                rt.TryMove("NODE_EXP_FARM_GATE", out oc);
                var go = rt.BestAt("контакт");
                rt.ChooseEncounterOption("talk", go != null ? go.Id : null);
                var cur = rt.Current;
                Expect(cur != null && cur.Id == "NODE_EXP_FARM_GATE", "not at gate, at " + rt.CurrentNodeId);
                // Этап 4 constraint #2: forced withdrawal is the LAST insurance — strip every
                // resolution means first (content is already handled by the talk above).
                cur.Room = null; cur.Event = null; cur.QueuedEvents.Clear(); cur.PendingEncounterId = null;
                var effs = new List<Effect>();
                foreach (var e in cur.Edges) effs.Add(new Effect { Kind = "route_block", Target = cur.Id + ">" + e.To });
                Expect(effs.Count > 0, "gate has no edges");
                rt.ApplyEffects(effs, new Outcome(), null, null, cur);
                Expect(rt.Stage == ExpStage.Failed, "stranded run still going, stage=" + rt.Stage);
            });

            Case("generator_1000_seeds_directed_sound", () =>
            {
                var cfg = lib.Expeditions["EXP_FARM_APPROACH"];
                for (int s = 0; s < 1000; s++)
                {
                    var rt = new ExpeditionRuntime(lib, cfg, 900000UL + (ulong)s, null);
                    Expect(rt.Nodes.Count >= 3, "seed " + s + " tiny graph");
                    foreach (var n in rt.Nodes)
                        foreach (var e in n.Edges)
                        {
                            var o = rt.Nodes.Find(x => x.Id == e.To);
                            Expect(o != null, "seed " + s + " dangling edge " + n.Id + "->" + e.To);
                            Expect(!e.IsBack, "seed " + s + " generator auto-created a back edge " + n.Id + "->" + e.To);
                            Expect(!string.IsNullOrEmpty(e.LinkId), "seed " + s + " edge without LinkId " + n.Id + "->" + e.To);
                        }
                }
            });

            Case("alert_hunts_the_party", () =>
            {
                // single-seed dice are a lottery; the escalation is verified statistically.
                // an intervention = a road ambush injected on approach (PendingEncounterId),
                // not merely entering an encounter-type node.
                int ambushes = 0, runs = 0;
                for (int s = 0; s < 30; s++)
                {
                    var rt = new ExpeditionRuntime(lib, lib.Expeditions["EXP_FARM_SWEEP"], 500UL + (ulong)s, null);
                    rt.Alert = 10; rt.Noise = 0;
                    runs++;
                    string a = rt.CurrentNodeId, b = rt.Current.Edges[0].To;
                    // §3.2: routes are directed now — open the return road author-style for the ping-pong probe
                    rt.ApplyEffects(new List<Effect> { new Effect { Kind = "route_unlock", Target = b + ">" + a } },
                        new Outcome(), null, null, rt.Current);
                    for (int i = 0; i < 6; i++)
                    {
                        Outcome oc;
                        rt.Alert = 10; rt.Noise = 0;   // hold the zone hot for the whole probe
                        rt.TryMove(rt.CurrentNodeId == a ? b : a, out oc);
                        if (Injected(rt)) { ambushes++; break; }
                        if (rt.Stage != ExpStage.Active) break;
                    }
                }
                Expect(ambushes >= 4, "ambushes=" + ambushes + "/" + runs + " runs with alert=10");
                // control: a calm zone (alert=0, noise=0) must never auto-intercept
                int calm = 0;
                for (int s = 0; s < 10; s++)
                {
                    var rt = new ExpeditionRuntime(lib, lib.Expeditions["EXP_FARM_SWEEP"], 500UL + (ulong)s, null);
                    string a = rt.CurrentNodeId, b = rt.Current.Edges[0].To;
                    // §3.2: routes are directed now — open the return road author-style for the ping-pong probe
                    rt.ApplyEffects(new List<Effect> { new Effect { Kind = "route_unlock", Target = b + ">" + a } },
                        new Outcome(), null, null, rt.Current);
                    for (int i = 0; i < 6; i++)
                    {
                        Outcome oc;
                        rt.Alert = 0; rt.Noise = 0;
                        rt.TryMove(rt.CurrentNodeId == a ? b : a, out oc);
                        if (Injected(rt)) { calm++; break; }
                        if (rt.Stage != ExpStage.Active) break;
                    }
                }
                Expect(calm == 0, "calm zone auto-ambushed " + calm + "/10 runs");
            });

            // ---------- spec-UI §2.3: equip is a physical move between pack and slot ----------
            Case("equip_moves_items", () =>
            {
                var rt = new ExpeditionRuntime(lib, lib.Expeditions["EXP_FARM_APPROACH"], 424242UL, null);
                var a = rt.Party[0]; var b = rt.Party.Count > 1 ? rt.Party[1] : rt.Party[0];
                ItemDef pipe, knife;
                lib.Items.TryGetValue("ITEM_PIPE", out pipe);
                lib.Items.TryGetValue("ITEM_KNIFE", out knife);
                Expect(pipe != null && knife != null, "test weapons absent from the library");
                System.Func<string, int> Of = id =>
                {
                    int n = 0; foreach (var s in rt.Inventory) if (s.ItemId == id) n += s.Count; return n;
                };
                if (a.WeaponId != null) Expect(rt.Unequip(a.Id, "weapon") == null, "unequip default (a) refused");
                if (b.WeaponId != null) Expect(rt.Unequip(b.Id, "weapon") == null, "unequip default (b) refused");
                // normalize: starting loot may already carry these items
                foreach (var id in new[] { "ITEM_PIPE", "ITEM_KNIFE", "ITEM_BANDAGE" })
                    while (Of(id) > 0) rt.RemoveItem(id, Of(id));
                rt.AddItem("ITEM_PIPE", 1, true);
                rt.AddItem("ITEM_KNIFE", 1, true);
                rt.AddItem("ITEM_BANDAGE", 1, true);
                Expect(Of("ITEM_PIPE") == 1 && Of("ITEM_KNIFE") == 1 && Of("ITEM_BANDAGE") == 1,
                    "pack seeding failed: pipe=" + Of("ITEM_PIPE") + " knife=" + Of("ITEM_KNIFE") + " bandage=" + Of("ITEM_BANDAGE"));
                // non-wearable: refused, nothing moved
                Expect(rt.Equip(a.Id, "ITEM_BANDAGE") != null, "bandage accepted as wearable");
                Expect(Of("ITEM_BANDAGE") == 1 && a.WeaponId != "ITEM_BANDAGE", "refused equip touched state");
                // legal equip: the item leaves the pack and occupies the slot
                Expect(rt.Equip(a.Id, "ITEM_PIPE") == null, "legal equip refused");
                Expect(a.WeaponId == "ITEM_PIPE" && Of("ITEM_PIPE") == 0, "pipe did not leave the pack");
                // conservation: one physical pipe cannot stand on two characters
                Expect(rt.Equip(b.Id, "ITEM_PIPE") != null, "the same pipe equipped twice");
                Expect(b.WeaponId != "ITEM_PIPE", "double equip wrote the slot");
                // knife to b and back: unequip returns it to the pile
                Expect(rt.Equip(b.Id, "ITEM_KNIFE") == null, "knife equip refused");
                Expect(Of("ITEM_KNIFE") == 0 && b.WeaponId == "ITEM_KNIFE", "knife did not leave the pack");
                Expect(rt.Unequip(b.Id, "weapon") == null, "unequip knife refused");
                Expect(Of("ITEM_KNIFE") == 1 && b.WeaponId == null, "unequipped knife did not return to the pack");
                // downed characters cannot equip or unequip
                a.Hp = 0;
                Expect(rt.Equip(a.Id, "ITEM_KNIFE") != null, "downed character equipped");
                a.Hp = a.HpMax;
                // empty-slot unequip is refused with a reason
                Expect(rt.Unequip(b.Id, "armor") != null, "unequip of an empty slot succeeded");
            });

            // spec 07.12 §2.1: the item card must show the real numbers from the data, not prose
            Case("item_info_real_numbers", () =>
            {
                ExpeditionSession.ResetForTesting();
                var l = ExpeditionSession.Library;
                var band = l.Items["ITEM_BANDAGE"];
                var lines = ItemInfo.Lines(band, sid => sid);
                Expect(lines.Count >= 2, "bandage lines=" + lines.Count);
                bool hp = false, bleed = false;
                foreach (var s in lines)
                {
                    if (s.Contains("+5")) hp = true;
                    if (s.Contains("STATUS_BLEED")) bleed = true;   // statusName passed through as the raw id
                }
                Expect(hp, "no +5 HP in bandage lines: " + string.Join(" | ", lines.ToArray()));
                Expect(bleed, "no bleed-removal line: " + string.Join(" | ", lines.ToArray()));
                var lim = ItemInfo.Limits(band, band.UseTime);
                Expect(lim.Contains("расход") || lim.Contains("consum"), "limits missing consumption: " + lim);
                var knife = l.Items["ITEM_KNIFE"];
                bool atk = false;
                foreach (var s in ItemInfo.Lines(knife, sid => sid))
                    if (s.Contains("+2") && s.Contains("+1")) atk = true;
                Expect(atk, "knife atk/acc numbers missing");
                Expect(!knife.UsableInExpedition, "knife usable_in_expedition=true in data?");
                var pipe = l.Items["ITEM_PIPE"];
                bool pipeAtk = false;
                foreach (var s in ItemInfo.Lines(pipe, sid => sid)) if (s.Contains("+4")) pipeAtk = true;
                Expect(pipeAtk, "pipe +4 attack missing");
            });

            // spec 07.12 §2.3: equipment is persistent world state — slot and pack must survive save/load
            Case("equip_survives_save", () =>
            {
                ExpeditionSession.ResetForTesting();
                var l = ExpeditionSession.Library;
                var rt = new ExpeditionRuntime(l, l.Expeditions["EXP_FARM_SWEEP"], 4244UL, null);
                var a = rt.Party[0];
                if (!string.IsNullOrEmpty(a.WeaponId)) rt.Unequip(a.Id, "weapon");
                foreach (var id in new[] { "ITEM_KNIFE", "ITEM_PIPE" })
                    while (rt.CountItem(id) > 0) rt.RemoveItem(id, rt.CountItem(id));
                rt.AddItem("ITEM_KNIFE", 1, true);
                Expect(rt.Equip(a.Id, "ITEM_KNIFE") == null, "equip refused");
                Expect(rt.CountItem("ITEM_KNIFE") == 0, "knife stayed in pack");
                var rt2 = ExpeditionRuntime.ImportState(l, rt.ExportState());
                Expect(rt2 != null, "import null");
                var a2 = rt2.Party.Find(c => c.Id == a.Id);
                Expect(a2 != null && a2.WeaponId == "ITEM_KNIFE",
                    "weapon slot lost through save: " + (a2 != null ? a2.WeaponId : "no char"));
                Expect(rt2.CountItem("ITEM_KNIFE") == 0, "knife duplicated from pack through save");
                Expect(rt2.Unequip(a.Id, "weapon") == null, "unequip after load refused");
                Expect(rt2.CountItem("ITEM_KNIFE") == 1, "unequipped knife not returned: " + rt2.CountItem("ITEM_KNIFE"));
            });

            // ---------- spec v2 §3: павшие в бою союзники возвращаются с 1 HP ----------

            Case("revive_fallen_ally_after_combat", () =>
            {
                var rt = new ExpeditionRuntime(lib, lib.Expeditions["EXP_FARM_APPROACH"], 424242UL, new Dictionary<string, object>());
                Expect(rt.Party.Count >= 2, "party=" + rt.Party.Count);
                rt.StartCombat(new CombatRequest { Definition = lib.Combats["COMBAT_FARM_GATE"], ReturnTo = "expedition", ContextId = "HARNESS_REV1" }, new Outcome());
                var ci = rt.GetOrCreateCombat();
                int guard = 0;
                while (ci.Status == "active" && guard++ < 40)
                {
                    CombatUnit atk = null, tgt = null;
                    foreach (var u in ci.Party) if (!u.Down) { atk = u; break; }
                    foreach (var u in ci.Enemies) if (!u.Down) { tgt = u; break; }
                    if (atk == null || tgt == null) break;
                    ci.PlayerAttack(atk.Id, tgt.Id);
                }
                var fallen = rt.Party[1];
                fallen.Hp = 0; fallen.Down = true;      // «пал в этом бою»
                rt.CombatFinished("victory", new Dictionary<string, object> { { "victor", "party" } });
                Expect(fallen.Hp == 1, "fallen hp=" + fallen.Hp);
                Expect(!fallen.Down, "fallen still down");
                Expect(rt.Stage != ExpStage.Combat, "stage stuck=" + rt.Stage);
            });

            Case("revive_keeps_survivors_and_preserves_precombat_down", () =>
            {
                var rt = new ExpeditionRuntime(lib, lib.Expeditions["EXP_FARM_APPROACH"], 424242UL, new Dictionary<string, object>());
                Expect(rt.Party.Count >= 3, "party=" + rt.Party.Count);
                var survivor = rt.Party[1]; survivor.Hp = 3;
                var downedBefore = rt.Party[2]; downedBefore.Hp = 0; downedBefore.Down = true;
                rt.StartCombat(new CombatRequest { Definition = lib.Combats["COMBAT_FARM_GATE"], ReturnTo = "expedition", ContextId = "HARNESS_REV2" }, new Outcome());
                Expect(!rt.PendingCombatPartyIds.Contains(downedBefore.Id), "down-before made it into the roster");
                Expect(rt.PendingCombatPartyIds.Contains(survivor.Id), "survivor missing from the roster");
                rt.CombatFinished("defeat", new Dictionary<string, object> { { "victor", "enemy" } });
                Expect(survivor.Hp == 3, "survivor hp=" + survivor.Hp);
                Expect(downedBefore.Hp == 0 && downedBefore.Down, "down-before was healed");
            });

            Case("revive_multiple_fallen_all_outcomes", () =>
            {
                var rt = new ExpeditionRuntime(lib, lib.Expeditions["EXP_FARM_APPROACH"], 424242UL, new Dictionary<string, object>());
                Expect(rt.Party.Count >= 3, "party=" + rt.Party.Count);
                rt.StartCombat(new CombatRequest { Definition = lib.Combats["COMBAT_FARM_GATE"], ReturnTo = "expedition", ContextId = "HARNESS_REV3" }, new Outcome());
                foreach (var ch in rt.Party) { ch.Hp = 0; ch.Down = true; }
                rt.CombatFinished("retreat", new Dictionary<string, object> { { "victor", "none" } });
                foreach (var ch in rt.Party)
                    Expect(ch.Hp == 1 && !ch.Down, ch.Id + " hp=" + ch.Hp + " down=" + ch.Down);
            });

            Case("revive_returns_to_expedition_active", () =>
            {
                var rt = new ExpeditionRuntime(lib, lib.Expeditions["EXP_FARM_APPROACH"], 424242UL, new Dictionary<string, object>());
                Outcome mv; rt.TryMove("NODE_EXP_FARM_GATE", out mv);
                rt.StartCombat(new CombatRequest { Definition = lib.Combats["COMBAT_FARM_GATE"], ReturnTo = "expedition", ContextId = "HARNESS_REV4" }, new Outcome());
                rt.Party[1].Hp = 0;
                rt.CombatFinished("victory", new Dictionary<string, object> { { "victor", "party" } });
                Expect(rt.Stage == ExpStage.Active, "stage=" + rt.Stage);
                Expect(rt.Current != null, "no current node after combat");
                Expect(rt.Party[1].Hp == 1, "hp=" + rt.Party[1].Hp);
                // the node stays usable: no stuck Combat stage
                Expect(rt.Current.Room != null || rt.Current.Event != null || rt.Current.Edges.Count > 0, "node is inert");
            });

            Case("revive_result_survives_save", () =>
            {
                var rt = new ExpeditionRuntime(lib, lib.Expeditions["EXP_FARM_APPROACH"], 424242UL, new Dictionary<string, object>());
                rt.StartCombat(new CombatRequest { Definition = lib.Combats["COMBAT_FARM_GATE"], ReturnTo = "expedition", ContextId = "HARNESS_REV5" }, new Outcome());
                Expect(rt.PendingCombatPartyIds.Count > 0, "roster empty at combat start");
                rt.Party[1].Hp = 0;
                rt.CombatFinished("victory", new Dictionary<string, object> { { "victor", "party" } });
                Expect(rt.Party[1].Hp == 1, "pre-save hp=" + rt.Party[1].Hp);
                Expect(rt.PendingCombatPartyIds.Count == 0, "roster not cleared");
                string json = rt.ExportState();
                var rt2 = ExpeditionRuntime.ImportState(lib, json);
                Expect(rt2 != null, "import null");
                ExpCharacter ch = null;
                foreach (var p in rt2.Party) if (p.Id == rt.Party[1].Id) ch = p;
                Expect(ch != null, "character missing after load");
                Expect(ch.Hp == 1 && !ch.Down, "after load hp=" + ch.Hp + " down=" + ch.Down);
                Expect(rt2.PendingCombatPartyIds.Count == 0, "roster leaked into the save");
            });

            // ---------- spec v2 §11: повторный осмотр комнаты невозможен в Runtime ----------

            Case("room_search_once_runtime_guard", () =>
            {
                var rt = new ExpeditionRuntime(lib, lib.Expeditions["EXP_FARM_APPROACH"], 424242UL, new Dictionary<string, object>());
                Outcome mv; rt.TryMove("NODE_EXP_FARM_GATE", out mv);
                rt.TryMove("NODE_EXP_FARM_YARD", out mv);
                var room = rt.Current != null ? rt.Current.Room : null;
                Expect(room != null, "no room at " + (rt.Current != null ? rt.Current.Id : "?"));
                foreach (var ch in rt.Party) ch.BaseStats["наблюдательность"] = 20;   // успех детерминирован
                rt.SearchRoom(null);
                Expect(room.Searched, "not marked searched after a successful look");
                int dsc = 0; foreach (var o in room.Objects) if (o.Discovered) dsc++;
                var s2 = rt.SearchRoom(null);
                int dsc2 = 0; foreach (var o in room.Objects) if (o.Discovered) dsc2++;
                Expect(dsc2 == dsc, "objects changed after repeat: " + dsc + "->" + dsc2);
                Expect(s2.Toasts.Count > 0, "no refusal toast");
                Expect(s2.Check == null, "second search rolled a check anyway");
            });

            Case("room_search_failure_is_retryable", () =>
            {
                var rt = new ExpeditionRuntime(lib, lib.Expeditions["EXP_FARM_APPROACH"], 424242UL, new Dictionary<string, object>());
                Outcome mv; rt.TryMove("NODE_EXP_FARM_GATE", out mv);
                rt.TryMove("NODE_EXP_FARM_YARD", out mv);
                var room = rt.Current.Room;
                foreach (var ch in rt.Party) ch.BaseStats["наблюдательность"] = -50;  // d2 непроходим
                var s1 = rt.SearchRoom(null);
                Expect(s1.Check != null && !s1.Check.Success && !s1.Check.Partial, "expected a failed check");
                Expect(!room.Searched, "failed look marked the room searched");
                foreach (var ch in rt.Party) ch.BaseStats["наблюдательность"] = 20;
                rt.SearchRoom(null);
                Expect(room.Searched, "retry after a failure never succeeded");
            });

            Case("room_search_state_survives_save", () =>
            {
                var rt = new ExpeditionRuntime(lib, lib.Expeditions["EXP_FARM_APPROACH"], 424242UL, new Dictionary<string, object>());
                Outcome mv; rt.TryMove("NODE_EXP_FARM_GATE", out mv);
                rt.TryMove("NODE_EXP_FARM_YARD", out mv);
                foreach (var ch in rt.Party) ch.BaseStats["наблюдательность"] = 20;
                rt.SearchRoom(null);
                Expect(rt.Current.Room.Searched, "not searched before save");
                string json = rt.ExportState();
                var rt2 = ExpeditionRuntime.ImportState(lib, json);
                Expect(rt2 != null && rt2.Current != null && rt2.Current.Room != null, "import lost the room");
                Expect(rt2.Current.Room.Searched, "searched flag lost on load");
                int d1 = 0; foreach (var o in rt2.Current.Room.Objects) if (o.Discovered) d1++;
                var s = rt2.SearchRoom(null);
                int d2 = 0; foreach (var o in rt2.Current.Room.Objects) if (o.Discovered) d2++;
                Expect(s.Check == null && d2 == d1, "loaded run searched again: " + d1 + "->" + d2);
            });

            Case("room_search_reward_not_doubled", () =>
            {
                var rt = new ExpeditionRuntime(lib, lib.Expeditions["EXP_FARM_APPROACH"], 424242UL, new Dictionary<string, object>());
                Outcome mv; rt.TryMove("NODE_EXP_FARM_GATE", out mv);
                rt.TryMove("NODE_EXP_FARM_YARD", out mv);
                foreach (var ch in rt.Party) ch.BaseStats["наблюдательность"] = 20;
                rt.SearchRoom(null);
                var inv0 = rt.Inventory.Count; var items0 = 0;
                foreach (var st in rt.Inventory) items0 += st.Count;
                rt.SearchRoom(null); rt.SearchRoom(null);
                var inv1 = rt.Inventory.Count; var items1 = 0;
                foreach (var st in rt.Inventory) items1 += st.Count;
                Expect(inv0 == inv1 && items0 == items1, "inventory grew on repeated search: " + items0 + "->" + items1);
            });

            Case("room_search_time_charged_once", () =>
            {
                var rt = new ExpeditionRuntime(lib, lib.Expeditions["EXP_FARM_APPROACH"], 424242UL, new Dictionary<string, object>());
                Outcome mv; rt.TryMove("NODE_EXP_FARM_GATE", out mv);
                rt.TryMove("NODE_EXP_FARM_YARD", out mv);
                foreach (var ch in rt.Party) ch.BaseStats["наблюдательность"] = 20;
                int t0 = rt.TimeUnits;
                rt.SearchRoom(null);
                int t1 = rt.TimeUnits;
                Expect(t1 > t0, "first search charged no time");
                rt.SearchRoom(null);
                Expect(rt.TimeUnits == t1, "blocked search still charged time: +" + (rt.TimeUnits - t1));
            });

            // spec v2 §5 — graphics registry contract (UiArt)
            Case("ui_registry_clean", () =>
            {
                Resonance.Art.UiArt.ResetForTesting();
                int n = 0; var seen = new HashSet<string>();
                foreach (var e in Resonance.Art.UiArt.Entries)
                {
                    n++;
                    Expect(seen.Add(e.Key), "duplicate registry key " + e.Key);
                    Expect(!string.IsNullOrEmpty(e.File), "empty file for " + e.Key);
                }
                Expect(n >= 60, "registry entries=" + n);
                var le = new List<string>(Resonance.Art.UiArt.LoadErrors);
                Expect(le.Count == 0, "loadErrors: " + Join(le));
            });

            Case("ui_portraits_reuse_novel_art", () =>
            {
                var sp = Resonance.Art.UiArt.Get("PORTRAIT_IRENA");
                Expect(sp != null && sp.texture != null, "PORTRAIT_IRENA null");
                Expect(Resonance.Art.UiArt.PortraitKeyFor("CHAR_irena_558e72") == "PORTRAIT_IRENA",
                    "key for CHAR_irena_558e72 = " + Resonance.Art.UiArt.PortraitKeyFor("CHAR_irena_558e72"));
                Expect(Resonance.Art.UiArt.PortraitFor("CHAR_unknown_000000") != null, "generic portrait null");
            });

            Case("ui_item_icon_fallback_chain", () =>
            {
                var real = Resonance.Art.UiArt.ItemIcon("ITEM_BANDAGE", "medical");
                Expect(real != null && real.name == "ICON_ITEM_BANDAGE", "bandage -> " + (real == null ? "null" : real.name));
                var cat = Resonance.Art.UiArt.ItemIcon("ITEM_NOT_DEFINED_EVER", "consumable");
                Expect(cat != null && cat.name == "ICON_CAT_CONSUMABLE", "unknown item -> " + (cat == null ? "null" : cat.name));
                Expect(Resonance.Art.UiArt.StatusIcon("WOUND_LIGHT") != null, "status icon null");
            });

            Case("ui_missing_key_placeholders", () =>
            {
                var ph = Resonance.Art.UiArt.Get("KEY_TOTALLY_ABSENT");
                Expect(ph != null && ph.texture != null, "placeholder null");
                var tex = ph.texture as Texture2D;
                Expect(tex != null && tex.width > 0, "placeholder texture empty");
            });

            Case("ui_same_name_replace_contract", () =>
            {
                // a dropped PNG must be picked up through the registry file, no code path changes:
                // every registered key with an existing file resolves to that file's texture
                int checkedFiles = 0;
                foreach (var e in Resonance.Art.UiArt.Entries)
                {
                    var asset = UnityEngine.Resources.Load<Texture2D>(e.File);
                    if (asset == null) continue;
                    var sp = Resonance.Art.UiArt.Get(e.Key);
                    Expect(sp != null && sp.texture == asset, "key " + e.Key + " does not resolve to its file " + e.File);
                    checkedFiles++;
                }
                Expect(checkedFiles >= 40, "only " + checkedFiles + " registry files found on disk");
            });

            Resonance.Verify.CombatTestHarness.RunAll();

            Debug.Log("EXPTEST SUMMARY: pass=" + _pass + " fail=" + _fail);
        }

        static bool Injected(ExpeditionRuntime rt)
        {
            foreach (var n in rt.Nodes) if (!string.IsNullOrEmpty(n.PendingEncounterId)) return true;
            return false;
        }

        static string[] Nodes(Resonance.Expedition.ExpeditionRuntime rt)
        {
            var arr = new string[rt.Nodes.Count];
            for (int i = 0; i < rt.Nodes.Count; i++) arr[i] = rt.Nodes[i].Id;
            return arr;
        }

        static string Join(List<string> l) { return string.Join(" | ", l.ToArray()); }

        static void Case(string name, Action body)
        {
            try { body(); _pass++; Debug.Log("EXPTEST PASS " + name); }
            catch (Exception e) { _fail++; Debug.LogError("EXPTEST FAIL " + name + ": " + e.Message); }
        }

        static void Expect(bool cond, string info)
        {
            if (!cond) throw new Exception("false (" + info + ")");
        }
    }
}
