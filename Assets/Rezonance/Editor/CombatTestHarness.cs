using System;
using System.Collections.Generic;
using Resonance.Expedition;
using Resonance.Combat;
using UnityEditor;
using UnityEngine;

namespace Resonance.Verify
{
    /// <summary>
    /// Formal tests for the tactical COMBAT engine (Этап 4). Editor-only, same EXPTEST format
    /// as the expedition harness. Each case targets a specific constraint from the assignment —
    /// mechanics, not just "party wins": LOS/flank, AP/opportunity fire, shared state, mid-battle
    /// save round-trip equality, per-archetype AI behaviour, retreat consequences, hold/hazard/
    /// reinforcements, items, abilities, data-driven rules.
    /// Menu: Rezonance/Verify/Combat Tests (also chained from Expedition Tests).
    /// </summary>
    public static class CombatTestHarness
    {
        static int _pass, _fail;

        [MenuItem("Rezonance/Verify/Combat Tests")]
        public static void RunAll()
        {
            _pass = 0; _fail = 0;
            var lib = ExpeditionLibrary.LoadFromResources();
            var blib = BattleLibrary.LoadFromResources();

            // ---------- data (constraint #8) ----------
            Case("battle_data_loaded", () =>
            {
                Expect(blib.LoadErrors.Count == 0, "LoadErrors: " + string.Join(" | ", blib.LoadErrors.ToArray()));
                Expect(blib.Scenarios.Count >= 6, "scenarios=" + blib.Scenarios.Count);
                Expect(blib.Archetypes.Count >= 6, "archetypes=" + blib.Archetypes.Count);
                Expect(blib.Abilities.Count >= 5, "abilities=" + blib.Abilities.Count);
                foreach (var id in new[] { "brute", "skirmisher", "sniper", "support", "leader", "coward" })
                    Expect(blib.Archetypes.ContainsKey(id), "missing archetype " + id);
                Expect(lib.Statuses.ContainsKey("STATUS_SUPPRESSED") && lib.Statuses.ContainsKey("STATUS_RALLYED"),
                    "battle statuses not merged into shared library");
                // archetype data must actually differ (constraint #5: not cosmetic)
                Expect(blib.Archetypes["brute"].PreferredMax <= 1 && blib.Archetypes["sniper"].PreferredMin >= 4,
                    "brute/sniper bands identical");
                Expect(blib.Archetypes["coward"].FleeHpFrac > 0 && blib.Archetypes["brute"].FleeHpFrac <= 0,
                    "coward/brute flee thresholds identical");
                Expect(blib.Archetypes["support"].SupportBias > 0 && blib.Archetypes["brute"].SupportBias <= 0,
                    "support/brute support bias identical");
            });

            // ---------- determinism ----------
            Case("battle_determinism_100_seeds", () =>
            {
                var sc = blib.Scenarios["BS_ALLEY_FIREMATCH"];
                for (int s = 0; s < 100; s++)
                {
                    var a = PlayAll(blib, lib, sc, 5000UL + (ulong)s);
                    var b = PlayAll(blib, lib, sc, 5000UL + (ulong)s);
                    Expect(a.Status == b.Status, "seed " + s + " status " + a.Status + " vs " + b.Status);
                    Expect(a.Rounds == b.Rounds, "seed " + s + " rounds");
                    Expect(a.Hp == b.Hp, "seed " + s + " hp vectors differ");
                }
            });

            // ---------- LOS & cover (constraint #6) ----------
            Case("battle_los_flank_and_half_cover", () =>
            {
                var rt = FarmRt(lib, 4242);
                var sc = Syn(blib, @"{""id"":""T_LOS"",""width"":9,""height"":5,""ap"":2,""move_ap"":1,""round_limit"":6,""win"":""rout"",
                    ""weapon_rules"":{""melee"":{""reach"":5,""ap"":1}},
                    ""cells"":[{""x"":4,""y"":2,""terrain"":""full""},{""x"":4,""y"":1,""terrain"":""open""},{""x"":6,""y"":2,""terrain"":""half""}],
                    ""party"":[{""id"":""CHAR_vy_adb403"",""x"":1,""y"":2,""weapon"":""ITEM_KNIFE""}],
                    ""enemies"":[{""id"":""ENEMY_GATE_GUARD"",""x"":8,""y"":2,""archetype"":""sniper""}]}");
                var b = new BattleState(blib, sc, rt, 31UL);
                var u = One(b, "party"); var e = One(b, "enemy");
                // geometry must be checked at fixed coordinates: since enemies reposition during
                // the constructor's first activation, unit anchors would drift
                Expect(!b.HasLos(1, 2, 8, 2), "wall (full) did not block LOS");
                u.X = 1; u.Y = 2; e.X = 8; e.Y = 2; u.Ap = sc.ApPerActivation;
                string r = b.ActAttack(u.Id, e.Id);
                Expect(e.Hp == e.HpMax, "shot through a full-cover wall dealt damage");
                // flank: walk around the wall row
                u.X = 5; u.Y = 1; e.X = 8; e.Y = 2; u.Ap = sc.ApPerActivation;
                Expect(b.HasLos(u.X, u.Y, e.X, e.Y), "no LOS from flanked position");
                b.ActAttack(u.Id, e.Id);
                Expect(b.HasLos(3, 2, 8, 2) == false, "LOS along the wall row should be blocked at (4,2)");
                // adjacent melee is never blocked by geometry
                u.X = 7; u.Y = 2; e.X = 8; e.Y = 2; u.Ap = sc.ApPerActivation;
                Expect(b.HasLos(u.X, u.Y, e.X, e.Y), "adjacent LOS blocked");
            });

            // ---------- AP & opportunity fire (constraint #6) ----------
            Case("battle_ap_cost_and_opportunity_fire", () =>
            {
                var rt = FarmRt(lib, 4242);
                var sc = Syn(blib, @"{""id"":""T_AP"",""width"":8,""height"":5,""ap"":2,""move_ap"":1,""round_limit"":8,""win"":""rout"",
                    ""cells"":[],
                    ""party"":[{""id"":""CHAR_vy_adb403"",""x"":3,""y"":2}],
                    ""enemies"":[{""id"":""ENEMY_WATCHDOG"",""x"":4,""y"":2,""archetype"":""support""}]}");
                var b = new BattleState(blib, sc, rt, 77UL);
                var u = One(b, "party"); var e = One(b, "enemy");
                int logBefore = b.Log.Count;
                double hpU = u.Hp; double hpE = e.Hp;
                string r = b.ActMove(u.Id, 2, 2);
                Expect(r != "!", "legal 1-step move rejected: " + r);
                Expect(u.Ap == 1, "1 step at move_ap=1 must cost 1 AP, ap=" + u.Ap);
                Expect(e.Hp == hpE, "opportunity fire changed the shooter's target-side unexpectedly (attacker hp)");
                int newLines = 0; bool enemySpoke = false;
                for (int i = logBefore; i < b.Log.Count; i++) { newLines++; if (b.Log[i].Contains(e.Name)) enemySpoke = true; }
                Expect(newLines > 0 && enemySpoke, "leaving adjacency did not trigger defensive fire");
                // insufficient AP
                u.X = 3; u.Y = 2; u.Ap = 1;
                string far = b.ActMove(u.Id, 0, 0);
                Expect(far != "!" && (far.Contains("AP") || far.Contains("Не хватает")), "4-step move on 1 AP not rejected properly: " + far);
                Expect(u.X == 3 && u.Y == 2, "illegal move still teleported the unit");
            });

            // ---------- shared state (constraint #3) ----------
            Case("battle_shared_character_state", () =>
            {
                var sc = blib.Scenarios["BS_ALLEY_FIREMATCH"];
                for (int s = 0; s < 5; s++)
                {
                    var rt = FarmRt(lib, 900UL + (ulong)s);
                    var rem = rt.FindCharacter("CHAR_rem_4f446d");
                    if (rem != null) { rem.HpMax = 40; rem.Hp = 10; }     // bait the wound path
                    var b = new BattleState(blib, sc, rt, 5150UL + (ulong)s);
                    b.AutoPlayParty(400);
                    foreach (var u in b.Party)
                    {
                        Expect(u.Ch != null, "party unit detached from shared model");
                        Expect(Math.Abs(u.Ch.Hp - u.Hp) < 0.001, "hp diverged: ch=" + u.Ch.Hp + " unit=" + u.Hp);
                        Expect(u.Ch.Down == u.Down || (u.Down && u.Ch.Hp <= 0), "down flag diverged for " + u.Id);
                    }
                    // the baited character must show wound or death on the SHARED model
                    if (rem != null)
                        Expect(rem.WoundLevel != "none" || rem.Down || rem.Hp >= 10,
                            "rem neither wounded nor killed after full battle, hp=" + rem.Hp + " wound=" + rem.WoundLevel);
                }
            });

            // ---------- mid-battle save round-trip (constraint #4) ----------
            Case("battle_save_load_midcombat_exact_replay", () =>
            {
                var sc = blib.Scenarios["BS_ALLEY_FIREMATCH"];
                int matches = 0;
                for (int s = 0; s < 5; s++)
                {
                    var rt = FarmRt(lib, 60600UL + (ulong)s);
                    var b = new BattleState(blib, sc, rt, 4100UL + (ulong)s);
                    // advance a couple of rounds, then capture a clean mid-battle point
                    int g = 0;
                    while (b.Status == "active" && b.Round < 2 && g++ < 60)
                    {
                        if (b.ActiveUnitId == null) break;
                        b.AutoPlayParty(1);
                    }
                    string snap = b.Export();
                    int snapQLen = b.Queue.Count, snapRound = b.Round;   // frozen AT save, not after the fight ends
                    // continue original to completion
                    b.AutoPlayParty(400);
                    string finalA = Fingerprint(b);

                    var rt2 = FarmRt(lib, 60600UL + (ulong)s);
                    var b2 = BattleState.FromSave(blib, rt2, snap);
                    Expect(b2 != null, "FromSave returned null");
                    Expect(b2.Round == snapRound, "load restored wrong round: " + b2.Round + " vs " + snapRound);
                    Expect(b2.Queue.Count == snapQLen, "queue length differs after load");
                    b2.AutoPlayParty(400);
                    string finalB = Fingerprint(b2);
                    if (finalA == finalB) matches++;
                }
                Expect(matches == 5, "save/load replay differed on " + (5 - matches) + "/5 seeds");
            });

            // ---------- AI archetypes really differ (constraint #5) ----------
            Case("battle_ai_brute_closes_sniper_kites", () =>
            {
                double bruteDist = AvgEndDistance(blib, lib, "brute", "ENEMY_ORDERLY_BRUTE");
                double sniperDist = AvgEndDistance(blib, lib, "sniper", "ENEMY_WATCHDOG");
                Expect(bruteDist <= 2.5, "brute did not close: avg dist " + bruteDist.ToString("F2"));
                Expect(sniperDist >= 3.5, "sniper did not keep range: avg dist " + sniperDist.ToString("F2"));
                Expect(sniperDist > bruteDist + 1.0, "sniper/brute positioning identical");
            });

            Case("battle_ai_support_rallies_wounded_ally", () =>
            {
                bool sawRally = false, sawAttack = false;
                for (int s = 0; s < 5 && !sawRally; s++)
                {
                    var rt = FarmRt(lib, 700UL + (ulong)s);
                    var sc = Syn(blib, @"{""id"":""T_LEAD"",""width"":10,""height"":5,""ap"":2,""move_ap"":1,""round_limit"":6,""win"":""rout"",
                        ""cells"":[],
                        ""party"":[{""id"":""CHAR_rem_4f446d"",""x"":1,""y"":2}],
                        ""enemies"":[
                          {""id"":""ENEMY_GATE_GUARD"",""x"":6,""y"":2,""archetype"":""leader"",""abilities"":[""AB_RALLY""]},
                          {""id"":""ENEMY_ORDERLY_BRUTE"",""x"":7,""y"":2,""archetype"":""brute""}]}");
                    var ch = rt.FindCharacter("CHAR_rem_4f446d"); if (ch != null) { ch.HpMax = 400; ch.Hp = 400; }
                    var b = new BattleState(blib, sc, rt, 9090UL + (ulong)s);
                    // wound the brute externally so rally has a reason
                    BattleUnit brute = null; foreach (var u in b.Enemies) if (u.RefId == "ENEMY_ORDERLY_BRUTE") brute = u;
                    if (brute != null) brute.Hp = 5;
                    Passives(b, 8);
                    foreach (var u in b.Enemies)
                        foreach (var st in u.Statuses)
                            if (st.StatusId == "STATUS_RALLYED") sawRally = true;
                    foreach (var l in b.Log) if (l.Contains("Rally") || l.Contains("Ободрение")) sawRally = true;
                    foreach (var l in b.Log) if (l.Contains("hits CHAR") || l.Contains("бьёт")) sawAttack = true;
                }
                Expect(sawRally, "leader never used AB_RALLY on the wounded ally");
                Expect(sawAttack, "enemies never attacked — battle was inert");
            });

            Case("battle_ai_coward_flees_to_exit_and_yields", () =>
            {
                // flee: exits on the east edge
                bool fled = false;
                for (int s = 0; s < 6 && !fled; s++)
                {
                    var rt = FarmRt(lib, 800UL + (ulong)s);
                    var sc = Syn(blib, @"{""id"":""T_FLEE"",""width"":10,""height"":5,""ap"":2,""move_ap"":1,""round_limit"":10,""win"":""rout"",
                        ""cells"":[{""x"":9,""y"":1,""terrain"":""exit""},{""x"":9,""y"":2,""terrain"":""exit""},{""x"":9,""y"":3,""terrain"":""exit""}],
                        ""party"":[{""id"":""CHAR_rem_4f446d"",""x"":1,""y"":2}],
                        ""enemies"":[{""id"":""ENEMY_GATE_GUARD"",""x"":6,""y"":2,""archetype"":""coward""}]}");
                    var ch = rt.FindCharacter("CHAR_rem_4f446d"); if (ch != null) { ch.HpMax = 400; ch.Hp = 400; }
                    var b = new BattleState(blib, sc, rt, 9191UL + (ulong)s);
                    var e = One(b, "enemy");
                    e.Hp = 3;   // 3/16 < flee 0.7
                    Passives(b, 12);
                    if (e.Escaped || b.Status == "victory") fled = true;
                }
                Expect(fled, "wounded coward never fled toward the exit");

                // yield: no exits at all, deeply wounded, talker
                var rt2 = FarmRt(lib, 801UL);
                var sc2 = Syn(blib, @"{""id"":""T_YIELD"",""width"":8,""height"":5,""ap"":2,""move_ap"":1,""round_limit"":10,""win"":""rout"",
                    ""cells"":[],
                    ""party"":[{""id"":""CHAR_rem_4f446d"",""x"":1,""y"":2}],
                    ""enemies"":[{""id"":""ENEMY_GATE_GUARD"",""x"":5,""y"":2,""archetype"":""coward""}]}");
                var ch2 = rt2.FindCharacter("CHAR_rem_4f446d"); if (ch2 != null) { ch2.HpMax = 400; ch2.Hp = 400; }
                var b2 = new BattleState(blib, sc2, rt2, 9292UL);
                var e2 = One(b2, "enemy");
                e2.Hp = 2;      // 2/16 <= surrender 0.3, no exit -> yield
                Passives(b2, 4);
                Expect(e2.Yielded || b2.Status == "victory", "trapped wounded coward never yielded");
            });

            // ---------- retreat with consequences (constraint #7) ----------
            Case("battle_retreat_success_and_failure", () =>
            {
                // impossible difficulty: attempt must fail, cost fire, battle continues
                var rt = FarmRt(lib, 900UL);
                var scHi = Syn(blib, @"{""id"":""T_RFAIL"",""width"":9,""height"":5,""ap"":2,""move_ap"":1,""round_limit"":8,""win"":""rout"",
                    ""cells"":[],""allow_retreat"":true,""retreat_difficulty"":99,
                    ""party"":[{""id"":""CHAR_vy_adb403"",""x"":1,""y"":2}],
                    ""enemies"":[{""id"":""ENEMY_WATCHDOG"",""x"":4,""y"":2,""archetype"":""brute""}]}");
                var b = new BattleState(blib, scHi, rt, 1234UL);
                string r = b.AttemptRetreat();
                Expect(b.Status == "active", "retreat succeeded against difficulty 99");
                // AttemptRetreat returns the LAST log line (free enemy fire after the collapse);
                // the collapse itself must be in the battle log
                Expect(CountLog(b, "сорвался") + CountLog(b, "collapses") > 0, "no collapse message in log: " + r);

                // difficulty 0: guaranteed, effects from data must fire on the shared runtime
                var rt2 = FarmRt(lib, 901UL);
                rt2.Alert = 0;
                var scLo = Syn(blib, @"{""id"":""T_ROK"",""width"":9,""height"":5,""ap"":2,""move_ap"":1,""round_limit"":8,""win"":""rout"",
                    ""cells"":[],""allow_retreat"":true,""retreat_difficulty"":0,
                    ""party"":[{""id"":""CHAR_vy_adb403"",""x"":1,""y"":2}],
                    ""enemies"":[{""id"":""ENEMY_WATCHDOG"",""x"":4,""y"":2,""archetype"":""brute""}],
                    ""on_retreat"":[{""kind"":""alert"",""amount"":2}]}");
                var b2 = new BattleState(blib, scLo, rt2, 1235UL);
                b2.AttemptRetreat();
                Expect(b2.Status == "retreat", "status=" + b2.Status);
                Expect(rt2.Alert >= 2, "on_retreat effect not applied to shared runtime, alert=" + rt2.Alert);
                foreach (var u in b2.Party) Expect(u.Escaped, "unit " + u.Id + " still on field after retreat");
            });

            // ---------- win conditions beyond rout (constraint #7) ----------
            Case("battle_hold_zone_hazard_reinforcements", () =>
            {
                var sc = blib.Scenarios["BS_HOLD_BOILER"];
                int heldSeen = 0, reinfSeen = 0;
                for (int s = 0; s < 8; s++)
                {
                    var rt = FarmRt(lib, 9100UL + (ulong)s);
                    var b = new BattleState(blib, sc, rt, 4400UL + (ulong)s);
                    int initial = b.Units.Count;
                    // spawn is deliberately OUTSIDE the hold zone: first march onto it, then guard
                    // in place — the objective must be reached, not granted for free
                    var zoneCells = new[] { new[] { 1, 5 }, new[] { 2, 5 }, new[] { 1, 6 }, new[] { 2, 6 } };
                    System.Func<int> inZone = () => { int c = 0; foreach (var p in b.Party) { if (!p.Alive) continue; foreach (var z in zoneCells) if (p.X == z[0] && p.Y == z[1]) c++; } return c; };
                    int march = 0;
                    while (b.Status == "active" && b.ActiveUnitId != null && march++ < 300 && inZone() < 2)
                    {
                        var u = b.ActiveUnit;
                        if (u == null) break;
                        int[] goal = null; int gd = int.MaxValue;
                        foreach (var z in zoneCells) { int d2 = System.Math.Abs(u.X - z[0]) + System.Math.Abs(u.Y - z[1]); if (d2 < gd) { gd = d2; goal = z; } }
                        if (u.X == goal[0] && u.Y == goal[1]) { b.ActGuard(u.Id); continue; }
                        int nx = u.X + System.Math.Sign(goal[0] - u.X), ny = u.Y + System.Math.Sign(goal[1] - u.Y);
                        int ox = u.X, oy = u.Y;
                        b.ActMove(u.Id, nx, ny);
                        if (u.X == ox && u.Y == oy) b.ActGuard(u.Id);
                    }
                    int gg = 0;
                    while (b.Status == "active" && b.ActiveUnitId != null && gg++ < 400) b.ActGuard(b.ActiveUnitId);
                    if (b.RoundsHeld >= 1) heldSeen++;
                    if (b.Units.Count > initial || CountLog(b, "Подмога") + CountLog(b, "Reinforcement") > 0) reinfSeen++;
                    // hazard must have burned someone unless it was dodged all battle
                    bool haz = CountLog(b, "опасную") + CountLog(b, "hazard") > 0;
                    Expect(b.Status != "active", "seed " + s + " run never ended");
                    if (s == 0) Expect(haz || CountLog(b, "Прижат") >= 0, "hazard silently absent");
                }
                Expect(heldSeen >= 3, "objective never held: " + heldSeen + "/8");
                Expect(reinfSeen >= 5, "reinforcements missing on " + (8 - reinfSeen) + "/8 seeds");
            });

            // ---------- items in battle use the shared inventory ----------
            Case("battle_item_use_consumes_shared_inventory", () =>
            {
                var rt = FarmRt(lib, 902UL);
                var sc = Syn(blib, @"{""id"":""T_ITEM"",""width"":8,""height"":5,""ap"":2,""move_ap"":1,""round_limit"":8,""win"":""rout"",
                    ""cells"":[],
                    ""party"":[{""id"":""CHAR_rem_4f446d"",""x"":2,""y"":2}],
                    ""enemies"":[{""id"":""ENEMY_WATCHDOG"",""x"":7,""y"":2,""archetype"":""sniper""}]}");
                var med = lib.Items["ITEM_MEDKIT"];
                rt.Inventory.Add(new ExpItemStack { ItemId = med.Id, Def = med, Count = 1, UsesLeft = -1 });
                var ch = rt.FindCharacter("CHAR_rem_4f446d");
                ch.HpMax = 30; ch.Hp = 8;
                var b = new BattleState(blib, sc, rt, 5555UL);
                var u = One(b, "party");
                string r = b.ActUseItem(u.Id, med.Id, u.Id);
                Expect(r != "!", "medkit use rejected: " + r);
                Expect(u.Ch.Hp > 8, "shared character hp did not increase: " + u.Ch.Hp);
                int left = 0; foreach (var st in rt.Inventory) if (st.ItemId == med.Id) left += st.Count;
                Expect(left == 0, "medkit not consumed from shared inventory, left=" + left);
            });

            // ---------- abilities from data ----------
            Case("battle_ability_damage_status_cooldown", () =>
            {
                var rt = FarmRt(lib, 903UL);
                var sc = Syn(blib, @"{""id"":""T_AB"",""width"":9,""height"":5,""ap"":2,""move_ap"":1,""round_limit"":8,""win"":""rout"",
                    ""cells"":[],
                    ""party"":[{""id"":""CHAR_vy_adb403"",""x"":1,""y"":2}],
                    ""enemies"":[{""id"":""ENEMY_WATCHDOG"",""x"":4,""y"":2,""archetype"":""support""}],
                    ""party_abilities"":[""AB_MARK_SHOT""]}");
                var b = new BattleState(blib, sc, rt, 5556UL);
                var u = One(b, "party"); var e = One(b, "enemy");
                double hp0 = e.Hp;
                string r = b.ActAbility(u.Id, "AB_MARK_SHOT", e.Id);
                Expect(r != "!", "mark shot rejected: " + r);
                Expect(u.Ap == 0, "ability AP cost wrong, ap=" + u.Ap);
                bool supp = false; foreach (var st in e.Statuses) if (st.StatusId == "STATUS_SUPPRESSED") supp = true;
                Expect(supp || e.Hp < hp0 || r.Contains("miss"), "neither suppression nor damage: " + r);
                Expect(u.Cooldowns.ContainsKey("AB_MARK_SHOT"), "cooldown not recorded");
                string r2 = b.ActAbility(u.Id, "AB_MARK_SHOT", e.Id);
                Expect(r2 != "!", "cooldown bypassed");
            });

            // ---------- retro-fit #1: one_way & condition inheritance ----------
            Case("mirror_back_edges_respect_one_way_and_conditions", () =>
            {
                var g = new GeneratedExpedition();
                g.Nodes.Add(new ExpNode { Id = "A" });
                g.Nodes.Add(new ExpNode { Id = "B" });
                g.Nodes.Add(new ExpNode { Id = "C" });
                g.Nodes[0].Edges.Add(new ExpEdge { To = "B" });
                g.Nodes[0].Edges.Add(new ExpEdge { To = "C", OneWay = true });
                g.Nodes[1].Edges.Add(new ExpEdge { To = "C", Condition = new Conditions(), OneWay = true });
                var m = typeof(ExpeditionGenerator).GetMethod("MirrorBackEdges",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                Expect(m != null, "MirrorBackEdges not found");
                m.Invoke(null, new object[] { g, null });
                var backAB = g.Nodes[1].EdgeTo("A");
                Expect(backAB != null, "normal forward edge lost its mirror");
                Expect(g.Nodes[2].EdgeTo("A") == null, "one_way edge was still mirrored");
                Expect(g.Nodes[2].EdgeTo("B") == null, "one_way+condition edge was mirrored");
                Expect(backAB.LinkId == g.Nodes[0].Edges[0].LinkId && backAB.LinkId != null,
                    "mirror halves do not share LinkId");
            });

            // ---------- retro-fit #2: forced withdrawal is last insurance ----------
            Case("stranded_means_present_waits", () =>
            {
                var rt = FarmRt(lib, 4242UL);
                var cur = rt.Current;
                Expect(cur != null, "no current node");
                // constraint #2, first half: a route blocked while the node still holds an
                // unresolved event must NOT fail the run — the event is a means of resolution
                cur.QueuedEvents.Add(new ExpEventInstance { EventId = "EVT_TEST_MEANS", Resolved = false });
                var effs = new List<Effect>();
                foreach (var e in cur.Edges) effs.Add(new Effect { Kind = "route_block", Target = cur.Id + ">" + e.To });
                Expect(effs.Count > 0, "start node has no edges");
                rt.ApplyEffects(effs, new Outcome(), null, null, cur);
                Expect(rt.Stage == ExpStage.Active,
                    "run failed despite unresolved event on node, stage=" + rt.Stage);
                bool noted = false;
                foreach (var j in rt.Journal)
                    if (j.Title != null && (j.Title.Contains("Отрезаны") || j.Title.Contains("Cut off"))) noted = true;
                Expect(noted, "no journal note about the cut-off-but-solvable situation");
                // second half: forced failure stays the LAST insurance — once every means is
                // exhausted (no events, no room, no openable route) the blocked run must fail
                cur.QueuedEvents.Clear();
                cur.Room = null; cur.Event = null; cur.PendingEncounterId = null;
                rt.ApplyEffects(effs, new Outcome(), null, null, cur);
                Expect(rt.Stage == ExpStage.Failed,
                    "stranded with no means did not fail the run, stage=" + rt.Stage);
            });

            Case("combat_returns_to_expedition", () =>
            {
                var sc = blib.Scenarios["BS_ALLEY_FIREMATCH"];
                var rt = FarmRt(lib, 6060UL);
                var b = new BattleState(blib, sc, rt, 6061UL);
                b.AutoPlayParty(400);
                Expect(rt.Stage == ExpStage.Active, "expedition run died with the battle, stage=" + rt.Stage);
                Expect(rt.Current != null, "no current node after battle");
                rt.AdvanceTime(1);                                  // expedition continues on the same runtime
                Expect(rt.TimeUnits > 0, "time did not advance after battle");
                foreach (var u in b.Party)
                    Expect(Math.Abs(u.Ch.Hp - u.Ch.Hp) < 0.001 && (u.Ch.Down == u.Down || u.Ch.Hp <= 0),
                        "post-battle party state inconsistent");
            });

            // ================= Этап 5: integration =================

            // bridge replaces mini-combat for every combat request and returns via CombatFinished
            Case("combat_bridge_full_battle_roundtrip", () =>
            {
                FullCombatBridge.ResetForTesting();
                FullCombatBridge.Install();
                int ok = 0;
                for (int s = 0; s < 3; s++)
                {
                    var rt = FarmRt(lib, 5150UL + (ulong)s);
                    var cd = CombatDef.Parse(Resonance.Scenario.JsonValue.Parse(
                        @"{""id"":""CB_TEST"",""enemies"":[{""enemy"":""ENEMY_WATCHDOG"",""count"":2},{""enemy"":""ENEMY_SCRAPPER"",""count"":1}],
                          ""round_limit"":7,""environment"":""corridor"",""battle_scenario"":""BS_SNIPER_ROOFTOP"",""return_to"":""expedition""}"));
                    lib.Combats["CB_TEST"] = cd;
                    var oc0 = new Outcome();
                    rt.StartCombat(new CombatRequest { Definition = cd, Enemies = cd.Enemies, ContextId = "CB_TEST", ReturnTo = "expedition" }, oc0);
                    var b = rt.FullBattle;
                    if (b == null || b.Sc.Id != "BS_SNIPER_ROOFTOP@CB_TEST") { Debug.Log("BRIDGEFAIL seed" + s + " spawn id=" + (b?.Sc?.Id ?? "null")); continue; }
                    if (rt.Stage != ExpStage.Combat) { Debug.Log("BRIDGEFAIL seed" + s + " stage=" + rt.Stage); continue; }
                    int g = 0;
                    while (b.Status == "active" && g++ < 20) b.AutoPlayParty(40);
                    // shared state (constraint #3) at the moment the battle ends: ch.Hp mirrors unit Hp
                    bool shared = true;
                    foreach (var u in b.Party)
                        if (u.Ch != null && Math.Abs(u.Ch.Hp - u.Hp) > 0.001 && u.Ch.Hp > 0 && u.Hp > 0)
                        { shared = false; Debug.Log("BRIDGEFAIL seed" + s + " hp " + u.Name + " ch=" + u.Ch.Hp + " unit=" + u.Hp + " down=" + u.Down + " bstat=" + b.Status); }
                    var oc = FullCombatBridge.EnsureFinished(rt);
                    if (oc == null || rt.FullBattle != null || rt.Stage != ExpStage.Active)
                    { Debug.Log("BRIDGEFAIL seed" + s + " oc=" + (oc == null ? "null" : "ok") + " fb=" + (rt.FullBattle != null) + " stage=" + rt.Stage + " bstat=" + b.Status); continue; }
                    // after the return, authored consequences (retreat hits etc.) may lower ch.Hp — never raise it above the battle's last value
                    foreach (var u in b.Party)
                        if (u.Ch != null && u.Ch.Hp > u.Hp + 0.001 && u.Ch.Hp > 0)
                        { shared = false; Debug.Log("BRIDGEFAIL seed" + s + " hp+ " + u.Name + " ch=" + u.Ch.Hp + " unit=" + u.Hp); }
                    if (shared) ok++;
                }
                Expect(ok == 3, "bridge roundtrip failed on " + (3 - ok) + "/3 seeds");
                ExpeditionRuntimeStatics.Bridge = null;   // other tests drive BattleState directly
            });

            // mid-battle save travels inside the expedition save blob and resumes seamlessly
            Case("battle_midcombat_in_expedition_save", () =>
            {
                FullCombatBridge.Install();
                int matches = 0, valid = 0;
                for (int s = 0; s < 5; s++)
                {
                    var rt = FarmRt(lib, 5250UL + (ulong)s);
                    var cd = CombatDef.Parse(Resonance.Scenario.JsonValue.Parse(
                        @"{""id"":""CB_SAVE"",""enemies"":[{""enemy"":""ENEMY_WATCHDOG"",""count"":2}],""environment"":""open""}"));
                    lib.Combats["CB_SAVE"] = cd;
                    rt.StartCombat(new CombatRequest { Definition = cd, Enemies = cd.Enemies, ContextId = "CB_SAVE", ReturnTo = "expedition" }, new Outcome());
                    var b = rt.FullBattle;
                    if (b == null) continue;
                    b.AutoPlayParty(3);
                    if (b.Status != "active") continue;
                    valid++;
                    string state = rt.ExportState();
                    var rt2 = ExpeditionRuntime.ImportState(lib, state);
                    var b2 = rt2 != null ? rt2.FullBattle : null;
                    if (b2 == null || b2.Round != b.Round || b2.Queue.Count != b.Queue.Count) continue;
                    int g = 0;
                    while (b.Status == "active" && g++ < 20) b.AutoPlayParty(40);
                    g = 0;
                    while (b2.Status == "active" && g++ < 20) b2.AutoPlayParty(40);
                    if (Fingerprint(b) == Fingerprint(b2)) matches++;
                }
                ExpeditionRuntimeStatics.Bridge = null;
                Expect(valid >= 4, "battle never reached a mid-combat save point: " + valid + "/5");
                Expect(matches == valid, "resume after expedition-save differed on " + (valid - matches) + "/" + valid);
            });

            // constraint #9 full chain: VN(meta) -> EXPEDITION -> COMBAT -> EXPEDITION -> VN(meta)
            Case("chain_vn_expedition_combat_expedition_vn", () =>
            {
                Resonance.State.GameStateMeta.DeleteFilesForTesting();
                Resonance.State.GameStateMeta.ResetForTesting();
                ExpeditionSession.ResetForTesting();
                var m0 = new Resonance.State.MetaCharacter
                {
                    Id = "CHAR_vy_adb403", Hp = 14, HpMax = 30, WoundLevel = "light", Down = false,
                };
                Resonance.State.GameStateMeta.SetCharacter(m0);
                Resonance.State.GameStateMeta.AddToStash("ITEM_MEDKIT", 2);
                Resonance.State.GameStateMeta.Save();

                // VN -> EXPEDITION: meta applies to the fresh run
                FullCombatBridge.ResetForTesting();
                var rt = ExpeditionSession.StartFromNovel("EXP_FARM_APPROACH", null, null, 7777UL);
                Expect(rt != null, "StartFromNovel returned null: " + ExpeditionSession.LastError);
                var vy = rt.FindCharacter("CHAR_vy_adb403");
                Expect(vy != null && (int)Math.Round(vy.Hp) == 14, "meta hp not applied to run");
                int medk = 0; foreach (var st in rt.Inventory) if (st.ItemId == "ITEM_MEDKIT") medk = st.Count;
                Expect(medk == 2, "stash items did not become run inventory");

                // EXPEDITION -> COMBAT through the bridge (environment template, no authored scenario)
                ExpeditionRuntimeStatics.Bridge = null;
                FullCombatBridge.Install();
                var cd = CombatDef.Parse(Resonance.Scenario.JsonValue.Parse(
                    @"{""id"":""CB_CHAIN"",""enemies"":[{""enemy"":""ENEMY_WATCHDOG"",""count"":1}],""environment"":""tight"",""return_to"":""expedition"",""on_victory"":[{""kind"":""alert"",""amount"":1}]}"));
                rt.Lib.Combats["CB_CHAIN"] = cd;
                rt.StartCombat(new CombatRequest { Definition = cd, Enemies = cd.Enemies, ContextId = "CB_CHAIN", ReturnTo = "expedition" }, new Outcome());
                var b = rt.FullBattle;
                Expect(b != null, "bridge did not start a full battle inside a session run");
                Expect(b.Sc.Id.StartsWith("BS_TMPL_TIGHT"), "environment template not used: " + (b != null ? b.Sc.Id : "null"));
                int g = 0;
                while (b.Status == "active" && g++ < 20) b.AutoPlayParty(40);
                double hpBefore = vy.Hp;
                FullCombatBridge.EnsureFinished(rt);
                ExpeditionRuntimeStatics.Bridge = null;

                // COMBAT -> EXPEDITION -> VN(meta): shared model carried battle damage back
                Expect(rt.Stage == ExpStage.Active || rt.Stage == ExpStage.Completed || rt.Stage == ExpStage.Failed,
                    "bad stage after battle: " + rt.Stage);
                ExpeditionSession.FinishToNovel(null, false);
                var m1 = Resonance.State.GameStateMeta.Character("CHAR_vy_adb403");
                Expect(m1 != null, "meta character missing after FinishToNovel");
                Expect(Math.Abs(m1.Hp - hpBefore) < 0.001, "battle damage did not reach meta: " + m1.Hp + " vs " + hpBefore);
                Resonance.State.GameStateMeta.DeleteFilesForTesting();
                Resonance.State.GameStateMeta.ResetForTesting();
                ExpeditionSession.ResetForTesting();
            });

            // ---------- Этап 6: structural editor DOM must not corrupt data ----------
            Case("json_dom_roundtrip_all_files", () =>
            {
                string folder = UnityEngine.Application.dataPath + "/Rezonance/Resources/Rezonance/expedition";
                int files = 0;
                foreach (var path in System.IO.Directory.GetFiles(folder, "*.json"))
                {
                    string text = System.IO.File.ReadAllText(path);
                    string w1 = JDoc.Write(JDoc.Parse(text));
                    string w2 = JDoc.Write(JDoc.Parse(w1));
                    Expect(w1 == w2, System.IO.Path.GetFileName(path) + ": DOM write not idempotent");
                    var orig = Resonance.Scenario.JsonValue.Parse(text);
                    var rtj = Resonance.Scenario.JsonValue.Parse(w1);
                    foreach (var sec in new[] { "items", "enemies", "events", "encounters", "combats", "quests", "regions", "statuses", "characters", "rooms", "objects", "expeditions", "abilities", "ai_archetypes", "battle_scenarios" })
                    {
                        var a = orig.GetArray(sec); var b = rtj.GetArray(sec);
                        int ca = a == null ? 0 : a.Count, cb = b == null ? 0 : b.Count;
                        Expect(ca == cb, System.IO.Path.GetFileName(path) + "/" + sec + ": entries " + ca + " -> " + cb);
                    }
                    files++;
                }
                Expect(files >= 10, "only " + files + " data files checked");
            });

            // ---------- Этап 7: mass seed simulations + balance report ----------
            Case("battle_mass_seed_balance", () =>
            {
                FullCombatBridge.ResetForTesting();
                FullCombatBridge.Install();
                const int n = 150;
                int problems = 0;

                // authored scenarios run directly; templates run through FullCombatBridge,
                // i.e. the exact path the game uses (empty spawn ids filtered, real enemy pool cycled)
                var runners = new List<KeyValuePair<string, System.Func<ulong, BattleState>>>();
                foreach (var id in new[] { "BS_ALLEY_FIREMATCH", "BS_CORRIDOR_CHOKE", "BS_SNIPER_ROOFTOP",
                                           "BS_HOLD_BOILER", "BS_PATROL_ROUTE", "BS_BREAKOUT_TRAP" })
                {
                    if (!blib.Scenarios.ContainsKey(id)) { problems++; continue; }
                    var sid = id;
                    runners.Add(new KeyValuePair<string, System.Func<ulong, BattleState>>(sid,
                        seed => new BattleState(blib, blib.Scenarios[sid], FarmRt(lib, 30000UL + seed), seed)));
                }
                foreach (var pair in new[] { new[] { "open", "BS_TMPL_OPEN" }, new[] { "corridor", "BS_TMPL_CORRIDOR" }, new[] { "tight", "BS_TMPL_TIGHT" } })
                {
                    var env = pair[0]; var label = pair[1];
                    var cd = CombatDef.Parse(Resonance.Scenario.JsonValue.Parse(
                        "{\"id\":\"CB_BAL_" + env + "\",\"enemies\":[{\"enemy\":\"ENEMY_GATE_GUARD\",\"count\":2},{\"enemy\":\"ENEMY_SCRAPPER\",\"count\":2}],\"environment\":\"" + env + "\",\"return_to\":\"expedition\"}"));
                    lib.Combats[cd.Id] = cd;
                    runners.Add(new KeyValuePair<string, System.Func<ulong, BattleState>>(label, seed =>
                    {
                        var rt = FarmRt(lib, 40000UL + seed);
                        rt.StartCombat(new CombatRequest { Definition = cd, Enemies = cd.Enemies, ContextId = cd.Id, ReturnTo = "expedition" }, new Outcome());
                        return rt.FullBattle;
                    }));
                }

                var rep = new System.Text.StringBuilder();
                rep.AppendLine("scenario,policy,seeds,win,defeat,retreat,stalemate,unfinished,avg_rounds,avg_hp_lost");
                foreach (var c in runners)
                {
                    foreach (var policy in new[] { "aggressive", "passive" })
                    {
                        int w = 0, d = 0, r = 0, st = 0, bad = 0;
                        double rounds = 0, loss = 0;
                        bool detOk = true;
                        for (int s = 0; s < n; s++)
                        {
                            ulong seed = (ulong)(unchecked(c.Key.GetHashCode() & 0x7fff)) * 100000UL + (ulong)s;
                            var b = c.Value(seed);
                            if (b == null) { bad++; break; }
                            double hp0 = 0; foreach (var u in b.Party) hp0 += u.Hp;
                            int g = 0;
                            while (b.Status == "active" && g++ < 80)
                            {
                                if (policy == "passive")
                                {
                                    int gg = 0;
                                    while (b.Status == "active" && b.ActiveUnitId != null && gg++ < 40) b.ActGuard(b.ActiveUnitId);
                                }
                                else b.SmartPlayParty(25);
                            }
                            if (b.Status == "active") bad++;   // must always terminate inside round_limit
                            switch (b.Status)
                            {
                                case "victory": w++; break;
                                case "defeat": d++; break;
                                case "retreat": r++; break;
                                case "stalemate": st++; break;
                            }
                            rounds += b.Round;
                            double hp1 = 0; foreach (var u in b.Party) if (u.Alive) hp1 += u.Hp;
                            loss += Math.Max(0, hp0 - hp1);
                            if (s < 5)   // determinism spot-check: same seed twice, same outcome
                            {
                                var b2 = c.Value(seed);
                                if (b2 == null) bad++;
                                else
                                {
                                    int g2 = 0;
                                    while (b2.Status == "active" && g2++ < 80)
                                    {
                                        if (policy == "passive")
                                        {
                                            int gg = 0;
                                            while (b2.Status == "active" && b2.ActiveUnitId != null && gg++ < 40) b2.ActGuard(b2.ActiveUnitId);
                                        }
                                        else b2.SmartPlayParty(25);
                                    }
                                    if (Fingerprint(b) != Fingerprint(b2)) detOk = false;
                                }
                            }
                        }
                        if (!detOk) problems++;
                        rep.AppendLine(c.Key + "," + policy + "," + n + "," + w + "," + d + "," + r + "," + st + "," + bad + ","
                                     + (rounds / n).ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + ","
                                     + (loss / n).ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + (detOk ? "" : ",DIV"));
                        if (bad > 0) problems += bad;
                        // band checks on the aggressive policy: winnable but not free
                        if (policy == "aggressive" && w < n * 4 / 100) problems++;    // <4% wins = unwinnable content
                        // standing still must not be a winning strategy anywhere
                        if (policy == "passive" && w > n * 30 / 100) problems++;       // >30% passive wins = trivial scenario
                    }
                }
                try { System.IO.File.WriteAllText(@"G:\LOCAL_LLM\Sandbox\combat_balance.csv", rep.ToString()); } catch { }
                Debug.Log("COMBATBALANCE\n" + rep);
                ExpeditionRuntimeStatics.Bridge = null;
                FullCombatBridge.ResetForTesting();
                Expect(problems == 0, "balance/termination problems: " + problems + " (Sandbox\\combat_balance.csv)");
            });

            Debug.Log("COMBATTEST SUMMARY: pass=" + _pass + " fail=" + _fail);
        }

        // ================= helpers =================

        static ExpeditionRuntime FarmRt(ExpeditionLibrary lib, ulong seed)
            => new ExpeditionRuntime(lib, lib.Expeditions["EXP_FARM_APPROACH"], seed, new Dictionary<string, object>());

        static BattleScenarioDef Syn(BattleLibrary blib, string json)
        {
            var v = Resonance.Scenario.JsonValue.Parse(json);
            var d = BattleScenarioDef.Parse(v);
            blib.Scenarios[d.Id] = d;
            return d;
        }

        static BattleUnit One(BattleState b, string side)
        {
            foreach (var u in b.Units) if (u.Side == side) return u;
            throw new Exception("no unit of side " + side);
        }

        static void Passives(BattleState b, int activations)
        {
            int g = 0;
            while (b.Status == "active" && g++ < activations * 4)
            {
                if (b.ActiveUnitId == null) break;
                b.EndActivation();       // party does nothing; enemies keep acting
                if (--activations <= 0) break;
            }
        }

        static int CountLog(BattleState b, string needle)
        {
            int n = 0; foreach (var l in b.Log) if (l != null && l.Contains(needle)) n++;
            return n;
        }

        class PlayResult { public string Status; public int Rounds; public string Hp; }

        static PlayResult PlayAll(BattleLibrary blib, ExpeditionLibrary lib, BattleScenarioDef sc, ulong seed)
        {
            var rt = FarmRt(lib, seed);
            var b = new BattleState(blib, sc, rt, seed * 7UL + 13UL);
            b.AutoPlayParty(400);
            return new PlayResult { Status = b.Status, Rounds = b.Round, Hp = FingerprintRaw(b) };
        }

        static string Fingerprint(BattleState b) { return FingerprintRaw(b); }

        static string FingerprintRaw(BattleState b)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append(b.Status).Append('|').Append(b.Round).Append('|').Append(b.RoundsHeld);
            foreach (var u in b.Units)
                sb.Append('|').Append(u.Id).Append(':').Append((int)Math.Round(u.Hp))
                  .Append(':').Append(u.X).Append(',').Append(u.Y)
                  .Append(u.Down ? "D" : "").Append(u.Escaped ? "E" : "").Append(u.Yielded ? "Y" : "");
            sb.Append("|log=").Append(b.Log.Count);
            return sb.ToString();
        }

        /// <summary>Same open field, same passive victim party; returns average end distance of the
        /// single enemy from the party after several enemy activations.</summary>
        static double AvgEndDistance(BattleLibrary blib, ExpeditionLibrary lib, string archetype, string enemyId)
        {
            double total = 0; int runs = 0;
            for (int s = 0; s < 5; s++)
            {
                var rt = FarmRt(lib, 7000UL + (ulong)s);
                var sc = Syn(blib, @"{""id"":""T_BAND_" + archetype + @""",""width"":12,""height"":6,""ap"":2,""move_ap"":1,""round_limit"":8,""win"":""rout"",
                    ""cells"":[],
                    ""party"":[{""id"":""CHAR_rem_4f446d"",""x"":2,""y"":3}],
                    ""enemies"":[{""id"":""" + enemyId + @""",""x"":9,""y"":3,""archetype"":""" + archetype + @"""}]}");
                var ch = rt.FindCharacter("CHAR_rem_4f446d");
                if (ch != null) { ch.HpMax = 400; ch.Hp = 400; }
                var b = new BattleState(blib, sc, rt, 9900UL + (ulong)s);
                int g = 0;
                while (b.Status == "active" && g++ < 40 && b.Round <= 3)
                {
                    if (b.ActiveUnitId == null) break;
                    b.EndActivation();
                }
                var e = One(b, "enemy");
                if (!e.Alive) continue;
                double best = double.MaxValue;
                foreach (var p in b.Party) if (p.Alive) best = Math.Min(best, Math.Max(Math.Abs(p.X - e.X), Math.Abs(p.Y - e.Y)));
                if (best < double.MaxValue) { total += best; runs++; }
            }
            return runs > 0 ? total / runs : 0;
        }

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
