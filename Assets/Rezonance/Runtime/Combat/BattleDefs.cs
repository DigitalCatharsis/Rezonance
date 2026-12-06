using System;
using System.Collections.Generic;
using Resonance.Scenario;
using Resonance.Expedition;

namespace Resonance.Combat
{
    // Terrain vocabulary (grid cell types). Everything else in battle is data:
    // nothing about damage, range, AP or AI tuning is hardcoded in the engine.
    //   open   — free move, no cover
    //   half   — free move, shooting cover: −2 to hit, does NOT block line of sight
    //   full   — free move, blocks line of sight (must be flanked / approached)
    //   block  — impassable wall, also blocks line of sight
    //   hazard — walkable, deals damage to whoever stands on it at activation start
    //   exit   — walkable edge tile; a unit that reaches it leaves the battle
    public sealed class CellDef
    {
        public int X, Y;
        public string Terrain = "open";
        public string Zone;               // optional objective tag ("hold_a", "objective")

        public static CellDef Parse(JsonValue v) => new CellDef
        {
            X = Exp.Int(v.Get("x")), Y = Exp.Int(v.Get("y")),
            Terrain = v.GetString("terrain", "open"),
            Zone = v.GetString("zone"),
        };
    }

    public sealed class SpawnDef
    {
        public string RefId;              // character id (party) or enemy id (enemies)
        public int X, Y;
        public string Archetype;          // ai archetype override (enemies)
        public string WeaponId;           // weapon override
        public int Count = 1;             // multiple instances around the same tile
        public List<string> Abilities = new List<string>();

        public static SpawnDef Parse(JsonValue v)
        {
            var s = new SpawnDef
            {
                RefId = v.GetString("id"), X = Exp.Int(v.Get("x")), Y = Exp.Int(v.Get("y")),
                Archetype = v.GetString("archetype"), WeaponId = v.GetString("weapon"),
                Count = Exp.Int(v.Get("count"), 1),
            };
            var ab = v.GetArray("abilities");
            if (ab != null) foreach (var a in ab) if (a.Str != null) s.Abilities.Add(a.Str);
            return s;
        }
    }

    public sealed class ReinforcementDef
    {
        public int Round;                 // arrives at the START of this round
        public string Side = "enemy";     // enemy | party
        public string RefId;
        public int X, Y;
        public string Archetype;
        public int Count = 1;

        public static ReinforcementDef Parse(JsonValue v) => new ReinforcementDef
        {
            Round = Exp.Int(v.Get("round"), 1),
            Side = v.GetString("side", "enemy"),
            RefId = v.GetString("id"), X = Exp.Int(v.Get("x")), Y = Exp.Int(v.Get("y")),
            Archetype = v.GetString("archetype"), Count = Exp.Int(v.Get("count"), 1),
        };
    }

    /// <summary>Data-driven battle ability. Target kinds: self | ally | enemy | cell(empty push) .</summary>
    public sealed class AbilityDef
    {
        public string Id, NameRu, NameEn, DescRu, DescEn;
        public int Ap = 1;
        public int Reach = 1;                 // 0 = affects self / own tile
        public int Radius;                    // >0 = splash around target cell (cells, Chebyshev)
        public string Target = "enemy";       // self | ally | enemy
        public double RollBonus;              // added to the d6 of the hit roll
        public double PowerBonus;             // added to attack power on damage abilities
        public double FlatDamage;             // if >0, deterministic floor of damage
        public string StatusId;               // status applied on the target (shared Statuses table)
        public int StatusRounds = 2;
        public int Cooldown = 2;
        public string Requires;               // "aiming" | "guarding" | "hp_below:0.5" | null
        public double HealAmount;             // >0 = restores hp (flat, plus stat*0)
        public bool Persist;                  // true = mirror the status into the shared expedition model after battle

        public static AbilityDef Parse(JsonValue v) => new AbilityDef
        {
            Id = v.GetString("id"),
            NameRu = v.GetString("name_ru"), NameEn = v.GetString("name_en"),
            DescRu = v.GetString("desc_ru"), DescEn = v.GetString("desc_en"),
            Ap = Exp.Int(v.Get("ap"), 1),
            Reach = Exp.Int(v.Get("reach"), 1),
            Radius = Exp.Int(v.Get("radius"), 0),
            Target = v.GetString("target", "enemy"),
            RollBonus = Exp.Num(v.Get("roll_bonus")),
            PowerBonus = Exp.Num(v.Get("power_bonus")),
            FlatDamage = Exp.Num(v.Get("flat_damage")),
            StatusId = v.GetString("status"),
            StatusRounds = Exp.Int(v.Get("status_rounds"), 2),
            Cooldown = Exp.Int(v.Get("cooldown"), 2),
            Requires = v.GetString("requires"),
            HealAmount = Exp.Num(v.Get("heal")),
            Persist = Exp.Bool(v.Get("persist"), false),
        };
    }

    /// <summary>
    /// AI archetype tuning — pure data. The engine reads these weights when scoring
    /// candidate (cell, action) pairs; archetypes differ because these numbers differ.
    /// </summary>
    public sealed class AiArchetypeDef
    {
        public string Id;
        public int PreferredMin = 1, PreferredMax = 1;   // engagement band, cells
        public int DefaultReach = 1;                     // reach if the unit has no ranged weapon data
        public int CoverValue;                           // score per cover quality of a candidate cell (0..3 terrain weight)
        public int ThreatWeight = 10;                    // score lost per enemy-of-AI that can shoot the cell
        public int ObjectiveWeight;                      // pull toward the objective zone (per cell of distance)
        public int AimBias;                              // preference for aiming when the shot is hard
        public int FocusWeight;                          // bonus for finishing wounded targets
        public int FlankBias;                            // extra score for shots that ignore/steal cover
        public double FleeHpFrac;                        // below this hp fraction -> route toward exit
        public double SurrenderHpFrac;                   // wounded + trapped -> yield (if enemy can talk)
        public int MoveBias;                             // small nudge to close/keep distance per cell
        public int SupportBias;                          // heal/buff allies preference
        public int MeleeBonus;                           // extra score for attacking adjacent targets

        public static AiArchetypeDef Parse(JsonValue v) => new AiArchetypeDef
        {
            Id = v.GetString("id"),
            PreferredMin = Exp.Int(v.Get("pref_min"), 1),
            PreferredMax = Exp.Int(v.Get("pref_max"), 1),
            DefaultReach = Exp.Int(v.Get("default_reach"), 1),
            CoverValue = Exp.Int(v.Get("cover_value"), 0),
            ThreatWeight = Exp.Int(v.Get("threat_weight"), 10),
            ObjectiveWeight = Exp.Int(v.Get("objective_weight"), 0),
            AimBias = Exp.Int(v.Get("aim_bias"), 0),
            FocusWeight = Exp.Int(v.Get("focus_weight"), 0),
            FlankBias = Exp.Int(v.Get("flank_bias"), 0),
            FleeHpFrac = Exp.Num(v.Get("flee_hp_frac"), 0),
            SurrenderHpFrac = Exp.Num(v.Get("surrender_hp_frac"), 0),
            MoveBias = Exp.Int(v.Get("move_bias"), 0),
            SupportBias = Exp.Int(v.Get("support_bias"), 0),
            MeleeBonus = Exp.Int(v.Get("melee_bonus"), 0),
        };

        public static AiArchetypeDef Fallback() => new AiArchetypeDef();
    }

    /// <summary>Per weapon-kind battle rules (reach/ap). Authored in 62_battles.json "weapon_rules";
    /// a weapon's own "ap"/"reach" fields override them; the last fallback is reach=1 ap=1.</summary>
    public sealed class WeaponRule { public int Reach = 1; public int Ap = 1; public double DamageAdd; }

    /// <summary>One tactical battle scenario: grid, spawns, win/lose rules, rewards. Loaded from 62_battles.json.</summary>
    public sealed class BattleScenarioDef
    {
        public string Id, NameRu, NameEn, BriefRu, BriefEn;
        public int Width = 12, Height = 8;
        public int ApPerActivation = 2;
        public int MoveAp = 1;                    // AP per cell of movement
        public int RoundLimit = 12;
        public string WinCondition = "rout";      // rout | survive | hold | clear  (clear == rout, alias)
        public int WinRounds;                     // survive: win when Round > this
        public string ObjectiveZone;              // hold: zone tag; party must keep >=1 alive inside
        public int HoldRounds;                    // hold: rounds required
        public bool AllowRetreat = true;
        public int RetreatDifficulty = 3;         // ловкость check to disengage cleanly
        public string Tiebreak;                   // attrition: round limit decided by remaining HP fraction instead of stalemate
        public Dictionary<string, WeaponRule> WeaponRules = new Dictionary<string, WeaponRule>();
        public List<CellDef> Cells = new List<CellDef>();
        public List<SpawnDef> Party = new List<SpawnDef>();
        public List<SpawnDef> Enemies = new List<SpawnDef>();
        public List<ReinforcementDef> Reinforcements = new List<ReinforcementDef>();
        public List<string> PartyAbilities = new List<string>();   // granted to every party member
        public List<Effect> OnVictory = new List<Effect>();
        public List<Effect> OnDefeat = new List<Effect>();
        public List<Effect> OnRetreat = new List<Effect>();
        public List<Effect> OnStalemate = new List<Effect>();

        public static BattleScenarioDef Parse(JsonValue v)
        {
            var d = new BattleScenarioDef
            {
                Id = v.GetString("id"),
                NameRu = v.GetString("name_ru"), NameEn = v.GetString("name_en"),
                BriefRu = v.GetString("brief_ru"), BriefEn = v.GetString("brief_en"),
                Width = Exp.Int(v.Get("width"), 12), Height = Exp.Int(v.Get("height"), 8),
                ApPerActivation = Exp.Int(v.Get("ap"), 2),
                MoveAp = Exp.Int(v.Get("move_ap"), 1),
                RoundLimit = Exp.Int(v.Get("round_limit"), 12),
                WinCondition = v.GetString("win", "rout"),
                WinRounds = Exp.Int(v.Get("win_rounds"), 0),
                ObjectiveZone = v.GetString("objective_zone"),
                HoldRounds = Exp.Int(v.Get("hold_rounds"), 0),
                AllowRetreat = Exp.Bool(v.Get("allow_retreat"), true),
                RetreatDifficulty = Exp.Int(v.Get("retreat_difficulty"), 3),
                Tiebreak = v.GetString("tiebreak"),
                OnVictory = Effect.ParseList(v.Get("on_victory")),
                OnDefeat = Effect.ParseList(v.Get("on_defeat")),
                OnRetreat = Effect.ParseList(v.Get("on_retreat")),
                OnStalemate = Effect.ParseList(v.Get("on_stalemate")),
            };
            var cells = v.GetArray("cells");
            if (cells != null) foreach (var c in cells) d.Cells.Add(CellDef.Parse(c));
            var pc = v.GetArray("party");
            if (pc != null) foreach (var s in pc) d.Party.Add(SpawnDef.Parse(s));
            var ec = v.GetArray("enemies");
            if (ec != null) foreach (var s in ec) d.Enemies.Add(SpawnDef.Parse(s));
            var rc = v.GetArray("reinforcements");
            if (rc != null) foreach (var s in rc) d.Reinforcements.Add(ReinforcementDef.Parse(s));
            var pa = v.GetArray("party_abilities");
            if (pa != null) foreach (var a in pa) if (a.Str != null) d.PartyAbilities.Add(a.Str);
            var wr = v.Get("weapon_rules");
            if (wr != null && wr.Kind == JsonKind.Object)
                foreach (var kv in wr.Obj)
                {
                    var r = new WeaponRule
                    {
                        Reach = Exp.Int(kv.Value.Get("reach"), 1),
                        Ap = Exp.Int(kv.Value.Get("ap"), 1),
                        DamageAdd = Exp.Num(kv.Value.Get("damage_add")),
                    };
                    d.WeaponRules[kv.Key] = r;
                }
            return d;
        }
    }
}
