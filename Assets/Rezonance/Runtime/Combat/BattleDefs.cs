using System;
using System.Collections.Generic;
using Resonance.Scenario;
using Resonance.Expedition;

namespace Resonance.Combat
{
    // ============================================================
    //  COMBAT v2 data model (spec: ПОЛНАЯ РЕАЛИЗАЦИЯ ТАКТИЧЕСКОЙ
    //  БОЕВОЙ СИСТЕМЫ). Everything the engine can tune lives here:
    //  ranks, ОД costs, skills, states, AI, stress/break, win rules.
    //  No grid, no terrain: 4 ranks per side are the position model.
    // ============================================================

    public sealed class SpawnDef
    {
        public string RefId;              // character id (party) or enemy id (enemies)
        public int Rank = 1;              // 1..scenario.ranks (1 = front line)
        public string Archetype;          // ai archetype override (enemies)
        public string WeaponId;           // weapon override
        public int Count = 1;
        public List<string> Skills = new List<string>();      // explicit skill set (usually empty -> pool/loadout decides)
        public Dictionary<string, int> Stocks = new Dictionary<string, int>(); // personal consumables
        public Dictionary<string, string> Overrides = new Dictionary<string, string>(); // forward-compatible knobs

        public static SpawnDef Parse(JsonValue v)
        {
            var s = new SpawnDef
            {
                RefId = v.GetString("id"),
                Rank = Math.Max(1, Exp.Int(v.Get("rank"), 1)),
                Archetype = v.GetString("archetype"),
                WeaponId = v.GetString("weapon"),
                Count = Exp.Int(v.Get("count"), 1),
            };
            var ab = v.GetArray("skills");
            if (ab != null) foreach (var a in ab) if (a.Str != null) s.Skills.Add(a.Str);
            var st = v.Get("stocks");
            if (st != null && st.Kind == JsonKind.Object)
                foreach (var kv in st.Obj)
                {
                    int n = Exp.Int(kv.Value, 0);
                    if (!string.IsNullOrEmpty(kv.Key) && n > 0) s.Stocks[kv.Key] = n;
                }
            var ov = v.Get("overrides");
            if (ov != null && ov.Kind == JsonKind.Object)
                foreach (var kv in ov.Obj)
                    if (!string.IsNullOrEmpty(kv.Key)) s.Overrides[kv.Key] = kv.Value?.ToString() ?? "";
            return s;
        }
    }

    public sealed class ReinforcementDef
    {
        public int Round;                 // arrives at the START of this round
        public string Side = "enemy";     // enemy | party
        public string RefId;
        public int Rank = 1;
        public string Archetype;
        public string WeaponId;
        public int Count = 1;
        public List<string> Skills = new List<string>();
        public Dictionary<string, int> Stocks = new Dictionary<string, int>();

        public static ReinforcementDef Parse(JsonValue v)
        {
            var r = new ReinforcementDef
            {
                Round = Exp.Int(v.Get("round"), 1),
                Side = v.GetString("side", "enemy"),
                RefId = v.GetString("id"),
                Rank = Math.Max(1, Exp.Int(v.Get("rank"), 1)),
                Archetype = v.GetString("archetype"),
                WeaponId = v.GetString("weapon"),
                Count = Exp.Int(v.Get("count"), 1),
            };
            var ab = v.GetArray("skills");
            if (ab != null) foreach (var a in ab) if (a.Str != null) r.Skills.Add(a.Str);
            var sp = SpawnDef.Parse(v);              // reuse skills/stocks parsing
            foreach (var s in sp.Skills) if (!r.Skills.Contains(s)) r.Skills.Add(s);
            foreach (var kv in sp.Stocks) if (!r.Stocks.ContainsKey(kv.Key)) r.Stocks[kv.Key] = kv.Value;
            return r;
        }
    }

    /// <summary>One extra effect rolled when a skill resolves (status application).
    /// `on`: target | self | all_enemies | all_allies. Chance is post-wits multiplier for Глория.</summary>
    public sealed class SkillEffectDef
    {
        public string Status;
        public double Chance = 1.0;
        public int Rounds = 2;
        public string On = "target";
        public double Power;

        public static SkillEffectDef Parse(JsonValue v) => new SkillEffectDef
        {
            Status = v.GetString("status"),
            Chance = Exp.Num(v.Get("chance"), 1.0),
            Rounds = Exp.Int(v.Get("rounds"), 2),
            On = v.GetString("on", "target"),
            Power = Exp.Num(v.Get("power")),
        };
    }

    /// <summary>A tactical skill (§4.2 full parameter list). The engine never hardcodes
    /// individual skills: Короткий удар and Шрапнельная граната are the same code path.</summary>
    public sealed class SkillDef
    {
        public string Id, NameRu, NameEn, DescRu, DescEn;
        // attack | multi | control | buff | debuff | heal | move | rush | push | defend | improvise | passive
        public string Type = "attack";
        public int Od = 2;
        public List<int> CasterRanks = new List<int>();       // empty = any rank
        public string TargetSide = "enemy";                   // self | ally | ally_all | enemy | enemy_all | any
        public List<int> TargetRanks = new List<int>();       // empty = any rank
        public int MaxTargets = 1;
        public int RadiusRanks;                               // >0: also hits targets within N ranks of each primary

        // damage: dealt = max(min_dmg, round((dmg_flat + dmg_dice*d6 + atk_scale*Atk - def_scale*Def) ))
        public double DmgFlat, DmgDice, DmgAtkScale = 1.0, DmgDefScale = 1.0;
        public double MinDamage = 1;
        public string DamageType = "physical";                // physical | impact | burn
        public double HitBonus;                               // added to hit roll of the attacker
        public double CritBonus;                              // added to d20 crit roll chance denominator
        public double CritMult = 2.0;

        public List<SkillEffectDef> Effects = new List<SkillEffectDef>();
        public double HealFlat;                               // >0 restores hp on ally targets
        public int Cooldown;                                  // measured in the OWNER's activations (§4.3)
        public string RequiresItem;                           // item id that must be present
        public bool Consumes;                                 // consume RequiresItem on commit
        public int ConsumeCount = 1;
        public bool FromStock;                                // true: take from the unit's personal stock, not shared inventory
        public string Requires;                               // "marked_target" | "hp_below:0.5" | "not_broken" | null
        public int MoveSteps;                                 // move/rush: ranks traveled (sign: toward enemy = negative delta? see ApplyMovement)
        public bool MoveToFront;                              // rush: force the unit to its front rank
        public bool MoveSwap;                                 // destination occupied -> swap instead of refuse
        public bool AllOrNone;                                // mandatory movement: refuse whole action if the final spot is impossible
        public double PushChance;                             // push effect on the target (1 rank back)
        public string Visual = "flash";                       // flash | shake | darken | shift | highlight
        public string VisualColor;                            // hex, for the temp VFX
        public string Sfx;
        public string AnimEvent;
        public string SourcePerson;                           // character id that can learn/own this skill (§5 импровизация)
        public bool Learnable = true;
        public bool Passive;                                  // shorthand for type == "passive"
        public Dictionary<string, double> Params = new Dictionary<string, double>(); // named knobs for special passives

        public static SkillDef Parse(JsonValue v)
        {
            var d = new SkillDef
            {
                Id = v.GetString("id"),
                NameRu = v.GetString("name_ru"), NameEn = v.GetString("name_en"),
                DescRu = v.GetString("desc_ru"), DescEn = v.GetString("desc_en"),
                Type = v.GetString("type", "attack"),
                Od = Exp.Int(v.Get("od"), Exp.Int(v.Get("ap"), 2)),
                TargetSide = v.GetString("target", "enemy"),
                MaxTargets = Math.Max(1, Exp.Int(v.Get("max_targets"), 1)),
                RadiusRanks = Exp.Int(v.Get("radius"), 0),
                DmgFlat = Exp.Num(v.Get("dmg_flat")),
                DmgDice = Exp.Num(v.Get("dmg_dice")),
                DmgAtkScale = Exp.Num(v.Get("dmg_atk_scale"), 1.0),
                DmgDefScale = Exp.Num(v.Get("dmg_def_scale"), 1.0),
                MinDamage = Exp.Num(v.Get("min_damage"), 1),
                DamageType = v.GetString("damage_type", "physical"),
                HitBonus = Exp.Num(v.Get("hit_bonus")),
                CritBonus = Exp.Num(v.Get("crit_bonus")),
                CritMult = Exp.Num(v.Get("crit_mult"), 2.0),
                HealFlat = Exp.Num(v.Get("heal")),
                Cooldown = Exp.Int(v.Get("cooldown"), 0),
                RequiresItem = v.GetString("requires_item"),
                Consumes = Exp.Bool(v.Get("consumes"), false),
                ConsumeCount = Math.Max(1, Exp.Int(v.Get("consume_count"), 1)),
                FromStock = Exp.Bool(v.Get("from_stock"), false),
                Requires = v.GetString("requires"),
                MoveSteps = Exp.Int(v.Get("move_steps"), 0),
                MoveToFront = Exp.Bool(v.Get("move_to_front"), false),
                MoveSwap = Exp.Bool(v.Get("move_swap"), false),
                AllOrNone = Exp.Bool(v.Get("all_or_none"), false),
                PushChance = Exp.Num(v.Get("push_chance")),
                Visual = v.GetString("visual", "flash"),
                VisualColor = v.GetString("visual_color"),
                Sfx = v.GetString("sfx"),
                AnimEvent = v.GetString("anim_event"),
                SourcePerson = v.GetString("source_person"),
                Learnable = Exp.Bool(v.Get("learnable"), true),
            };
            d.Passive = d.Type == "passive" || Exp.Bool(v.Get("passive"), false);
            var cr = v.GetArray("caster_ranks");
            if (cr != null) foreach (var r in cr) d.CasterRanks.Add((int)Math.Round(r.Number));
            var tr = v.GetArray("target_ranks");
            if (tr != null) foreach (var r in tr) d.TargetRanks.Add((int)Math.Round(r.Number));
            var ef = v.GetArray("effects");
            if (ef != null) foreach (var e in ef) { var s = SkillEffectDef.Parse(e); if (!string.IsNullOrEmpty(s.Status)) d.Effects.Add(s); }
            var pr = v.Get("params");
            if (pr != null && pr.Kind == JsonKind.Object)
                foreach (var kv in pr.Obj) d.Params[kv.Key] = Exp.Num(kv.Value);
            if (d.CasterRanks.Count == 0) for (int r = 1; r <= 4; r++) d.CasterRanks.Add(r);
            if (d.TargetRanks.Count == 0 && d.TargetSide != "self") for (int r = 1; r <= 4; r++) d.TargetRanks.Add(r);
            return d;
        }
    }

    /// <summary>
    /// AI archetype tuning — pure data (v2: ranks instead of cells).
    /// pref_min/pref_max = preferred engagement rank band (1 = own front).
    /// </summary>
    public sealed class AiArchetypeDef
    {
        public string Id;
        public int PreferredMin = 1, PreferredMax = 1;
        public int DefaultReach = 1;                // extra ranks of target tolerance for the default attack
        public List<string> DefaultSkills = new List<string>();
        public int ThreatWeight = 10;               // attractiveness of the highest-threat target
        public int ObjectiveWeight;                 // advance toward the enemy front (pressure)
        public int AimBias;                         // prefer buffs/aim-like setups when hits are hard
        public int FocusWeight;                     // finish wounded targets
        public int FlankBias;                       // prefer back-rank targets when reachable
        public double FleeHpFrac;                   // below this hp fraction -> run to the back rank and escape
        public double SurrenderHpFrac;              // wounded + trapped -> yield
        public int MoveBias;                        // nudge to keep the preferred band
        public int SupportBias;                     // heal/buff allies preference
        public int MeleeBonus;                      // extra score for front-rank targets
        // stress/break defaults for units of this archetype (overridable per spawn/character)
        public double StressThreshold = 10;
        public double StressOnDamage = 0.35;        // per point of hp lost
        public double StressOnCritTaken = 2;
        public double StressOnAllyDown = 3;
        public double StressDecayPerActivation = 1;
        public string BreakBehavior = "flee";       // flee | fight_on | stupor | surrender
        public double RecoveryBase = 0.25;
        public double RecoveryStep = 0.2;

        public static AiArchetypeDef Parse(JsonValue v)
        {
            var d = new AiArchetypeDef
            {
                Id = v.GetString("id"),
                PreferredMin = Exp.Int(v.Get("pref_min"), 1),
                PreferredMax = Exp.Int(v.Get("pref_max"), 1),
                DefaultReach = Exp.Int(v.Get("default_reach"), 1),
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
                StressThreshold = Exp.Num(v.Get("stress_threshold"), 10),
                StressOnDamage = Exp.Num(v.Get("stress_on_damage"), 0.35),
                StressOnCritTaken = Exp.Num(v.Get("stress_on_crit"), 2),
                StressOnAllyDown = Exp.Num(v.Get("stress_on_ally_down"), 3),
                StressDecayPerActivation = Exp.Num(v.Get("stress_decay"), 1),
                BreakBehavior = v.GetString("break_behavior", "flee"),
                RecoveryBase = Exp.Num(v.Get("recovery_base"), 0.25),
                RecoveryStep = Exp.Num(v.Get("recovery_step"), 0.2),
            };
            var ds = v.GetArray("default_skills");
            if (ds != null) foreach (var s in ds) if (s.Str != null) d.DefaultSkills.Add(s.Str);
            return d;
        }

        public static AiArchetypeDef Fallback() => new AiArchetypeDef();
    }

    /// <summary>Scenario-level stress/break defaults; characters/archetypes override.</summary>
    public sealed class StressRulesDef
    {
        public double Threshold = 8;
        public double OnDamagePerPoint = 0.5;
        public double OnCritTaken = 2;
        public double OnAllyDown = 3;
        public double OnMiss = 0.5;
        public double OnBleedTick = 1;
        public double DecayPerActivation = 1;
        public double RecoveryBase = 0.2;
        public double RecoveryStep = 0.2;
        public double RecoveryResolveBonusPerWill = 0.03;
        public double BreakCheckBase = 0.25;        // chance at threshold
        public double BreakCheckPerOverage = 0.1;   // per stress point above threshold

        public static StressRulesDef Parse(JsonValue v)
        {
            if (v == null) return new StressRulesDef();
            return new StressRulesDef
            {
                Threshold = Exp.Num(v.Get("threshold"), 8),
                OnDamagePerPoint = Exp.Num(v.Get("stress_on_damage"), 0.5),
                OnCritTaken = Exp.Num(v.Get("stress_on_crit"), 2),
                OnAllyDown = Exp.Num(v.Get("stress_on_ally_down"), 3),
                OnMiss = Exp.Num(v.Get("stress_on_miss"), 0.5),
                OnBleedTick = Exp.Num(v.Get("stress_on_bleed"), 1),
                DecayPerActivation = Exp.Num(v.Get("stress_decay"), 1),
                RecoveryBase = Exp.Num(v.Get("recovery_base"), 0.2),
                RecoveryStep = Exp.Num(v.Get("recovery_step"), 0.2),
                RecoveryResolveBonusPerWill = Exp.Num(v.Get("recovery_will_bonus"), 0.03),
                BreakCheckBase = Exp.Num(v.Get("break_base"), 0.25),
                BreakCheckPerOverage = Exp.Num(v.Get("break_per_overage"), 0.1),
            };
        }
    }

    /// <summary>One tactical battle scenario (v2): ranks, spawns, ОД, win rules, stress, rewards.</summary>
    public sealed class BattleScenarioDef
    {
        public string Id, NameRu, NameEn, BriefRu, BriefEn;
        public int Ranks = 4;
        public int ApPerActivation = 5;             // ОД granted at activation start (§3.1)
        public int MoveOd = 1;                      // ОД per rank step (§3.2)
        public int ItemOd = 1;                      // ОД for a plain inventory use
        public int RoundLimit = 10;
        public string WinCondition = "rout";        // rout | survive  (extension point, §15)
        public int WinRounds;                       // survive: objective met once Round > this
        public bool AllowRetreat = true;
        public int RetreatDifficulty = 3;
        public string Tiebreak;                     // attrition: round limit decided by remaining HP fraction
        public int MaxParty = 4;
        public List<SpawnDef> Party = new List<SpawnDef>();
        public List<SpawnDef> Enemies = new List<SpawnDef>();
        public List<ReinforcementDef> Reinforcements = new List<ReinforcementDef>();
        public List<string> PartySkills = new List<string>();       // extra skills granted to every party member
        public StressRulesDef Stress = new StressRulesDef();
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
                Ranks = Math.Max(1, Math.Min(4, Exp.Int(v.Get("ranks"), 4))),
                ApPerActivation = Exp.Int(v.Get("ap"), 5),
                MoveOd = Exp.Int(v.Get("move_od") ?? v.Get("move_ap"), 1),
                ItemOd = Exp.Int(v.Get("item_od"), 1),
                RoundLimit = Exp.Int(v.Get("round_limit"), 10),
                WinCondition = v.GetString("win", "rout"),
                WinRounds = Exp.Int(v.Get("win_rounds"), 0),
                AllowRetreat = Exp.Bool(v.Get("allow_retreat"), true),
                RetreatDifficulty = Exp.Int(v.Get("retreat_difficulty"), 3),
                Tiebreak = v.GetString("tiebreak"),
                MaxParty = Math.Max(1, Math.Min(4, Exp.Int(v.Get("max_party"), 4))),
                Stress = StressRulesDef.Parse(v.Get("stress")),
                OnVictory = Effect.ParseList(v.Get("on_victory")),
                OnDefeat = Effect.ParseList(v.Get("on_defeat")),
                OnRetreat = Effect.ParseList(v.Get("on_retreat")),
                OnStalemate = Effect.ParseList(v.Get("on_stalemate")),
            };
            var pc = v.GetArray("party");
            if (pc != null) foreach (var s in pc) d.Party.Add(SpawnDef.Parse(s));
            var ec = v.GetArray("enemies");
            if (ec != null) foreach (var s in ec) d.Enemies.Add(SpawnDef.Parse(s));
            var rc = v.GetArray("reinforcements");
            if (rc != null) foreach (var s in rc) d.Reinforcements.Add(ReinforcementDef.Parse(s));
            var pa = v.GetArray("party_skills");
            if (pa == null) pa = v.GetArray("party_abilities");      // accept the v1 key name
            if (pa != null) foreach (var a in pa) if (a.Str != null) d.PartySkills.Add(a.Str);
            return d;
        }
    }
}
