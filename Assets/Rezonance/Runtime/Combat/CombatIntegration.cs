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

        /// <summary>Base scenario from data, with spawns replaced by the actual roster of the request.</summary>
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

            // party: living members of the shared expedition roster, cycled over template cells
            sc.Party.Clear();
            var pcells = new List<SpawnDef>();
            foreach (var s in baseSc.Party) pcells.Add(s);
            if (pcells.Count == 0) { pcells.Add(new SpawnDef { X = 1, Y = 1 }); pcells.Add(new SpawnDef { X = 1, Y = 2 }); }
            int pi = 0;
            foreach (var ch in rt.Party)
            {
                if (!ch.InParty || ch.Hp <= 0) continue;
                var cell = pcells[pi % pcells.Count];
                // shared state (constraint #3): the character's equipped weapon rides into battle;
                // a template cell may override it (authored loadout for this scenario)
                sc.Party.Add(new SpawnDef { RefId = ch.Id, X = cell.X + pi / pcells.Count, Y = cell.Y,
                    WeaponId = cell.WeaponId ?? ch.WeaponId });
                pi++;
            }
            if (pi == 0) return null;   // nothing alive to fight with — caller falls back to mini-combat

            // enemies: from the request (encounter overrides definition), cycled over template cells
            var list = req.Enemies != null && req.Enemies.Count > 0 ? req.Enemies
                     : req.Definition != null ? req.Definition.Enemies : null;
            var ecells = new List<SpawnDef>();
            foreach (var s in baseSc.Enemies) ecells.Add(s);
            if (ecells.Count == 0) { ecells.Add(new SpawnDef { X = sc.Width - 2, Y = sc.Height / 2 }); }
            sc.Enemies.Clear();
            int ei = 0;
            if (list != null)
                foreach (var kv in list)
                    for (int n = 0; n < Math.Max(1, kv.Value); n++)
                    {
                        var cell = ecells[ei % ecells.Count];
                        int push = ei / ecells.Count;
                        sc.Enemies.Add(new SpawnDef
                        {
                            RefId = kv.Key,
                            X = Math.Max(0, Math.Min(sc.Width - 1, cell.X - push)),
                            Y = Math.Max(0, Math.Min(sc.Height - 1, cell.Y + (push % 2 == 1 ? 1 : 0) - push / 2)),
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
                Width = s.Width, Height = s.Height,
                ApPerActivation = s.ApPerActivation, MoveAp = s.MoveAp, RoundLimit = s.RoundLimit,
                WinCondition = s.WinCondition, WinRounds = s.WinRounds,
                Tiebreak = s.Tiebreak,
                ObjectiveZone = s.ObjectiveZone, HoldRounds = s.HoldRounds,
                AllowRetreat = s.AllowRetreat, RetreatDifficulty = s.RetreatDifficulty,
            };
            foreach (var c in s.Cells) d.Cells.Add(new CellDef { X = c.X, Y = c.Y, Terrain = c.Terrain, Zone = c.Zone });
            foreach (var kv in s.WeaponRules) d.WeaponRules[kv.Key] = new WeaponRule { Reach = kv.Value.Reach, Ap = kv.Value.Ap, DamageAdd = kv.Value.DamageAdd };
            foreach (var r in s.Reinforcements) d.Reinforcements.Add(r);
            foreach (var a in s.PartyAbilities) d.PartyAbilities.Add(a);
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
