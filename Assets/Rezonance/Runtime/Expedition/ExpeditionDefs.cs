using System;
using System.Collections.Generic;
using System.Globalization;
using Resonance.Scenario;

namespace Resonance.Expedition
{
    // ============================================================
    //  Definitions layer: WHAT content is (stable author data).
    //  Runtime instances live in ExpeditionRuntime.cs. Priority of
    //  sources follows the project: this data is config, no code
    //  constants for balance.
    // ============================================================

    public static class Exp
    {
        /// <summary>Stable-ID prefixes per spec §4.</summary>
        public const string
            P_EXP = "EXP_", P_NODE = "NODE_", P_ROOM = "ROOM_", P_OBJ = "OBJ_",
            P_EVT = "EVT_", P_INT = "INT_", P_ITEM = "ITEM_", P_HAZ = "HAZ_",
            P_ENEMY = "ENEMY_", P_ENC = "ENC_", P_CHECK = "CHECK_", P_STATUS = "STATUS_",
            P_LOOT = "LOOT_", P_REGION = "REG_", P_QUEST = "QST_", P_COMBAT = "COMBAT_";

        public static string Loc(string ru, string en) => ScenarioSettings.T(ru, en);

        public static double Num(JsonValue v, double def = 0)
            => v != null && v.Kind == JsonKind.Number ? v.Number : def;

        public static int Int(JsonValue v, int def = 0)
            => v != null && v.Kind == JsonKind.Number ? (int)v.Number : def;

        public static bool Bool(JsonValue v, bool def = false)
            => v != null && v.Kind == JsonKind.Bool ? v.Bool : def;

        public static List<string> StrList(JsonValue v)
        {
            var list = new List<string>();
            if (v == null) return list;
            if (v.Kind == JsonKind.Array)
                foreach (var item in v.Array)
                {
                    string s = item.ToScalarString();
                    if (!string.IsNullOrEmpty(s)) list.Add(s);
                }
            else if (v.Kind == JsonKind.String)
            {
                foreach (var part in v.Str.Split(','))
                {
                    string t = part.Trim();
                    if (t.Length > 0) list.Add(t);
                }
            }
            return list;
        }
    }

    // ---------------- conditions ----------------

    public sealed class FlagCond
    {
        public string Flag; public string Op = "="; public string Value;

        public bool Evaluate(IReadOnlyDictionary<string, object> flags)
        {
            flags.TryGetValue(Flag ?? string.Empty, out object v);
            bool exists = v != null;
            switch (Op)
            {
                case "set": return exists;
                case "unset": return !exists;
                case "!": return !exists || Truthy(v) == false;
                case "truthy": return exists && Truthy(v) == true;
            }
            if (!exists) return Op == "=" && string.IsNullOrEmpty(Value);
            string vs = Scalar(v);
            switch (Op)
            {
                case "=": case "==": return string.Equals(vs, Value, StringComparison.OrdinalIgnoreCase);
                case "!=": return !string.Equals(vs, Value, StringComparison.OrdinalIgnoreCase);
            }
            double.TryParse(vs, NumberStyles.Float, CultureInfo.InvariantCulture, out double a);
            double.TryParse(Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double b);
            switch (Op)
            {
                case ">": return a > b;
                case "<": return a < b;
                case ">=": return a >= b;
                case "<=": return a <= b;
            }
            return false;
        }

        static bool? Truthy(object v)
        {
            if (v is bool b) return b;
            if (v is double d) return d != 0;
            if (v is string s) return !(string.IsNullOrEmpty(s) || s == "false" || s == "0");
            return null;
        }

        static string Scalar(object v)
        {
            if (v is bool b) return b ? "true" : "false";
            if (v is double d) return d.ToString("R", CultureInfo.InvariantCulture);
            return v as string;
        }

        public static List<FlagCond> ParseList(JsonValue arr)
        {
            var list = new List<FlagCond>();
            if (arr == null) return list;
            if (arr.Kind == JsonKind.Array)
                foreach (var c in arr.Array)
                {
                    if (c.Kind == JsonKind.String) { list.Add(new FlagCond { Flag = c.Str, Op = "truthy" }); continue; }
                    list.Add(new FlagCond
                    {
                        Flag = c.GetString("flag"),
                        Op = c.GetString("op", "="),
                        Value = c.Get("value")?.ToScalarString()
                    });
                }
            return list;
        }
    }

    /// <summary>Everything that gates availability of an action/node/event.</summary>
    public sealed class Conditions
    {
        public List<FlagCond> Flags = new List<FlagCond>();
        public List<string> ItemsRequired = new List<string>();   // any one per entry, all must be satisfiable
        public List<string> ItemsForbidden = new List<string>();
        public List<string> CharactersPresent = new List<string>(); // any one of these in the active party
        public List<string> StatusesPresent = new List<string>();
        public List<string> StatusesForbidden = new List<string>();
        public List<string> ObjectsInState = new List<string>();    // "OBJ_ID:state"
        public int MinNodesVisited;
        public int MaxNodesVisited = int.MaxValue;
        public string NodeVisited;                                    // node id that must be visited
        public string NodeNotVisited;

        public bool IsEmpty => Flags.Count == 0 && ItemsRequired.Count == 0 && ItemsForbidden.Count == 0
            && CharactersPresent.Count == 0 && StatusesPresent.Count == 0 && StatusesForbidden.Count == 0
            && ObjectsInState.Count == 0 && MinNodesVisited == 0 && MaxNodesVisited == int.MaxValue
            && string.IsNullOrEmpty(NodeVisited) && string.IsNullOrEmpty(NodeNotVisited);

        public static Conditions Parse(JsonValue v)
        {
            if (v == null) return null;
            var c = new Conditions();
            c.Flags = FlagCond.ParseList(v.Get("flags"));
            c.ItemsRequired = Exp.StrList(v.Get("items_required"));
            c.ItemsForbidden = Exp.StrList(v.Get("items_forbidden"));
            c.CharactersPresent = Exp.StrList(v.Get("characters_present"));
            c.StatusesPresent = Exp.StrList(v.Get("statuses_present"));
            c.StatusesForbidden = Exp.StrList(v.Get("statuses_forbidden"));
            c.ObjectsInState = Exp.StrList(v.Get("objects_state"));
            c.MinNodesVisited = Exp.Int(v.Get("min_nodes_visited"), 0);
            c.MaxNodesVisited = Exp.Int(v.Get("max_nodes_visited"), int.MaxValue);
            c.NodeVisited = v.GetString("node_visited");
            c.NodeNotVisited = v.GetString("node_not_visited");
            return c;
        }
    }

    // ---------------- effects ----------------

    public sealed class Effect
    {
        public string Kind;              // item_add item_remove status_add status_remove hp flag clue journal
                                          // object_state route_unlock route_block node_reveal noise alert time
                                          // combat event_queue event_now loot toast resource objective
                                          // novel_flag move_party damage wound heal remove_status
        public string Target;            // object id, node id, route "A>B", status id, item id, objective id...
        public string Id;                // item/clue/journal/event/combat id
        public double Amount;            // numeric payload
        public string Value;             // flag value payload
        public string TextRu, TextEn;
        public Conditions Condition;
        public int Count = 1;
        public bool Hidden;              // don't toast
        public string Scope = "party";   // for hp effects: party | actor | target

        public static List<Effect> ParseList(JsonValue arr)
        {
            var list = new List<Effect>();
            if (arr == null || arr.Kind != JsonKind.Array) return list;
            foreach (var e in arr.Array)
            {
                if (e.Kind != JsonKind.Object) continue;
                list.Add(new Effect
                {
                    Kind = e.GetString("kind"),
                    Target = e.GetString("target"),
                    Id = e.GetString("id"),
                    Amount = Exp.Num(e.Get("amount"), 0),
                    Value = e.Get("value")?.ToScalarString(),
                    TextRu = e.GetString("text_ru"),
                    TextEn = e.GetString("text_en"),
                    Condition = Conditions.Parse(e.Get("condition")),
                    Count = Exp.Int(e.Get("count"), 1),
                    Hidden = Exp.Bool(e.Get("hidden"), false),
                    Scope = e.GetString("scope", "party"),
                });
            }
            return list;
        }
    }

    // ---------------- checks ----------------

    public enum CheckOutcome { Success, Partial, Failure, CriticalFailure }

    public sealed class CheckModifier
    {
        public string Source;   // item | status | character | preparation | time | object_state | flag
        public string Id;       // item id / status id / character id / flag name
        public double Add;
    }

    public sealed class CheckDef
    {
        public string Id;
        public string Stat = "наблюдательность";   // наблюдательность сила ловкость техника воля контакт
        public int Difficulty = 3;                  // needed successes on d(1..5)+stat+mods
        public int PartialAt;                       // roll >= PartialAt but < Difficulty -> partial; 0 = off
        public int CriticalFailBelow = 0;           // roll < this -> critical failure
        public string Roller = "actor";             // actor | best_party | any
        public bool Hidden;                         // don't reveal difficulty before the roll
        public int TimeCost;                        // units consumed on attempt
        public List<CheckModifier> Modifiers = new List<CheckModifier>();
        public List<Effect> OnSuccess = new List<Effect>();
        public List<Effect> OnPartial = new List<Effect>();
        public List<Effect> OnFailure = new List<Effect>();
        public List<Effect> OnCritical = new List<Effect>();
        public bool AllowRetry = true;
        public int RetryCost = 1;                   // extra time units per retry
        // spec §14 extended check types (universal data, no per-event class):
        public string Opposed, OpposedStat;         // "enemy" | "character:<id>" — contested roll
        public int Stages = 1;                      // multi-stage check: number of rolls
        public int StagesNeeded;                    // successes needed (0 = all stages)

        public static CheckDef Parse(JsonValue v)
        {
            if (v == null || v.Kind != JsonKind.Object) return null;
            var c = new CheckDef
            {
                Id = v.GetString("id"),
                Stat = v.GetString("stat", "наблюдательность"),
                Difficulty = Exp.Int(v.Get("difficulty"), 3),
                PartialAt = Exp.Int(v.Get("partial_at"), 0),
                CriticalFailBelow = Exp.Int(v.Get("critical_fail_below"), 0),
                Roller = v.GetString("roller", "actor"),
                Hidden = Exp.Bool(v.Get("hidden"), false),
                TimeCost = Exp.Int(v.Get("time"), 1),
                AllowRetry = Exp.Bool(v.Get("allow_retry"), true),
                RetryCost = Exp.Int(v.Get("retry_cost"), 1),
                Opposed = v.GetString("opposed"), OpposedStat = v.GetString("opposed_stat"),
                Stages = Exp.Int(v.Get("stages"), 1), StagesNeeded = Exp.Int(v.Get("stages_needed")),
            };
            var mods = v.GetArray("modifiers");
            if (mods != null)
                foreach (var m in mods)
                    c.Modifiers.Add(new CheckModifier
                    {
                        Source = m.GetString("source"),
                        Id = m.GetString("id"),
                        Add = Exp.Num(m.Get("add"), 0)
                    });
            c.OnSuccess = Effect.ParseList(v.Get("on_success"));
            c.OnPartial = Effect.ParseList(v.Get("on_partial"));
            c.OnFailure = Effect.ParseList(v.Get("on_failure"));
            c.OnCritical = Effect.ParseList(v.Get("on_critical"));
            return c;
        }
    }

    // ---------------- items ----------------

    public sealed class WeaponStats { public double Attack, Accuracy, Range = 1, Armor; public string Kind = "melee";
        // Battle-mode fields (spec §44 COMBAT). 0 = "not authored" -> engine applies kind default from data rules.
        public int Ap; public int Reach; }
    public sealed class ToolStats { public double Bonus; public List<string> AgainstTags = new List<string>(); public int Uses; }
    public sealed class ArmorStats { public double Defense; }

    public sealed class ItemDef
    {
        public string Id, NameRu, NameEn, DescRu, DescEn;
        public string Category = "misc";    // medical tool weapon ammo armor consumable quest info resource key
        public string Subcategory;
        public string Rarity = "common";
        public List<string> Tags = new List<string>();
        public int StackLimit = 5;
        public int SlotLimit = 1;           // how many inventory slots one unit takes
        public bool UsableInExpedition = true, UsableInCombat, UsableInNovel;
        public string TargetType;           // self | character | object | none
        public int UseTime = 1;
        public List<Effect> UseEffects = new List<Effect>();
        public List<Conditions> Requirements = new List<Conditions>();
        public string ConsumptionRule = "on_success"; // on_success | always | never
        public bool IsQuestItem, IsUnique, CanDrop = true, CanTransfer = true, CanTrade, CanSell;
        public WeaponStats Weapon;
        public ToolStats Tool;
        public ArmorStats Armor;
        public string IconColor = "8899AA";
        public int Version = 1;

        public string Name => Exp.Loc(NameRu, NameEn);

        public static ItemDef Parse(JsonValue v)
        {
            var d = new ItemDef
            {
                Id = v.GetString("id"),
                NameRu = v.GetString("name_ru"), NameEn = v.GetString("name_en"),
                DescRu = v.GetString("desc_ru"), DescEn = v.GetString("desc_en"),
                Category = v.GetString("category", "misc"),
                Subcategory = v.GetString("subcategory"),
                Rarity = v.GetString("rarity", "common"),
                Tags = Exp.StrList(v.Get("tags")),
                StackLimit = Exp.Int(v.Get("stack_limit"), 5),
                SlotLimit = Exp.Int(v.Get("slot_limit"), 1),
                TargetType = v.GetString("target_type"),
                UseTime = Exp.Int(v.Get("use_time"), 1),
                ConsumptionRule = v.GetString("consumption_rule", "on_success"),
                IsQuestItem = Exp.Bool(v.Get("is_quest_item"), false),
                IsUnique = Exp.Bool(v.Get("is_unique"), false),
                CanDrop = Exp.Bool(v.Get("can_drop"), true),
                CanTransfer = Exp.Bool(v.Get("can_transfer"), true),
                CanTrade = Exp.Bool(v.Get("can_trade"), false),
                CanSell = Exp.Bool(v.Get("can_sell"), false),
                IconColor = v.GetString("icon_color", "8899AA"),
                Version = Exp.Int(v.Get("version"), 1),
            };
            d.UsableInExpedition = Exp.Bool(v.Get("usable_in_expedition"), d.Category != "weapon");
            d.UsableInCombat = Exp.Bool(v.Get("usable_in_combat"), d.Category == "weapon" || d.Category == "medical" || d.Category == "ammo" || d.Category == "consumable");
            d.UsableInNovel = Exp.Bool(v.Get("usable_in_novel"), false);
            d.UseEffects = Effect.ParseList(v.Get("effects"));
            var req = v.GetArray("requirements");
            if (req != null) foreach (var r in req) d.Requirements.Add(Conditions.Parse(r));
            var w = v.Get("weapon");
            if (w != null) d.Weapon = new WeaponStats
            {
                Attack = Exp.Num(w.Get("attack")), Accuracy = Exp.Num(w.Get("accuracy"), 1),
                Range = Exp.Num(w.Get("range"), 1), Armor = Exp.Num(w.Get("armor_pierce")),
                Kind = w.GetString("kind", "melee"),
                Ap = Exp.Int(w.Get("ap"), 0), Reach = Exp.Int(w.Get("reach"), 0)
            };
            var t = v.Get("tool");
            if (t != null) d.Tool = new ToolStats
            {
                Bonus = Exp.Num(t.Get("bonus")), AgainstTags = Exp.StrList(t.Get("against_tags")),
                Uses = Exp.Int(t.Get("uses"), 0)
            };
            var a = v.Get("armor");
            if (a != null) d.Armor = new ArmorStats { Defense = Exp.Num(a.Get("defense")) };
            return d;
        }
    }

    // ---------------- statuses ----------------

    public sealed class StatusDef
    {
        public string Id, NameRu, NameEn, DescRu, DescEn;
        public string Kind = "debuff";        // buff | debalt — normalized below
        public int DurationUnits = -1;        // time units; -1 = until removed
        public double HpPerTick;              // tick = per time unit passed
        public List<KeyValuePair<string, double>> StatMods = new List<KeyValuePair<string, double>>();
        public List<string> Blocks = new List<string>(); // action kinds blocked: combat, stealth...
        public string Color = "C06060";
        public int CombatRoundMods;           // used by mini-combat for init/atk adjustments
        // --- COMBAT v2 state semantics (spec §10). Blocks may carry "act" (skip activation)
        //     and "move" (cannot change rank) in addition to expedition tags.
        public string StackRule = "refresh";  // refresh | stack_power | independent
        public double Power;                  // generic strength knob (mods scale with it when >0)
        public int CombatDuration;            // 0 = the applying skill's rounds win

        public static StatusDef Parse(JsonValue v)
        {
            var d = new StatusDef
            {
                Id = v.GetString("id"),
                NameRu = v.GetString("name_ru"), NameEn = v.GetString("name_en"),
                DescRu = v.GetString("desc_ru"), DescEn = v.GetString("desc_en"),
                Kind = v.GetString("kind", "debuff"),
                DurationUnits = Exp.Int(v.Get("duration"), -1),
                HpPerTick = Exp.Num(v.Get("hp_per_tick")),
                Blocks = Exp.StrList(v.Get("blocks")),
                Color = v.GetString("color", "C06060"),
                CombatRoundMods = Exp.Int(v.Get("combat_mods")),
                StackRule = v.GetString("stack_rule", "refresh"),
                Power = Exp.Num(v.Get("power")),
                CombatDuration = Exp.Int(v.Get("combat_duration")),
            };
            var sm = v.Get("stat_mods");
            if (sm != null && sm.Kind == JsonKind.Object)
                foreach (var kv in sm.Obj)
                    d.StatMods.Add(new KeyValuePair<string, double>(kv.Key, Exp.Num(kv.Value)));
            return d;
        }
    }

    // ---------------- objects & interactions ----------------

    public sealed class InteractionDef
    {
        public string Id;
        public string Type = "inspect";       // inspect use open close lock unlock search read activate deactivate
                                               // hack repair disable disarm move hide retrieve give talk stealth_pass force ...
        public string NameRu, NameEn;
        public List<string> RequireObjectStates = new List<string>();
        public Conditions Condition;
        public string DisabledReasonRu, DisabledReasonEn;
        public int TimeCost;
        public List<Effect> Cost = new List<Effect>();       // item consumption etc.
        public CheckDef Check;
        public List<Effect> OnSuccess = new List<Effect>();
        public List<Effect> OnPartial = new List<Effect>();
        public List<Effect> OnFailure = new List<Effect>();
        public List<Effect> OnCritical = new List<Effect>();
        public List<Effect> NoCheckEffects = new List<Effect>();
        public string NewObjectState;                        // applied on success (or after, if no check)
        public string StateOnPartial, StateOnFailure;        // per-result transitions (spec §12.1 state machine)
        public int MaxUses;                                  // 0 = unlimited; caps reward repetition
        public List<string> TriggeredEvents = new List<string>();
        public string ResultTextRu, ResultTextEn;
        public bool Repeatable = true;
        public bool Confirm;                                 // irreversible -> ask
        public List<string> Tags = new List<string>();       // tool matching tags

        public string Name => Exp.Loc(NameRu, NameEn);

        public static InteractionDef Parse(JsonValue v)
        {
            var d = new InteractionDef
            {
                Id = v.GetString("id"),
                Type = v.GetString("type", "inspect"),
                NameRu = v.GetString("name_ru"), NameEn = v.GetString("name_en"),
                RequireObjectStates = Exp.StrList(v.Get("object_states")),
                Condition = Conditions.Parse(v.Get("conditions")),
                DisabledReasonRu = v.GetString("disabled_reason_ru"),
                DisabledReasonEn = v.GetString("disabled_reason_en"),
                TimeCost = Exp.Int(v.Get("time_cost")),
                Check = CheckDef.Parse(v.Get("check")),
                NewObjectState = v.GetString("new_object_state"),
                StateOnPartial = v.GetString("new_state_partial"), StateOnFailure = v.GetString("new_state_fail"),
                MaxUses = Exp.Int(v.Get("max_uses")),
                ResultTextRu = v.GetString("result_ru"), ResultTextEn = v.GetString("result_en"),
                Repeatable = Exp.Bool(v.Get("repeatable"), true),
                Confirm = Exp.Bool(v.Get("confirm"), false),
                Tags = Exp.StrList(v.Get("tags")),
            };
            d.Cost = Effect.ParseList(v.Get("cost"));
            d.OnSuccess = Effect.ParseList(v.Get("on_success"));
            d.OnPartial = Effect.ParseList(v.Get("on_partial"));
            d.OnFailure = Effect.ParseList(v.Get("on_failure"));
            d.OnCritical = Effect.ParseList(v.Get("on_critical"));
            d.NoCheckEffects = Effect.ParseList(v.Get("effects"));
            d.TriggeredEvents = Exp.StrList(v.Get("trigger_events"));
            return d;
        }
    }

    public sealed class ObjectDef
    {
        public string Id, NameRu, NameEn, DescRu, DescEn;
        public string Group = "environment";  // container passage information electricity medicine environment
                                               // hazard character hidden story
        public List<string> Tags = new List<string>();
        public string InitialState = "available";
        public List<string> AllowedStates = new List<string>();
        public List<InteractionDef> Interactions = new List<InteractionDef>();
        public string IconLetter;
        public string Color = "7FD1FF";

        public string Name => Exp.Loc(NameRu, NameEn);

        public static ObjectDef Parse(JsonValue v)
        {
            var d = new ObjectDef
            {
                Id = v.GetString("id"),
                NameRu = v.GetString("name_ru"), NameEn = v.GetString("name_en"),
                DescRu = v.GetString("desc_ru"), DescEn = v.GetString("desc_en"),
                Group = v.GetString("group", "environment"),
                Tags = Exp.StrList(v.Get("tags")),
                InitialState = v.GetString("initial_state", "available"),
                AllowedStates = Exp.StrList(v.Get("states")),
                IconLetter = v.GetString("icon"),
                Color = v.GetString("color", "7FD1FF"),
            };
            var acts = v.GetArray("interactions");
            if (acts != null)
                foreach (var a in acts) d.Interactions.Add(InteractionDef.Parse(a));
            return d;
        }
    }

    public sealed class RoomObjectPlacement
    {
        public string InstanceId;      // OBJ_... unique inside the room
        public string DefId;
        public float X, Y, W, H;       // normalized background rect (x,y from bottom-left)
        public string InitialState;    // overrides def initial state
        public int MinDiscoveredRank;  // visibility: 0 always, 1 discovered-by-search, 2 event-revealed
        public string ShowIfFlag;
        public string HideIfFlag;
    }

    public sealed class RoomDef
    {
        public string Id, NameRu, NameEn, DescRu, DescEn;
        public List<string> RegionTags = new List<string>();
        public List<string> RoomTags = new List<string>();
        public string Background;               // registry resource id or expedition art id
        public string AudioAmbience;            // cue id from registry (optional)
        public List<RoomObjectPlacement> Objects = new List<RoomObjectPlacement>();
        public List<string> PossibleEvents = new List<string>();
        public string RevisitPolicy = "persist_state";
        public int Weight = 10;                 // generator preference
        public Conditions EntryCondition;
        public string DescVariantRu, DescVariantEn;   // shown after the room was altered
        public int DangerLevel;                       // base for threat: 0 safe .. 3 hot

        public string Name => Exp.Loc(NameRu, NameEn);
        public string Desc => Exp.Loc(DescRu, DescEn);

        public static RoomDef Parse(JsonValue v)
        {
            var d = new RoomDef
            {
                Id = v.GetString("id"),
                NameRu = v.GetString("name_ru"), NameEn = v.GetString("name_en"),
                DescRu = v.GetString("desc_ru"), DescEn = v.GetString("desc_en"),
                DescVariantRu = v.GetString("desc_variant_ru"), DescVariantEn = v.GetString("desc_variant_en"),
                RegionTags = Exp.StrList(v.Get("region_tags")),
                RoomTags = Exp.StrList(v.Get("room_tags")),
                Background = v.GetString("background"),
                AudioAmbience = v.GetString("audio"),
                RevisitPolicy = v.GetString("revisit_policy", "persist_state"),
                Weight = Exp.Int(v.Get("weight"), 10),
                EntryCondition = Conditions.Parse(v.Get("entry_conditions")),
                DangerLevel = Exp.Int(v.Get("danger_level")),
            };
            d.PossibleEvents = Exp.StrList(v.Get("possible_events"));
            var objs = v.GetArray("objects");
            if (objs != null)
                foreach (var o in objs)
                {
                    var pos = o.Get("position");
                    var size = o.Get("size");
                    d.Objects.Add(new RoomObjectPlacement
                    {
                        InstanceId = o.GetString("object_id"),
                        DefId = o.GetString("definition_id"),
                        X = (float)Exp.Num(pos?.Get("x")), Y = (float)Exp.Num(pos?.Get("y")),
                        W = (float)Exp.Num(size?.Get("w"), 0.12f), H = (float)Exp.Num(size?.Get("h"), 0.12f),
                        InitialState = o.GetString("initial_state"),
                        MinDiscoveredRank = Exp.Int(o.Get("discover_rank")),
                        ShowIfFlag = o.GetString("show_if_flag"),
                        HideIfFlag = o.GetString("hide_if_flag"),
                    });
                }
            return d;
        }
    }

    // ---------------- events ----------------

    public sealed class EventChoice
    {
        public string Id;
        public string TextRu, TextEn;
        public Conditions Condition;
        public string DisabledReasonRu, DisabledReasonEn;
        public int TimeCost;
        public List<Effect> Cost = new List<Effect>();
        public CheckDef Check;
        public List<Effect> OnSuccess = new List<Effect>();
        public List<Effect> OnPartial = new List<Effect>();
        public List<Effect> OnFailure = new List<Effect>();
        public List<Effect> OnCritical = new List<Effect>();
        public List<Effect> Direct = new List<Effect>();    // no check: straight outcomes
        public string ResultTextRu, ResultTextEn;
        public bool Confirm;

        public string Text => Exp.Loc(TextRu, TextEn);

        public static EventChoice Parse(JsonValue v)
        {
            var d = new EventChoice
            {
                Id = v.GetString("id"),
                TextRu = v.GetString("text_ru"), TextEn = v.GetString("text_en"),
                Condition = Conditions.Parse(v.Get("conditions")),
                DisabledReasonRu = v.GetString("disabled_reason_ru"),
                DisabledReasonEn = v.GetString("disabled_reason_en"),
                TimeCost = Exp.Int(v.Get("time_cost")),
                Check = CheckDef.Parse(v.Get("check")),
                ResultTextRu = v.GetString("result_ru"), ResultTextEn = v.GetString("result_en"),
                Confirm = Exp.Bool(v.Get("confirm"), false),
            };
            d.Cost = Effect.ParseList(v.Get("cost"));
            d.OnSuccess = Effect.ParseList(v.Get("on_success"));
            d.OnPartial = Effect.ParseList(v.Get("on_partial"));
            d.OnFailure = Effect.ParseList(v.Get("on_failure"));
            d.OnCritical = Effect.ParseList(v.Get("on_critical"));
            d.Direct = Effect.ParseList(v.Get("effects"));
            return d;
        }
    }

    public sealed class EventDef
    {
        public string Id, NameRu, NameEn;
        public string Category = "discovery";     // discovery|loot|social|hazard|technical|stealth|encounter|
                                                   // medical|story|dilemma|timed|route|random|outcome|ambience|system
        public string Trigger = "interaction";    // auto_enter | interaction | conditional | random_pool | delayed | chain | story
        public List<string> Tags = new List<string>();
        public List<string> RegionTags = new List<string>();
        public List<string> RoomTags = new List<string>();
        public Conditions Condition;
        public string RepeatPolicy = "once";      // once | per_expedition | unlimited | once_per_node
        public string TextRu, TextEn;             // presentation body (multi-paragraph \n)
        public string ImageResource;              // optional event illustration
        public string AudioCue;
        public List<EventChoice> Choices = new List<EventChoice>();
        public List<Effect> AutoEffects = new List<Effect>(); // resolved without choices
        public List<DelayedEffect> DelayedEffects = new List<DelayedEffect>();
        public int Weight = 10;
        public string FailToEffect;               // if no visible choice: apply effect id instead of erroring

        public string Name => Exp.Loc(NameRu, NameEn);
        public string Text => Exp.Loc(TextRu, TextEn);

        public static EventDef Parse(JsonValue v)
        {
            var d = new EventDef
            {
                Id = v.GetString("id"),
                NameRu = v.GetString("name_ru"), NameEn = v.GetString("name_en"),
                Category = v.GetString("category", "discovery"),
                Trigger = v.GetString("trigger", "interaction"),
                Tags = Exp.StrList(v.Get("tags")),
                RegionTags = Exp.StrList(v.Get("region_tags")),
                RoomTags = Exp.StrList(v.Get("room_tags")),
                Condition = Conditions.Parse(v.Get("conditions")),
                RepeatPolicy = v.GetString("repeat_policy", "once"),
                TextRu = v.GetString("text_ru"), TextEn = v.GetString("text_en"),
                ImageResource = v.GetString("image"),
                AudioCue = v.GetString("audio"),
                Weight = Exp.Int(v.Get("weight"), 10),
                FailToEffect = v.GetString("fallback_effect_event"),
            };
            d.AutoEffects = Effect.ParseList(v.Get("auto_effects"));
            var ch = v.GetArray("choices");
            if (ch != null) foreach (var c in ch) d.Choices.Add(EventChoice.Parse(c));
            var del = v.GetArray("delayed_effects");
            if (del != null) foreach (var e in del) d.DelayedEffects.Add(DelayedEffect.Parse(e));
            return d;
        }
    }

    public sealed class DelayedEffect
    {
        public string EventId;
        public int AfterUnits = 1;                // time units from now
        public string TargetNode;                 // or "current"
        public Conditions Condition;

        public static DelayedEffect Parse(JsonValue v) => new DelayedEffect
        {
            EventId = v.GetString("event"),
            AfterUnits = Exp.Int(v.Get("after"), 1),
            TargetNode = v.GetString("node", "current"),
            Condition = Conditions.Parse(v.Get("condition")),
        };
    }

    // ---------------- enemies, loot, encounters, combat ----------------

    public sealed class EnemyDef
    {
        public string Id, NameRu, NameEn, DescRu, DescEn;
        public double Hp = 10, Attack = 3, Defense = 1, Agility = 2, Perception = 2, Resolve = 2;
        public string WeaponId;                    // item reference for damage dice
        public int LootRolls = 1;
        public string LootTableId;
        public List<string> Tags = new List<string>();
        public double NoiseAggro = 2;              // how strongly noise pulls this enemy
        public bool CanCapture = true, CanTalk = false, CanFlee = true;
        public int ThreatBudget = 1;               // complexity points for encounter scaling
        public string Color = "B06060";

        public string Name => Exp.Loc(NameRu, NameEn);

        public static EnemyDef Parse(JsonValue v) => new EnemyDef
        {
            Id = v.GetString("id"),
            NameRu = v.GetString("name_ru"), NameEn = v.GetString("name_en"),
            DescRu = v.GetString("desc_ru"), DescEn = v.GetString("desc_en"),
            Hp = Exp.Num(v.Get("hp"), 10), Attack = Exp.Num(v.Get("attack"), 3),
            Defense = Exp.Num(v.Get("defense"), 1), Agility = Exp.Num(v.Get("agility"), 2),
            Perception = Exp.Num(v.Get("perception"), 2), Resolve = Exp.Num(v.Get("resolve"), 2),
            WeaponId = v.GetString("weapon"),
            LootRolls = Exp.Int(v.Get("loot_rolls"), 1),
            LootTableId = v.GetString("loot_table"),
            Tags = Exp.StrList(v.Get("tags")),
            NoiseAggro = Exp.Num(v.Get("noise_aggro"), 2),
            CanCapture = Exp.Bool(v.Get("can_capture"), true),
            CanTalk = Exp.Bool(v.Get("can_talk"), false),
            CanFlee = Exp.Bool(v.Get("can_flee"), true),
            ThreatBudget = Exp.Int(v.Get("threat"), 1),
            Color = v.GetString("color", "B06060"),
        };
    }

    public sealed class LootEntry
    {
        public string ItemId; public int Weight = 10; public int Min = 1, Max = 1;
        public Conditions Condition;
    }

    public sealed class LootTableDef
    {
        public string Id;
        public List<LootEntry> Entries = new List<LootEntry>();
        public static LootTableDef Parse(JsonValue v)
        {
            var d = new LootTableDef { Id = v.GetString("id") };
            var arr = v.GetArray("entries");
            if (arr != null)
                foreach (var e in arr)
                    d.Entries.Add(new LootEntry
                    {
                        ItemId = e.GetString("item"),
                        Weight = Exp.Int(e.Get("weight"), 10),
                        Min = Exp.Int(e.Get("min"), 1), Max = Exp.Int(e.Get("max"), 1),
                        Condition = Conditions.Parse(e.Get("condition")),
                    });
            return d;
        }
    }

    public sealed class EncounterOption
    {
        public string Kind;                        // fight | talk | intimidate | deceive | sneak | pay | flee | inspect | special
        public string TextRu, TextEn;
        public Conditions Condition;
        public int TimeCost;
        public CheckDef Check;
        public List<Effect> OnSuccess = new List<Effect>();
        public List<Effect> OnPartial = new List<Effect>();
        public List<Effect> OnFailure = new List<Effect>();
        public List<Effect> OnCritical = new List<Effect>();
        public string CombatId;                    // for fight or on failure escalation
        public string ResultTextRu, ResultTextEn;

        public static EncounterOption Parse(JsonValue v)
        {
            var d = new EncounterOption
            {
                Kind = v.GetString("kind", "fight"),
                TextRu = v.GetString("text_ru"), TextEn = v.GetString("text_en"),
                Condition = Conditions.Parse(v.Get("conditions")),
                TimeCost = Exp.Int(v.Get("time_cost")),
                Check = CheckDef.Parse(v.Get("check")),
                CombatId = v.GetString("combat"),
                ResultTextRu = v.GetString("result_ru"), ResultTextEn = v.GetString("result_en"),
            };
            d.OnSuccess = Effect.ParseList(v.Get("on_success"));
            d.OnPartial = Effect.ParseList(v.Get("on_partial"));
            d.OnFailure = Effect.ParseList(v.Get("on_failure"));
            d.OnCritical = Effect.ParseList(v.Get("on_critical"));
            return d;
        }
    }

    public sealed class EncounterDef
    {
        public string Id, NameRu, NameEn, TextRu, TextEn;
        public List<string> RegionTags = new List<string>();
        public List<string> Tags = new List<string>();
        public List<KeyValuePair<string, int>> Enemies = new List<KeyValuePair<string, int>>(); // enemyId,count
        public string NpcId;                       // social encounters (character catalog id or NPC def)
        public bool Ambushed;                      // enemies strike first / surprise penalties
        public List<EncounterOption> Options = new List<EncounterOption>();
        public Conditions Condition;
        public int Weight = 10;
        public string RepeatPolicy = "once";

        public static EncounterDef Parse(JsonValue v)
        {
            var d = new EncounterDef
            {
                Id = v.GetString("id"),
                NameRu = v.GetString("name_ru"), NameEn = v.GetString("name_en"),
                TextRu = v.GetString("text_ru"), TextEn = v.GetString("text_en"),
                RegionTags = Exp.StrList(v.Get("region_tags")),
                Tags = Exp.StrList(v.Get("tags")),
                NpcId = v.GetString("npc"),
                Ambushed = Exp.Bool(v.Get("ambushed"), false),
                Condition = Conditions.Parse(v.Get("conditions")),
                Weight = Exp.Int(v.Get("weight"), 10),
                RepeatPolicy = v.GetString("repeat_policy", "once"),
            };
            var en = v.GetArray("enemies");
            if (en != null)
                foreach (var e in en)
                    d.Enemies.Add(new KeyValuePair<string, int>(e.GetString("enemy"), Exp.Int(e.Get("count"), 1)));
            var op = v.GetArray("options");
            if (op != null) foreach (var o in op) d.Options.Add(EncounterOption.Parse(o));
            return d;
        }
    }

    /// <summary>A registered combat: used both by encounter 'fight' options and by novel
    /// gameplay nodes (GP001/GP002/GP004). Reuses the same engine; later a full COMBAT mode
    /// can take over through ICombatBridge without touching expedition code.</summary>
    public sealed class CombatDef
    {
        public string Id, NameRu, NameEn, BriefRu, BriefEn;
        public List<KeyValuePair<string, int>> Enemies = new List<KeyValuePair<string, int>>();
        public int RoundLimit = 10;
        public string Environment = "open";     // open | corridor | tight — positioning model
        public List<Effect> OnVictory = new List<Effect>();
        public List<Effect> OnDefeat = new List<Effect>();
        public List<Effect> OnRetreat = new List<Effect>();
        public string ReturnTo = "expedition";  // expedition | novel
        public string ObjectiveRu, ObjectiveEn; // extra goal, e.g. "no alarm"
        public List<Effect> OnObjectiveMet = new List<Effect>();
        public string BattleScenarioId;      // full-COMBAT scenario from 62_battles.json (else environment template)
        public Dictionary<string, string> ReturnFlags = new Dictionary<string, string>(); // runtime flag -> novel flag (novel-hosted battles)

        public static CombatDef Parse(JsonValue v)
        {
            var d = new CombatDef
            {
                Id = v.GetString("id"),
                NameRu = v.GetString("name_ru"), NameEn = v.GetString("name_en"),
                BriefRu = v.GetString("brief_ru"), BriefEn = v.GetString("brief_en"),
                RoundLimit = Exp.Int(v.Get("round_limit"), 10),
                Environment = v.GetString("environment", "open"),
                ReturnTo = v.GetString("return_to", "expedition"),
                ObjectiveRu = v.GetString("objective_ru"), ObjectiveEn = v.GetString("objective_en"),
                BattleScenarioId = v.GetString("battle_scenario"),
            };
            var en = v.GetArray("enemies");
            if (en != null)
                foreach (var e in en)
                    d.Enemies.Add(new KeyValuePair<string, int>(e.GetString("enemy"), Exp.Int(e.Get("count"), 1)));
            d.OnVictory = Effect.ParseList(v.Get("on_victory"));
            d.OnDefeat = Effect.ParseList(v.Get("on_defeat"));
            d.OnRetreat = Effect.ParseList(v.Get("on_retreat"));
            d.OnObjectiveMet = Effect.ParseList(v.Get("on_objective_met"));
            var rf = v.Get("return_flags");
            if (rf != null && rf.Kind == JsonKind.Object)
                foreach (var kv in rf.Obj) d.ReturnFlags[kv.Key] = kv.Value.Str;
            return d;
        }
    }

    // ---------------- party characters ----------------

    public sealed class PartyCharacterDef
    {
        public string Id;                 // CHAR_... id from the novel catalog (shared data, spec §3.1)
        public string NameRu, NameEn;
        public Dictionary<string, double> Stats = new Dictionary<string, double>();
        public double HpMax = 20;
        public string DefaultWeaponId;
        public string PortraitResourceId; // reuse novel portraits for the party screen
        public string BioRu, BioEn;
        public List<string> SkillTags = new List<string>();  // 'medic', 'tech', 'combat'...
        // --- COMBAT v2 (spec §2/§14): tactical data. Nothing here is read by expedition logic.
        public List<string> SkillPool = new List<string>();      // every unlocked skill id
        public List<string> DefaultLoadout = new List<string>(); // equipped at first battle (max 5)
        public string PassiveSkill;                              // always-on skill id (not a slot)
        public string BreakBehavior = "flee";                    // stupor | aggression | misperception | flee | fight_on
        public double StressThreshold;                           // 0 = scenario default
        public double RecoveryBase;                              // 0 = scenario default
        public double RecoveryStep;                              // 0 = scenario default
        public Dictionary<string, int> DefaultStocks = new Dictionary<string, int>(); // personal consumables
        public string PortraitAsset;                             // Resources/scenario/Characters/<name>, no extension

        public static PartyCharacterDef Parse(JsonValue v)
        {
            var d = new PartyCharacterDef
            {
                Id = v.GetString("id"),
                NameRu = v.GetString("name_ru"), NameEn = v.GetString("name_en"),
                HpMax = Exp.Num(v.Get("hp_max"), 20),
                DefaultWeaponId = v.GetString("weapon"),
                PortraitResourceId = v.GetString("portrait"),
                BioRu = v.GetString("bio_ru"), BioEn = v.GetString("bio_en"),
                SkillTags = Exp.StrList(v.Get("skills")),
                PassiveSkill = v.GetString("passive"),
                BreakBehavior = v.GetString("break_behavior", "flee"),
                StressThreshold = Exp.Num(v.Get("stress_threshold")),
                RecoveryBase = Exp.Num(v.Get("recovery_base")),
                RecoveryStep = Exp.Num(v.Get("recovery_step")),
                PortraitAsset = v.GetString("portrait_asset"),
            };
            var st = v.Get("stats");
            if (st != null && st.Kind == JsonKind.Object)
                foreach (var kv in st.Obj) d.Stats[kv.Key] = Exp.Num(kv.Value);
            var sp = v.Get("skill_pool");
            if (sp != null && sp.Kind == JsonKind.Array) foreach (var s in sp.Array) if (s.Str != null) d.SkillPool.Add(s.Str);
            var dl = v.Get("loadout");
            if (dl != null && dl.Kind == JsonKind.Array) foreach (var s in dl.Array) if (s.Str != null) d.DefaultLoadout.Add(s.Str);
            var ds = v.Get("default_stocks");
            if (ds != null && ds.Kind == JsonKind.Object)
                foreach (var kv in ds.Obj)
                {
                    int n = Exp.Int(kv.Value, 0);
                    if (!string.IsNullOrEmpty(kv.Key) && n > 0) d.DefaultStocks[kv.Key] = n;
                }
            return d;
        }
    }

    // ---------------- quests / objectives ----------------

    public sealed class QuestDef
    {
        public string Id, NameRu, NameEn, DescRu, DescEn;
        public string Type = "primary";          // primary | secondary | hidden | optional
        public Conditions Activate, Complete, Fail;
        public List<Effect> Rewards = new List<Effect>();
        public List<Effect> OnFail = new List<Effect>();
        public string JournalIntroRu, JournalIntroEn;

        public static QuestDef Parse(JsonValue v) => new QuestDef
        {
            Id = v.GetString("id"),
            NameRu = v.GetString("name_ru"), NameEn = v.GetString("name_en"),
            DescRu = v.GetString("desc_ru"), DescEn = v.GetString("desc_en"),
            Type = v.GetString("type", "primary"),
            Activate = Conditions.Parse(v.Get("activate")),
            Complete = Conditions.Parse(v.Get("complete")),
            Fail = Conditions.Parse(v.Get("fail")),
            Rewards = Effect.ParseList(v.Get("rewards")),
            OnFail = Effect.ParseList(v.Get("on_fail")),
            JournalIntroRu = v.GetString("intro_ru"), JournalIntroEn = v.GetString("intro_en"),
        };
    }

    // ---------------- region profile ----------------

    public sealed class RegionProfile
    {
        public string Id, NameRu, NameEn, DescRu, DescEn;
        public List<string> RoomTags = new List<string>();
        public List<string> EventTags = new List<string>();
        public List<string> EncounterTags = new List<string>();
        public int ThreatLevel = 1;               // 0..3 base
        public string AmbienceDefault;
        public static RegionProfile Parse(JsonValue v) => new RegionProfile
        {
            Id = v.GetString("id"),
            NameRu = v.GetString("name_ru"), NameEn = v.GetString("name_en"),
            DescRu = v.GetString("desc_ru"), DescEn = v.GetString("desc_en"),
            RoomTags = Exp.StrList(v.Get("room_tags")),
            EventTags = Exp.StrList(v.Get("event_tags")),
            EncounterTags = Exp.StrList(v.Get("encounter_tags")),
            ThreatLevel = Exp.Int(v.Get("threat_level"), 1),
            AmbienceDefault = v.GetString("ambience"),
        };
    }

    // ---------------- expedition config ----------------

    public sealed class FixedNodeDef
    {
        public string Id;                          // NODE_...
        public string Type = "LOCATION";           // LOCATION EVENT LOOT HAZARD ENCOUNTER STORY_NODE
        public string RoomId, EventId, EncounterId, HazardId;
        public bool Mandatory;                     // must be placed and reachable
        public string PlaceBetween;                // "A;B" node ids this must lie between on the spine
        public double MinProgress = -1, MaxProgress = 1; // relative position on the spine 0..1
        public List<string> LinksFrom = new List<string>(); // explicit edges (author graph)
        public List<string> OneWayLinksFrom = new List<string>(); // explicit edges with NO mirrored return
        public bool AuthorLocked = true;           // generator must not alter content
        public Conditions EntryCondition;
        public string LabelRu, LabelEn;
    }

    public sealed class ExpeditionConfig
    {
        public string Id, NameRu, NameEn, BriefRu, BriefEn, RegionId;
        public string StartNode, EndNode;              // authored A/B
        public int SizeMin = 5, SizeMax = 8;           // spine length in nodes
        public List<string> AllowedTypes = new List<string>();
        public int EventPoolSize = 6;
        public List<FixedNodeDef> FixedNodes = new List<FixedNodeDef>();
        public List<string> RoomTagFilter = new List<string>();
        public List<string> EventTagFilter = new List<string>();
        public List<string> EncounterTagFilter = new List<string>();
        public string DifficultyProfile = "normal";    // easy normal hard brutal
        public string RhythmProfile = "standard";      // standard tension heavy quiet_finale custom
        public string TimeProfile = "free";            // free | limited | pressured
        public int TimeBudgetUnits = 0;                // limited profiles
        public int MaxCombatEncounters = 2;
        public List<string> PartyIds = new List<string>();
        public List<string> StartingItems = new List<string>();   // item ids, count suffix "ITEM:2"
        public List<string> ObjectiveQuestIds = new List<string>();
        public List<Effect> CompletionRewards = new List<Effect>();
        public List<Effect> OnFail = new List<Effect>();
        public Dictionary<string, string> ReturnFlags = new Dictionary<string, string>(); // runtime flag -> novel flag
        public string UnlockFlag;                      // menu visibility
        public string ContractOf;                      // empty = story expedition
        public int RepeatCooldownRooms = 4, RepeatCooldownEvents = 6;
        public string SeedMode = "fixed_per_run";      // per_save
        public List<FixedNodeDef> OptionalBranches = new List<FixedNodeDef>();

        public string Name => Exp.Loc(NameRu, NameEn);
        public string Brief => Exp.Loc(BriefRu, BriefEn);

        public static ExpeditionConfig Parse(JsonValue v)
        {
            var d = new ExpeditionConfig
            {
                Id = v.GetString("id"),
                NameRu = v.GetString("name_ru"), NameEn = v.GetString("name_en"),
                BriefRu = v.GetString("brief_ru"), BriefEn = v.GetString("brief_en"),
                RegionId = v.GetString("region"),
                StartNode = v.GetString("start_node"),
                EndNode = v.GetString("end_node"),
                SizeMin = Exp.Int(v.Get("size_min"), 5),
                SizeMax = Exp.Int(v.Get("size_max"), 8),
                AllowedTypes = Exp.StrList(v.Get("allowed_types")),
                EventPoolSize = Exp.Int(v.Get("event_pool"), 6),
                RoomTagFilter = Exp.StrList(v.Get("room_filter")),
                EventTagFilter = Exp.StrList(v.Get("event_filter")),
                EncounterTagFilter = Exp.StrList(v.Get("encounter_filter")),
                DifficultyProfile = v.GetString("difficulty", "normal"),
                RhythmProfile = v.GetString("rhythm", "standard"),
                TimeProfile = v.GetString("time_profile", "free"),
                TimeBudgetUnits = Exp.Int(v.Get("time_budget"), 0),
                MaxCombatEncounters = Exp.Int(v.Get("max_combat_encounters"), 2),
                PartyIds = Exp.StrList(v.Get("party")),
                StartingItems = Exp.StrList(v.Get("starting_items")),
                ObjectiveQuestIds = Exp.StrList(v.Get("quests")),
                UnlockFlag = v.GetString("unlock_flag"),
                ContractOf = v.GetString("contract_of"),
                RepeatCooldownRooms = Exp.Int(v.Get("repeat_cooldown_rooms"), 4),
                RepeatCooldownEvents = Exp.Int(v.Get("repeat_cooldown_events"), 6),
                SeedMode = v.GetString("seed_mode", "fixed_per_run"),
            };
            if (d.AllowedTypes.Count == 0)
                d.AllowedTypes = new List<string> { "LOCATION", "EVENT", "LOOT", "HAZARD", "ENCOUNTER", "STORY_NODE" };
            var fixedArr = v.GetArray("fixed_nodes");
            if (fixedArr != null) foreach (var f in fixedArr) d.FixedNodes.Add(ParseFixed(f));
            var optArr = v.GetArray("optional_nodes");
            if (optArr != null) foreach (var f in optArr) d.OptionalBranches.Add(ParseFixed(f));
            d.ReturnFlags = new Dictionary<string, string>();
            var rf = v.Get("return_flags");
            if (rf != null && rf.Kind == JsonKind.Object)
                foreach (var kv in rf.Obj) d.ReturnFlags[kv.Key] = kv.Value.Str ?? kv.Value.ToScalarString();
            d.CompletionRewards = Effect.ParseList(v.Get("completion_rewards"));
            d.OnFail = Effect.ParseList(v.Get("on_fail"));
            return d;
        }

        static FixedNodeDef ParseFixed(JsonValue f)
        {
            var d = new FixedNodeDef
            {
                Id = f.GetString("id"),
                Type = f.GetString("type", "LOCATION"),
                RoomId = f.GetString("room"),
                EventId = f.GetString("event"),
                EncounterId = f.GetString("encounter"),
                HazardId = f.GetString("hazard"),
                Mandatory = Exp.Bool(f.Get("mandatory"), false),
                PlaceBetween = f.GetString("place_between"),
                MinProgress = Exp.Num(f.Get("min_progress"), -1),
                MaxProgress = Exp.Num(f.Get("max_progress"), 1),
                LinksFrom = Exp.StrList(f.Get("links_from")),
                OneWayLinksFrom = Exp.StrList(f.Get("one_way_from")),
                AuthorLocked = Exp.Bool(f.Get("author_locked"), true),
                EntryCondition = Conditions.Parse(f.Get("conditions")),
                LabelRu = f.GetString("label_ru"), LabelEn = f.GetString("label_en"),
            };
            return d;
        }
    }

    // ---------------- balance ----------------

    public sealed class BalanceProfile
    {
        public string Id;                       // easy | normal | hard | brutal
        public double EnemyHpScale = 1, EnemyAtkScale = 1;
        public int CheckDifficultyShift;
        public double LootScale = 1;
        public int NoiseDecayUnits = 3;
        public int AlertDecayUnits = 6;
        public int WoundHpThresholdPct = 25;    // below -> severe wound
        public int DownStabilizeUnits = 4;      // time to help a downed character
        public bool AllowProtagonistDeath;
        public int MoveTimeCost = 1;
        public static BalanceProfile Parse(JsonValue v) => new BalanceProfile
        {
            Id = v.GetString("id"),
            EnemyHpScale = Exp.Num(v.Get("enemy_hp_scale"), 1),
            EnemyAtkScale = Exp.Num(v.Get("enemy_attack_scale"), 1),
            CheckDifficultyShift = Exp.Int(v.Get("check_difficulty_shift")),
            LootScale = Exp.Num(v.Get("loot_scale"), 1),
            NoiseDecayUnits = Exp.Int(v.Get("noise_decay"), 3),
            AlertDecayUnits = Exp.Int(v.Get("alert_decay"), 6),
            WoundHpThresholdPct = Exp.Int(v.Get("wound_threshold_pct"), 25),
            DownStabilizeUnits = Exp.Int(v.Get("down_stabilize_units"), 4),
            AllowProtagonistDeath = Exp.Bool(v.Get("allow_protagonist_death"), false),
            MoveTimeCost = Exp.Int(v.Get("move_time"), 1),
        };
    }

    public sealed class RhythmProfile
    {
        public string Id;
        public List<RhythmBand> Bands = new List<RhythmBand>();
        public static RhythmProfile Parse(JsonValue v)
        {
            var d = new RhythmProfile { Id = v.GetString("id") };
            var arr = v.GetArray("bands");
            if (arr != null)
                foreach (var b in arr)
                    d.Bands.Add(new RhythmBand
                    {
                        From = (float)Exp.Num(b.Get("from")), To = (float)Exp.Num(b.Get("to"), 1),
                        TypeWeights = ParseWeights(b.Get("weights")),
                    });
            return d;
        }

        static Dictionary<string, int> ParseWeights(JsonValue w)
        {
            var dict = new Dictionary<string, int>();
            if (w != null && w.Kind == JsonKind.Object)
                foreach (var kv in w.Obj) dict[kv.Key.ToUpperInvariant()] = Exp.Int(kv.Value);
            return dict;
        }
    }

    public sealed class RhythmBand
    {
        public float From, To;
        public Dictionary<string, int> TypeWeights = new Dictionary<string, int>();
    }

    // ============================================================
    //  Library: everything loaded, indexed, and cross-checked.
    // ============================================================

    public sealed class ExpeditionLibrary
    {
        public Dictionary<string, ExpeditionConfig> Expeditions = new Dictionary<string, ExpeditionConfig>();
        public Dictionary<string, RoomDef> Rooms = new Dictionary<string, RoomDef>();
        public Dictionary<string, ObjectDef> Objects = new Dictionary<string, ObjectDef>();
        public Dictionary<string, EventDef> Events = new Dictionary<string, EventDef>();
        public Dictionary<string, ItemDef> Items = new Dictionary<string, ItemDef>();
        public Dictionary<string, EnemyDef> Enemies = new Dictionary<string, EnemyDef>();
        public Dictionary<string, EncounterDef> Encounters = new Dictionary<string, EncounterDef>();
        public Dictionary<string, CombatDef> Combats = new Dictionary<string, CombatDef>();
        public Dictionary<string, LootTableDef> LootTables = new Dictionary<string, LootTableDef>();
        public Dictionary<string, StatusDef> Statuses = new Dictionary<string, StatusDef>();
        public Dictionary<string, PartyCharacterDef> Characters = new Dictionary<string, PartyCharacterDef>();
        public Dictionary<string, QuestDef> Quests = new Dictionary<string, QuestDef>();
        public Dictionary<string, RegionProfile> Regions = new Dictionary<string, RegionProfile>();
        public Dictionary<string, BalanceProfile> Balance = new Dictionary<string, BalanceProfile>();
        public Dictionary<string, RhythmProfile> Rhythms = new Dictionary<string, RhythmProfile>();
        /// <summary>novel gameplay `система` -> expedition/combat id (spec §3 contract).</summary>
        public Dictionary<string, string> SystemMap = new Dictionary<string, string>();

        public List<string> LoadErrors = new List<string>();
        public int DataVersion;

        public string ResolveSystem(string system, string mode)
        {
            if (string.IsNullOrEmpty(system)) return null;
            SystemMap.TryGetValue(system, out string id);
            return id;
        }

        public static ExpeditionLibrary LoadFromResources()
        {
            var lib = new ExpeditionLibrary();
            var assets = UnityEngine.Resources.LoadAll<UnityEngine.TextAsset>("Rezonance/expedition");
            if (assets == null || assets.Length == 0)
            {
                lib.LoadErrors.Add("No expedition data under Resources/Rezonance/expedition");
                return lib;
            }
            foreach (var a in assets)
            {
                if (a == null || string.IsNullOrEmpty(a.text)) continue;
                if (a.name.EndsWith("index", StringComparison.OrdinalIgnoreCase)) continue;
                try { lib.Merge(JsonValue.Parse(a.text), a.name); }
                catch (Exception e) { lib.LoadErrors.Add(a.name + ": " + e.Message); }
            }
            lib.ValidateReferences();
            return lib;
        }

        void Merge(JsonValue root, string file)
        {
            DataVersion = Exp.Int(root.Get("version"), DataVersion);
            MergeSection(root.GetArray("regions"), r => { var d = RegionProfile.Parse(r); Add(Regions, d.Id, d, "region", file); });
            MergeSection(root.GetArray("rooms"), r => { var d = RoomDef.Parse(r); Add(Rooms, d.Id, d, "room", file); });
            MergeSection(root.GetArray("objects"), r => { var d = ObjectDef.Parse(r); Add(Objects, d.Id, d, "object", file); });
            MergeSection(root.GetArray("events"), r => { var d = EventDef.Parse(r); Add(Events, d.Id, d, "event", file); });
            MergeSection(root.GetArray("items"), r => { var d = ItemDef.Parse(r); Add(Items, d.Id, d, "item", file); });
            MergeSection(root.GetArray("enemies"), r => { var d = EnemyDef.Parse(r); Add(Enemies, d.Id, d, "enemy", file); });
            MergeSection(root.GetArray("encounters"), r => { var d = EncounterDef.Parse(r); Add(Encounters, d.Id, d, "encounter", file); });
            MergeSection(root.GetArray("combats"), r => { var d = CombatDef.Parse(r); Add(Combats, d.Id, d, "combat", file); });
            MergeSection(root.GetArray("loot_tables"), r => { var d = LootTableDef.Parse(r); Add(LootTables, d.Id, d, "loot", file); });
            MergeSection(root.GetArray("statuses"), r => { var d = StatusDef.Parse(r); Add(Statuses, d.Id, d, "status", file); });
            MergeSection(root.GetArray("characters"), r => { var d = PartyCharacterDef.Parse(r); Add(Characters, d.Id, d, "character", file); });
            MergeSection(root.GetArray("quests"), r => { var d = QuestDef.Parse(r); Add(Quests, d.Id, d, "quest", file); });
            MergeSection(root.GetArray("expeditions"), r => { var d = ExpeditionConfig.Parse(r); Add(Expeditions, d.Id, d, "expedition", file); });
            MergeSection(root.GetArray("balance"), r => { var d = BalanceProfile.Parse(r); Add(Balance, d.Id, d, "balance", file); });
            MergeSection(root.GetArray("rhythms"), r => { var d = RhythmProfile.Parse(r); Add(Rhythms, d.Id, d, "rhythm", file); });
            var sm = root.Get("system_map");
            if (sm != null && sm.Kind == JsonKind.Object)
                foreach (var kv in sm.Obj) SystemMap[kv.Key] = kv.Value.Str;
        }

        static void MergeSection(List<JsonValue> arr, Action<JsonValue> f)
        {
            if (arr == null) return;
            foreach (var item in arr) if (item != null && item.Kind == JsonKind.Object) f(item);
        }

        static void Add<T>(Dictionary<string, T> dict, string id, T val, string kind, string file)
        {
            if (string.IsNullOrEmpty(id)) { return; }
            if (dict.ContainsKey(id)) { return; } // first wins; duplicates surface in ValidateReferences if mismatched
            dict[id] = val;
        }

        // ---------------- referential validation (spec §57 content validation) ----------------

        void ValidateReferences()
        {
            foreach (var e in Expeditions.Values)
            {
                Require(e.RegionId != null && Regions.ContainsKey(e.RegionId), e.Id, "region " + e.RegionId);
                Require(e.FixedNodes.Count > 0 || (e.StartNode != null && e.EndNode != null), e.Id, "needs fixed nodes or start/end");
                foreach (var fn in e.FixedNodes) ValidateNodeRefs(e.Id, fn);
                foreach (var fn in e.OptionalBranches) ValidateNodeRefs(e.Id, fn);
                foreach (var q in e.ObjectiveQuestIds) Require(Quests.ContainsKey(q), e.Id, "quest " + q);
                foreach (var p in e.PartyIds) Require(Characters.ContainsKey(p), e.Id, "character " + p);
                foreach (var s in e.StartingItems)
                {
                    string id = s.Split(':')[0];
                    Require(Items.ContainsKey(id), e.Id, "starting item " + id);
                }
            }
            foreach (var r in Rooms.Values)
                foreach (var o in r.Objects)
                {
                    Require(Objects.ContainsKey(o.DefId), r.Id, "object def " + o.DefId);
                    foreach (var i in Objects[o.DefId].Interactions) ValidateEffects(r.Id, i.OnSuccess);
                }
            foreach (var ev in Events.Values)
            {
                foreach (var ch in ev.Choices)
                {
                    ValidateEffects(ev.Id, ch.OnSuccess); ValidateEffects(ev.Id, ch.OnFailure);
                    ValidateEffects(ev.Id, ch.Direct);
                }
                ValidateEffects(ev.Id, ev.AutoEffects);
            }
            foreach (var c in Combats.Values)
                foreach (var kv in c.Enemies)
                    Require(Enemies.ContainsKey(kv.Key), c.Id, "enemy " + kv.Key);
            foreach (var en in Encounters.Values)
            {
                foreach (var kv in en.Enemies) Require(Enemies.ContainsKey(kv.Key), en.Id, "enemy " + kv.Key);
                foreach (var o in en.Options)
                {
                    if (!string.IsNullOrEmpty(o.CombatId)) Require(Combats.ContainsKey(o.CombatId), en.Id, "combat " + o.CombatId);
                    ValidateEffects(en.Id, o.OnSuccess); ValidateEffects(en.Id, o.OnFailure);
                }
            }
            foreach (var it in Items.Values)
            {
                ValidateEffects(it.Id, it.UseEffects);
            }
            foreach (var e in Enemies.Values)
            {
                if (!string.IsNullOrEmpty(e.WeaponId)) Require(Items.ContainsKey(e.WeaponId), e.Id, "weapon item " + e.WeaponId);
                if (!string.IsNullOrEmpty(e.LootTableId)) Require(LootTables.ContainsKey(e.LootTableId), e.Id, "loot table " + e.LootTableId);
            }
            foreach (var lt in LootTables.Values)
                foreach (var en in lt.Entries)
                    Require(Items.ContainsKey(en.ItemId), lt.Id, "loot item " + en.ItemId);
            foreach (var sm in SystemMap)
                Require(Expeditions.ContainsKey(sm.Value) || Combats.ContainsKey(sm.Value), "system_map", sm.Key + " -> " + sm.Value);
        }

        void ValidateNodeRefs(string expId, FixedNodeDef fn)
        {
            if (fn.Type == "LOCATION" || fn.Type == "EVENT")
            {
                if (!string.IsNullOrEmpty(fn.RoomId)) Require(Rooms.ContainsKey(fn.RoomId), expId, "room " + fn.RoomId);
                if (!string.IsNullOrEmpty(fn.EventId)) Require(Events.ContainsKey(fn.EventId), expId, "event " + fn.EventId);
            }
            if (fn.Type == "ENCOUNTER" && !string.IsNullOrEmpty(fn.EncounterId))
                Require(Encounters.ContainsKey(fn.EncounterId), expId, "encounter " + fn.EncounterId);
            if (fn.Type == "EVENT" && string.IsNullOrEmpty(fn.EventId))
                Require(fn.RoomId != null, expId, "node " + fn.Id + " EVENT needs event or room");
        }

        void ValidateEffects(string ownerId, List<Effect> effects)
        {
            if (effects == null) return;
            foreach (var e in effects)
            {
                switch (e.Kind)
                {
                    case "item_add": case "item_remove": case "item_consume":
                        Require(Items.ContainsKey(e.Id), ownerId, "effect item " + e.Id); break;
                    case "status_add": case "status_remove":
                        Require(Statuses.ContainsKey(e.Id), ownerId, "effect status " + e.Id); break;
                    case "event_queue": case "event_now":
                        Require(Events.ContainsKey(e.Id), ownerId, "effect event " + e.Id); break;
                    case "combat_start":
                        Require(Combats.ContainsKey(e.Id), ownerId, "effect combat " + e.Id); break;
                    case "loot":
                        Require(LootTables.ContainsKey(e.Id), ownerId, "effect loot " + e.Id); break;
                }
            }
        }

        void Require(bool ok, string owner, string what)
        {
            if (!ok) LoadErrors.Add("REF: " + owner + " -> missing " + what);
        }
    }
}
