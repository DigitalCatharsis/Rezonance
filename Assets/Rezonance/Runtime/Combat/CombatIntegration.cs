using System;
using System.Collections.Generic;
using Resonance.Scenario;
using Resonance.Expedition;

namespace Resonance.Combat
{
    /// <summary>
    /// Integration of the full grid COMBAT into the expedition pipeline (Этап 5).
    /// Registered as ExpeditionRuntimeStatics.Bridge, it replaces the built-in mini-combat
    /// for every combat request: encounter 'fight' options, CombatDefs and novel story-battles
    /// all land in the same BattleState engine, share the same characters/inventory (constraint #3)
    /// and return through ExpeditionRuntime.CombatFinished (constraint #7).
    /// Scenario choice is data-driven: combat_def.battle_scenario, else combat_defaults[environment]
    /// from 62_battles.json — nothing about which map or rules to use is hardcoded here.
    /// </summary>
    public sealed class FullCombatBridge : ICombatBridge
    {
        static BattleLibrary _blib;

        public static BattleLibrary BattleLib()
        {
            if (_blib == null)
            {
                try { _blib = BattleLibrary.LoadFromResources(); }
                catch { _blib = null; }
            }
            return _blib;
        }

        public static void ResetForTesting() { _blib = null; }

        /// <summary>Register the full COMBAT as the active bridge (idempotent).</summary>
        public static void Install()
        {
            if (ExpeditionRuntimeStatics.Bridge == null)
                ExpeditionRuntimeStatics.Bridge = new FullCombatBridge();
        }

        public bool TryStartCombat(ExpeditionRuntime rt, CombatRequest req)
        {
            if (rt == null || req == null) return false;
            var blib = BattleLib();
            if (blib == null) return false;
            var sc = BuildScenario(blib, rt, req);
            if (sc == null) return false;

            ulong seed = rt.Seed ^ ((ulong)Math.Abs((req.ContextId ?? req.Definition?.Id ?? "b").GetHashCode()) * 0x9E3779B97F4A7C15UL);
            var b = new BattleState(blib, sc, rt, seed);
            b.ContextId = req.ContextId;
            b.ReturnTo = req.ReturnTo ?? "expedition";
            rt.FullBattle = b;
            return true;
        }

        /// <summary>Base scenario from data, with spawns replaced by the actual roster of the request.
        /// v2: template "positions" are ranks (1 = front); extra bodies stack behind in PlaceAtEmptyRank.</summary>
        static BattleScenarioDef BuildScenario(BattleLibrary blib, ExpeditionRuntime rt, CombatRequest req)
        {
            string baseId = req.Definition != null ? req.Definition.BattleScenarioId : null;
            if (string.IsNullOrEmpty(baseId))
            {
                string env = req.Definition != null ? req.Definition.Environment : "open";
                if (!blib.CombatDefaults.TryGetValue(env ?? "open", out baseId))
                    blib.CombatDefaults.TryGetValue("open", out baseId);
            }
            if (string.IsNullOrEmpty(baseId) || !blib.Scenarios.TryGetValue(baseId, out var baseSc)) return null;

            var sc = CloneLayout(baseSc);
            sc.Id = baseSc.Id + "@" + (req.ContextId ?? req.Definition?.Id ?? "gen");
            if (req.Definition != null && req.Definition.RoundLimit > 0) sc.RoundLimit = req.Definition.RoundLimit;

            // party: living members of the shared expedition roster, cycled over template ranks
            sc.Party.Clear();
            var pranks = new List<SpawnDef>();
            foreach (var s in baseSc.Party) pranks.Add(s);
            if (pranks.Count == 0) { pranks.Add(new SpawnDef { Rank = 1 }); pranks.Add(new SpawnDef { Rank = 2 }); }
            int pi = 0;
            foreach (var ch in rt.Party)
            {
                if (!ch.InParty || ch.Hp <= 0) continue;
                var cell = pranks[pi % pranks.Count];
                // shared state (constraint #3): the character's equipped weapon rides into battle;
                // a template slot may override it (authored loadout for this scenario)
                sc.Party.Add(new SpawnDef { RefId = ch.Id, Rank = Math.Min(sc.Ranks, cell.Rank + pi / pranks.Count),
                    WeaponId = cell.WeaponId ?? ch.WeaponId });
                pi++;
            }
            if (pi == 0) return null;   // nothing alive to fight with — caller falls back to mini-combat
            sc.MaxParty = Math.Max(sc.MaxParty, Math.Min(4, pi));

            // enemies: from the request (encounter overrides definition), cycled over template ranks
            var list = req.Enemies != null && req.Enemies.Count > 0 ? req.Enemies
                     : req.Definition != null ? req.Definition.Enemies : null;
            var eranks = new List<SpawnDef>();
            foreach (var s in baseSc.Enemies) eranks.Add(s);
            if (eranks.Count == 0) eranks.Add(new SpawnDef { Rank = 1 });
            sc.Enemies.Clear();
            int ei = 0;
            if (list != null)
                foreach (var kv in list)
                    for (int n = 0; n < Math.Max(1, kv.Value); n++)
                    {
                        var cell = eranks[ei % eranks.Count];
                        sc.Enemies.Add(new SpawnDef
                        {
                            RefId = kv.Key,
                            Rank = Math.Max(1, Math.Min(sc.Ranks, cell.Rank + ei / eranks.Count)),
                            Archetype = cell.Archetype,
                            WeaponId = cell.WeaponId,
                        });
                        ei++;
                    }
            if (ei == 0) return null;

            blib.Scenarios[sc.Id] = sc;   // keep it addressable for save/load of this battle
            return sc;
        }

        static BattleScenarioDef CloneLayout(BattleScenarioDef s)
        {
            var d = new BattleScenarioDef
            {
                Id = s.Id, NameRu = s.NameRu, NameEn = s.NameEn, BriefRu = s.BriefRu, BriefEn = s.BriefEn,
                Ranks = s.Ranks, ApPerActivation = s.ApPerActivation, MoveOd = s.MoveOd, ItemOd = s.ItemOd,
                RoundLimit = s.RoundLimit, WinCondition = s.WinCondition, WinRounds = s.WinRounds,
                AllowRetreat = s.AllowRetreat, RetreatDifficulty = s.RetreatDifficulty,
                Tiebreak = s.Tiebreak, MaxParty = s.MaxParty, Stress = s.Stress,
                OnVictory = s.OnVictory, OnDefeat = s.OnDefeat, OnRetreat = s.OnRetreat, OnStalemate = s.OnStalemate,
            };
            foreach (var r in s.Reinforcements) d.Reinforcements.Add(r);
            foreach (var a in s.PartySkills) d.PartySkills.Add(a);
            foreach (var p in s.Party) d.Party.Add(p);       // templates; replaced per request
            foreach (var p in s.Enemies) d.Enemies.Add(p);
            return d;   // effects stay on the CombatDef side — CombatFinished applies them once
        }

        // ---------------- resolution back into the expedition ----------------

        static string MapResult(BattleState b)
        {
            switch (b.Status)
            {
                case "victory": return "victory";
                case "retreat": return "retreat";
                case "stalemate": return "retreat";    // time out without a rout: everyone survives, objective missed
                default: return "defeat";
            }
        }

        /// <summary>If the battle has ended, pour its outcome back into the expedition (shared model
        /// already carries hp/wounds/items; CombatFinished applies the authored CombatDef effects and
        /// routes return_to=novel). Safe to call every frame.</summary>
        public static Outcome EnsureFinished(ExpeditionRuntime rt)
        {
            var b = rt != null ? rt.FullBattle : null;
            if (b == null || b.Status == "active") return null;
            bool victory = b.Status == "victory";
            var extras = new Dictionary<string, object>
            {
                { "victor", victory ? "party" : (b.Status == "defeat" ? "enemy" : "none") },
                { "objective_met", victory },
                { "rounds", b.Round },
            };
            rt.FullBattle = null;
            return rt.CombatFinished(MapResult(b), extras);
        }

        /// <summary>True while a full battle owns the screen (view must draw the grid, not mini-combat).</summary>
        public static bool Active(ExpeditionRuntime rt) => rt != null && rt.FullBattle != null;
    }
}
