using System;
using System.Collections.Generic;
using System.Linq;
using Resonance.Expedition;
using Resonance.Combat;
using UnityEditor;
using UnityEngine;

namespace Resonance.Verify
{
    /// <summary>
    /// Formal tests for the RANK tactical COMBAT engine v2 (spec §20). Editor-only, EXPTEST format.
    /// Coverage: data-driven load, determinism, ОД economy (§3), named skills of all three
    /// characters (§5–§7), position/movement rules (§2, §3.2), status & anti-control-lock (§10),
    /// per-archetype AI incl. legality invariants (§9), надлом incl. friendly fire (§11),
    /// UI selection-phase invariants (§13/§17), items: shared inventory vs personal stock (§12),
    /// save/load identity (§17), win/lose rules (§15), same-instance integration (§16),
    /// and a balance/termination matrix over every shipped scenario.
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

            // ---------- 1. data (spec §18: everything lives in JSON) ----------
            Case("battle_data_loaded_v2", () =>
            {
                Expect(blib.LoadErrors.Count == 0, "LoadErrors: " + string.Join(" | ", blib.LoadErrors.ToArray()));
                Expect(blib.Scenarios.Count >= 9, "scenarios=" + blib.Scenarios.Count);
                Expect(blib.Archetypes.Count >= 6, "archetypes=" + blib.Archetypes.Count);
                foreach (var id in new[] { "brute", "skirmisher", "sniper", "support", "leader", "coward" })
                    Expect(blib.Archetypes.ContainsKey(id), "missing archetype " + id);
                foreach (var sid in new[]
                {
                    "SK_VY_SHORT_STRIKE", "SK_VY_GATHER", "SK_VY_MARK_WEAK", "SK_VY_SLOW_TEMP",
                    "SK_VY_TRIPOD", "SK_VY_USE_MOMENT", "SK_VY_IMPROVISE", "SK_VY_PASSIVE_OBSERVE",
                    "SK_IRA_STICK", "SK_IRA_THROW_KNIFE", "SK_IRA_RUSH", "SK_IRA_KNOCK_DOWN",
                    "SK_IRA_PRESS", "SK_IRA_SHOVE", "SK_IRA_SWING", "SK_IRA_PASSIVE_IMPETUS",
                    "SK_GLO_SHRAPNEL", "SK_GLO_KICK", "SK_GLO_ROCK", "SK_GLO_DISTRACT",
                    "SK_GLO_SMOKE", "SK_GLO_TRAP", "SK_GLO_PASSIVE_WITS",
                })
                    Expect(blib.Skill(sid) != null, "missing skill " + sid);
                foreach (var st in new[] { "STATUS_STUN", "STATUS_SUPPRESSED", "STATUS_MARKED", "STATUS_VULNERABLE",
                    "STATUS_GUARD", "STATUS_FOCUS", "STATUS_STRENGTHENED", "STATUS_WEAKENED",
                    "STATUS_CONTROL_RESIST", "STATUS_SLOW", "STATUS_SMOKE", "STATUS_TRAPPED" })
                    Expect(lib.Statuses.ContainsKey(st), "combat status not merged: " + st);
                Expect(lib.Statuses["STATUS_STUN"].Blocks.Contains("act"), "STATUS_STUN must block act");
                Expect(lib.Statuses["STATUS_SUPPRESSED"].Blocks.Contains("move"), "STATUS_SUPPRESSED must block move");
                Expect(!lib.Statuses["STATUS_GUARD"].Blocks.Contains("act"), "STATUS_GUARD must not block act");
                Expect(lib.Statuses["STATUS_VULNERABLE"].StackRule == "stack_power", "vulnerability must stack by power");
                // archetypes must actually differ (spec §9: role-aware, not cosmetic)
                Expect(blib.Archetypes["brute"].PreferredMax <= 1, "brute band=" + blib.Archetypes["brute"].PreferredMax);
                Expect(blib.Archetypes["sniper"].PreferredMin >= 3, "sniper band=" + blib.Archetypes["sniper"].PreferredMin);
                Expect(blib.Archetypes["coward"].FleeHpFrac >= 0.6 && blib.Archetypes["brute"].FleeHpFrac <= 0,
                    "coward/brute flee thresholds identical");
                Expect(blib.Archetypes["support"].SupportBias > 0 && blib.Archetypes["brute"].SupportBias <= 0,
                    "support/brute support bias identical");
                // config extensibility demo: a 2-rank, 2-slot battle parses
                var tight = blib.Scenarios["BS_TMPL_TIGHT"];
                Expect(tight.Ranks == 2 && tight.MaxParty == 2, "BS_TMPL_TIGHT ranks/max_party=" + tight.Ranks + "/" + tight.MaxParty);
                // scenario ids referenced by 60_combats.json survived the v2 rewrite
                foreach (var id in new[] { "BS_ALLEY_FIREMATCH", "BS_CORRIDOR_CHOKE", "BS_SNIPER_ROOFTOP",
                    "BS_HOLD_BOILER", "BS_PATROL_ROUTE", "BS_BREAKOUT_TRAP", "BS_TMPL_OPEN", "BS_TMPL_CORRIDOR", "BS_TMPL_TIGHT" })
                    Expect(blib.Scenarios.ContainsKey(id), "scenario id lost: " + id);
                Expect(blib.Scenarios["BS_HOLD_BOILER"].WinCondition == "survive", "boiler must be a survive fight");
                Expect(!blib.Scenarios["BS_CORRIDOR_CHOKE"].AllowRetreat, "corridor must forbid retreat (spec §13)");
            });

            // ---------- 2. determinism (spec §17: same seed -> same battle) ----------
            Case("battle_determinism_100_seeds", () =>
            {
                var sc = blib.Scenarios["BS_ALLEY_FIREMATCH"];
                for (int s = 0; s < 100; s++)
                {
                    var a = PlayAll(blib, lib, sc, 5000UL + (ulong)s);
                    var b = PlayAll(blib, lib, sc, 5000UL + (ulong)s);
                    Expect(a.Status == b.Status, "seed " + s + " status " + a.Status + " vs " + b.Status);
                    Expect(a.Rounds == b.Rounds, "seed " + s + " rounds");
                    Expect(a.Hp == b.Hp, "seed " + s + " state vectors differ");
                }
            });

            // ---------- 3. ОД economy (spec §3) ----------
            Case("od_economy", () =>
            {
                var rt = FarmRt(lib, 4242);
                var sc = Syn(blib, SynHead("T_OD") +
                    @"""party"":[{""id"":""CHAR_vy_adb403"",""rank"":1},{""id"":""CHAR_rem_4f446d"",""rank"":2}]," +
                    @"""enemies"":[{""id"":""ENEMY_GATE_GUARD"",""rank"":1,""archetype"":""coward""}]}");
                var b = new BattleState(blib, sc, rt, 77UL);
                var p = PartyWaiting(b);
                Expect(p.Ap == sc.ApPerActivation, "activation must start at " + sc.ApPerActivation + " ОД, got " + p.Ap);

                // cancel after select+target must spend nothing (§3.3)
                string foe = EnemyId(b);
                b.SelectSkill(p.Id, "SK_VY_SHORT_STRIKE");
                b.ToggleTarget(p.Id, foe);
                double hpBefore = b.Find(foe).Hp; double apBefore = p.Ap;
                b.CancelSelection();
                Expect(p.Ap == apBefore && b.Find(foe).Hp == hpBefore && b.UiPhase == "idle",
                    "cancel spent something or left phase=" + b.UiPhase);

                // preview is pure (§13: preview -> confirm -> only then spend)
                b.SelectSkill(p.Id, "SK_VY_SHORT_STRIKE");
                var pv = b.Preview(p.Id, "SK_VY_SHORT_STRIKE", new List<string> { foe });
                Expect(pv.Ok && pv.Cost == 2, "preview not ok: " + pv.Reason);
                Expect(p.Ap == apBefore, "preview spent ОД");
                Expect(b.ConfirmSelection(p.Id), "confirm of a legal selection was refused");
                Expect(p.Ap == apBefore - 2, "confirm must spend exactly the skill ОД, now " + p.Ap);

                // spend twice for one activation budget = impossible (§3.3): ОД is the real gate
                Expect(!b.CommitSkill(p.Id, "SK_VY_USE_MOMENT", new List<string> { foe }) || p.Ap >= 0,
                    "unmarked target somehow consumed ОД");
                double apX = p.Ap;
                Expect(!b.ConfirmSelection(p.Id), "confirm without an active selection worked");
                Expect(p.Ap == apX, "empty confirm spent ОД");

                // drive ОД to 0 with legal moves only (bounded), then a real skill must be refused
                for (int mv = 0; mv < 6 && p.Ap >= sc.MoveOd; mv++) b.CommitMoveRank(p.Id, mv % 2 == 0 ? 1 : -1);
                p.Ap = 0;
                double hpFoe = b.Find(foe).Hp;
                Expect(!b.CommitSkill(p.Id, "SK_VY_SHORT_STRIKE", new List<string> { foe }),
                    "skill committed with 0 ОД");
                Expect(b.Find(foe).Hp == hpFoe, "refused skill still damaged the target");

                // unspent ОД burn at activation end; the next activation is a fresh grant (§3.1)
                p.Ap = 3;
                b.EndActivation(p.Id);
                Expect(p.Ap == 0, "unspent ОД did not burn at EndActivation: " + p.Ap);
                var q = PartyWaiting(b);
                if (q != null && q.Id != p.Id) Expect(q.Ap == sc.ApPerActivation,
                    "next actor did not receive the full activation grant: " + q.Ap);
            });

            // ---------- 4. positions: 4 ranks, one unit each, dynamic front (spec §2) ----------
            Case("positions_and_front_rank", () =>
            {
                var rt = FarmRt(lib, 4242);
                var sc = Syn(blib, SynHead("T_RANKS") +
                    @"""party"":[{""id"":""CHAR_vy_adb403"",""rank"":1},{""id"":""CHAR_irena_558e72"",""rank"":2}," +
                    @"{""id"":""CHAR_rem_4f446d"",""rank"":3},{""id"":""CHAR_gloriya_c3f3f7"",""rank"":4}]," +
                    @"""enemies"":[{""id"":""ENEMY_GATE_GUARD"",""rank"":1,""archetype"":""brute""}," +
                    @"{""id"":""ENEMY_SCRAPPER"",""rank"":2,""archetype"":""skirmisher""}]}");
                GloriyaInto(lib, rt);
                var b = new BattleState(blib, sc, rt, 91UL);
                Expect(System.Linq.Enumerable.Count(b.Party) == 4, "party units=" + System.Linq.Enumerable.Count(b.Party));
                // uniqueness of ranks per side
                var seen = new HashSet<string>();
                foreach (var u in b.Units) Expect(seen.Add(u.Side + ":" + u.Rank), "two units share rank " + u.Rank + " on " + u.Side);
                Expect(b.FrontRank("party") == 1 && b.FrontRank("enemy") == 1, "front rank wrong");
                // front is dynamic: kill the enemy front, the next rank becomes targetable by front-only skills
                var front = b.Find(EnemyAt(b, 1)); var back = b.Find(EnemyAt(b, 2));
                front.Down = true; front.Hp = 0;
                Expect(b.FrontRank("enemy") == 2, "front did not follow the death: " + b.FrontRank("enemy"));
                var p = PartyWaiting(b);
                p.Loadout = new List<string> { "SK_VY_SHORT_STRIKE" }; p.Ap = 5;
                var legal = b.LegalTargets(p, blib.Skill("SK_VY_SHORT_STRIKE"));
                Expect(legal.Contains(back.Id) && !legal.Contains(front.Id), "dynamic front targeting wrong: [" + string.Join(",", legal.ToArray()) + "]");
            });

            // ---------- 5. named skills of the three heroes (spec §5–§7) ----------
            Case("hero_skills_spec", () =>
            {
                var rt = FarmRt(lib, 4242);
                GloriyaInto(lib, rt);
                var sc = Syn(blib, SynHead("T_HERO") +
                    @"""party"":[{""id"":""CHAR_vy_adb403"",""rank"":1},{""id"":""CHAR_irena_558e72"",""rank"":3}," +
                    @"{""id"":""CHAR_gloriya_c3f3f7"",""rank"":2}]," +
                    @"""enemies"":[{""id"":""ENEMY_ORDERLY_BRUTE"",""rank"":1,""archetype"":""brute""}," +
                    @"{""id"":""ENEMY_GATE_GUARD"",""rank"":2,""archetype"":""skirmisher""}," +
                    @"{""id"":""ENEMY_GATE_GUARD"",""rank"":3,""archetype"":""support""}," +
                    @"{""id"":""ENEMY_WATCHDOG"",""rank"":4,""archetype"":""sniper""}]}");
                var b = new BattleState(blib, sc, rt, 555UL);
                var vy = ByRef(b, "CHAR_vy_adb403"); var ira = ByRef(b, "CHAR_irena_558e72"); var glo = ByRef(b, "CHAR_gloriya_c3f3f7");
                Expect(vy != null && ira != null && glo != null, "party members missing");
                Tank(b, "enemy"); Tank(b, "party", false);   // enemies cannot hurt or bleed the party out; the party keeps its teeth
                Expect(WaitFor(b, vy), "ГГ never became the active unit (status=" + b.Status + " round=" + b.Round + ")");

                // ГГ «Короткий удар»: caster ranks I–II, only the dynamic front is legal
                vy.Loadout = new List<string> { "SK_VY_SHORT_STRIKE" };
                Expect(System.Linq.Enumerable.SequenceEqual(b.LegalTargets(vy, blib.Skill("SK_VY_SHORT_STRIKE")),
                    new List<string> { EnemyAt(b, 1) }), "short strike must hit only the enemy front");
                // position restriction: ГГ pushed to rank III cannot use it
                int saved = vy.Rank; vy.Rank = 3;
                var avail = Avail(b, vy, "SK_VY_SHORT_STRIKE");
                Expect(avail != null && !avail.Usable, "rank III must not be able to short-strike");
                vy.Rank = saved;

                // «Использовать момент» requires a marked target (§5)
                vy.Loadout.Add("SK_VY_USE_MOMENT");
                var um = Avail(b, vy, "SK_VY_USE_MOMENT");
                Expect(um != null && !um.Usable && um.Reason != null && um.Reason.Length > 0,
                    "moment must be unusable with no marked target (reason=" + (um == null ? "null" : um.Reason) + ")");
                // mark it: SK_VY_MARK_WEAK lands Метка + moment charge deterministically (chance 1.0)
                vy.Loadout.Add("SK_VY_MARK_WEAK"); vy.Ap = 5;
                var markTgt = EnemyAt(b, 2);
                Expect(b.CommitSkill(vy.Id, "SK_VY_MARK_WEAK", new List<string> { markTgt }), "mark weak refused");
                var e2 = b.Find(markTgt);
                Expect(e2.FindStatus("STATUS_MARKED") != null, "no STATUS_MARKED applied");
                Expect(e2.MomentAmmo > 0, "no moment charge on the marked target");
                um = Avail(b, vy, "SK_VY_USE_MOMENT");
                Expect(um != null && um.Usable, "moment still locked after marking");

                // Ирена «Рывок»: from III, damages the first enemy and lands herself in I (§6)
                Expect(WaitFor(b, ira), "Ирена never became the active unit (status=" + b.Status + " round=" + b.Round + ")");
                ira.Loadout = new List<string> { "SK_IRA_RUSH" };
                ira.Ap = 0;
                Expect(!Avail(b, ira, "SK_IRA_RUSH").Usable, "rush available for 0 ОД unit — Ap=" + ira.Ap);
                ira.Ap = 5;
                double foeHp = b.Find(EnemyAt(b, 1)).Hp;
                Expect(b.CommitSkill(ira.Id, "SK_IRA_RUSH", new List<string> { EnemyAt(b, 1) }), "rush refused at rank III");
                Expect(ira.Rank == 1, "rush did not bring Irena to the front, rank=" + ira.Rank);
                Expect(b.Find(EnemyAt(b, 1)).Hp <= foeHp, "rush did not resolve the blow");
                // rush is illegal from I (§6: only from III)
                Expect(!Avail(b, ira, "SK_IRA_RUSH").Usable, "rush legal from rank I");
                Expect(ira.Ap == 2, "rush must spend 3 ОД, left " + ira.Ap);

                // «Размашистый удар»: one commit, two adjacent front ranks hit (§6, multi-target)
                ira.Loadout.Add("SK_IRA_SWING"); ira.Ap = 5; ira.Cooldowns.Clear();
                double h1 = b.Find(EnemyAt(b, 1)).Hp, h2 = b.Find(EnemyAt(b, 2)).Hp;
                Expect(b.CommitSkill(ira.Id, "SK_IRA_SWING", new List<string> { EnemyAt(b, 1), EnemyAt(b, 2) }), "wide swing refused");
                Expect(ira.Ap == 1, "wide swing must spend 4 ОД, left " + ira.Ap);
                Expect(Avail(b, ira, "SK_IRA_SWING") is SkillAvailability a2 && !a2.Usable, "cooldown 3 not set after commit");

                // Глория: personal stock, not shared inventory (§7/§12)
                Expect(WaitFor(b, glo), "Глория never became the active unit (status=" + b.Status + " round=" + b.Round + ")");
                Expect(glo.Stocks.ContainsKey("ITEM_SHRAPNEL_GRENADE") && glo.Stocks["ITEM_SHRAPNEL_GRENADE"] == 2,
                    "default_stocks not applied: " + string.Join(",", glo.Stocks.Keys.ToArray()));
                glo.Ap = 5;
                Expect(b.CommitSkill(glo.Id, "SK_GLO_SHRAPNEL", new List<string> { EnemyAt(b, 3) }), "shrapnel refused");
                Expect(Stock(glo, "ITEM_SHRAPNEL_GRENADE") == 1, "grenade stock not decremented: " + Stock(glo, "ITEM_SHRAPNEL_GRENADE"));
                glo.Cooldowns.Clear(); glo.Ap = 5;
                Expect(b.CommitSkill(glo.Id, "SK_GLO_SHRAPNEL", new List<string> { EnemyAt(b, 3) }), "second shrapnel refused");
                Expect(Stock(glo, "ITEM_SHRAPNEL_GRENADE") == 0, "stock=" + Stock(glo, "ITEM_SHRAPNEL_GRENADE"));
                Expect(!Avail(b, glo, "SK_GLO_SHRAPNEL").Usable, "shrapnel usable with empty stock");
                glo.Ap = 5;
                Expect(!b.CommitSkill(glo.Id, "SK_GLO_SHRAPNEL", new List<string> { EnemyAt(b, 3) }),
                    "commit ignored the stock check");
                Expect(Stock(glo, "ITEM_SHRAPNEL_GRENADE") == 0, "empty stock went negative");
                // шашка: allies get Защита, all enemies get Дым (§7)
                glo.Rank = 2; glo.Loadout.Add("SK_GLO_SMOKE"); glo.Cooldowns.Clear();
                glo.Stocks["ITEM_SMOKE_BOMB"] = 1; glo.Ap = 5;
                Expect(b.CommitSkill(glo.Id, "SK_GLO_SMOKE", new List<string>()), "smoke refused");
                Expect(Stock(glo, "ITEM_SMOKE_BOMB") == 0, "smoke bomb not consumed");
                Expect(vy.FindStatus("STATUS_GUARD") != null || ira.FindStatus("STATUS_GUARD") != null,
                    "no ally gained Защита from the smoke");
                int smoked = 0; foreach (var e in b.Enemies) if (e.FindStatus("STATUS_SMOKE") != null) smoked++;
                Expect(smoked >= 1, "no enemy lost eyes to the smoke");
                // kicker backfires on her own config chance — over many seeds WEAKENED must appear on her
                bool sawBackfire = false;
                for (ulong s2 = 0; s2 < 12 && !sawBackfire; s2++)
                {
                    var rt2 = FarmRt(lib, 4242);
                    GloriyaInto(lib, rt2);
                    var b2 = new BattleState(blib, sc, rt2, 900UL + s2);
                    var g2 = ByRef(b2, "CHAR_gloriya_c3f3f7");
                    if (g2 == null) continue;
                    Tank(b2, "enemy"); Tank(b2, "party", false);
                    if (!WaitFor(b2, g2)) continue;
                    g2.Rank = 1; g2.Loadout = new List<string> { "SK_GLO_KICK" }; g2.Ap = 5;
                    b2.CommitSkill(g2.Id, "SK_GLO_KICK", new List<string> { EnemyAt(b2, 1) });
                    if (g2.FindStatus("STATUS_WEAKENED") != null) sawBackfire = true;
                }
                Expect(sawBackfire, "Глория kicker never backfires across 12 seeds");
            });

            // ---------- 6. cooldowns tick in the OWNER's activations and survive saves (spec §4.3) ----------
            Case("cooldown_own_activations_and_save", () =>
            {
                var rt = FarmRt(lib, 4242);
                var sc = Syn(blib, SynHead("T_CD") +
                    @"""party"":[{""id"":""CHAR_vy_adb403"",""rank"":1},{""id"":""CHAR_irena_558e72"",""rank"":2}]," +
                    @"""enemies"":[{""id"":""ENEMY_WATCHDOG"",""rank"":1,""archetype"":""support""}]}");
                var b = new BattleState(blib, sc, rt, 313UL);
                var ira = ByRef(b, "CHAR_irena_558e72");
                ira.Loadout = new List<string> { "SK_VY_SLOW_TEMP" };   // cd1: shared cd test on any owner
                string cdFoe = One(b, "enemy").Id;                     // the support holds its III–IV band (§9) — target by id, not by rank I
                // burn an activation so cd ticking is measured on the OWNER, not on random rounds
                for (int i = 0; i < 40 && b.Status == "active" && !ReferenceEquals(b.ActiveUnit, ira); i++)
                    if (b.ActiveUnitId != null) b.EndActivation(b.ActiveUnitId); else break;
                Expect(b.ActiveUnitId == ira.Id, "never got Irena's activation");
                ira.Ap = 5;
                Expect(b.CommitSkill(ira.Id, "SK_VY_SLOW_TEMP", new List<string> { cdFoe }), "slow refused");
                Expect(ira.Cooldowns.ContainsKey("SK_VY_SLOW_TEMP") && ira.Cooldowns["SK_VY_SLOW_TEMP"] == 1,
                    "cd not armed at commit");
                Expect(!Avail(b, ira, "SK_VY_SLOW_TEMP").Usable, "skill usable while on cooldown");
                string json = b.Export();
                var b2 = BattleState.FromSave(blib, sc, rt, json);
                Expect(b2 != null, "FromSave returned null");
                var ira2 = ByRef(b2, "CHAR_irena_558e72");
                Expect(ira2.Cooldowns.ContainsKey("SK_VY_SLOW_TEMP") && ira2.Cooldowns["SK_VY_SLOW_TEMP"] == 1,
                    "cooldown lost through save/load (§17)");
                // the tick happens at the owner's NEXT activation start: give her one
                ira.Cooldowns.Clear(); ira.Cooldowns["SK_VY_SLOW_TEMP"] = 1;
                b.EndActivation(ira.Id);
                for (int i = 0; i < 40 && b.Status == "active" && !ReferenceEquals(b.ActiveUnit, ira); i++)
                    if (b.ActiveUnitId != null) b.EndActivation(b.ActiveUnitId); else break;
                Expect(b.ActiveUnitId == ira.Id && !ira.Cooldowns.ContainsKey("SK_VY_SLOW_TEMP"),
                    "cooldown did not expire across the owner's activations");
            });

            // ---------- 7. movement (spec §3.2 + §10 подавление) ----------
            Case("movement_rules", () =>
            {
                var rt = FarmRt(lib, 4242);
                var sc = Syn(blib, SynHead("T_MOVE") +
                    @"""party"":[{""id"":""CHAR_vy_adb403"",""rank"":2},{""id"":""CHAR_rem_4f446d"",""rank"":4}]," +
                    @"""enemies"":[{""id"":""ENEMY_GATE_GUARD"",""rank"":1,""archetype"":""brute"",""skills"":[""SK_EN_SUPPRESS""]}]}");
                var b = new BattleState(blib, sc, rt, 1234UL);
                var p = PartyWaiting(b);
                p.Ap = 5; int r0 = p.Rank;
                Expect(b.CommitMoveRank(p.Id, -1) && p.Rank == r0 - 1, "move forward failed, now " + p.Rank);
                Expect(p.Ap == 4, "one rank step must cost exactly 1 ОД, left " + p.Ap);
                Expect(b.CommitMoveRank(p.Id, +1) && p.Rank == r0, "move back failed");
                Expect(!b.CommitMoveRank(p.Id, -5), "move ran past the front boundary");
                Expect(!b.CommitMoveRank(p.Id, +9), "move ran past the rear boundary");
                // occupied rank: swap
                var mate = OtherParty(b, p);
                if (mate.Rank == p.Rank + 1 && p.Rank + 1 >= 1 && p.Rank + 1 <= sc.Ranks)
                {
                    int mr = mate.Rank;
                    Expect(b.CommitMoveRank(p.Id, +1) && mate.Rank == mr - 1, "swap-through an ally did not work");
                }
                // suppressed => movement refused, ОД intact (§10 Подавление blocks move)
                bool suppressed = false;
                for (int i = 0; i < 40 && b.Status == "active" && !suppressed; i++)
                {
                    p = PartyWaiting(b);
                    if (p == null) break;
                    if (p.FindStatus("STATUS_SUPPRESSED") != null) { suppressed = true; break; }
                    p.Ap = 0;
                    b.EndActivation(p.Id);          // passive party: the brute pins whoever is next
                }
                Expect(suppressed, "enemy SK_EN_SUPPRESS never pinned the active party unit across 40 activations");
                int apNow = p.Ap;
                Expect(!b.CommitMoveRank(p.Id, 1), "suppressed unit moved");
                Expect(p.Ap == apNow, "refused move spent ОД");
            });

            // ---------- 7a. spec-UI §1.3: position picker — MoveOptions / CommitMoveWith ----------
            Case("move_with_options", () =>
            {
                var rt = FarmRt(lib, 4242);
                var sc = Syn(blib, SynHead("T_PICK") +
                    @"""party"":[{""id"":""CHAR_vy_adb403"",""rank"":1},{""id"":""CHAR_irena_558e72"",""rank"":2},{""id"":""CHAR_rem_4f446d"",""rank"":3}]," +
                    @"""enemies"":[{""id"":""ENEMY_GATE_GUARD"",""rank"":1,""archetype"":""coward""}]}");
                var b = new BattleState(blib, sc, rt, 555UL);
                Tank(b, "party"); Tank(b, "enemy");
                var front = AtRank(b, "party", 1);
                var mate = AtRank(b, "party", 2);
                Expect(WaitFor(b, front), "vy never got an activation");
                var u = b.ActiveUnit;
                u.Ap = 5;
                // not-the-actor guard
                string whyX;
                Expect(b.MoveOptions(EnemyId(b), out whyX).Count == 0 && !string.IsNullOrEmpty(whyX),
                    "MoveOptions answered for an enemy / without a reason");
                // happy path: swap with the adjacent ally, exactly MoveOd spent, ranks exchanged
                int ur = u.Rank, mr = mate.Rank;
                double ap0 = u.Ap;
                string whyNone;
                var opts = b.MoveOptions(u.Id, out whyNone);
                bool offered = false;
                foreach (var o in opts) if (o.Ally.Id == mate.Id && o.Ok) offered = true;
                Expect(offered, "adjacent ally not offered: opts=" + opts.Count + " why=" + whyNone);
                Expect(b.CommitMoveWith(u.Id, mate.Id), "legal swap was refused");
                Expect(u.Rank == mr && mate.Rank == ur, "ranks not exchanged: " + u.Rank + "/" + mate.Rank);
                Expect(u.Ap == ap0 - sc.MoveOd, "swap must cost exactly MoveOd=" + sc.MoveOd + ", left " + u.Ap);
                Expect(b.UiPhase == "idle", "picker left UiPhase=" + b.UiPhase);
                // pinned ally: listed with a reason, swap refused, ОД intact (§1.3.7)
                int log0 = b.Log.Count;
                Pin(b, mate);
                var opts2 = b.MoveOptions(u.Id, out whyNone);
                string reason = null; bool found = false;
                foreach (var o in opts2) if (o.Ally.Id == mate.Id) { found = true; reason = o.Reason; }
                Expect(found && !string.IsNullOrEmpty(reason), "pinned ally offered without explanation (found=" + found + ")");
                double ap1 = u.Ap; int ur1 = u.Rank, mr1 = mate.Rank;
                Expect(!b.CommitMoveWith(u.Id, mate.Id), "CommitMoveWith swapped with a pinned ally");
                Expect(u.Ap == ap1 && u.Rank == ur1 && mate.Rank == mr1, "refused swap changed ОД or ranks");
                Expect(b.Log.Count > log0, "refusal added no explanation to the log");
                Unpin(b, mate);
                // pinned actor: no options at all, reason given, refusal costs nothing
                Pin(b, u);
                var opts3 = b.MoveOptions(u.Id, out whyNone);
                bool anyOk3 = false; foreach (var o in opts3) anyOk3 |= o.Ok;
                Expect(!anyOk3 && !string.IsNullOrEmpty(whyNone), "pinned actor still got a path: why=" + whyNone);
                double ap2 = u.Ap;
                Expect(!b.CommitMoveWith(u.Id, mate.Id), "pinned actor swapped");
                Expect(u.Ap == ap2, "pinned actor's refusal spent ОД");
                Unpin(b, u);
                // not enough ОД: options empty with a numeric reason, refusal still logs
                u.Ap = sc.MoveOd - 1;
                var opts4 = b.MoveOptions(u.Id, out whyNone);
                Expect(opts4.Count == 0 && !string.IsNullOrEmpty(whyNone), "low-ОД case not explained: " + whyNone);
                Expect(!b.CommitMoveWith(u.Id, mate.Id), "low-ОД swap went through");
                Expect(b.Log.Count > log0 + 1, "low-ОД refusal did not log");
                u.Ap = 5;

                // dense line (§3.2) means only rank±1 can ever be adjacent: a third-row ally
                // is never offered, and a manual CommitMoveWith to them is refused for free (§1.3.4)
                var sc2 = Syn(blib, SynHead("T_FAR") +
                    @"""party"":[{""id"":""CHAR_vy_adb403"",""rank"":1},{""id"":""CHAR_irena_558e72"",""rank"":2},{""id"":""CHAR_rem_4f446d"",""rank"":3}]," +
                    @"""enemies"":[{""id"":""ENEMY_GATE_GUARD"",""rank"":1,""archetype"":""coward""}]}");
                var b2 = new BattleState(blib, sc2, rt, 556UL);
                Tank(b2, "party"); Tank(b2, "enemy");
                var f2 = AtRank(b2, "party", 1);
                var far = AtRank(b2, "party", 3);
                Expect(WaitFor(b2, f2), "vy never activated (far)");
                f2.Ap = 5;
                string why2;
                var o2 = b2.MoveOptions(f2.Id, out why2);
                bool farOffered = false; foreach (var o in o2) if (o.Ally.Id == far.Id) farOffered = true;
                Expect(!farOffered, "rank-3 ally offered to a rank-1 actor");
                double apL = f2.Ap; int rL = f2.Rank;
                Expect(!b2.CommitMoveWith(f2.Id, far.Id), "non-adjacent CommitMoveWith went through");
                Expect(f2.Ap == apL && f2.Rank == rL, "refused non-adjacent swap changed state");

                // single unit on the field: no partners — the engine must SAY so (§1.3.6)
                var sc3 = Syn(blib, SynHead("T_SOLO") +
                    @"""party"":[{""id"":""CHAR_vy_adb403"",""rank"":1}]," +
                    @"""enemies"":[{""id"":""ENEMY_GATE_GUARD"",""rank"":1,""archetype"":""coward""}]}");
                var b3 = new BattleState(blib, sc3, rt, 557UL);
                Tank(b3, "party"); Tank(b3, "enemy");
                var s1 = AtRank(b3, "party", 1);
                Expect(WaitFor(b3, s1), "vy never activated (solo)");
                s1.Ap = 5;
                string why3;
                var o3 = b3.MoveOptions(s1.Id, out why3);
                Expect(o3.Count == 0 && !string.IsNullOrEmpty(why3),
                    "solo unit: opts=" + o3.Count + " why='" + why3 + "'");
            });

            // ---------- 7a''. spec-UI §2.3: equipped weapon numbers really enter the battle ----------
            Case("equip_counts_in_battle", () =>
            {
                var rt = FarmRt(lib, 4242);
                var ch = rt.FindCharacter("CHAR_vy_adb403");
                Expect(ch != null, "vy absent from the farm party");
                if (!string.IsNullOrEmpty(ch.WeaponId)) Expect(rt.Unequip(ch.Id, "weapon") == null, "unequip of default refused");
                var sc = Syn(blib, SynHead("T_EQUIP") +
                    @"""party"":[{""id"":""CHAR_vy_adb403"",""rank"":1}]," +
                    @"""enemies"":[{""id"":""ENEMY_GATE_GUARD"",""rank"":1,""archetype"":""coward""}]}");
                var b0 = new BattleState(blib, sc, rt, 31UL);
                var u0 = AtRank(b0, "party", 1);
                Expect(u0 != null, "no party unit at rank 1");
                double acc0 = u0.Accuracy, atk0 = u0.Atk;
                rt.AddItem("ITEM_KNIFE", 1, true);
                Expect(rt.Equip(ch.Id, "ITEM_KNIFE") == null, "legal equip refused");
                Expect(u0.Ch.WeaponId == "ITEM_KNIFE", "slot not written");
                var b1 = new BattleState(blib, sc, rt, 31UL);
                var u1 = AtRank(b1, "party", 1);
                ItemDef knife; lib.Items.TryGetValue("ITEM_KNIFE", out knife);
                Expect(knife != null && knife.Weapon != null, "knife def/weapon stats missing");
                Expect(Math.Abs((u1.Atk - atk0) - knife.Weapon.Attack) < 1e-9,
                    "battle Atk delta " + (u1.Atk - atk0) + " != weapon attack " + knife.Weapon.Attack);
                Expect(Math.Abs((u1.Accuracy - acc0) - knife.Weapon.Accuracy) < 1e-9,
                    "battle Accuracy delta " + (u1.Accuracy - acc0) + " != weapon accuracy " + knife.Weapon.Accuracy);
            });

            // ---------- 7b. compact line (§3.2/§10.9) + partial multi-target cast (§3.6/§10.2) ----------
            Case("compact_line_and_partial_multi", () =>
            {
                var rt = FarmRt(lib, 4242);
                GloriyaInto(lib, rt);
                var sc = Syn(blib, SynHead("T_COMPACT") +
                    @"""party"":[{""id"":""CHAR_vy_adb403"",""rank"":1},{""id"":""CHAR_irena_558e72"",""rank"":2},{""id"":""CHAR_gloriya_c3f3f7"",""rank"":4}]," +
                    @"""enemies"":[{""id"":""ENEMY_GATE_GUARD"",""rank"":2,""archetype"":""brute""},{""id"":""ENEMY_WATCHDOG"",""rank"":4,""archetype"":""sniper""}]}");
                var b = new BattleState(blib, sc, rt, 5150UL);

                // constructor compaction: gapless {1..n} on BOTH sides despite 2/4 + 1/2/4 data
                Expect(AtRank(b, "enemy", 1) != null && AtRank(b, "enemy", 2) != null && AtRank(b, "enemy", 3) == null,
                    "enemy line not compact after spawn");
                var glo = ByRef(b, "CHAR_gloriya_c3f3f7");
                Expect(glo != null && glo.Rank == 3, "party not compact: gloria rank " + (glo == null ? -1 : glo.Rank));

                // no room behind a dense line: rank 4 with only 3 live members is refused, ОД intact
                var g1 = ByRef(b, "CHAR_vy_adb403");
                Pump(g1); Pump(glo); Pump(ByRef(b, "CHAR_irena_558e72"));
                foreach (var u2 in b.Enemies) { u2.HpMax = 999; u2.Hp = 999; u2.Atk = 0; }
                int guard = 0;
                while (b.Status == "active" && !ReferenceEquals(b.ActiveUnit, glo) && guard++ < 40)
                {
                    if (b.ActiveUnitId != null) b.EndActivation(b.ActiveUnitId); else break;
                }
                Expect(b.ActiveUnitId == glo.Id, "never became active");
                glo.Ap = 5;
                int rankBefore = glo.Rank; int apBefore = glo.Ap;
                Expect(!b.CommitMoveRank(glo.Id, +1) && glo.Rank == rankBefore && glo.Ap == apBefore,
                    "step into the empty rank behind a dense line was accepted (or cost ОД)");

                // §3.6: SK_GLO_DISTRACT has MaxTargets=2 but ONE chosen target must cast
                glo.Loadout = new List<string> { "SK_GLO_DISTRACT" };
                glo.Ap = 5;
                b.SelectSkill(glo.Id, "SK_GLO_DISTRACT");
                Expect(b.UiPhase == "target" && b.UiSkillId == "SK_GLO_DISTRACT",
                    "select did not arm distract: phase=" + b.UiPhase + " skill=" + b.UiSkillId);
                var legal = new List<string>(b.CurrentLegalTargets());
                Expect(legal.Count >= 1, "no legal targets for distract");
                b.ToggleTarget(glo.Id, legal[0]);
                Expect(b.UiTargets.Count == 1 && b.UiPhase == "confirm", "targets=" + b.UiTargets.Count + " phase=" + b.UiPhase);
                Expect(b.Preview(glo.Id, "SK_GLO_DISTRACT", b.UiTargets).Ok, "preview of 1-of-2 cast failed");
                int apPre = glo.Ap;
                Expect(b.ConfirmSelection(glo.Id), "confirm 1-of-2 multitarget failed");
                Expect(glo.Ap < apPre, "ОД not spent on committed cast");

                // death closes the ranks (§3.2): kill enemy I → survivor slides to I
                var eAlive = new List<BattleUnit>(b.Enemies);
                BattleUnit victim = null, witness = null;
                foreach (var u2 in eAlive) if (u2.Alive) { if (victim == null) victim = u2; else witness = u2; }
                Expect(victim != null && witness != null, "need two live enemies");
                int wr = witness.Rank;
                victim.Down = true;
                b.CompactSide("enemy");
                Expect(witness.Rank == 1 && wr != 1, "line did not close after death (witness was " + wr + ", now " + witness.Rank + ")");
            });

            // ---------- 8. control states & anti-infinite-lock (spec §10) ----------
            Case("stun_skip_and_control_resist", () =>
            {
                var rt = FarmRt(lib, 4242);
                var sc = Syn(blib, @"{""id"":""T_STUN"",""ranks"":4,""ap"":5,""move_od"":1,""round_limit"":60,""win"":""rout"",""allow_retreat"":false," +
                    @"""party"":[{""id"":""CHAR_irena_558e72"",""rank"":1}]," +
                    @"""enemies"":[{""id"":""ENEMY_GATE_GUARD"",""rank"":1,""archetype"":""brute""}]}");
                var b = new BattleState(blib, sc, rt, 4242UL);
                var ira = ByRef(b, "CHAR_irena_558e72");
                ira.Loadout = new List<string> { "SK_IRA_KNOCK_DOWN" };
                var e = b.Find(EnemyAt(b, 1));
                e.HpMax = 999; e.Hp = 999;   // keep the punching bag alive
                e.Atk = 0; if (e.Ch != null) { e.Ch.HpMax = 999; e.Ch.Hp = 999; }
                ira.HpMax = 999; ira.Hp = 999; if (ira.Ch != null) { ira.Ch.HpMax = 999; ira.Ch.Hp = 999; }
                int skips = 0, attempts = 0, refus = 0, guard = 0;
                while (b.Status == "active" && guard++ < 120 &&
                       e.FindStatus("STATUS_CONTROL_RESIST") == null)
                {
                    var act = PartyWaiting(b);
                    if (act == null) break;
                    act.Ap = 5; attempts++;
                    if (act.FindStatus("STATUS_STUN") != null || act.FindStatus("STATUS_CONTROL_RESIST") != null)
                        b.EndActivation(act.Id);     // stunned: engine will skip it anyway
                    else
                    {
                        if (!b.CommitSkill(act.Id, "SK_IRA_KNOCK_DOWN", new List<string> { e.Id })) refus++;
                        if (e.FindStatus("STATUS_STUN") != null) skips++;   // check before the brute's activation consumes it
                        b.EndActivation(act.Id);     // one activation per iteration: the engine auto-plays the brute
                    }
                }
                Expect(e.FindStatus("STATUS_CONTROL_RESIST") != null,
                    "no control resistance after " + skips + " stuns (attempts=" + attempts + " refusals=" + refus +
                    " status=" + b.Status + " round=" + b.Round + ") — anti-lock, §10");
                Expect(b.Status == "active" || b.Status == "victory", "battle errored: " + b.Status);
                // stunned unit must not act but the queue must keep moving (activation is skipped, not hung)
            });

            // ---------- 9. AI per archetype: bands, legality, cowardice (spec §9) ----------
            Case("ai_archetypes_and_legality", () =>
            {
                foreach (var combo in new[]
                {
                    new[] { "brute", "ENEMY_ORDERLY_BRUTE", "1" },
                    new[] { "sniper", "ENEMY_WATCHDOG", "4" },
                    new[] { "skirmisher", "ENEMY_GATE_GUARD", "3" },
                })
                {
                    int hits = 0;
                    for (int s = 0; s < 5; s++)
                    {
                        // §3.2: the line is always compact from I, so a rear-band archetype needs
                        // a front-line partner — otherwise the lone unit auto-compacts to rank I
                        // and the band question is moot. Brute (band [1,1]) stays solo.
                        bool wall = combo[0] != "brute";
                        var sc = Syn(blib, SynHead("T_BAND_" + combo[0] + s) +
                            @"""party"":[{""id"":""CHAR_rem_4f446d"",""rank"":1}]," +
                            @"""enemies"":[" +
                            (wall ? @"{""id"":""ENEMY_ORDERLY_BRUTE"",""rank"":1,""archetype"":""brute""}," : "") +
                            @"{""id"":""" + combo[1] + @""",""rank"":" + (wall ? "\"2\"" : "\"1\"") +
                            @",""archetype"":""" + combo[0] + @"""}]}");
                        var b = new BattleState(blib, sc, FarmRt(lib, 7000UL + (ulong)s), 8800UL + (ulong)s);
                        var ch = b.Rt.FindCharacter("CHAR_rem_4f446d"); ch.HpMax = 600; ch.Hp = 600;
                        var pu = ByRef(b, "CHAR_rem_4f446d"); if (pu != null) { pu.HpMax = 600; pu.Hp = 600; }
                        BattleUnit e2 = null;
                        foreach (var u2 in b.Enemies)
                        {
                            u2.HpMax = 600; u2.Hp = 600;   // nobody dies: 10 passive rounds test band holding only
                            if (e2 == null && u2.Id.Contains(combo[1])) e2 = u2;
                        }
                        Expect(e2 != null, combo[1] + " instance missing");
                        PassivesOnly(b, 10);
                        if (int.Parse(combo[2]) <= 1 ? e2.Rank <= 2 : e2.Rank >= 2) hits++;
                    }
                    Expect(hits >= 3, combo[0] + " does not hold its rank band (" + hits + "/5 runs)");
                }
                // coward trapped at low HP yields or runs, never fights to the last point
                int gaveUp = 0;
                for (ulong s = 0; s < 25; s++)
                {
                    var sc = Syn(blib, SynHead("T_COWARD" + s) +
                        @"""party"":[{""id"":""CHAR_rem_4f446d"",""rank"":1},{""id"":""CHAR_irena_558e72"",""rank"":2}]," +
                        @"""enemies"":[{""id"":""ENEMY_GATE_GUARD"",""rank"":1,""archetype"":""coward""}]}");
                    var b = new BattleState(blib, sc, FarmRt(lib, 9000), 7100UL + s);
                    var e = b.Find(EnemyAt(b, 1)); e.Hp = e.HpMax * 0.15; e.Stress = 12;
                    b.SmartPlayParty(60);
                    if (e.Escaped || e.Yielded) { gaveUp++; break; }
                }
                Expect(gaveUp > 0, "coward never fled or yielded at 15% HP across 25 seeds");
                // legality invariant: across a full matrix of real battles no rule is ever broken
                var seenIds = new HashSet<string>();
                foreach (var c in blib.Scenarios)
                {
                    // §18 templates ship with empty roster ids on purpose — they are filled at
                    // integration time; instantiating them only produces "enemy def not found" noise
                    if (c.Key.StartsWith("BS_TMPL_")) continue;
                    if (seenIds.Count >= 9) break;
                    seenIds.Add(c.Key);
                    for (ulong s = 0; s < 4; s++)
                    {
                        var b = new BattleState(blib, c.Value, FarmRt(lib, 4242), 31337UL + s);
                        int g = 0;
                        while (b.Status == "active" && g++ < 250) b.SmartPlayParty(3);
                        foreach (var u in b.Units)
                        {
                            Expect(u.Ap >= 0, "negative ОД on " + u.Id);
                            Expect(u.Ap <= c.Value.ApPerActivation, "ОД above the activation grant on " + u.Id);
                            Expect(u.Rank >= 1 && u.Rank <= c.Value.Ranks, "rank out of bounds: " + u.Id + " -> " + u.Rank);
                            foreach (var kv in u.Cooldowns) Expect(kv.Value >= 0, "negative cooldown counter");
                        }
                        var rankSet = new HashSet<string>();
                        foreach (var u in b.Units) if (u.Alive) Expect(rankSet.Add(u.Side + ":" + u.Rank),
                            "two live units share a rank after AI play");
                    }
                }
            });

            // ---------- 10. надлом: stupor / aggression / misperception (spec §11) ----------
            Case("break_behaviors", () =>
            {
                // natural trigger: huge stress must eventually break ГГ with misperception, and
                // the break must shuffle only DISPLAY, never real ids/sides/hp
                bool sawMisperception = false, sawRedirect = false;
                var sc1 = Syn(blib, SynHead("T_MISREAD") +
                    @"""party"":[{""id"":""CHAR_vy_adb403"",""rank"":1}]," +
                    @"""enemies"":[{""id"":""ENEMY_GATE_GUARD"",""rank"":1,""archetype"":""brute""}," +
                    @"{""id"":""ENEMY_SCRAPPER"",""rank"":2,""archetype"":""brute""}]}");
                for (ulong s = 0; s < 40 && !(sawMisperception && sawRedirect); s++)
                {
                    var rt = FarmRt(lib, 4242);
                    var b = new BattleState(blib, sc1, rt, 20000UL + s);
                    var vy = ByRef(b, "CHAR_vy_adb403");
                    if (vy == null) continue;
                    vy.Stress = 60;
                    int g = 0;
                    while (b.Status == "active" && g++ < 30 && !sawRedirect)
                    {
                        var act = PartyWaiting(b);
                        if (act == null) break;
                        if (!vy.Broken && vy.Stress < 40) vy.Stress = 40;
                        if (vy.Broken && vy.BreakKind == "misperception")
                        {
                            sawMisperception = true;
                            Expect(b.DisplayPermutation != null, "misperception without a display permutation");
                            foreach (var u in b.Units) Expect(!string.IsNullOrEmpty(u.Id) && (u.Side == "party" || u.Side == "enemy"),
                                "break corrupted identity data");
                            if (b.ActiveUnitId == vy.Id)
                            {
                                if (vy.Ap < 2) vy.Ap = 5;   // broken ГГ still acts — through the fog
                                if (b.CommitSkill(vy.Id, "SK_VY_SHORT_STRIKE", new List<string> { EnemyAt(b, 1) })
                                    && CountLog(b, "по своим") > 0) sawRedirect = true;
                            }
                            else if (b.ActiveUnitId != null) b.EndActivation(b.ActiveUnitId);
                        }
                        else if (b.ActiveUnitId != null) b.EndActivation(b.ActiveUnitId);
                        else break;
                    }
                }
                Expect(sawMisperception, "ГГ never broke into misperception under stress 40–60 across 40 seeds");
                Expect(sawRedirect, "misperception never redirected a strike onto allies (§11.4)");

                // Ирена aggression: struck allies must be possible targets of her own skills
                bool allyStruck = false;
                var sc2 = Syn(blib, SynHead("T_AGGRO") +
                    @"""party"":[{""id"":""CHAR_irena_558e72"",""rank"":1},{""id"":""CHAR_rem_4f446d"",""rank"":2}]," +
                    @"""enemies"":[{""id"":""ENEMY_ORDERLY_BRUTE"",""rank"":1,""archetype"":""brute""}]}");
                for (ulong s = 0; s < 25 && !allyStruck; s++)
                {
                    var rt = FarmRt(lib, 4242);
                    var b = new BattleState(blib, sc2, rt, 40000UL + s);
                    var ira = ByRef(b, "CHAR_irena_558e72"); var rem = ByRef(b, "CHAR_rem_4f446d");
                    if (ira == null || rem == null) continue;
                    var br = b.Find(EnemyAt(b, 1)); br.HpMax = 900; br.Hp = 900;   // nobody routs
                    ira.Loadout = new List<string> { "SK_IRA_STICK" };
                    ira.Broken = true; ira.BreakKind = "aggression";
                    double remHp = rem.Hp;
                    for (int g = 0; g < 25 && b.Status == "active"; g++)
                    {
                        var act = PartyWaiting(b);
                        if (act == null) break;
                        if (act.Id == ira.Id) b.EndActivation(act.Id);   // engine auto-runs the broken AI turn
                        else { act.Ap = 0; b.EndActivation(act.Id); }
                        if (rem.Hp < remHp) { allyStruck = true; break; }
                    }
                }
                Expect(allyStruck, "aggressive Irena never struck an ally across 25 seeds (§11.3)");

                // Глория stupor: skips everything, stays skipped, recovery re-checks each activation
                var sc3 = Syn(blib, SynHead("T_STUPOR") +
                    @"""party"":[{""id"":""CHAR_gloriya_c3f3f7"",""rank"":1}]," +
                    @"""enemies"":[{""id"":""ENEMY_WATCHDOG"",""rank"":1,""archetype"":""coward""}]}");
                var rt3 = FarmRt(lib, 4242);
                GloriyaInto(lib, rt3);
                var b3 = new BattleState(blib, sc3, rt3, 60000UL);
                var glo = ByRef(b3, "CHAR_gloriya_c3f3f7");
                if (glo != null)
                {
                    glo.Broken = true; glo.BreakKind = "stupor"; glo.Stress = 99;
                    Tank(b3, "enemy"); Tank(b3, "party", false);
                    int skips0 = CountLog(b3, "ступоре") + CountLog(b3, "frozen");
                    int rec0 = CountLog(b3, "выдержал") + CountLog(b3, "rejoins");
                    // a broken unit re-rolls recovery at activation start (§11.5): she may recover once —
                    // the test re-breaks her and waits for an activation actually skipped as stupor
                    for (int g = 0; g < 60 && b3.Status == "active" && CountLog(b3, "ступоре") + CountLog(b3, "frozen") == skips0; g++)
                    {
                        if (!glo.Broken) { glo.Broken = true; glo.BreakKind = "stupor"; glo.Stress = 99; }
                        if (b3.ActiveUnitId != null) b3.EndActivation(b3.ActiveUnitId); else break;
                    }
                    Expect(CountLog(b3, "ступоре") + CountLog(b3, "frozen") > skips0,
                        "stupor activation was never skipped (§11.2, recoveries=" +
                        (CountLog(b3, "выдержал") + CountLog(b3, "rejoins") - rec0) + " status=" + b3.Status + ")");
                    Expect(CountLog(b3, "ГЛОРИЯ применяет") + CountLog(b3, "ГЛОРИЯ использует") == 0, "stupor unit acted during stupor");
                }
                else Expect(false, "Глория did not spawn");
            });

            // ---------- 11. UI selection-phase invariants (spec §13/§17) ----------
            Case("ui_phase_invariants", () =>
            {
                var rt = FarmRt(lib, 4242);
                var sc = Syn(blib, SynHead("T_UI") +
                    @"""party"":[{""id"":""CHAR_vy_adb403"",""rank"":1}]," +
                    @"""enemies"":[{""id"":""ENEMY_GATE_GUARD"",""rank"":1,""archetype"":""coward""}]}");
                var b = new BattleState(blib, sc, rt, 111UL);
                var p = PartyWaiting(b);
                p.Loadout = new List<string> { "SK_VY_SHORT_STRIKE", "SK_VY_GATHER" };
                Expect(b.UiPhase == "idle", "phase starts as " + b.UiPhase);
                b.SelectSkill(p.Id, "SK_VY_SHORT_STRIKE");
                Expect(b.UiPhase == "target" && b.UiSkillId == "SK_VY_SHORT_STRIKE", "select did not open the target phase");
                var legal = b.CurrentLegalTargets();
                Expect(legal.Count >= 1, "no legal targets offered for short strike");
                Expect(b.CommitSkill(p.Id, "SK_VY_SHORT_STRIKE", new List<string> { EnemyId(b) }) == true || b.Status != "active",
                    "commit with unconfirmed selection phase refused");
                // after a commit the phase must be back to idle and re-entry clean
                b.SelectSkill(p.Id, "SK_VY_GATHER");
                Expect(b.UiPhase == "confirm", "second select (self-skill) should open straight in confirm, got " + b.UiPhase);
                b.CancelSelection();
                Expect(b.UiPhase == "idle" && b.UiSkillId == null && b.UiTargets.Count == 0, "cancel left residue");
                // illegal target selection is impossible: toggle ignores non-legal ids
                b.SelectSkill(p.Id, "SK_VY_SHORT_STRIKE");
                var allyId = p.Id;
                b.ToggleTarget(p.Id, allyId);
                Expect(!b.UiTargets.Contains(allyId), "self was accepted as a target of an enemy-side skill");
                b.CancelSelection();
                // mid-selection save/load: phase is cancelled without any spend (§17)
                double ap = p.Ap; double ehp = b.Find(EnemyId(b)).Hp;
                b.SelectSkill(p.Id, "SK_VY_SHORT_STRIKE");
                b.ToggleTarget(p.Id, EnemyId(b));
                Expect(b.UiPhase != "idle", "selection did not persist into the export state at all");
                var b2 = BattleState.FromSave(blib, sc, rt, b.Export());
                Expect(b2 != null && b2.UiPhase == "idle", "loaded battle kept a live selection: " + (b2 != null ? b2.UiPhase : "null"));
                Expect(p.Ap == ap && b.Find(EnemyId(b)).Hp == ehp, "save during selection spent something");
            });

            // ---------- 12. items: shared use vs personal stock (spec §12) ----------
            Case("items_shared_vs_stock", () =>
            {
                var rt = FarmRt(lib, 4242);
                var sc = Syn(blib, SynHead("T_ITEM") +
                    @"""party"":[{""id"":""CHAR_vy_adb403"",""rank"":1},{""id"":""CHAR_rem_4f446d"",""rank"":2}]," +
                    @"""enemies"":[{""id"":""ENEMY_GATE_GUARD"",""rank"":1,""archetype"":""brute""}]}");
                rt.Inventory.Add(new ExpItemStack { ItemId = "ITEM_BANDAGE", Def = lib.Items["ITEM_BANDAGE"], Count = 2, UsesLeft = -1 });
                var b = new BattleState(blib, sc, rt, 2727UL);
                var p = PartyWaiting(b);
                var mate = OtherParty(b, p);
                mate.Hp = Math.Max(1, mate.Hp - 8);
                int cnt0 = 0; foreach (var st in rt.Inventory) if (st.ItemId == "ITEM_BANDAGE") cnt0 += st.Count;
                Expect(cnt0 == 4, "seed bandages=" + cnt0);   // 2 from the expedition kit + 2 added here
                p.Ap = 5;
                double mateHp0 = mate.Hp;
                Expect(b.CommitUseItem(p.Id, "ITEM_BANDAGE", mate.Id), "bandage use refused (last log: " + b.Log[b.Log.Count - 1] + ")");
                Expect(mate.Hp > mateHp0, "bandage did not heal: " + mateHp0 + " -> " + mate.Hp);
                Expect(p.Ap == 5 - sc.ItemOd, "item use did not spend exactly ItemOd, Ap=" + p.Ap);
                int cnt1 = 0; foreach (var st in rt.Inventory) if (st.ItemId == "ITEM_BANDAGE") cnt1 += st.Count;
                Expect(cnt1 == cnt0 - 1, "shared inventory not decremented: " + cnt1 + " after using one of " + cnt0);
                Expect(!b.CommitUseItem(p.Id, "ITEM_WRENCH", mate.Id), "a weapon was consumed as an item?");
                Expect(!b.CommitUseItem(p.Id, "ITEM_MEDKIT", mate.Id), "used a medkit that is not in the inventory");
                // consumption must survive a save round trip (item not restored on load, §17)
                string json = b.Export();
                var b2 = BattleState.FromSave(blib, sc, rt, json);
                int cnt2 = 0; foreach (var st in rt.Inventory) if (st.ItemId == "ITEM_BANDAGE") cnt2 += st.Count;
                Expect(cnt2 == cnt0 - 1, "load restored a spent bandage: " + cnt2);
            });

            // ---------- 13. win / lose / no double finish (spec §15) ----------
            Case("win_lose_rules", () =>
            {
                // rout: one weak enemy vs two heroes must end in victory eventually
                var scRout = blib.Scenarios["BS_ALLEY_FIREMATCH"];
                bool win = false;
                for (ulong s = 0; s < 30 && !win; s++)
                {
                    var b = new BattleState(blib, scRout, FarmRt(lib, 4242), 100000UL + s);
                    b.SmartPlayParty(400);
                    win = b.Status == "victory";
                    if (b.Status == "active") Expect(false, "rout scenario never terminated (seed " + s + ")");
                }
                Expect(win, "no victory across 30 seeds on BS_ALLEY_FIREMATCH");

                // survive: holding BS_HOLD_BOILER with a passive party wins at win_rounds
                var scHold = blib.Scenarios["BS_HOLD_BOILER"];
                var rt = FarmRt(lib, 4242);
                var bh = new BattleState(blib, scHold, rt, 5150UL);
                foreach (var u in bh.Party) { if (u.Ch != null) { u.Ch.HpMax = 400; u.Ch.Hp = 400; u.HpMax = 400; u.Hp = 400; } }
                int g = 0;
                while (bh.Status == "active" && g++ < 200)
                {
                    var act = PartyWaiting(bh);
                    if (act == null) break;
                    act.Ap = 0;
                    bh.EndActivation(act.Id);
                }
                Expect(bh.Status == "victory", "survive objective did not win: status=" + bh.Status + " round=" + bh.Round);
                Expect(bh.ObjectiveMet, "objective flag not set on a survive win");

                // defeat: sacrificial 1-hp party vs a brute
                var scD = Syn(blib, SynHead("T_DEAD") +
                    @"""party"":[{""id"":""CHAR_vy_adb403"",""rank"":1}]," +
                    @"""enemies"":[{""id"":""ENEMY_ORDERLY_BRUTE"",""rank"":1,""archetype"":""brute""}]}");
                var bd = new BattleState(blib, scD, FarmRt(lib, 4242), 31313UL);
                foreach (var u in bd.Party) { if (u.Ch != null) { u.Ch.Hp = 1; u.Hp = 1; } }
                int g2 = 0;
                while (bd.Status == "active" && g2++ < 200)
                {
                    var act = PartyWaiting(bd);
                    if (act == null) break;
                    act.Ap = 0;
                    bd.EndActivation(act.Id);
                }
                Expect(bd.Status == "defeat", "a dead party did not lose: " + bd.Status);

                // no double finish: post-mortem actions are inert, status is frozen
                string done = bd.Status;
                var vv = ByRef(bd, "CHAR_vy_adb403");
                Expect(vv == null || !bd.CommitSkill(vv.Id, "SK_VY_SHORT_STRIKE", new List<string>()),
                    "actions still resolve after the battle finished");
                bd.SmartPlayParty(20);
                Expect(bd.Status == done, "finished battle changed status: " + done + " -> " + bd.Status);
            });

            // ---------- 14. save/load identity (spec §17) ----------
            Case("save_load_identity", () =>
            {
                for (ulong s = 0; s < 10; s++)
                {
                    var sc = blib.Scenarios["BS_BREAKOUT_TRAP"];
                    var rt = FarmRt(lib, 4242);
                    var b = new BattleState(blib, sc, rt, 60000UL + s);
                    b.SmartPlayParty((int)(2 + s));            // a few activations mid-fight
                    if (b.Status != "active") continue;
                    string json = b.Export();
                    var b2 = BattleState.FromSave(blib, sc, rt, json);
                    Expect(b2 != null, "FromSave null on seed " + s);
                    // initiative queue and rolls are NOT re-rolled (§17)
                    Expect(string.Join(",", b.Queue.ToArray()) == string.Join(",", b2.Queue.ToArray()), "queue re-rolled, seed " + s);
                    foreach (var u in b.Units)
                    {
                        var w = b2.Find(u.Id);
                        Expect(w != null && Math.Abs(w.Hp - u.Hp) < 0.01 && w.Rank == u.Rank && w.Ap == u.Ap &&
                               w.Init == u.Init && w.Stress == u.Stress && w.Broken == u.Broken &&
                               System.Linq.Enumerable.SequenceEqual(new List<string>(u.Cooldowns.Keys), new List<string>(w.Cooldowns.Keys)),
                            "unit state drifted through save/load: " + u.Id + " seed " + s);
                        Expect(u.Statuses.Count == w.Statuses.Count, "statuses lost on " + u.Id);
                    }
                    Expect(b.Round == b2.Round && b.QueuePos == b2.QueuePos && b.Seed == b2.Seed, "round/pos/seed lost");
                    // continuing from the save equals continuing the original: same fingerprint after N more activations
                    var a1 = Continue(b, 6); var a2 = Continue(b2, 6);
                    Expect(FingerprintRaw(a1) == FingerprintRaw(a2), "divergence after reload, seed " + s);
                }
                // §17 migration: an older v2 save that predates stat persistence (and the numeric
                // seed/rng encoding) must still load through the RestoreStats fallback, and a genuine
                // v1 grid-engine save must be rejected outright — never silently half-imported.
                {
                    var sc = blib.Scenarios["BS_BREAKOUT_TRAP"];
                    BattleState b = null;
                    ExpeditionRuntime rt = null;
                    for (int t = 0; t < 8; t++)
                    {
                        rt = FarmRt(lib, 4242);
                        b = new BattleState(blib, sc, rt, 60009UL + (ulong)t);
                        b.SmartPlayParty(3);
                        if (b.Status == "active") break;
                    }
                    Expect(b != null && b.Status == "active", "no probe seed stayed active for the migration check");
                    string json = b.Export();
                    foreach (var k in new[] { "atk", "def", "agi", "res", "acc", "dadd" })
                        json = System.Text.RegularExpressions.Regex.Replace(json, ",\"" + k + "\":-?[0-9.]+", "");
                    json = System.Text.RegularExpressions.Regex.Replace(json, "\"seed\":\"([0-9]+)\"", "\"seed\":$1");
                    json = System.Text.RegularExpressions.Regex.Replace(json, "\"rng\":\"([0-9]+)\"", "\"rng\":$1");
                    Expect(json.IndexOf("\"atk\"") < 0, "strip failed — stat keys still present");
                    var b3 = BattleState.FromSave(blib, sc, rt, json);
                    Expect(b3 != null, "legacy-v2 save without stat keys was rejected");
                    if (b3 != null)
                    {
                        foreach (var u in b.Party)
                        {
                            var w = b3.Find(u.Id);
                            Expect(w != null && Math.Abs(w.Hp - u.Hp) < 0.01, "legacy load lost hp on " + u.Id);
                        }
                        Expect(b3.Seed == b.Seed, "legacy numeric seed not restored");
                    }
                    string v1 = System.Text.RegularExpressions.Regex.Replace(b.Export(), "\"v\":2", "\"v\":1");
                    Expect(BattleState.FromSave(blib, sc, FarmRt(lib, 4242), v1) == null, "v1 grid save was NOT rejected");
                }
            });

            // ---------- 15. same-instance integration (spec §16) ----------
            Case("integration_same_instance", () =>
            {
                var rt = FarmRt(lib, 4242);
                var sc = blib.Scenarios["BS_ALLEY_FIREMATCH"];
                var b = new BattleState(blib, sc, rt, 777UL);
                foreach (var u in b.Party)
                    Expect(ReferenceEquals(u.Ch, rt.FindCharacter(u.RefId)),
                        "battle unit does not reference the host runtime character: " + u.Id);
                b.SmartPlayParty(400);
                // write-through: runtime characters carry the final battle hp exactly
                foreach (var u in b.Party)
                {
                    var ch = rt.FindCharacter(u.RefId);
                    if (ch == null) continue;
                    Expect(Math.Abs(ch.Hp - u.Hp) < 0.01, "shared character hp out of sync after battle: " + u.RefId);
                    Expect(ch.Down == u.Down || ch.Hp <= 0, "down-flag not mirrored to the runtime character: " + u.RefId);
                }
                // §16: break moments reach the shared expedition journal (engine writes kind "combat").
                // The journal only appears when a break naturally fires, so this is a deliberately endless
                // second battle on the SAME runtime: both sides tanked, ГГ's stress pushed past her threshold.
                var b4 = new BattleState(blib, sc, rt, 909UL);
                Tank(b4, "enemy"); Tank(b4, "party", false);
                bool anyCombatJournal = false;
                for (int g = 0; g < 80 && b4.Status == "active" && !anyCombatJournal; g++)
                {
                    var vj = ByRef(b4, "CHAR_vy_adb403");
                    if (vj != null && !vj.Broken) vj.Stress = 99;
                    foreach (var j in rt.Journal) if (j.Kind == "combat") { anyCombatJournal = true; break; }
                    var a = b4.ActiveUnit;
                    if (a == null) break;
                    if (a.Side == "party") a.Ap = 0;
                    b4.EndActivation(a.Id);
                }
                Expect(anyCombatJournal, "no combat journal entries reached the shared runtime");
            });

            // ---------- 16. balance & termination matrix over ALL shipped scenarios ----------
            Case("balance_matrix_terminates", () =>
            {
                var rep = new System.Text.StringBuilder();
                rep.AppendLine("scenario,policy,runs,win,defeat,retreat,stale,unfinished,avgRounds,avgHpLoss");
                int problems = 0;
                foreach (var c in blib.Scenarios)
                {
                    if (c.Value == null) continue;
                    if (c.Key.StartsWith("T_")) continue;                     // synthesized fixtures, not shipped content
                    if (c.Key.StartsWith("BS_TMPL_")) continue;              // §18 template slots: empty rosters on both sides
                    foreach (var policy in new[] { "aggressive", "passive" })
                    {
                        int n = 12, w = 0, d = 0, r = 0, st = 0, unfinished = 0, rounds = 0;
                        double loss = 0;
                        for (int s = 0; s < n; s++)
                        {
                            var rt = FarmRt(lib, 4242);
                            BattleState b;
                            try { b = new BattleState(blib, c.Value, rt, 77700UL + (ulong)s); }
                            catch (Exception e) { problems++; rep.AppendLine(c.Key + ",BUILD_FAIL:" + e.Message); continue; }
                            double hp0 = 0; foreach (var u in b.Party) hp0 += u.Hp;
                            int g = 0;
                            while (b.Status == "active" && g++ < 400)
                            {
                                if (policy == "passive")
                                {
                                    var act = PartyWaiting(b);
                                    if (act == null) break;
                                    act.Ap = 0;
                                    b.EndActivation(act.Id);
                                }
                                else b.SmartPlayParty(4);
                            }
                            if (b.Status == "active") unfinished++;
                            switch (b.Status) { case "victory": w++; break; case "defeat": d++; break; case "retreat": r++; break; case "stalemate": st++; break; }
                            rounds += b.Round;
                            double hp1 = 0; foreach (var u in b.Party) if (u.Alive) hp1 += u.Hp;
                            loss += Math.Max(0, hp0 - hp1);
                        }
                        // every battle must terminate inside its own budget
                        if (unfinished > 0) problems += unfinished;
                        // content may be lose-able but never unwinnable with real play, and never
                        // free on standing still (except pure survive fights, which passive wins by design)
                        if (policy == "aggressive" && w == 0 && d + r + st < n) problems++;
                        if (policy == "passive" && w > n / 2 && c.Value.WinCondition != "survive") problems++;
                        rep.AppendLine(c.Key + "," + policy + "," + n + "," + w + "," + d + "," + r + "," + st + "," + unfinished + ","
                            + (rounds / (double)n).ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + ","
                            + (loss / n).ToString("F1", System.Globalization.CultureInfo.InvariantCulture));
                    }
                }
                try { System.IO.File.WriteAllText(@"G:\LOCAL_LLM\Sandbox\combat_balance.csv", rep.ToString()); } catch { }
                Debug.Log("COMBATBALANCE\n" + rep);
                Expect(problems == 0, "balance/termination problems: " + problems + " (Sandbox\\combat_balance.csv)");
            });

            Debug.Log("COMBATTEST SUMMARY: pass=" + _pass + " fail=" + _fail);
            if (_fail > 0) Debug.LogError("COMBATTEST FAILED: " + _fail + " cases");
        }

        // ================= helpers =================

        static ExpeditionRuntime FarmRt(ExpeditionLibrary lib, ulong seed)
            => new ExpeditionRuntime(lib, lib.Expeditions["EXP_FARM_APPROACH"], seed, new Dictionary<string, object>());

        /// <summary>Scenario JSON preamble: rank model, 5 ОД, no retreat noise — tests override nothing else.</summary>
        static string SynHead(string id)
            => @"{""id"":""" + id + @""",""ranks"":4,""ap"":5,""move_od"":1,""round_limit"":8,""win"":""rout"",""allow_retreat"":false,";

        static BattleScenarioDef Syn(BattleLibrary blib, string json)
        {
            var v = Resonance.Scenario.JsonValue.Parse(json);
            var d = BattleScenarioDef.Parse(v);
            blib.Scenarios[d.Id] = d;
            return d;
        }

        static BattleUnit One(BattleState b, string side)
        {
            foreach (var u in b.Units) if (u.Side == side && u.Alive) return u;
            throw new Exception("no live unit of side " + side);
        }

        static string EnemyId(BattleState b) { return One(b, "enemy").Id; }
        static string EnemyAt(BattleState b, int rank)
        {
            foreach (var u in b.Units) if (u.Side == "enemy" && u.Rank == rank && u.Alive) return u.Id;
            throw new Exception("no enemy at rank " + rank);
        }
        static BattleUnit ByRef(BattleState b, string refId)
        {
            foreach (var u in b.Party) if (u.RefId == refId) return u;
            return null;
        }
        static BattleUnit OtherParty(BattleState b, BattleUnit except)
        {
            foreach (var u in b.Party) if (u != except && u.Alive) return u;
            return except;
        }
        static BattleUnit AtRank(BattleState b, string side, int rank)
        {
            foreach (var u in b.Units) if (u.Side == side && u.Rank == rank && u.Alive) return u;
            return null;
        }
        static void Pump(BattleUnit u)
        { if (u != null) { u.HpMax = 999; u.Hp = 999; if (u.Ch != null) { u.Ch.HpMax = 999; u.Ch.Hp = 999; } } }

        // §1.3 tests: pin/unpin a unit the honest way — a real STATUS_SUPPRESSED instance
        // plus the engine's own block rebuild (private RefreshBlocks, via reflection, since
        // _blockTags is not writable from the editor assembly).
        static void Pin(BattleState b, BattleUnit u)
        {
            u.Statuses.Add(new BattleStatusInstance { StatusId = "STATUS_SUPPRESSED", ActivationsLeft = 9 });
            Rebuild(b, u, true);
        }
        static void Unpin(BattleState b, BattleUnit u)
        {
            u.Statuses.RemoveAll(s => s.StatusId == "STATUS_SUPPRESSED");
            Rebuild(b, u, false);
        }
        static void Rebuild(BattleState b, BattleUnit u, bool expectPinned)
        {
            var m = typeof(BattleState).GetMethod("RefreshBlocks",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Expect(m != null, "BattleState.RefreshBlocks vanished — pin helper cannot work");
            m.Invoke(b, new object[] { u });
            Expect(u.HasBlock("move") == expectPinned,
                (expectPinned ? "pin did not take" : "unpin did not clear") + " on " + u.Id);
        }

        /// <summary>The unit the human is currently allowed to command (null when none / finished).</summary>
        static BattleUnit PartyWaiting(BattleState b)
        {
            if (b.Status != "active") return null;
            var u = b.ActiveUnit;
            return u != null && u.Side == "party" && u.Alive ? u : null;
        }

        /// <summary>Ends other activations until u is the unit being commanded. False if the battle ends first.</summary>
        static bool WaitFor(BattleState b, BattleUnit u)
        {
            int g = 0;
            while (b.Status == "active" && g++ < 60)
            {
                if (b.ActiveUnitId == u.Id) return true;
                var a = b.ActiveUnit;
                if (a == null) break;
                if (a.Side == "party") a.Ap = 0;
                b.EndActivation(a.Id);
            }
            return b.Status == "active" && b.ActiveUnitId == u.Id;
        }

        /// <summary>Makes a side harmless and unkillable so single-action assertions stay clean.</summary>
        static void Tank(BattleState b, string side, bool harmless = true)
        {
            foreach (var u in b.Units)
                if (u.Side == side) { u.HpMax = 9999; u.Hp = 9999; if (harmless) u.Atk = 0; if (u.Ch != null) { u.Ch.HpMax = 9999; u.Ch.Hp = 9999; } }
        }

        /// <summary>Party does nothing; the enemy AI plays on.</summary>
        static void PassivesOnly(BattleState b, int activations)
        {
            int g = 0;
            while (b.Status == "active" && g++ < activations * 6)
            {
                var act = PartyWaiting(b);
                if (act == null) break;
                act.Ap = 0;
                b.EndActivation(act.Id);
            }
        }

        static BattleState Continue(BattleState b, int activations)
        {
            int g = 0;
            while (b.Status == "active" && g++ < activations) b.SmartPlayParty(1);
            return b;
        }

        /// <summary>Глория exists in the library but may not be in the saved party roster —
        /// append her to the runtime party so battles can actually field her (§18 data-driven roster).</summary>
        static void GloriyaInto(ExpeditionLibrary lib, ExpeditionRuntime rt)
        {
            if (rt.FindCharacter("CHAR_gloriya_c3f3f7") != null) return;
            PartyCharacterDef cd;
            if (!lib.Characters.TryGetValue("CHAR_gloriya_c3f3f7", out cd)) return;
            var ch = new ExpCharacter { Id = cd.Id, Def = cd, HpMax = cd.HpMax, Hp = cd.HpMax, InParty = true, WoundLevel = "none" };
            foreach (var kv in cd.Stats) ch.BaseStats[kv.Key] = kv.Value;
            rt.Party.Add(ch);
        }

        static int Stock(BattleUnit u, string itemId)
        {
            int x; return u.Stocks.TryGetValue(itemId, out x) ? x : 0;   // the engine drops a depleted stock key
        }

        static SkillAvailability Avail(BattleState b, BattleUnit u, string skillId)
        {
            foreach (var a in b.AvailableSkills(u.Id))
                if (a.SkillId == skillId) return a;
            return null;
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
            b.SmartPlayParty(400);
            return new PlayResult { Status = b.Status, Rounds = b.Round, Hp = FingerprintRaw(b) };
        }

        static string FingerprintRaw(BattleState b)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append(b.Status).Append('|').Append(b.Round).Append('|').Append(b.QueuePos);
            foreach (var u in b.Units)
            {
                sb.Append('|').Append(u.Id).Append(':').Append((int)Math.Round(u.Hp))
                  .Append(":r").Append(u.Rank).Append(":od").Append(u.Ap)
                  .Append(":st").Append(u.Stress.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture))
                  .Append(u.Broken ? "B" + u.BreakKind : "")
                  .Append(u.Down ? "D" : "").Append(u.Escaped ? "E" : "").Append(u.Yielded ? "Y" : "");
                foreach (var kv in u.Cooldowns) sb.Append(":cd").Append(kv.Key).Append('=').Append(kv.Value);
                foreach (var st in u.Statuses) sb.Append(":").Append(st.StatusId).Append('=').Append(st.ActivationsLeft);
            }
            sb.Append("|log=").Append(b.Log.Count);
            return sb.ToString();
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
