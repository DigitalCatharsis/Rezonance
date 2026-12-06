using System;
using System.Collections.Generic;
using Resonance.Scenario;
using Resonance.Expedition;

namespace Resonance.Combat
{
    /// <summary>
    /// BattleLibrary v2 — registry for COMBAT data sections:
    ///   combat_skills    -> SkillDef (full tactical skill model, spec §4.2)
    ///   ai_archetypes    -> AiArchetypeDef (rank bands, weights, stress defaults)
    ///   battle_scenarios -> BattleScenarioDef (ranks, ОД, win rules, stress)
    ///   combat_defaults  -> environment -> template scenario id
    /// Separate from ExpeditionLibrary: expedition code never references combat.
    /// </summary>
    public sealed class BattleLibrary
    {
        public Dictionary<string, BattleScenarioDef> Scenarios = new Dictionary<string, BattleScenarioDef>();
        public Dictionary<string, SkillDef> Skills = new Dictionary<string, SkillDef>();
        public Dictionary<string, AiArchetypeDef> Archetypes = new Dictionary<string, AiArchetypeDef>();
        public Dictionary<string, string> CombatDefaults = new Dictionary<string, string>();   // environment -> template scenario id
        public List<string> LoadErrors = new List<string>();

        public static BattleLibrary LoadFromResources()
        {
            var lib = new BattleLibrary();
            var assets = UnityEngine.Resources.LoadAll<UnityEngine.TextAsset>("Rezonance/expedition");
            if (assets != null)
                foreach (var a in assets)
                    if (a != null && !string.IsNullOrEmpty(a.text))
                    {
                        try { lib.Merge(a.text); }
                        catch (Exception e) { lib.LoadErrors.Add(a.name + ": " + e.Message); }
                    }
            return lib;
        }

        /// <summary>Parse one JSON document and register its battle sections (idempotent per id).</summary>
        public void Merge(string json)
        {
            var root = JsonValue.Parse(json);
            if (root == null) return;
            var sk = root.GetArray("combat_skills");
            if (sk != null) foreach (var v in sk)
                { var d = SkillDef.Parse(v); if (d.Id != null && !Skills.ContainsKey(d.Id)) Skills[d.Id] = d; }
            var ar = root.GetArray("ai_archetypes");
            if (ar != null) foreach (var v in ar)
                { var d = AiArchetypeDef.Parse(v); if (d.Id != null && !Archetypes.ContainsKey(d.Id)) Archetypes[d.Id] = d; }
            var sc = root.GetArray("battle_scenarios");
            if (sc != null) foreach (var v in sc)
                { var d = BattleScenarioDef.Parse(v); if (d.Id != null && !Scenarios.ContainsKey(d.Id)) Scenarios[d.Id] = d; }
            var cd = root.GetArray("combat_defaults");
            if (cd != null) foreach (var v in cd)
                { var env = v.GetString("environment"); var sid = v.GetString("scenario");
                  if (!string.IsNullOrEmpty(env) && !string.IsNullOrEmpty(sid) && !CombatDefaults.ContainsKey(env)) CombatDefaults[env] = sid; }
        }

        public AiArchetypeDef Archetype(string id)
            => id != null && Archetypes.TryGetValue(id, out var a) ? a : AiArchetypeDef.Fallback();
        public SkillDef Ability(string id)
            => id != null && Skills.TryGetValue(id, out var a) ? a : null;
        public SkillDef Skill(string id) => Ability(id);
    }

    /// <summary>Activation-scoped combat status. Persistent wounds live on the shared
    /// ExpCharacter model, never here. Duration is counted in the bearer's own activations.</summary>
    public sealed class BattleStatusInstance
    {
        public string StatusId;
        public int ActivationsLeft;
        public string SourceUnitId;
        public string SourceSkillId;
        public double Power;
    }

    /// <summary>Visual/audio feedback record (§19). The view drains Fx after each action;
    /// sfx/animation ids ride along so real assets can be attached later.</summary>
    public sealed class BattleFx
    {
        public string Kind;           // hit | miss | crit | death | move | skill | item | status | break | recovery | end
        public string UnitId, TargetId;
        public string Visual;         // flash | shake | darken | shift | highlight
        public string Color;
        public string Sfx, AnimEvent;
    }

    public sealed class BattleUnit
    {
        public string Id, Side, RefId;          // side: party | enemy
        public ExpCharacter Ch;                 // party members: SHARED state, no parallel copy
        public EnemyDef Ed;                     // enemy definition, null for party
        public PartyCharacterDef Cd;            // party character definition (break behavior, portrait)
        public ItemDef Weapon;
        public string ArchetypeId;
        public AiArchetypeDef Ai = AiArchetypeDef.Fallback();

        public int Rank = 1;                    // 1 = front line
        public double Hp, HpMax, Atk, Def, Agi, Resolve;
        public double DamageAdd, Accuracy;
        public int Ap;                          // ОД left in this activation
        public bool Down, Escaped, Yielded;
        public int Init;
        public List<string> Loadout = new List<string>();   // up to 5 equipped active skills
        public string Passive;                              // always-on skill id
        public Dictionary<string, int> Cooldowns = new Dictionary<string, int>(); // own-activations (§4.3)
        public List<BattleStatusInstance> Statuses = new List<BattleStatusInstance>();
        public Dictionary<string, int> Stocks = new Dictionary<string, int>();    // personal consumables (§7/§12)

        // --- надлом (§11) ---
        public double Stress;
        public bool Broken;
        public string BreakKind;                // stupor | aggression | misperception | flee | fight_on
        public int BreakAttempts;               // recovery rolls done while broken
        public int ControlStreak;               // consecutive forced skips -> resistance (§10 anti-lock)
        public int MomentAmmo;                  // «Использовать момент» charges vs this unit
        public HashSet<string> Observed = new HashSet<string>();       // ГГ: enemies already hit
        public HashSet<string> ObserverArmed = new HashSet<string>();  // allies' next hit buffed vs these
        public int ImpetusStack;                // Ирена: N direct physical hits -> charged
        public bool ImpetusReady;
        public int FleeProgress;                // flee: activations spent at the back rank

        internal BattleState State;             // back-reference for status defs
        List<string> _blockTags;                // rebuilt by the engine

        public bool Alive => !Down && !Escaped && !Yielded;
        public double HpFrac => HpMax > 0 ? Hp / HpMax : 0;
        public string Name => Ch != null
            ? Exp.Loc(Ch.Def != null ? Ch.Def.NameRu : Ch.Id, Ch.Def != null ? Ch.Def.NameEn : Ch.Id)
            : Exp.Loc(Ed != null ? Ed.NameRu : RefId, Ed != null ? Ed.NameEn : RefId);

        public BattleStatusInstance FindStatus(string id)
        { foreach (var s in Statuses) if (s.StatusId == id) return s; return null; }

        public bool HasBlock(string block)
        { return _blockTags != null && _blockTags.Contains(block); }

        internal void RebuildBlocks(List<string> blocks) { _blockTags = blocks; }

        public double Mod(string key)
        {
            double m = 0;
            foreach (var s in Statuses)
            {
                var def = State != null ? State.Def(s.StatusId) : null;
                if (def == null) continue;
                foreach (var kv in def.StatMods) if (kv.Key == key) m += kv.Value;
                if (def.Power != 0 && s.Power != 0 && (key == "dmg" || key == "hit")) m += def.Power * s.Power;
            }
            return m;
        }
        public double HitMod => Mod("hit");
        public double DmgMod => Mod("dmg");
        public double AtkNow => Atk + Mod("atk") + (ImpetusReady ? 2 : 0);
        public double DefNow => Def + Mod("def");
        public double AgiNow => Agi + Mod("agi");
    }

    /// <summary>
    /// Rank tactical engine v2 (spec §2–§15). Ruleset, consistent by construction:
    ///  - each side: up to 4 ranks (1 = front), one unit per rank;
    ///  - initiative per round: speed*2 + d6; never re-rolled on load;
    ///  - activation grants Sc.ApPerActivation ОД; unspent ОД burn at EndActivation;
    ///  - attacks exist only as skills (SkillDef) — no generic attack/aim/guard buttons;
    ///  - Preview mutates nothing; Commit is the only place ОД/items/cooldowns are spent;
    ///  - stress -> break check at the bearer's activation start -> per-character behavior
    ///    (stupor / aggression / misperception); recovery re-checked every broken activation;
    ///  - party HP/wounds/items are the shared ExpCharacter objects — battle writes them through.
    /// </summary>
    public sealed class BattleState
    {
        public readonly BattleScenarioDef Sc;
        public readonly BattleLibrary Lib;
        public readonly ExpeditionRuntime Rt;       // host for shared state; null only for enemy-only smoke tests
        public readonly List<BattleUnit> Units = new List<BattleUnit>();
        public readonly List<string> Log = new List<string>();
        public readonly List<BattleFx> Fx = new List<BattleFx>();
        public List<string> Queue = new List<string>();
        public int QueuePos;
        public int Round = 1;
        public string Status = "active";            // active | victory | defeat | retreat | stalemate
        public string ContextId, ReturnTo = "expedition";
        public string ActiveUnitId;
        public ulong Seed;
        public bool ObjectiveMet;
        /// <summary>UI-only permutation of enemy identities while ГГ misreads (§11.4):
        /// visual slot i shows real enemy index DisplayPermutation[i]. Real data untouched.</summary>
        public List<int> DisplayPermutation = new List<int>();
        ExpRng _rng;
        long _token;                                  // stale-click guard (§3.3)

        // UI selection phase (persisted per §17; a load cancels it without any spend)
        public string UiPhase = "idle";               // idle | target | confirm
        public string UiSkillId;
        public List<string> UiTargets = new List<string>();

        public bool IsFinished => Status != "active";
        public BattleUnit ActiveUnit => Find(ActiveUnitId);
        public long Token => _token;
        public IEnumerable<BattleUnit> Party
        { get { foreach (var u in Units) if (u.Side == "party") yield return u; } }
        public IEnumerable<BattleUnit> Enemies
        { get { foreach (var u in Units) if (u.Side == "enemy") yield return u; } }

        public BattleUnit Find(string id)
        { foreach (var u in Units) if (u.Id == id) return u; return null; }

        int SideCount(string side)
        { int n = 0; foreach (var u in Units) if (u.Side == side) n++; return n; }

        /// <summary>Status definitions live in the expedition library (same resource folder);
        /// for runtime-less smoke tests we parse them straight from the JSON once.</summary>
        public StatusDef Def(string statusId)
        {
            if (string.IsNullOrEmpty(statusId)) return null;
            if (Rt != null && Rt.Lib != null)
            {
                StatusDef d;
                if (Rt.Lib.Statuses.TryGetValue(statusId, out d)) return d;
            }
            if (_bareStatuses == null) LoadBareStatuses();
            StatusDef f;
            return _bareStatuses.TryGetValue(statusId, out f) ? f : null;
        }
        Dictionary<string, StatusDef> _bareStatuses;

        void LoadBareStatuses()
        {
            _bareStatuses = new Dictionary<string, StatusDef>();
            var assets = UnityEngine.Resources.LoadAll<UnityEngine.TextAsset>("Rezonance/expedition");
            if (assets == null) return;
            foreach (var a in assets)
            {
                if (a == null || string.IsNullOrEmpty(a.text)) continue;
                try
                {
                    var root = JsonValue.Parse(a.text);
                    var sts = root.GetArray("statuses");
                    if (sts == null) continue;
                    foreach (var v in sts) { var d = StatusDef.Parse(v); if (d.Id != null && !_bareStatuses.ContainsKey(d.Id)) _bareStatuses[d.Id] = d; }
                }
                catch { }
            }
        }

        // ---------------- construction ----------------

        public BattleState(BattleLibrary lib, BattleScenarioDef sc, ExpeditionRuntime rt, ulong seed)
        {
            Lib = lib; Sc = sc; Rt = rt; Seed = seed;
            _rng = new ExpRng(seed == 0 ? 0xA17E55D0UL : seed);
            BuildUnits();
            RollInitiative();
            QueuePos = 0;
            Log.Add(Exp.Loc("Бой: " + (sc.NameRu ?? sc.Id), "Battle: " + (sc.NameEn ?? sc.Id)));
            AdvanceToNextActor();
        }

        BattleState(BattleLibrary lib, BattleScenarioDef sc, ExpeditionRuntime rt, bool bare)
        { Lib = lib; Sc = sc; Rt = rt; _rng = new ExpRng(1); }   // everything else imported from the save

        void BuildUnits()
        {
            var elib = Rt != null ? Rt.Lib : null;
            int pi = 0;
            var pool = new List<ExpCharacter>();
            if (Rt != null) foreach (var ch in Rt.Party) if (ch.InParty && !ch.Down) pool.Add(ch);

            foreach (var s in Sc.Party)
            {
                for (int n = 0; n < Math.Max(1, s.Count); n++)
                {
                    if (SideCount("party") >= Sc.MaxParty) break;
                    ExpCharacter ch = null;
                    if (!string.IsNullOrEmpty(s.RefId) && Rt != null) ch = Rt.FindCharacter(s.RefId);
                    else if (pi < pool.Count) ch = pool[pi++];
                    if (ch == null) continue;
                    var u = new BattleUnit { Id = "P" + ch.Id + (s.Count > 1 ? "#" + (n + 1) : ""), Side = "party", RefId = ch.Id, State = this };
                    u.Ch = ch;
                    u.Cd = ch.Def;
                    u.HpMax = Math.Max(1, ch.HpMax);
                    u.Hp = Math.Max(1, ch.Hp);
                    u.Atk = 1 + ch.Stat("сила", Rt) * 0.8;
                    u.Def = ch.Stat("ловкость", Rt) * 0.4;
                    u.Agi = ch.Stat("ловкость", Rt);
                    u.Resolve = ch.Stat("воля", Rt);
                    u.Rank = Math.Max(1, s.Rank);
                    var wid = s.WeaponId ?? ch.WeaponId;
                    ItemDef it;
                    if (wid != null && elib != null && elib.Items.TryGetValue(wid, out it) && it.Weapon != null)
                    { u.Weapon = it; u.Atk += it.Weapon.Attack; u.Accuracy += it.Weapon.Accuracy; }
                    // §2.3: worn armor really enters the fight — Def is subtracted from incoming hits
                    ItemDef ar;
                    if (ch.ArmorId != null && elib != null && elib.Items.TryGetValue(ch.ArmorId, out ar) && ar.Armor != null)
                        u.Def += ar.Armor.Defense;
                    // skills: explicit spawn list wins; else the persisted (or default) loadout; + scenario extras
                    foreach (var sk in s.Skills) if (!u.Loadout.Contains(sk)) u.Loadout.Add(sk);
                    if (u.Loadout.Count == 0 && ch.Def != null)
                    {
                        var saved = Resonance.State.GameStateMeta.GetLoadout(ch.Id);
                        List<string> src = saved != null && saved.Count > 0 ? saved : ch.Def.DefaultLoadout;
                        if (src != null)
                            foreach (var id in src)
                            {
                                if (u.Loadout.Count >= 5) break;
                                var dd = Lib.Skill(id);
                                if (dd != null && !dd.Passive && ch.Def.SkillPool.Contains(id) && !u.Loadout.Contains(id)) u.Loadout.Add(id);
                            }
                        u.Passive = ch.Def.PassiveSkill;
                    }
                    foreach (var ex in Sc.PartySkills) if (!u.Loadout.Contains(ex) && u.Loadout.Count < 5) u.Loadout.Add(ex);
                    if (u.Loadout.Count > 5) u.Loadout.RemoveRange(5, u.Loadout.Count - 5);
                    // personal stocks: meta wins once the character exists there, else character defaults, else spawn override
                    if (ch.Def != null && ch.Def.DefaultStocks.Count > 0)
                    {
                        var savedStocks = Resonance.State.GameStateMeta.GetStocks(ch.Id);
                        foreach (var kv in ch.Def.DefaultStocks)
                        {
                            int have;
                            u.Stocks[kv.Key] = savedStocks != null && savedStocks.TryGetValue(kv.Key, out have) ? Math.Max(0, have) : kv.Value;
                        }
                    }
                    foreach (var kv in s.Stocks) { if (!u.Stocks.ContainsKey(kv.Key)) u.Stocks[kv.Key] = 0; u.Stocks[kv.Key] = Math.Max(u.Stocks[kv.Key], kv.Value); }
                    u.BreakKind = ch.Def != null && !string.IsNullOrEmpty(ch.Def.BreakBehavior) ? ch.Def.BreakBehavior : "flee";
                    PlaceAtEmptyRank(u);
                    Units.Add(u);
                }
            }

            foreach (var s in Sc.Enemies)
            {
                for (int n = 0; n < Math.Max(1, s.Count); n++)
                {
                    EnemyDef ed = null;
                    if (elib != null) elib.Enemies.TryGetValue(s.RefId ?? "", out ed);
                    if (ed == null) { LoadError("enemy def not found: " + s.RefId); continue; }
                    var u = new BattleUnit
                    {
                        Id = "E" + s.RefId + "#" + Units.Count, Side = "enemy", RefId = s.RefId, State = this,
                        ArchetypeId = s.Archetype, Ed = ed, Rank = Math.Max(1, s.Rank),
                    };
                    double hs = Rt != null && Rt.Balance != null ? Rt.Balance.EnemyHpScale : 1;
                    double asx = Rt != null && Rt.Balance != null ? Rt.Balance.EnemyAtkScale : 1;
                    u.HpMax = Math.Max(1, Math.Round(ed.Hp * hs)); u.Hp = u.HpMax;
                    u.Atk = Math.Round(ed.Attack * asx); u.Def = ed.Defense; u.Agi = ed.Agility; u.Resolve = ed.Resolve;
                    if (!string.IsNullOrEmpty(s.Archetype)) u.Ai = Lib.Archetype(s.Archetype);
                    foreach (var sk in s.Skills) u.Loadout.Add(sk);
                    if (u.Loadout.Count == 0) foreach (var sk in u.Ai.DefaultSkills) u.Loadout.Add(sk);
                    var wid = s.WeaponId ?? ed.WeaponId;
                    ItemDef it;
                    if (wid != null && elib != null && elib.Items.TryGetValue(wid, out it) && it.Weapon != null)
                    { u.Weapon = it; u.Atk += it.Weapon.Attack; u.Accuracy += it.Weapon.Accuracy; }
                    u.BreakKind = u.Ai.BreakBehavior;
                    PlaceAtEmptyRank(u);
                    Units.Add(u);
                }
            }

            // §3.1/§10.9: a configured line with holes (e.g. two enemies at III/IV) is
            // illegal — compact both sides into consecutive ranks from I.
            CompactSide("party");
            CompactSide("enemy");
        }

        void LoadError(string msg) { UnityEngine.Debug.LogWarning("[Battle] " + msg); }

        void PlaceAtEmptyRank(BattleUnit u)
        {
            if (Occupied(u.Side, u.Rank) == null) return;
            for (int r = 1; r <= Sc.Ranks; r++) if (Occupied(u.Side, r) == null) { u.Rank = r; return; }
            u.Rank = Sc.Ranks;   // over-cap edge case: stack on the back rank
        }

        /// <summary>§3.2/§3.1: living members of a side always occupy consecutive ranks from I.
        /// Runs after construction, reinforcements and every departure (down/escape/yield), and
        /// on load defensively. Relative order inside the side is preserved.</summary>
        public void CompactSide(string side)
        {
            var live = new List<BattleUnit>();
            foreach (var u in Units) if (u.Side == side && u.Alive) live.Add(u);
            live.Sort((a, b) => a.Rank != b.Rank ? a.Rank.CompareTo(b.Rank) : string.CompareOrdinal(a.Id, b.Id));
            for (int i = 0; i < live.Count; i++) live[i].Rank = Math.Min(Sc.Ranks, i + 1);
        }

        /// <summary>Alive members of a side; with the gapless invariant (§3.2) this equals the
        /// deepest occupied rank.</summary>
        public int LiveOnSide(string side)
        {
            int n = 0;
            foreach (var u in Units) if (u.Side == side && u.Alive) n++;
            return n;
        }

        BattleUnit Occupied(string side, int rank)
        { foreach (var u in Units) if (u.Side == side && u.Rank == rank && u.Alive) return u; return null; }

        /// <summary>Front rank = lowest occupied rank (0 if the side is empty).</summary>
        public int FrontRank(string side)
        {
            int best = int.MaxValue;
            foreach (var u in Units) if (u.Side == side && u.Alive && u.Rank < best) best = u.Rank;
            return best == int.MaxValue ? 0 : best;
        }

        public int BackRank(string side)
        {
            int best = 0;
            foreach (var u in Units) if (u.Side == side && u.Alive && u.Rank > best) best = u.Rank;
            return best;
        }

        // ---------------- initiative & turn flow ----------------

        void RollInitiative()
        {
            foreach (var u in Units)
                if (u.Alive) u.Init = (int)Math.Round(u.AgiNow * 2) + _rng.Next(1, 6);
            Queue = new List<string>();
            foreach (var u in Units) if (u.Alive) Queue.Add(u.Id);
            Queue.Sort((a, b) =>
            {
                var ua = Find(a); var ub = Find(b);
                int c = ub.Init.CompareTo(ua.Init);
                if (c != 0) return c;
                c = (ua.Side == "party" ? 0 : 1).CompareTo(ub.Side == "party" ? 0 : 1);
                if (c != 0) return c;
                return string.CompareOrdinal(ua.Id, ub.Id);
            });
        }

        /// <summary>Move to the next living actor. Party actors wait for the player; enemies and
        /// broken-ally aggressors are driven automatically.</summary>
        void AdvanceToNextActor()
        {
            while (true)
            {
                if (IsFinished) { ActiveUnitId = null; return; }
                if (QueuePos >= Queue.Count) { StartNextRound(); if (IsFinished) { ActiveUnitId = null; return; } continue; }
                var u = Find(Queue[QueuePos]);
                if (u == null || !u.Alive) { QueuePos++; continue; }
                if (BeginActivation(u)) return;      // player input required
                QueuePos++;
            }
        }

        /// <summary>Starts u's activation. True = the actor needs player input;
        /// false = activation consumed internally (skip/stun/AI) or the unit died.</summary>
        bool BeginActivation(BattleUnit u)
        {
            // cooldowns tick in the owner's own activations (§4.3)
            var keys = new List<string>(u.Cooldowns.Keys);
            foreach (var k in keys)
            {
                if (u.Cooldowns[k] > 0) u.Cooldowns[k]--;
                if (u.Cooldowns[k] <= 0) u.Cooldowns.Remove(k);
            }
            RefreshBlocks(u);

            // damage-over-time ticks at activation start (even while stunned)
            foreach (var st in new List<BattleStatusInstance>(u.Statuses))
            {
                var def = Def(st.StatusId);
                if (def == null || def.HpPerTick >= 0) continue;
                double d = -def.HpPerTick;
                u.Hp -= d;
                if (u.Ch != null) u.Ch.Hp = Math.Max(0, u.Hp);
                AddStress(u, Sc.Stress.OnBleedTick);
                EmitFx("status", null, u.Id, "darken", def.Color, "sfx_bleed", null);
                Log.Add(Exp.Loc(u.Name + ": кровь — " + Fmt(d) + ".", u.Name + ": bleeding " + Fmt(d) + "."));
            }
            if (u.Hp <= 0 && u.Alive) { SetDown(u, false); CheckEnd(); if (!u.Alive) return false; }
            if (IsFinished || !u.Alive) return false;

            // надлом: break check when the threshold is crossed, on the bearer's activation (§11)
            if (!u.Broken && u.Stress >= BreakThreshold(u))
            {
                double p = Sc.Stress.BreakCheckBase + Sc.Stress.BreakCheckPerOverage * (u.Stress - BreakThreshold(u));
                p = Math.Max(0.05, Math.Min(0.95, p - u.Resolve * 0.03));
                if (_rng.NextDouble() < p) SetBroken(u);
            }
            if (u.Broken)
            {
                double rec = RecoveryChance(u);
                u.BreakAttempts++;
                if (_rng.NextDouble() < rec)
                {
                    u.Broken = false; u.BreakAttempts = 0;
                    u.Stress = Math.Max(0, BreakThreshold(u) * 0.5);
                    AddStatus(u, "STATUS_WEAKENED", u.Id, "recovery", 2, 0);
                    EmitFx("recovery", u.Id, null, "shift", "8FD694", "sfx_break_recover", null);
                    Log.Add(Exp.Loc(u.Name + " выдержал и вернулся в строй.", u.Name + " pulls through and rejoins the fight."));
                    if (Rt != null && u.Side == "party") Rt.JournalAdd("combat", Exp.Loc("Надлом", "Break"), Exp.Loc(u.Name + " выдержал и вернулся в строй.", u.Name + " came back."));
                }
                else if (BreakKindOf(u) == "stupor")
                {
                    EmitFx("break", u.Id, null, "darken", "5A5A66", "sfx_break_stupor", null);
                    Log.Add(Exp.Loc(u.Name + " в ступоре — активация пропущена.", u.Name + " is frozen — activation skipped."));
                    if (Rt != null && u.Side == "party") Rt.JournalAdd("combat", Exp.Loc("Надлом", "Break"), Exp.Loc(u.Name + " не реагирует ни на что.", u.Name + " reacts to nothing."));
                    EndActivationInternal(u);
                    return false;
                }
            }

            RefreshBlocks(u);
            if (u.HasBlock("act"))
            {
                u.ControlStreak++;
                if (u.ControlStreak >= 2) { AddStatus(u, "STATUS_CONTROL_RESIST", u.Id, "anti-lock", 3, 1); u.ControlStreak = 0; }
                Log.Add(Exp.Loc(u.Name + " оглушён — пропуск активации.", u.Name + " is stunned — activation skipped."));
                EmitFx("status", null, u.Id, "shake", "E8E8E8", "sfx_stun", null);
                EndActivationInternal(u);
                return false;
            }

            // the unit actually gets to act: the forced-skip chain is broken (§10 anti-lock)
            u.ControlStreak = 0;
            u.Ap = Sc.ApPerActivation;
            ActiveUnitId = u.Id;
            _token++;

            bool auto = u.Side == "enemy" || (u.Side == "party" && u.Broken && BreakKindOf(u) == "aggression");
            if (auto)
            {
                RunAiTurn(u);
                EndActivationInternal(u);
                return false;
            }
            return true;         // the player acts
        }

        void StartNextRound()
        {
            Round++;
            SpawnReinforcements(Round);
            RollInitiative();
            QueuePos = 0;
            Log.Add(Exp.Loc("— Раунд " + Round + " —", "— Round " + Round + " —"));
            if (Sc.WinCondition == "survive" && !ObjectiveMet && Round > Sc.WinRounds)
            {
                ObjectiveMet = true;
                Log.Add(Exp.Loc("Цель удержана.", "Objective held."));
            }
            CheckEnd();
        }

        void SpawnReinforcements(int round)
        {
            var elib = Rt != null ? Rt.Lib : null;
            foreach (var r in Sc.Reinforcements)
            {
                if (r.Round != round) continue;
                var sp = new SpawnDef { RefId = r.RefId, Rank = r.Rank, Archetype = r.Archetype, WeaponId = r.WeaponId, Count = r.Count };
                foreach (var s in r.Skills) sp.Skills.Add(s);
                foreach (var kv in r.Stocks) sp.Stocks[kv.Key] = kv.Value;
                BattleUnit u = null;
                if (r.Side == "party")
                {
                    ExpCharacter ch = Rt != null ? Rt.FindCharacter(r.RefId) : null;
                    if (ch == null) continue;
                    u = new BattleUnit { Id = "P" + ch.Id + "#rein" + Units.Count, Side = "party", RefId = ch.Id, Ch = ch, Cd = ch.Def, State = this };
                    u.HpMax = Math.Max(1, ch.HpMax); u.Hp = Math.Max(1, ch.Hp);
                    u.Atk = 1 + ch.Stat("сила", Rt) * 0.8; u.Def = ch.Stat("ловкость", Rt) * 0.4;
                    u.Agi = ch.Stat("ловкость", Rt); u.Resolve = ch.Stat("воля", Rt);
                    foreach (var s in sp.Skills) u.Loadout.Add(s);
                    if (u.Loadout.Count == 0 && ch.Def != null) foreach (var id in ch.Def.DefaultLoadout) u.Loadout.Add(id);
                    if (ch.Def != null) { u.Passive = ch.Def.PassiveSkill; u.BreakKind = ch.Def.BreakBehavior; }
                }
                else
                {
                    EnemyDef ed = null;
                    if (elib != null) elib.Enemies.TryGetValue(r.RefId ?? "", out ed);
                    if (ed == null) continue;
                    u = new BattleUnit { Id = "E" + ed.Id + "#rein" + Units.Count, Side = "enemy", RefId = ed.Id, Ed = ed, State = this, ArchetypeId = r.Archetype };
                    double hs = Rt != null && Rt.Balance != null ? Rt.Balance.EnemyHpScale : 1;
                    double asx = Rt != null && Rt.Balance != null ? Rt.Balance.EnemyAtkScale : 1;
                    u.HpMax = Math.Max(1, Math.Round(ed.Hp * hs)); u.Hp = u.HpMax;
                    u.Atk = Math.Round(ed.Attack * asx); u.Def = ed.Defense; u.Agi = ed.Agility; u.Resolve = ed.Resolve;
                    if (!string.IsNullOrEmpty(r.Archetype)) u.Ai = Lib.Archetype(r.Archetype);
                    foreach (var s in sp.Skills) u.Loadout.Add(s);
                    if (u.Loadout.Count == 0) foreach (var s in u.Ai.DefaultSkills) u.Loadout.Add(s);
                    u.BreakKind = u.Ai.BreakBehavior;
                }
                u.Rank = Math.Max(1, r.Rank);
                PlaceAtEmptyRank(u);
                Units.Add(u);
                EmitFx("move", u.Id, null, "shift", "FFD166", "sfx_reinforce", null);
                Log.Add(Exp.Loc("Подкрепление: " + u.Name + ".", "Reinforcement: " + u.Name + "."));
            }
            CompactSide("party");
            CompactSide("enemy");
        }

        // ---------------- status & stress helpers ----------------

        void RefreshBlocks(BattleUnit u)
        {
            var blocks = new List<string>();
            foreach (var s in u.Statuses)
            {
                var def = Def(s.StatusId);
                if (def != null && def.Blocks != null) blocks.AddRange(def.Blocks);
            }
            u.RebuildBlocks(blocks);
        }

        bool AddStatus(BattleUnit target, string statusId, string srcUnit, string srcSkill, int rounds, double power)
        {
            if (string.IsNullOrEmpty(statusId)) return false;
            var def = Def(statusId);
            if (def == null) { LoadError("status def not found: " + statusId); return false; }
            if (def.Blocks != null && def.Blocks.Contains("act") && target.FindStatus("STATUS_CONTROL_RESIST") != null)
                return false;   // anti infinite-control (§10)
            int dur = rounds > 0 ? rounds : (def.CombatDuration > 0 ? def.CombatDuration : 2);
            dur = Math.Max(1, dur);
            var cur = target.FindStatus(statusId);
            if (cur != null)
            {
                if (def.StackRule == "stack_power") { cur.Power += power; cur.ActivationsLeft = Math.Max(cur.ActivationsLeft, dur); }
                else if (def.StackRule == "independent") target.Statuses.Add(new BattleStatusInstance { StatusId = statusId, ActivationsLeft = dur, SourceUnitId = srcUnit, SourceSkillId = srcSkill, Power = power });
                else cur.ActivationsLeft = Math.Max(cur.ActivationsLeft, dur);
            }
            else target.Statuses.Add(new BattleStatusInstance { StatusId = statusId, ActivationsLeft = dur, SourceUnitId = srcUnit, SourceSkillId = srcSkill, Power = power });
            RefreshBlocks(target);
            EmitFx("status", srcUnit, target.Id, "highlight", def.Color, "sfx_status", null);
            return true;
        }

        public void RemoveStatus(BattleUnit u, string statusId)
        {
            var s = u.FindStatus(statusId);
            if (s != null) { u.Statuses.Remove(s); RefreshBlocks(u); }
        }

        double BreakThreshold(BattleUnit u)
        {
            if (u.Cd != null && u.Cd.StressThreshold > 0) return u.Cd.StressThreshold;
            if (u.Ed != null && u.Ai != null && u.Ai.StressThreshold > 0) return u.Ai.StressThreshold;
            return Sc.Stress.Threshold;
        }

        string BreakKindOf(BattleUnit u)
        {
            if (!string.IsNullOrEmpty(u.BreakKind)) return u.BreakKind;
            return u.Side == "party" ? "flee" : (u.Ai != null ? u.Ai.BreakBehavior : "flee");
        }

        double RecoveryChance(BattleUnit u)
        {
            double basev = Sc.Stress.RecoveryBase, step = Sc.Stress.RecoveryStep;
            if (u.Cd != null && u.Cd.RecoveryBase > 0) basev = u.Cd.RecoveryBase;
            if (u.Cd != null && u.Cd.RecoveryStep > 0) step = u.Cd.RecoveryStep;
            if (u.Ed != null)
            {
                if (u.Ai != null && u.Ai.RecoveryBase > 0) basev = u.Ai.RecoveryBase;
                if (u.Ai != null && u.Ai.RecoveryStep > 0) step = u.Ai.RecoveryStep;
            }
            return Math.Min(0.95, basev + step * u.BreakAttempts + u.Resolve * Sc.Stress.RecoveryResolveBonusPerWill);
        }

        void AddStress(BattleUnit u, double amount)
        {
            if (amount <= 0 || !u.Alive) return;
            u.Stress += amount;
        }

        void SetBroken(BattleUnit u)
        {
            if (u.Broken) return;
            u.Broken = true; u.BreakAttempts = 0;
            string bk = BreakKindOf(u);
            EmitFx("break", u.Id, null, "shake", "C05050", "sfx_break", null);
            string what =
                bk == "stupor" ? Exp.Loc("застывает в ужасе", "freezes in terror") :
                bk == "aggression" ? Exp.Loc("срывается в агрессию", "snaps into aggression") :
                bk == "misperception" ? Exp.Loc("теряет различение: лица плывут", "loses who-is-who: faces swim") :
                bk == "surrender" ? Exp.Loc("опускает оружие", "lowers the weapon") :
                Exp.Loc("ищет, куда бы сбежать", "looks for a way out");
            Log.Add(Exp.Loc("НАДЛОМ: " + u.Name + " — " + what + ".", "BREAK: " + u.Name + " — " + what + "."));
            if (Rt != null && u.Side == "party")
                Rt.JournalAdd("combat", Exp.Loc("Надлом", "Break"), Exp.Loc(u.Name + ": " + what + ".", u.Name + ": " + what + "."));
            if (bk == "misperception") ShufflePerception();
            foreach (var a in Units) if (a != u && a.Side == u.Side && a.Alive) AddStress(a, Sc.Stress.OnAllyDown * 0.5);
        }

        void ShufflePerception()
        {
            // permute the DISPLAY order of enemies only (§11.4); ids/teams/positions untouched
            var real = new List<BattleUnit>(Enemies);
            var ids = new List<int>();
            for (int i = 0; i < real.Count; i++) ids.Add(i);
            for (int i = ids.Count - 1; i > 0; i--) { int j = _rng.Next(i + 1); int t = ids[i]; ids[i] = ids[j]; ids[j] = t; }
            // occasional duplicate: two visual slots show the same face
            if (ids.Count > 1 && _rng.Chance(40)) ids[_rng.Next(ids.Count)] = ids[_rng.Next(ids.Count)];
            DisplayPermutation = ids;
        }

        public void ClearPerceptionShuffle() { DisplayPermutation = new List<int>(); }

        /// <summary>Which real enemy index the UI should show at visual slot i.</summary>
        public int DisplayedEnemyIndex(int i)
        {
            if (DisplayPermutation == null || DisplayPermutation.Count == 0) return i;
            if (i < 0 || i >= DisplayPermutation.Count) return i;
            return DisplayPermutation[i];
        }

        void SetDown(BattleUnit u, bool byFriendlyFire)
        {
            if (!u.Alive) return;
            if (u.Ch != null)
            {
                bool protag = u.Ch.Id != null && u.Ch.Id.StartsWith("CHAR_vy");
                bool allowDeath = Rt != null && Rt.Balance != null && Rt.Balance.AllowProtagonistDeath;
                u.Hp = protag && !allowDeath ? 1 : 0;
                u.Ch.Hp = u.Hp;
                u.Ch.Down = true;
                u.Down = true;
                double frac = u.HpMax > 0 ? u.Hp / u.HpMax : 0;
                int lightPct = Rt != null && Rt.Balance != null ? Rt.Balance.WoundHpThresholdPct : 25;
                if (frac <= 0.10) Rt.AddStatus(u.Ch, "STATUS_WOUND_SEVERE");
                else if (frac * 100 < lightPct) Rt.AddStatus(u.Ch, "STATUS_WOUND_LIGHT");
            }
            else u.Down = true;
            EmitFx("death", u.Id, null, "darken", "C05050", "sfx_down", null);
            Log.Add(Exp.Loc(u.Name + " выбыл из боя.", u.Name + " is down."));
            foreach (var a in Units) if (a != u && a.Side == u.Side && a.Alive) AddStress(a, Sc.Stress.OnAllyDown);
            CompactSide(u.Side);   // §3.2: the line closes ranks the moment a member falls
        }

        // ---------------- validation (shared by UI and AI) ----------------

        /// <summary>All skills of u with per-skill denial reason (spec §13 skill panel).</summary>
        public List<SkillAvailability> AvailableSkills(string unitId)
        {
            var res = new List<SkillAvailability>();
            var u = Find(unitId);
            if (u == null) return res;
            foreach (var sid in u.Loadout)
            {
                var sk = Lib.Skill(sid);
                var a = new SkillAvailability { SkillId = sid, Skill = sk };
                if (sk == null) { a.Reason = "missing def"; res.Add(a); continue; }
                string reason;
                bool ok = ValidateSkill(u, sk, out reason);
                a.Targets = ok ? LegalTargets(u, sk) : new List<string>();
                if (ok && a.Targets.Count == 0) reason = Exp.Loc("нет целей", "no targets");
                a.Reason = reason;
                res.Add(a);
            }
            return res;
        }

        /// <summary>Gate for the current actor (UI path). Everything cost/position/cooldown/item/condition.</summary>
        bool ValidateSkill(BattleUnit u, SkillDef sk, out string reason)
        {
            reason = null;
            if (u == null || sk == null) { reason = "bad"; return false; }
            if (sk.Passive) { reason = "passive"; return false; }
            if (ActiveUnitId != u.Id) { reason = Exp.Loc("не сейчас активен", "not the active unit"); return false; }
            if (!u.Alive) { reason = Exp.Loc("выбыл", "down"); return false; }
            if (IsFinished) { reason = "ended"; return false; }
            return ValidateSkillRaw(u, sk, out reason);
        }

        bool ValidateSkillRaw(BattleUnit u, SkillDef sk, out string reason)
        {
            reason = null;
            if (sk.Passive) return false;
            if (u.Ap < sk.Od) { reason = Exp.Loc("нужно " + sk.Od + " ОД", "needs " + sk.Od + " ОД"); return false; }
            if (!sk.CasterRanks.Contains(u.Rank)) { reason = Exp.Loc("не с позиции " + Roman(u.Rank), "cannot use from position " + Roman(u.Rank)); return false; }
            if (u.Cooldowns.ContainsKey(sk.Id)) { reason = Exp.Loc("перезарядка " + u.Cooldowns[sk.Id], "cooldown " + u.Cooldowns[sk.Id]); return false; }
            if ((sk.MoveSteps != 0 || sk.MoveToFront) && u.HasBlock("move")) { reason = Exp.Loc("прижат — перемещение невозможно", "pinned — cannot move"); return false; }
            if (!string.IsNullOrEmpty(sk.RequiresItem))
            {
                int have = sk.FromStock ? StockOf(u, sk.RequiresItem) : SharedCount(sk.RequiresItem);
                if (have < sk.ConsumeCount) { reason = Exp.Loc("нет: " + ItemName(sk.RequiresItem), "missing: " + ItemName(sk.RequiresItem)); return false; }
            }
            if (!string.IsNullOrEmpty(sk.Requires))
            {
                if (sk.Requires == "not_broken" && u.Broken) { reason = Exp.Loc("в надломе недоступно", "unavailable while broken"); return false; }
                if (sk.Requires == "broken" && !u.Broken) { reason = Exp.Loc("только в надломе", "only while broken"); return false; }
                if (sk.Requires.StartsWith("hp_below:"))
                {
                    if (double.TryParse(sk.Requires.Substring(9), System.Globalization.NumberStyles.Float, System.Globalization.NumberFormatInfo.InvariantInfo, out double f)
                        && u.HpFrac >= f)
                    { reason = Exp.Loc("нужно здоровье ниже " + (int)(f * 100) + "%", "needs hp below " + (int)(f * 100) + "%"); return false; }
                }
            }
            if (sk.Type == "improvise" && PickImproviseSource(u) == null) { reason = Exp.Loc("нечего перенять", "nothing to borrow"); return false; }
            return true;
        }

        public static string Roman(int rank) { return rank == 1 ? "I" : rank == 2 ? "II" : rank == 3 ? "III" : "IV"; }

        /// <summary>Targets legal for skill `sk` cast by u. Rank 0 in target_ranks = the current front rank.</summary>
        public List<string> LegalTargets(BattleUnit u, SkillDef sk, bool allowAnySide = false)
        {
            var list = new List<string>();
            if (u == null || sk == null) return list;
            if (sk.TargetSide == "self") { if (u.Alive) list.Add(u.Id); return list; }
            string foeSide = u.Side == "party" ? "enemy" : "party";
            foreach (var t in Units)
            {
                if (!t.Alive || t.Id == u.Id) continue;
                bool hostile = t.Side == foeSide;
                bool friendly = t.Side == u.Side;
                bool inPool;
                switch (sk.TargetSide)
                {
                    case "ally":
                    case "ally_all": inPool = friendly; break;
                    case "enemy":
                    case "enemy_all": inPool = hostile || (allowAnySide && friendly); break;
                    case "any": inPool = true; break;
                    default: inPool = hostile; break;
                }
                if (!inPool) continue;
                if (!TargetRankOk(sk, t)) continue;
                if (sk.Requires == "marked_target" && hostile && t.FindStatus("STATUS_MARKED") == null) continue;
                if (sk.HealFlat > 0 && t.Hp >= t.HpMax) continue;
                list.Add(t.Id);
            }
            return list;
        }

        bool TargetRankOk(SkillDef sk, BattleUnit t)
        {
            foreach (int r in sk.TargetRanks)
                if (r == 0 ? FrontRank(t.Side) == t.Rank : r == t.Rank) return true;
            return false;
        }

        bool IsMisreading(BattleUnit u)
            => u.Side == "party" && u.Broken && BreakKindOf(u) == "misperception";

        IEnumerable<BattleUnit> UnitsOf(string side)
        { foreach (var u in Units) if (u.Side == side) yield return u; }

        int StockOf(BattleUnit u, string itemId)
        { int n; return u.Stocks.TryGetValue(itemId, out n) ? n : 0; }

        int SharedCount(string itemId)
        {
            if (Rt == null) return 0;
            foreach (var s in Rt.Inventory) if (s.ItemId == itemId) return s.Count;
            return 0;
        }

        string ItemName(string itemId)
        {
            var el = Rt != null ? Rt.Lib : null;
            ItemDef d;
            if (el != null && el.Items.TryGetValue(itemId, out d)) return Exp.Loc(d.NameRu, d.NameEn);
            return itemId;
        }

        SkillDef PickImproviseSource(BattleUnit u)
        {
            // §5.4 stub: borrow a random ally's equipped attack skill (ownership data preserved in SkillDef)
            var cands = new List<SkillDef>();
            foreach (var a in Units)
            {
                if (a == u || a.Side != u.Side || !a.Alive) continue;
                foreach (var sid in a.Loadout)
                {
                    var sk = Lib.Skill(sid);
                    if (sk != null && !sk.Passive && (sk.DmgDice > 0 || sk.DmgFlat > 0)) cands.Add(sk);
                }
            }
            return cands.Count == 0 ? null : cands[_rng.Next(cands.Count)];
        }

        // ---------------- preview (pure) ----------------

        public sealed class PreviewInfo
        {
            public bool Ok;
            public string Reason;
            public int Cost;
            public List<string> Hits = new List<string>();
            public double HitChance;          // vs the first target, %
            public double CritChance;         // %
            public double DmgAvg, DmgMin, DmgMax;
        }

        public PreviewInfo Preview(string unitId, string skillId, List<string> targets)
        {
            var p = new PreviewInfo();
            var u = Find(unitId);
            var sk = Lib.Skill(skillId);
            if (u == null || sk == null) { p.Reason = "bad"; return p; }
            string reason;
            if (!ValidateSkill(u, sk, out reason)) { p.Reason = reason; return p; }
            var eff = EffectiveSkill(u, sk);
            var hits = ResolveTargets(u, eff, targets);
            if (hits.Count == 0) { p.Reason = Exp.Loc("нет целей", "no targets"); return p; }
            p.Ok = true; p.Cost = sk.Od; p.Hits = hits;
            var t0 = Find(hits[0]);
            if (t0 == null) return p;
            if (eff.HealFlat > 0) { p.DmgAvg = eff.HealFlat; return p; }
            if (eff.DmgDice > 0 || eff.DmgFlat > 0 || eff.DmgAtkScale != 0)
            {
                p.HitChance = HitChanceVs(u, eff, t0);
                p.CritChance = Math.Max(0, Math.Min(35, (2 + eff.CritBonus) / 20.0 * 100.0));
                double core = eff.DmgFlat + eff.DmgAtkScale * (u.AtkNow + eff.HitBonus * 0) + u.DmgMod + u.DamageAdd - eff.DmgDefScale * t0.DefNow;
                p.DmgAvg = Math.Max(eff.MinDamage, Math.Round(core + eff.DmgDice * 3.5));
                p.DmgMin = Math.Max(eff.MinDamage, Math.Round(core + eff.DmgDice * 1));
                p.DmgMax = Math.Max(eff.MinDamage, Math.Round(core + eff.DmgDice * 6));
            }
            return p;
        }

        SkillDef EffectiveSkill(BattleUnit u, SkillDef sk)
        {
            if (sk.Type != "improvise") return sk;
            var src = PickImproviseSource(u);
            return src != null ? src : sk;
        }

        double HitChanceVs(BattleUnit att, SkillDef sk, BattleUnit tgt)
        {
            double need = 3 + tgt.AgiNow / 2.0 - tgt.DefNow / 4.0;
            double bonus = att.AgiNow / 3.0 + att.Accuracy + sk.HitBonus + att.HitMod + ObserverBonus(att, tgt) + MomentBonus(att, tgt);
            double lo = Math.Ceiling(need - bonus);
            double p = (6 - Math.Max(1, Math.Min(6, lo)) + 1) / 6.0;
            return Math.Max(10, Math.Min(95, p * 100));
        }

        /// <summary>Final target list (primary + area expansion). Empty = none.</summary>
        List<string> ResolveTargets(BattleUnit u, SkillDef sk, List<string> chosen)
        {
            if (sk.TargetSide == "self") return new List<string> { u.Id };
            var legal = new HashSet<string>(LegalTargets(u, sk, sk.TargetSide == "any"));
            var prim = new List<string>();
            if (chosen != null)
                foreach (var cid in chosen)
                {
                    if (prim.Count >= sk.MaxTargets) break;
                    if (legal.Contains(cid) && !prim.Contains(cid)) prim.Add(cid);
                }
            if (prim.Count == 0)
                foreach (var lid in legal)
                {
                    if (prim.Count >= (sk.TargetSide.EndsWith("_all") ? legal.Count : sk.MaxTargets)) break;
                    if (!prim.Contains(lid)) prim.Add(lid);
                }
            if (prim.Count == 0) return prim;
            if (sk.RadiusRanks > 0 && sk.MaxTargets > 1)
            {
                var spread = new List<string>(prim);
                foreach (var pid in prim)
                {
                    var pt = Find(pid);
                    if (pt == null) continue;
                    foreach (var t in UnitsOf(pt.Side))
                    {
                        if (spread.Count >= sk.MaxTargets) break;
                        if (!t.Alive || spread.Contains(t.Id)) continue;
                        if (Math.Abs(t.Rank - pt.Rank) <= sk.RadiusRanks) spread.Add(t.Id);
                    }
                }
                return spread;
            }
            return prim;
        }

        // ---------------- commit: the ONLY place ОД/items/cooldowns are spent ----------------

        public bool CommitSkill(string unitId, string skillId, List<string> targets)
        {
            var u = Find(unitId);
            var sk0 = Lib.Skill(skillId);
            if (u == null || sk0 == null || IsFinished) return false;
            string reason;
            if (!ValidateSkill(u, sk0, out reason)) { Log.Add(Exp.Loc("Отказ: " + reason, "Denied: " + reason)); return false; }
            var sk = EffectiveSkill(u, sk0);
            var hits = ResolveTargets(u, sk, targets);
            if (hits.Count == 0) { Log.Add(Exp.Loc("Отказ: нет целей", "Denied: no targets")); return false; }

            // §11.4 ГГ misperception: ONE recognition check per hostile action; real state untouched
            string foeSide = u.Side == "party" ? "enemy" : "party";
            bool hostile = false;
            foreach (var hid in hits) { var h = Find(hid); if (h != null && h.Side == foeSide) { hostile = true; break; } }
            bool redirected = false;
            if (IsMisreading(u) && hostile)
            {
                double dc = Math.Max(0.1, 0.55 - 0.05 * u.Resolve);
                if (_rng.NextDouble() < dc)
                {
                    hits = RedreadTargets(u, sk, hits);
                    redirected = true;
                    Log.Add(Exp.Loc(u.Name + " промахивается взглядом: удар уходит по своим.", u.Name + " misreads the field: the strike lands on friendly lines."));
                    if (Rt != null) Rt.JournalAdd("combat", Exp.Loc("Надлом", "Break"), Exp.Loc(u.Name + " перепутал фигуры в дыму и ударил своих.", u.Name + " mixed up shapes in the smoke and struck allies."));
                }
            }

            // spend — validated above, happens once per commit (§3.3)
            u.Ap -= sk0.Od;
            if (sk0.Cooldown > 0) u.Cooldowns[sk0.Id] = sk0.Cooldown;
            if (!string.IsNullOrEmpty(sk0.RequiresItem) && sk0.Consumes) ConsumeItem(u, sk0);
            _token++;
            UiPhase = "idle"; UiSkillId = null; UiTargets.Clear();

            EmitFx("skill", u.Id, hits.Count > 0 ? hits[0] : null, sk.Visual, sk.VisualColor, sk.Sfx, sk.AnimEvent);
            Log.Add(Exp.Loc(u.Name + " применяет: " + Exp.Loc(sk.NameRu, sk.NameEn) + (redirected ? " — ПО СВОИМ!" : ""),
                            u.Name + " uses: " + Exp.Loc(sk.NameEn, sk.NameRu) + (redirected ? " — FRIENDS!" : "")));

            // movement baked into the skill (Рывок): all-or-none, refund on impossible destination (§6.2)
            if (sk0.MoveToFront || sk0.MoveSteps != 0)
            {
                string moveErr;
                int dest = TargetRankAfterMove(u, sk0, out moveErr);
                if (dest < 0)
                {
                    u.Ap += sk0.Od;
                    u.Cooldowns.Remove(sk0.Id);
                    if (!string.IsNullOrEmpty(sk0.RequiresItem) && sk0.Consumes) RefundItem(u, sk0);
                    Log.Add(Exp.Loc("Отказ: " + moveErr + " — навык не использован, ОД возвращены", "Refused: " + moveErr + " — skill not used, ОД refunded"));
                    _token++;
                    return false;
                }
                if (dest != u.Rank) ApplyRankMove(u, dest, sk0.MoveSwap);
            }
            if (sk0.Type == "improvise")
                Log.Add(Exp.Loc("Импровизация: перенят приём союзника (заглушка до системы обучения).",
                                "Improvisation: borrowed an ally's technique (stub until the learning system)."));

            foreach (var hid in hits)
            {
                var t = Find(hid);
                if (t == null || !t.Alive) continue;
                bool friendly = t.Side == u.Side;
                if (sk.HealFlat > 0 && !friendly) sk = EffectiveSkill(u, sk0); // no-op guard
                if (sk.HealFlat > 0 && (sk.TargetSide == "ally" || sk.TargetSide == "ally_all" || friendly && sk.TargetSide != "any"))
                { Heal(u, t, sk); ApplyExtras(u, t, sk, null, false); continue; }
                if (sk.HealFlat > 0 && sk.TargetSide == "self") { Heal(u, t, sk); continue; }
                if (sk.DmgDice > 0 || sk.DmgFlat > 0 || sk.DmgAtkScale != 0)
                { Strike(u, t, sk, redirected || (friendly && sk0.Type != "heal")); continue; }
                ApplyExtras(u, t, sk, null, false);
            }
            if (sk.TargetSide == "self") ApplyExtras(u, u, sk, null, false);
            CheckEnd();
            return true;
        }

        int TargetRankAfterMove(BattleUnit u, SkillDef sk, out string err)
        {
            err = null;
            if (u.HasBlock("move")) { err = Exp.Loc("прижат — перемещение невозможно", "pinned — cannot move"); return -1; }
            int dest = sk.MoveToFront ? 1 : Math.Max(1, Math.Min(Sc.Ranks, u.Rank + sk.MoveSteps));
            var occ = Occupied(u.Side, dest);
            if (occ == u) occ = null;
            if (occ != null && !sk.MoveSwap) { err = Exp.Loc("позиция " + Roman(dest) + " занята", "position " + Roman(dest) + " is occupied"); return -1; }
            return dest;
        }

        void ApplyRankMove(BattleUnit u, int dest, bool swap)
        {
            var occ = Occupied(u.Side, dest);
            int from = u.Rank;
            if (occ != null && swap && occ != u)
            {
                occ.Rank = from;
                EmitFx("move", occ.Id, null, "shift", "8FA1B3", "sfx_move", null);
            }
            u.Rank = dest;
            // §3.2: the line is gapless after EVERY rank change. A voluntary step into an empty
            // rank beyond the last live member collapses straight back (CompactSide is identity
            // when the set is already {1..n}), so save/load never has to invent a reshuffle.
            CompactSide(u.Side);
            EmitFx("move", u.Id, null, "shift", null, "sfx_move", null);
            Log.Add(Exp.Loc(u.Name + ": " + Roman(from) + "→" + Roman(u.Rank), u.Name + ": " + Roman(from) + "→" + Roman(u.Rank)));
        }

        bool ConsumeItem(BattleUnit u, SkillDef sk)
        {
            string iid = sk.RequiresItem;
            int cnt = sk.ConsumeCount;
            if (sk.FromStock)
            {
                if (StockOf(u, iid) < cnt) return false;
                u.Stocks[iid] -= cnt;
                if (u.Stocks[iid] <= 0) u.Stocks.Remove(iid);
            }
            else
            {
                if (Rt == null || SharedCount(iid) < cnt) return false;
                foreach (var s in Rt.Inventory)
                    if (s.ItemId == iid) { s.Count -= cnt; if (s.Count <= 0) Rt.Inventory.Remove(s); break; }
            }
            EmitFx("item", u.Id, null, "highlight", "FFD166", "sfx_item_use", null);
            return true;
        }

        void RefundItem(BattleUnit u, SkillDef sk)
        {
            string iid = sk.RequiresItem;
            int cnt = sk.ConsumeCount;
            if (sk.FromStock)
            {
                int have; u.Stocks.TryGetValue(iid, out have);
                u.Stocks[iid] = have + cnt;
            }
            else if (Rt != null)
            {
                foreach (var s in Rt.Inventory) if (s.ItemId == iid) { s.Count += cnt; return; }
                ItemDef def = null;
                var el = Rt.Lib;
                if (el != null) el.Items.TryGetValue(iid, out def);
                Rt.Inventory.Add(new ExpItemStack { ItemId = iid, Def = def, Count = cnt });
            }
        }

        List<string> RedreadTargets(BattleUnit u, SkillDef sk, List<string> intended)
        {
            // misread hit: single -> a suitable ally; area -> an ally-side band around the front
            var allies = new List<BattleUnit>();
            foreach (var a in UnitsOf(u.Side)) if (a.Alive && a != u) allies.Add(a);
            if (allies.Count == 0) return intended;
            var res = new List<string>();
            if (sk.MaxTargets <= 1 && !sk.TargetSide.EndsWith("_all"))
                res.Add(allies[_rng.Next(allies.Count)].Id);
            else
            {
                int band = FrontRank(u.Side);
                foreach (var a in allies)
                {
                    if (res.Count >= sk.MaxTargets) break;
                    if (Math.Abs(a.Rank - band) <= Math.Max(1, sk.RadiusRanks)) res.Add(a.Id);
                }
                if (res.Count == 0) res.Add(allies[0].Id);
            }
            return res;
        }

        // ---------------- attack resolution ----------------

        bool Strike(BattleUnit att, BattleUnit tgt, SkillDef sk, bool struckFriend)
        {
            double need = 3 + tgt.AgiNow / 2.0 - tgt.DefNow / 4.0;
            double bonus = att.AgiNow / 3.0 + att.Accuracy + sk.HitBonus + att.HitMod + ObserverBonus(att, tgt) + MomentBonus(att, tgt);
            double roll = _rng.Next(1, 6) + bonus;
            bool hit = roll >= need;
            bool crit = hit && _rng.Next(1, 20) <= CritWindow(sk, att);
            ConsumeMoment(att, tgt); ConsumeObserver(att, tgt);
            if (!hit)
            {
                AddStress(att, Sc.Stress.OnMiss);
                EmitFx("miss", tgt.Id, att.Id, "shift", "8FA1B3", "sfx_miss", null);
                Log.Add(Exp.Loc(att.Name + " — мимо по " + tgt.Name + ".", att.Name + " missed " + tgt.Name + "."));
                return false;
            }
            double impetus = att.ImpetusReady && sk.DamageType == "physical" && !struckFriend ? Param(att.Passive, "dmg_bonus", 2) : 0;
            double baseDmg = sk.DmgFlat + _rng.Next(1, 6) * sk.DmgDice + sk.DmgAtkScale * att.AtkNow + att.DmgMod + att.DamageAdd + impetus
                           - sk.DmgDefScale * tgt.DefNow * (tgt.HasBlock("act") ? 0.5 : 1.0) - Vulnerability(tgt);
            double dmg = Math.Max(sk.MinDamage, Math.Round(baseDmg * (crit ? sk.CritMult : 1.0) * (struckFriend ? 0.8 : 1.0)));
            DealDirect(att, tgt, dmg, sk, struckFriend, crit);
            if (impetus > 0) { att.ImpetusReady = false; Log.Add(Exp.Loc("Напор сгорел в ударе.", "Impetus burned into the blow.")); }
            return true;
        }

        int CritWindow(SkillDef sk, BattleUnit att)
        {
            // d20 <= window: base 2 (~10%), config bonuses, cap 6 (~30%)
            int w = 2 + (int)Math.Round(sk.CritBonus) + (int)Math.Round(att.Mod("crit"));
            return Math.Min(6, Math.Max(0, w));
        }

        double Vulnerability(BattleUnit t)
        {
            var v = t.FindStatus("STATUS_VULNERABLE");
            return v != null ? 1 + v.Power : 0;
        }

        double MomentBonus(BattleUnit att, BattleUnit tgt)
            => tgt != null && tgt.Side != att.Side && tgt.MomentAmmo > 0 ? Param("SK_VY_USE_MOMENT", "hit_bonus", 2) + 1 : 0;

        /// <summary>ГГ «Наблюдательность»: if an ally's next hit on this enemy is armed, it is truer (§5.5).</summary>
        double ObserverBonus(BattleUnit att, BattleUnit tgt)
        {
            if (att.Side != "party" || tgt == null || tgt.Side != "enemy") return 0;
            foreach (var vy in Units)
                if (vy.Passive == "SK_VY_PASSIVE_OBSERVE" && vy.Alive && vy.ObserverArmed.Contains(tgt.Id))
                    return Param(vy.Passive, "hit_bonus", 2);
            return 0;
        }

        void ConsumeMoment(BattleUnit att, BattleUnit tgt)
        {
            if (tgt != null && tgt.Side != att.Side && tgt.MomentAmmo > 0) tgt.MomentAmmo--;
        }

        void ConsumeObserver(BattleUnit att, BattleUnit tgt)
        {
            foreach (var vy in Units)
                if (vy.Passive == "SK_VY_PASSIVE_OBSERVE" && vy != att && vy.Side == att.Side && vy.ObserverArmed.Contains(tgt.Id))
                { vy.ObserverArmed.Remove(tgt.Id); break; }
        }

        void DealDirect(BattleUnit att, BattleUnit tgt, double dmg, SkillDef sk, bool struckFriend, bool crit)
        {
            tgt.Hp -= dmg;
            if (tgt.Ch != null) tgt.Ch.Hp = Math.Max(0, tgt.Ch.Hp - dmg);
            EmitFx(crit ? "crit" : "hit", att.Id, tgt.Id, crit ? "shake" : "flash", crit ? "FFD166" : (struckFriend ? "C05050" : "E0736B"),
                   crit ? "sfx_crit" : "sfx_hit", sk.AnimEvent);
            Log.Add(Exp.Loc(att.Name + " → " + tgt.Name + ": " + Fmt(dmg) + (crit ? " КРИТ" : "") + (struckFriend ? " (СВОЙ УДАР)" : "") + " [" + Exp.Loc("осталось", "left") + " " + Fmt(Math.Max(0, tgt.Hp)) + "]",
                            att.Name + " → " + tgt.Name + ": " + Fmt(dmg) + (crit ? " CRIT" : "") + (struckFriend ? " (FRIENDLY FIRE)" : "") + " [" + Fmt(Math.Max(0, tgt.Hp)) + " left]"));
            AddStress(tgt, Sc.Stress.OnDamagePerPoint * dmg);
            if (crit) AddStress(tgt, Sc.Stress.OnCritTaken);
            // passives feed on DIRECT PHYSICAL hostile damage only (no DoT / friendly / miss / defense)
            if (!struckFriend && sk.DamageType == "physical" && att.Side != tgt.Side)
            {
                UpdateVyObserver(att, tgt);
                UpdateIraImpetus(att);
            }
            ApplyExtras(att, tgt, sk, dmg, crit);
            if (tgt.Hp <= 0) SetDown(tgt, struckFriend);
        }

        void UpdateVyObserver(BattleUnit att, BattleUnit tgt)
        {
            if (att.Passive != "SK_VY_PASSIVE_OBSERVE") return;
            if (att.Observed.Contains(tgt.Id)) return;
            att.Observed.Add(tgt.Id);
            att.ObserverArmed.Add(tgt.Id);
            EmitFx("status", att.Id, tgt.Id, "highlight", "8FD694", null, null);
            Log.Add(Exp.Loc("Наблюдательность: цель изучена — следующий союзный удар точнее.",
                            "Observation: target studied — the ally's next hit is truer."));
        }

        void UpdateIraImpetus(BattleUnit att)
        {
            if (att.Passive != "SK_IRA_PASSIVE_IMPETUS" || att.ImpetusReady) return;
            att.ImpetusStack++;
            if (att.ImpetusStack >= (int)Param(att.Passive, "stacks", 3))
            {
                att.ImpetusStack = 0;
                att.ImpetusReady = true;
                EmitFx("status", att.Id, null, "highlight", "E0736B", "sfx_impetus", null);
                Log.Add(Exp.Loc("Напор: следующий удар Ирены сильнее.", "Impetus: Irena's next blow lands harder."));
            }
        }

        void Heal(BattleUnit att, BattleUnit t, SkillDef sk)
        {
            double before = t.Hp;
            t.Hp = Math.Min(t.HpMax, t.Hp + sk.HealFlat);
            if (t.Ch != null) t.Ch.Hp = t.Hp;
            EmitFx("status", att.Id, t.Id, "highlight", "8FD694", "sfx_heal", null);
            Log.Add(Exp.Loc(att.Name + " лечит " + t.Name + ": +" + Fmt(t.Hp - before), att.Name + " heals " + t.Name + ": +" + Fmt(t.Hp - before)));
            if (t.FindStatus("STATUS_BLEED") != null && t.Hp - before >= 4) RemoveStatus(t, "STATUS_BLEED");
        }

        void ApplyExtras(BattleUnit att, BattleUnit tgt, SkillDef sk, double? dealtDmg, bool crit)
        {
            foreach (var ef in sk.Effects)
            {
                double chance = ef.Chance;
                // Глория «Находчивость»: bonus to EXTRA EFFECT chances of her devices, not free items
                if (att.Passive == "SK_GLO_PASSIVE_WITS" && (sk.SourcePerson == att.RefId || sk.FromStock))
                    chance *= 1 + Param(att.Passive, "effect_mul", 0.25);
                if (dealtDmg.HasValue && crit) chance += 0.15;
                chance = Math.Min(0.95, chance);
                var def = Def(ef.Status);
                if (def == null) { LoadError("status def not found: " + ef.Status); continue; }
                if (ef.On == "all_allies")
                {
                    foreach (var a in UnitsOf(att.Side)) if (a.Alive && _rng.NextDouble() < chance) AddStatus(a, ef.Status, att.Id, sk.Id, ef.Rounds, ef.Power);
                    continue;
                }
                if (ef.On == "all_enemies")
                {
                    string foe = att.Side == "party" ? "enemy" : "party";
                    foreach (var a in UnitsOf(foe)) if (a.Alive && _rng.NextDouble() < chance) AddStatus(a, ef.Status, att.Id, sk.Id, ef.Rounds, ef.Power);
                    continue;
                }
                var who = ef.On == "self" ? att : tgt;
                if (who == null) continue;
                if (_rng.NextDouble() < chance)
                {
                    AddStatus(who, ef.Status, att.Id, sk.Id, ef.Rounds, ef.Power);
                    Log.Add(Exp.Loc(who.Name + ": " + StatusName(ef.Status), who.Name + ": " + StatusName(ef.Status)));
                }
                if (ef.On != "self" && tgt != null && tgt.Alive && sk.PushChance > 0 && _rng.NextDouble() < Math.Min(0.95, sk.PushChance))
                    PushBack(att, tgt);
            }
            if (sk.PushChance > 0 && sk.Effects.Count == 0 && tgt != null && tgt.Alive && tgt.Side != att.Side && _rng.NextDouble() < Math.Min(0.95, sk.PushChance))
                PushBack(att, tgt);
            // «Использовать момент»: arm the marked enemy so allies' next hits on it are stronger
            double moment;
            if (sk.Params != null && sk.Params.TryGetValue("moment_vs_target", out moment) && tgt != null && tgt.Side != att.Side)
            {
                tgt.MomentAmmo += (int)moment;
                Log.Add(Exp.Loc("Цель отмечена моментом: следующий союзный удар по ней опаснее.",
                                "Moment marked: the ally's next hit on this target will bite harder."));
            }
        }

        void PushBack(BattleUnit att, BattleUnit tgt)
        {
            int back = tgt.Rank + 1;
            if (back <= Sc.Ranks && Occupied(tgt.Side, back) == null)
            {
                tgt.Rank = back;
                EmitFx("move", att.Id, tgt.Id, "shift", "8FA1B3", "sfx_push", null);
                Log.Add(Exp.Loc(tgt.Name + " отброшен на " + Roman(back), tgt.Name + " pushed back to " + Roman(back)));
            }
        }

        double Param(string skillId, string key, double def)
        {
            var s = Lib != null ? Lib.Skill(skillId) : null;
            double v;
            if (s != null && s.Params != null && s.Params.TryGetValue(key, out v)) return v;
            return def;
        }

        string StatusName(string id)
        { var d = Def(id); return d != null ? Exp.Loc(d.NameRu, d.NameEn) : id; }

        static string Fmt(double d)
        { return d == Math.Floor(d) ? ((int)d).ToString() : d.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture); }

        // ---------------- simple actions ----------------

        /// <summary>Shift the active party unit by `delta` ranks; 1 ОД per rank (§3.2).</summary>
        public bool CommitMoveRank(string unitId, int delta)
        {
            var u = Find(unitId);
            if (u == null || IsFinished || ActiveUnitId != u.Id) return false;
            if (u.Side != "party") return false;
            if (u.Ap < Sc.MoveOd) { Log.Add(Exp.Loc("Не хватает ОД на перемещение", "Not enough ОД to move")); return false; }
            if (u.HasBlock("move")) { Log.Add(Exp.Loc(u.Name + " прижат — смещаться нельзя", u.Name + " is pinned — cannot shift")); return false; }
            int dest = u.Rank + delta;
            if (dest < 1 || dest > Sc.Ranks) { Log.Add(Exp.Loc("За пределами строя", "Outside the line")); return false; }
            var occ = Occupied("party", dest);
            if (occ == null && dest > LiveOnSide("party"))
            {
                Log.Add(Exp.Loc("Дальше конца уплотнённого строя некуда", "No room beyond the dense line end"));
                return false;
            }
            if (occ != null)
            {
                // §3.7/§10.6: an adjacent ally can be traded places with — same 1 ОД,
                // only a pinned ally blocks the exchange.
                if (occ.HasBlock("move")) { Log.Add(Exp.Loc("Союзник на " + Roman(dest) + " прижат — обмен невозможен", "Ally at " + Roman(dest) + " is pinned — cannot swap")); return false; }
                u.Ap -= Sc.MoveOd;
                ApplyRankMove(u, dest, true);
                _token++; UiPhase = "idle"; UiSkillId = null; UiTargets.Clear();
                return true;
            }
            u.Ap -= Sc.MoveOd;
            ApplyRankMove(u, dest, false);
            _token++; UiPhase = "idle"; UiSkillId = null; UiTargets.Clear();
            return true;
        }

        // ---- §1.3 (UI-спека 07.12): «Позиция» = выбор союзника, а не слепой сдвиг ----

        /// <summary>One swap candidate for the move picker: an adjacent party member and
        /// whether the exchange is currently legal. Blocked neighbours stay in the list with
        /// a human reason — the UI must explain, not silently grey them out.</summary>
        public sealed class MoveOption
        {
            public BattleUnit Ally;
            public bool Ok;
            public string Reason;       // null when Ok
        }

        /// <summary>Adjacent allies offered for a position swap. whyNone explains the case
        /// where there is nothing to offer at all (pinned self, no ОД, lonely line).</summary>
        public List<MoveOption> MoveOptions(string unitId, out string whyNone)
        {
            whyNone = null;
            var list = new List<MoveOption>();
            var u = Find(unitId);
            if (u == null || IsFinished || ActiveUnitId != u.Id || u.Side != "party" || !u.Alive)
            { whyNone = Exp.Loc("Сейчас не ваш ход", "Not your activation"); return list; }
            if (u.Ap < Sc.MoveOd)
            { whyNone = Exp.Loc("Нужно " + Sc.MoveOd + " ОД на перестроение", "Needs " + Sc.MoveOd + " ОД to reposition"); return list; }
            if (u.HasBlock("move"))
            { whyNone = Exp.Loc(u.Name + " прижат — смещаться нельзя", u.Name + " is pinned — cannot move"); return list; }
            foreach (int r in new[] { u.Rank - 1, u.Rank + 1 })
            {
                if (r < 1 || r > Sc.Ranks) continue;
                var a = Occupied("party", r);
                if (a == null || !a.Alive) continue;     // dense line (§3.2): no empty neighbours to offer
                var opt = new MoveOption { Ally = a };
                if (a.HasBlock("move"))
                { opt.Reason = Exp.Loc("Союзник на " + Roman(r) + " прижат — обмен невозможен", "Ally at " + Roman(r) + " is pinned — cannot swap"); }
                else opt.Ok = true;
                list.Add(opt);
            }
            if (list.Count == 0)
                whyNone = Exp.Loc("Рядом нет союзника, с которым можно поменяться", "No adjacent ally to trade places with");
            return list;
        }

        /// <summary>Swap ranks with a chosen adjacent ally. ОД is spent only on success;
        /// a refused exchange leaves Ap, ranks and logs an explanation (§1.3.7/1.3.8).</summary>
        public bool CommitMoveWith(string unitId, string allyId)
        {
            var u = Find(unitId); var a = Find(allyId);
            if (u == null || a == null || u.Side != "party" || a.Side != "party") return false;
            var opts = MoveOptions(unitId, out string whyNone);
            MoveOption pick = null;
            foreach (var o in opts) if (o.Ally.Id == a.Id) { pick = o; break; }
            if (pick == null)
            {
                Log.Add(whyNone ?? Exp.Loc("Обмен невозможен", "Cannot swap"));
                return false;
            }
            if (!pick.Ok)
            {
                Log.Add(pick.Reason);
                return false;
            }
            u.Ap -= Sc.MoveOd;
            ApplyRankMove(u, a.Rank, true);   // occupied destination → the two trade places
            _token++; UiPhase = "idle"; UiSkillId = null; UiTargets.Clear();
            return true;
        }

        /// <summary>Standalone inventory use (§12): item_od ОД, shared party inventory,
        /// UsableInCombat only, spent on commit only; effects route through the expedition effect engine.</summary>
        public bool CommitUseItem(string unitId, string itemId, string targetUnitId)
        {
            var u = Find(unitId);
            if (u == null || IsFinished || ActiveUnitId != u.Id || u.Ap < Sc.ItemOd) return false;
            if (Rt == null) return false;
            ExpItemStack stack = null;
            foreach (var s in Rt.Inventory) if (s.ItemId == itemId && s.Count > 0) { stack = s; break; }
            if (stack == null || stack.Def == null || !stack.Def.UsableInCombat) return false;
            var t = Find(targetUnitId) ?? u;
            u.Ap -= Sc.ItemOd;
            _token++;
            UiPhase = "idle"; UiSkillId = null; UiTargets.Clear();
            EmitFx("item", u.Id, t.Id, "highlight", stack.Def.IconColor, "sfx_item_use", null);
            Log.Add(Exp.Loc(u.Name + " использует " + Exp.Loc(stack.Def.NameRu, stack.Def.NameEn) + ".", u.Name + " uses " + Exp.Loc(stack.Def.NameEn, stack.Def.NameRu) + "."));
            if (t.Ch != null)
            {
                Rt.ApplyEffects(stack.Def.UseEffects, new Outcome(), t.Ch, null, null);
                t.Hp = Math.Max(0, t.Ch.Hp);
                if (u.Ch != null && u != t) { /* shared inventory: no actor-side surprise */ }
            }
            else
            {
                foreach (var e in stack.Def.UseEffects ?? new List<Effect>())
                    if (e.Kind == "hp") t.Hp = Math.Min(t.HpMax, t.Hp + e.Amount);
            }
            stack.Count--;
            if (stack.Count <= 0) Rt.Inventory.Remove(stack);
            CheckEnd();
            return true;
        }

        /// <summary>Ends the activation: remaining ОД burn, status durations tick down.</summary>
        public void EndActivation(string unitId)
        {
            var u = Find(unitId);
            if (u == null) { AdvanceToNextActor(); return; }
            if (u.Side == "party" && ActiveUnitId != u.Id) return;   // not this unit's activation
            if (IsFinished) return;
            if (ActiveUnitId != u.Id) return;
            EndActivationInternal(u);
            if (!IsFinished) { QueuePos++; AdvanceToNextActor(); }
        }

        void EndActivationInternal(BattleUnit u)
        {
            u.Ap = 0;
            var keep = new List<BattleStatusInstance>();
            foreach (var s in u.Statuses) { s.ActivationsLeft--; if (s.ActivationsLeft > 0) keep.Add(s); }
            u.Statuses = keep;
            RefreshBlocks(u);
            if (!u.Broken && u.Stress > 0)
            {
                double decay = Sc.Stress.DecayPerActivation;
                if (u.Ed != null && u.Ai != null) decay = u.Ai.StressDecayPerActivation;
                u.Stress = Math.Max(0, u.Stress - decay);
            }
            ActiveUnitId = null;
            _token++;
            CheckEnd();
        }

        // ---------------- retreat ----------------

        public bool AttemptRetreat()
        {
            if (IsFinished || !Sc.AllowRetreat) return false;
            int bestAgi = 0;
            foreach (var u in Party) if (u.Alive) bestAgi = Math.Max(bestAgi, (int)Math.Round(u.AgiNow));
            int roll = _rng.Next(1, 6) + bestAgi / 2;
            if (roll >= Sc.RetreatDifficulty)
            {
                Log.Add(Exp.Loc("Отход удался — группа уходит с линии огня.", "Clean break — the group slips out of the fire lane."));
                foreach (var u in Party) if (u.Alive) { u.Escaped = true; if (u.Ch != null) u.Ch.Hp = Math.Max(0, u.Hp); }
                Status = "retreat";
                OnEnd();
                return true;
            }
            Log.Add(Exp.Loc("Отход не удался: выстрелы накрывают отход.", "Break failed: shots cover your retreat."));
            foreach (var e in Enemies)
            {
                if (!e.Alive) continue;
                var tgt = NearestParty(e);
                if (tgt == null) break;
                var sk = FirstAttackSkill(e);
                if (sk != null) Strike(e, tgt, sk, false);
            }
            CheckEnd();
            return false;
        }

        BattleUnit NearestParty(BattleUnit from)
        {
            BattleUnit best = null; int bd = int.MaxValue;
            foreach (var p in Party)
            {
                if (!p.Alive) continue;
                int d = p.Rank + from.Rank;
                if (d < bd) { bd = d; best = p; }
            }
            return best;
        }

        SkillDef FirstAttackSkill(BattleUnit u)
        {
            foreach (var sid in u.Loadout)
            {
                var s = Lib.Skill(sid);
                if (s != null && !s.Passive && (s.DmgDice > 0 || s.DmgFlat > 0) && s.TargetSide == "enemy") return s;
            }
            return null;
        }

        // ---------------- win / lose ----------------

        bool AllDown(string side)
        {
            foreach (var u in UnitsOf(side)) if (u.Alive) return false;
            return true;
        }

        bool FoesRouted()
        {
            bool any = false;
            foreach (var u in UnitsOf("enemy")) { if (u.Alive) return false; any = true; }
            return any;
        }

        public bool CheckEnd()
        {
            if (IsFinished) return true;
            if (Sc.WinCondition == "survive")
            {
                if (AllDown("party")) { Status = "defeat"; OnEnd(); return true; }
                if (Round > Sc.RoundLimit) { Status = ObjectiveMet ? "victory" : "stalemate"; OnEnd(); return true; }
                return false;
            }
            if (FoesRouted()) { Status = "victory"; OnEnd(); return true; }
            if (AllDown("party")) { Status = "defeat"; OnEnd(); return true; }
            if (Round > Sc.RoundLimit)
            {
                if (Sc.Tiebreak == "attrition")
                {
                    double pf = 0, ef = 0; int pn = 0, en = 0;
                    foreach (var u in Party) { pn++; pf += u.HpFrac; }
                    foreach (var u in Enemies) { en++; ef += u.HpFrac; }
                    double a = pn > 0 ? pf / pn : 0, b = en > 0 ? ef / en : 0;
                    Status = a > b + 0.15 ? "victory" : b > a + 0.15 ? "defeat" : "stalemate";
                }
                else Status = "stalemate";
                OnEnd(); return true;
            }
            return false;
        }

        void OnEnd()
        {
            EmitFx("end", null, null, "darken", null, "sfx_battle_end", null);
            Log.Add(Status == "victory" ? Exp.Loc("ПОБЕДА", "VICTORY") :
                    Status == "defeat" ? Exp.Loc("ПОРАЖЕНИЕ", "DEFEAT") :
                    Status == "retreat" ? Exp.Loc("ОТХОД", "WITHDRAWN") : Exp.Loc("БОЙ ОСТАНОВЛЕН", "STANDSTILL"));
            ClearPerceptionShuffle();
            // надлом aftermath rides out of the battle on the shared model (§16)
            foreach (var u in Party) if (u.Broken && u.Ch != null) u.Stress = Math.Max(u.Stress, BreakThreshold(u) * 0.75);
            // §16/§17: personal stocks and residual stress persist through the meta layer
            foreach (var u in Party)
            {
                if (u.Ch == null) continue;
                Resonance.State.GameStateMeta.SetStocks(u.Ch.Id, u.Stocks);
                Resonance.State.GameStateMeta.SetStress(u.Ch.Id, u.Stress);
            }
            ActiveUnitId = null;
        }

        // ---------------- AI: enemies + broken-ally aggression ----------------

        void RunAiTurn(BattleUnit u)
        {
            if (u == null || !u.Alive || IsFinished) return;
            bool allyDriven = u.Side == "party";     // aggression mode
            string foeSide = u.Side == "party" ? "enemy" : "party";

            // panic flow: flee to the back rank, vanish; yield if trapped (archetype + break)
            bool forcedFlee = u.Broken && BreakKindOf(u) == "flee";
            bool lowFlee = u.Ed != null && u.Ed.CanFlee && u.Ai != null && u.Ai.FleeHpFrac > 0 && u.HpFrac <= u.Ai.FleeHpFrac;
            if (forcedFlee || lowFlee)
            {
                // §3.2: the rear of the line is the last OCCUPIED rank, not the nominal IV —
                // a fleeing unit swaps forward-compressing allies aside, so the line never gaps.
                int liveCount = 0;
                foreach (var v in Units) if (v.Side == u.Side && v.Alive) liveCount++;
                int back = Math.Min(Sc.Ranks, Math.Max(1, liveCount));
                if (u.Rank < back && !u.HasBlock("move"))
                {
                    ApplyRankMove(u, u.Rank + 1, true);
                    Log.Add(Exp.Loc(u.Name + " отбегает назад.", u.Name + " breaks for the rear."));
                    return;
                }
                u.FleeProgress++;
                u.Ap = 0;
                if (u.FleeProgress >= 2)
                {
                    u.Escaped = true;
                    Log.Add(Exp.Loc(u.Name + " покидает бой.", u.Name + " leaves the fight."));
                    CompactSide(u.Side);
                    CheckEnd();
                }
                return;
            }
            if (u.Ai != null && u.Ai.SurrenderHpFrac > 0 && u.Ed != null && u.Ed.CanTalk && u.HpFrac <= u.Ai.SurrenderHpFrac)
            {
                if (_rng.Chance(55))
                {
                    u.Yielded = true; u.Ap = 0;
                    Log.Add(Exp.Loc(u.Name + " сдаётся.", u.Name + " yields."));
                    CompactSide(u.Side);
                    CheckEnd();
                    return;
                }
            }

            int guard = 0;
            while (u.Ap > 0 && guard++ < 8 && !IsFinished)
            {
                SkillDef bestSk = null; List<string> bestT = null; double bestScore = 0;
                foreach (var sid in u.Loadout)
                {
                    var sk = Lib.Skill(sid);
                    if (sk == null) continue;
                    string reason;
                    if (!ValidateSkillRaw(u, sk, out reason)) continue;
                    var legal = LegalTargets(u, sk, allyDriven || BreakKindOf(u) == "aggression");
                    if (legal.Count == 0) continue;
                    var chosen = PickTargets(u, sk, legal);
                    if (chosen.Count == 0) continue;
                    double score = ScoreAction(u, sk, chosen, allyDriven);
                    if (score > bestScore) { bestScore = score; bestSk = sk; bestT = chosen; }
                }
                if (bestSk == null)
                {
                    // nothing worth doing: step toward the preferred band, else end
                    if (!u.HasBlock("move") && u.Ap >= Sc.MoveOd)
                    {
                        int want = u.Rank;
                        if (u.Ai != null)
                        {
                            // the preferred band is a hard posture constraint (§9): objective weight
                            // influences skill/target choice, it must never drag an archetype out of its band
                            if (u.Rank > u.Ai.PreferredMax) want = u.Rank - 1;
                            else if (u.Rank < u.Ai.PreferredMin) want = u.Rank + 1;
                        }
                        else if (u.Rank > 1) want = u.Rank - 1;
                        want = Math.Max(1, Math.Min(Sc.Ranks, want));
                        if (want != u.Rank && Occupied(u.Side, want) == null) { u.Ap -= Sc.MoveOd; ApplyRankMove(u, want, false); continue; }
                    }
                    break;
                }
                u.Ap -= bestSk.Od;
                if (bestSk.Cooldown > 0) u.Cooldowns[bestSk.Id] = bestSk.Cooldown;
                if (!string.IsNullOrEmpty(bestSk.RequiresItem) && bestSk.Consumes) ConsumeItem(u, bestSk);
                EmitFx("skill", u.Id, bestT[0], bestSk.Visual, bestSk.VisualColor, bestSk.Sfx, bestSk.AnimEvent);
                Log.Add(Exp.Loc(u.Name + ": " + Exp.Loc(bestSk.NameRu, bestSk.NameEn), u.Name + ": " + Exp.Loc(bestSk.NameEn, bestSk.NameRu)));
                if (bestSk.MoveToFront || bestSk.MoveSteps != 0)
                {
                    string merr;
                    int dest = TargetRankAfterMove(u, bestSk, out merr);
                    if (dest >= 0 && dest != u.Rank) ApplyRankMove(u, dest, bestSk.MoveSwap);
                }
                foreach (var hid in bestT)
                {
                    var t = Find(hid);
                    if (t == null || !t.Alive) continue;
                    bool friendly = t.Side == u.Side;
                    if (bestSk.HealFlat > 0 && friendly) { Heal(u, t, bestSk); continue; }
                    if (bestSk.DmgDice > 0 || bestSk.DmgFlat > 0 || bestSk.DmgAtkScale != 0)
                    {
                        if (!friendly || allyDriven) { Strike(u, t, bestSk, friendly); continue; }
                    }
                    ApplyExtras(u, t, bestSk, null, false);
                }
                CheckEnd();
            }
        }

        List<string> PickTargets(BattleUnit u, SkillDef sk, List<string> legal)
        {
            var chosen = new List<string>();
            if (sk.TargetSide == "self") { chosen.Add(u.Id); return chosen; }
            legal.Sort((a, b) =>
            {
                var ta = Find(a); var tb = Find(b);
                int c = ta.Hp.CompareTo(tb.Hp);            // finish the wounded / heal the most hurt
                if (c != 0) return sk.HealFlat > 0 ? -c : c;
                return string.CompareOrdinal(a, b);
            });
            int cap = sk.TargetSide.EndsWith("_all") ? legal.Count : sk.MaxTargets;
            foreach (var lid in legal)
            {
                if (chosen.Count >= cap) break;
                chosen.Add(lid);
            }
            return chosen;
        }

        double ScoreAction(BattleUnit u, SkillDef sk, List<string> targets, bool allyDriven)
        {
            string foeSide = u.Side == "party" ? "enemy" : "party";
            double score = 0;
            if (sk.HealFlat > 0)
            {
                var t = Find(targets[0]);
                if (t == null || t.HpFrac > 0.75f) return 0;
                return (u.Ai != null ? u.Ai.SupportBias : 0) * (1.0 - t.HpFrac) + 2;
            }
            if (sk.TargetSide == "ally" || sk.TargetSide == "ally_all")
            {
                if (u.Ai != null && u.Ai.SupportBias <= 0 && !allyDriven) return 0;
                foreach (var tid in targets)
                {
                    var t = Find(tid);
                    if (t == null) continue;
                    score += 3;
                    if (t.HpFrac < 0.6) score += 3;
                    foreach (var s in t.Statuses) { var def = Def(s.StatusId); if (def != null && def.Kind == "buff") score -= 2; }
                }
                score += u.Ai != null ? u.Ai.SupportBias * 0.4 : 0;
                if (score <= 0) return 0;
                return score / Math.Max(1, sk.Od);
            }
            if (sk.DmgDice > 0 || sk.DmgFlat > 0 || sk.DmgAtkScale != 0)
            {
                foreach (var tid in targets)
                {
                    var tu = Find(tid);
                    if (tu == null) continue;
                    double hit = HitChanceVs(u, sk, tu) / 100.0;
                    double avg = Math.Max(sk.MinDamage, sk.DmgFlat + 3.5 * sk.DmgDice + sk.DmgAtkScale * u.AtkNow - sk.DmgDefScale * tu.DefNow);
                    double s = hit * avg * (1 + (u.Ai != null ? u.Ai.ThreatWeight : 0) / 40.0);
                    if (tu.Side == foeSide && tu.Hp <= avg) s += 8 + (u.Ai != null ? u.Ai.FocusWeight : 0);    // lethal finish
                    if (tu.Rank == 1 && u.Ai != null) s += u.Ai.MeleeBonus * 0.3;
                    if (tu.Rank >= 3 && u.Ai != null) s += u.Ai.FlankBias * 0.2;
                    if (tu.ArchetypeId == "support" && tu.Side == foeSide) s += 2;
                    if (tu.Side == u.Side) s *= allyDriven ? 0.6 : 0;     // aggression still hits allies sometimes
                    score += s;
                }
            }
            foreach (var ef in sk.Effects)
            {
                var def = Def(ef.Status);
                if (def == null) continue;
                double s = ef.Chance * (def.Kind == "buff" ? 3 : 4);
                score += (sk.DmgFlat + sk.DmgDice > 0) ? s * 0.5 : s;
            }
            if (sk.Type == "defend") score += 1.5 + (u.Ai != null ? u.Ai.AimBias * 0.4 : 0);
            if (u.HpFrac < 0.4) score *= 1.1;
            return score / Math.Max(1, sk.Od);
        }

        // ---------------- player bots (tests/harness) ----------------

        /// <summary>Plays every party activation with the first legal damage/utility skill until the fight ends.</summary>
        public int AutoPlayParty(int maxActivations)
        {
            int n = 0;
            while (!IsFinished && n < maxActivations)
            {
                var u = ActiveUnit;
                if (u == null || u.Side != "party") break;
                bool acted = false;
                foreach (var sid in u.Loadout)
                {
                    var sk = Lib.Skill(sid);
                    if (sk == null || sk.Passive) continue;
                    string r;
                    if (!ValidateSkill(u, sk, out r)) continue;
                    var legal = LegalTargets(u, sk);
                    if (legal.Count == 0 && sk.TargetSide != "self") continue;
                    if (CommitSkill(u.Id, sid, sk.TargetSide == "self" ? null : legal)) { acted = true; break; }
                }
                if (!acted && u.Rank > 1 && u.Ap >= Sc.MoveOd && Occupied("party", u.Rank - 1) == null)
                    CommitMoveRank(u.Id, -1);
                if (IsFinished) break;
                if (ActiveUnit == u) EndActivation(u.Id);
                n++;
            }
            return n;
        }

        /// <summary>Bot with the AI scorer (used by harnesses for realistic playthroughs).</summary>
        public int SmartPlayParty(int maxActivations)
        {
            int n = 0;
            while (!IsFinished && n < maxActivations)
            {
                var u = ActiveUnit;
                if (u == null || u.Side != "party") break;
                RunAiTurn(u);
                if (IsFinished) break;
                if (ActiveUnit == u) EndActivation(u.Id);
                n++;
            }
            return n;
        }

        // ---------------- UI selection API ----------------

        public void SelectSkill(string unitId, string skillId)
        {
            var u = Find(unitId); var sk = Lib.Skill(skillId);
            if (u == null || sk == null || ActiveUnitId != u.Id || IsFinished) return;
            string reason;
            if (!ValidateSkill(u, sk, out reason)) return;
            UiSkillId = skillId;
            UiTargets = new List<string>();
            UiPhase = sk.TargetSide == "self" || sk.TargetSide == "ally_all" || sk.TargetSide == "enemy_all" ? "confirm" : "target";
            _token++;
        }

        public void ToggleTarget(string unitId, string targetId)
        {
            var u = Find(unitId); var sk = Lib.Skill(UiSkillId);
            if (u == null || sk == null || UiPhase != "target" || ActiveUnitId != u.Id) return;
            var legal = LegalTargets(u, sk);
            if (!legal.Contains(targetId)) return;
            if (sk.MaxTargets == 1) UiTargets = new List<string> { targetId };
            else if (UiTargets.Contains(targetId)) UiTargets.Remove(targetId);
            else if (UiTargets.Count < sk.MaxTargets) UiTargets.Add(targetId);
            UiPhase = UiTargets.Count > 0 ? "confirm" : "target";
            _token++;
        }

        public void CancelSelection()
        {
            UiPhase = "idle"; UiSkillId = null; UiTargets = new List<string>();
            _token++;
        }

        public bool ConfirmSelection(string unitId)
        {
            if (ActiveUnitId != unitId || UiSkillId == null) return false;
            return CommitSkill(unitId, UiSkillId, UiTargets.Count > 0 ? new List<string>(UiTargets) : null);
        }

        public List<string> CurrentLegalTargets()
        {
            var u = ActiveUnit; var sk = Lib.Skill(UiSkillId);
            if (u == null || sk == null) return new List<string>();
            return LegalTargets(u, sk);
        }

        // ---------------- save / load (v2) ----------------

        public string Export()
        {
            var sb = new System.Text.StringBuilder(4096);
            sb.Append("{\"v\":2");
            sb.Append(",\"sc\":\"").Append(Esc(Sc.Id)).Append('"');
            sb.Append(",\"ctx\":\"").Append(Esc(ContextId ?? "")).Append('"');
            sb.Append(",\"ret\":\"").Append(Esc(ReturnTo ?? "")).Append('"');
            sb.Append(",\"seed\":\"").Append(Seed.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append('"');
            sb.Append(",\"rng\":\"").Append(_rng.State.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append('"');
            sb.Append(",\"round\":").Append(Round);
            sb.Append(",\"status\":\"").Append(Esc(Status)).Append('"');
            sb.Append(",\"objmet\":").Append(ObjectiveMet ? "true" : "false");
            sb.Append(",\"queue\":[");
            for (int i = 0; i < Queue.Count; i++) { if (i > 0) sb.Append(','); sb.Append('"').Append(Esc(Queue[i])).Append('"'); }
            sb.Append("],\"qpos\":").Append(QueuePos);
            sb.Append(",\"active\":\"").Append(Esc(ActiveUnitId ?? "")).Append('"');
            sb.Append(",\"phase\":\"").Append(Esc(UiPhase ?? "idle")).Append("\",\"pskill\":\"").Append(Esc(UiSkillId ?? "")).Append('"');
            sb.Append(",\"ptargets\":[");
            for (int i = 0; i < UiTargets.Count; i++) { if (i > 0) sb.Append(','); sb.Append('"').Append(Esc(UiTargets[i])).Append('"'); }
            sb.Append("],\"perm\":[");
            for (int i = 0; i < DisplayPermutation.Count; i++) { if (i > 0) sb.Append(','); sb.Append(DisplayPermutation[i]); }
            sb.Append("],\"units\":[");
            for (int i = 0; i < Units.Count; i++)
            {
                var u = Units[i];
                if (i > 0) sb.Append(',');
                sb.Append("{\"id\":\"").Append(Esc(u.Id)).Append("\",\"side\":\"").Append(u.Side)
                  .Append("\",\"ref\":\"").Append(Esc(u.RefId ?? "")).Append('"');
                sb.Append(",\"rank\":").Append(u.Rank);
                sb.Append(",\"hp\":").Append(N(u.Hp)).Append(",\"hpMax\":").Append(N(u.HpMax));
                sb.Append(",\"od\":").Append(u.Ap);
                sb.Append(",\"init\":").Append(u.Init);
                sb.Append(",\"atk\":").Append(N(u.Atk)).Append(",\"def\":").Append(N(u.Def))
                  .Append(",\"agi\":").Append(N(u.Agi)).Append(",\"res\":").Append(N(u.Resolve))
                  .Append(",\"acc\":").Append(N(u.Accuracy)).Append(",\"dadd\":").Append(N(u.DamageAdd));
                sb.Append(",\"down\":").Append(u.Down ? "true" : "false");
                sb.Append(",\"esc\":").Append(u.Escaped ? "true" : "false");
                sb.Append(",\"yld\":").Append(u.Yielded ? "true" : "false");
                sb.Append(",\"cd\":{");
                bool f = true;
                foreach (var kv in u.Cooldowns) { if (!f) sb.Append(','); f = false; sb.Append('"').Append(Esc(kv.Key)).Append("\":").Append(kv.Value); }
                sb.Append("},\"st\":[");
                for (int s = 0; s < u.Statuses.Count; s++)
                {
                    if (s > 0) sb.Append(',');
                    var st = u.Statuses[s];
                    sb.Append("{\"s\":\"").Append(Esc(st.StatusId)).Append("\",\"r\":").Append(st.ActivationsLeft)
                      .Append(",\"su\":\"").Append(Esc(st.SourceUnitId ?? "")).Append("\",\"p\":").Append(N(st.Power)).Append('}');
                }
                sb.Append("],\"lo\":[");
                for (int s = 0; s < u.Loadout.Count; s++) { if (s > 0) sb.Append(','); sb.Append('"').Append(Esc(u.Loadout[s])).Append('"'); }
                sb.Append("],\"pa\":\"").Append(Esc(u.Passive ?? "")).Append('"');
                sb.Append(",\"stk\":{");
                f = true;
                foreach (var kv in u.Stocks) { if (!f) sb.Append(','); f = false; sb.Append('"').Append(Esc(kv.Key)).Append("\":").Append(kv.Value); }
                sb.Append("},\"stress\":").Append(N(u.Stress));
                sb.Append(",\"broken\":").Append(u.Broken ? "true" : "false");
                sb.Append(",\"bkind\":\"").Append(Esc(u.BreakKind ?? "")).Append("\",\"batt\":").Append(u.BreakAttempts);
                sb.Append(",\"ctl\":").Append(u.ControlStreak).Append(",\"mom\":").Append(u.MomentAmmo).Append(",\"flee\":").Append(u.FleeProgress);
                sb.Append(",\"obs\":["); AppendSet(sb, u.Observed);
                sb.Append("],\"obsarm\":["); AppendSet(sb, u.ObserverArmed);
                sb.Append("],\"imp\":").Append(u.ImpetusStack);
                sb.Append(",\"impready\":").Append(u.ImpetusReady ? "true" : "false");
                sb.Append('}');
            }
            sb.Append("],\"log\":[");
            int from = Math.Max(0, Log.Count - 60);
            for (int i = from; i < Log.Count; i++) { if (i > from) sb.Append(','); sb.Append('"').Append(Esc(Log[i])).Append('"'); }
            sb.Append("]}");
            return sb.ToString();
        }

        void AppendSet(System.Text.StringBuilder sb, HashSet<string> set)
        {
            bool f = true;
            foreach (var s in set) { if (!f) sb.Append(','); f = false; sb.Append('"').Append(Esc(s)).Append('"'); }
        }

        static string N(double d) { return d.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture); }

        public static BattleState FromSave(BattleLibrary lib, ExpeditionRuntime rt, string json)
        {
            // resolve the scenario id baked into the save (bridge clones are registered in the lib)
            try
            {
                var head = JsonValue.Parse(json);
                string sid = head != null ? head.GetString("sc") : null;
                BattleScenarioDef sc;
                if (!string.IsNullOrEmpty(sid) && lib != null && lib.Scenarios.TryGetValue(sid, out sc))
                    return FromSave(lib, sc, rt, json);
                UnityEngine.Debug.LogWarning("[Battle] FromSave: scenario '" + sid + "' not in library — battle cancelled");
                return null;
            }
            catch { return null; }
        }

        public static BattleState FromSave(BattleLibrary lib, BattleScenarioDef sc, ExpeditionRuntime rt, string json)
        {
            if (string.IsNullOrEmpty(json) || lib == null || sc == null) return null;
            try
            {
                var root = JsonValue.Parse(json);
                int v = (int)(root.Get("v")?.Number ?? root.Get("version")?.Number ?? 0);
                if (v != 2)
                {
                    // v1 was the grid engine; an in-flight grid battle cannot map onto ranks.
                    // Callers treat null as "battle cancelled, no rewards" (§17 migration note).
                    UnityEngine.Debug.LogWarning("[Battle] save v" + v + " is not v2 — old grid battle abandoned, no double rewards.");
                    return null;
                }
                var b = new BattleState(lib, sc, rt, true);
                b.Seed = UlongOf(root.Get("seed"));
                b._rng.Restore(UlongOf(root.Get("rng")));
                b.Round = (int)root.Get("round").Number;
                b.Status = root.GetString("status", "active");
                b.ObjectiveMet = root.Get("objmet")?.Bool ?? false;
                var q = root.GetArray("queue");
                if (q != null) foreach (var x in q) if (x.Str != null) b.Queue.Add(x.Str);
                b.QueuePos = (int)(root.Get("qpos")?.Number ?? 0);
                b.ActiveUnitId = Null(root.GetString("active"));
                // §17: a selection in flight is cancelled on load — safely, without any spend
                b.UiPhase = "idle"; b.UiSkillId = null; b.UiTargets = new List<string>();
                var perm = root.GetArray("perm");
                if (perm != null) foreach (var x in perm) b.DisplayPermutation.Add((int)x.Number);
                foreach (var ju in root.GetArray("units") ?? new List<JsonValue>())
                {
                    string side = ju.GetString("side");
                    string refId = ju.GetString("ref");
                    var u = new BattleUnit { Id = ju.GetString("id"), Side = side, RefId = refId, State = b };
                    if (side == "party")
                    {
                        u.Ch = rt != null ? rt.FindCharacter(refId) : null;
                        if (u.Ch == null) continue;
                        u.Cd = u.Ch.Def;
                    }
                    else
                    {
                        var el = rt != null ? rt.Lib : null;
                        EnemyDef ed;
                        if (el != null && el.Enemies.TryGetValue(refId ?? "", out ed)) u.Ed = ed;
                        if (u.Ed == null) continue;
                    }
                    u.Rank = (int)(ju.Get("rank")?.Number ?? 1);
                    u.Hp = Num(ju, "hp"); u.HpMax = Math.Max(1, Num(ju, "hpMax"));
                    u.Ap = (int)(ju.Get("od")?.Number ?? 0);
                    u.Init = (int)(ju.Get("init")?.Number ?? 0);
                    u.Down = ju.Get("down")?.Bool ?? false;
                    u.Escaped = ju.Get("esc")?.Bool ?? false;
                    u.Yielded = ju.Get("yld")?.Bool ?? false;
                    if (u.Ch != null) u.Ch.Hp = u.Hp;   // authoritative restore of the shared model
                    RestoreStats(b, u);
                    // §17: battle-time stats are authoritative in the save — re-deriving them from the
                    // shared runtime character (which can drift between save and load) broke continuation identity
                    if (ju.Get("atk") != null) u.Atk = Num(ju, "atk");
                    if (ju.Get("def") != null) u.Def = Num(ju, "def");
                    if (ju.Get("agi") != null) u.Agi = Num(ju, "agi");
                    if (ju.Get("res") != null) u.Resolve = Num(ju, "res");
                    if (ju.Get("acc") != null) u.Accuracy = Num(ju, "acc");
                    if (ju.Get("dadd") != null) u.DamageAdd = Num(ju, "dadd");
                    var cd = ju.Get("cd");
                    if (cd != null && cd.Kind == JsonKind.Object) foreach (var kv in cd.Obj) u.Cooldowns[kv.Key] = (int)kv.Value.Number;
                    foreach (var st in ju.GetArray("st") ?? new List<JsonValue>())
                        u.Statuses.Add(new BattleStatusInstance { StatusId = st.GetString("s"), ActivationsLeft = (int)(st.Get("r")?.Number ?? 0), SourceUnitId = st.GetString("su"), Power = Num(st, "p") });
                    foreach (var lo in ju.GetArray("lo") ?? new List<JsonValue>()) if (lo.Str != null) u.Loadout.Add(lo.Str);
                    u.Passive = Null(ju.GetString("pa"));
                    var stk = ju.Get("stk");
                    if (stk != null && stk.Kind == JsonKind.Object) foreach (var kv in stk.Obj) u.Stocks[kv.Key] = (int)kv.Value.Number;
                    u.Stress = Num(ju, "stress");
                    u.Broken = ju.Get("broken")?.Bool ?? false;
                    u.BreakKind = Null(ju.GetString("bkind"));
                    u.BreakAttempts = (int)(ju.Get("batt")?.Number ?? 0);
                    u.ControlStreak = (int)(ju.Get("ctl")?.Number ?? 0);
                    u.MomentAmmo = (int)(ju.Get("mom")?.Number ?? 0);
                    u.FleeProgress = (int)(ju.Get("flee")?.Number ?? 0);
                    foreach (var o in ju.GetArray("obs") ?? new List<JsonValue>()) if (o.Str != null) u.Observed.Add(o.Str);
                    foreach (var o in ju.GetArray("obsarm") ?? new List<JsonValue>()) if (o.Str != null) u.ObserverArmed.Add(o.Str);
                    u.ImpetusStack = (int)(ju.Get("imp")?.Number ?? 0);
                    u.ImpetusReady = ju.Get("impready")?.Bool ?? false;
                    b.Units.Add(u);
                    b.RefreshBlocks(u);
                }
                foreach (var l in root.GetArray("log") ?? new List<JsonValue>()) if (l.Str != null) b.Log.Add(l.Str);
                // §17: initiative is NOT re-rolled, items not restored, cooldowns kept.
                // Defensive §3.1 recompact: saves from the pre-invariant builds could hold
                // gapped lines; a fresh compact of a valid save is the identity.
                b.CompactSide("party");
                b.CompactSide("enemy");
                return b;
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[Battle] FromSave failed: " + e.Message);
                return null;
            }
        }

        /// <summary>ulong stored losslessly: the writer emits a decimal string; numbers stay readable for older saves.</summary>
        static ulong UlongOf(JsonValue v)
        {
            if (v == null) return 0UL;
            if (v.Kind == JsonKind.String && v.Str != null)
            {
                ulong x;
                if (ulong.TryParse(v.Str, System.Globalization.NumberStyles.Integer, System.Globalization.NumberFormatInfo.InvariantInfo, out x)) return x;
                return 0UL;
            }
            if (v.Kind == JsonKind.Number) return (ulong)(long)Math.Max(0d, Math.Floor(v.Number));
            return 0UL;
        }

        static void RestoreStats(BattleState b, BattleUnit u)        {
            var el = b.Rt != null ? b.Rt.Lib : null;
            if (u.Ch != null)
            {
                u.Atk = 1 + u.Ch.Stat("сила", b.Rt) * 0.8;
                u.Def = u.Ch.Stat("ловкость", b.Rt) * 0.4;
                u.Agi = u.Ch.Stat("ловкость", b.Rt);
                u.Resolve = u.Ch.Stat("воля", b.Rt);
                var wid = u.Ch.WeaponId;
                ItemDef it;
                if (wid != null && el != null && el.Items.TryGetValue(wid, out it) && it.Weapon != null)
                { u.Weapon = it; u.Atk += it.Weapon.Attack; u.Accuracy += it.Weapon.Accuracy; }
            }
            else if (u.Ed != null)
            {
                u.Atk = Math.Round(u.Ed.Attack * (b.Rt != null && b.Rt.Balance != null ? b.Rt.Balance.EnemyAtkScale : 1));
                u.Def = u.Ed.Defense; u.Agi = u.Ed.Agility; u.Resolve = u.Ed.Resolve;
                string arch = null, wid = u.Ed.WeaponId;
                foreach (var s in b.Sc.Enemies) if (s.RefId == u.RefId) { arch = s.Archetype; if (!string.IsNullOrEmpty(s.WeaponId)) wid = s.WeaponId; }
                u.ArchetypeId = arch;
                u.Ai = b.Lib.Archetype(arch);
                ItemDef it;
                if (wid != null && el != null && el.Items.TryGetValue(wid, out it) && it.Weapon != null)
                { u.Weapon = it; u.Atk += it.Weapon.Attack; u.Accuracy += it.Weapon.Accuracy; }
            }
            if (u.Ai == null) u.Ai = AiArchetypeDef.Fallback();
            u.State = b;
        }

        static double Num(JsonValue v, string key) { var x = v.Get(key); return x == null ? 0 : x.Number; }
        static string Null(string s) { return string.IsNullOrEmpty(s) ? null : s; }

        static string Esc(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            var sb = new System.Text.StringBuilder(s.Length + 8);
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default: if (c < 0x20) sb.Append(' '); else sb.Append(c); break;
                }
            }
            return sb.ToString();
        }

        // ---------------- fx ----------------

        void EmitFx(string kind, string unitId, string targetId, string visual, string color, string sfx, string anim)
        { Fx.Add(new BattleFx { Kind = kind, UnitId = unitId, TargetId = targetId, Visual = visual, Color = color, Sfx = sfx, AnimEvent = anim }); }

        public List<BattleFx> DrainFx()
        {
            if (Fx.Count == 0) return new List<BattleFx>();
            var copy = new List<BattleFx>(Fx);
            Fx.Clear();
            return copy;
        }
    }

    /// <summary>Skill panel row: the skill plus, when unusable, the human-readable reason (§13).</summary>
    public sealed class SkillAvailability
    {
        public string SkillId;
        public SkillDef Skill;
        public List<string> Targets;
        public string Reason;
        public bool Usable => Reason == null && Targets != null && Targets.Count > 0;
    }
}
