using System;
using System.Collections.Generic;
using Resonance.Scenario;

namespace Resonance.Expedition
{
    public enum ExpStage { Initializing, Active, Event, Encounter, Combat, Evacuating, Completed, Failed }

    public sealed class CheckResult
    {
        public bool Performed;
        public bool Success;
        public bool Partial;
        public bool Critical;
        public int Die, StatBonus, ModBonus, Total, Target, PartialTarget;
        public string ActorId, StatName;
        // extended checks (spec §14): opposed rival roll and multi-stage progress
        public int OpponentTotal, Successes, StagesTotal;
        public string OpponentId;
        public List<string> ModLines = new List<string>();   // human-readable modifiers for the UI
    }

    public sealed class Outcome
    {
        public List<string> Toasts = new List<string>();
        public List<string> Clues = new List<string>();
        public CheckResult Check;
        public bool StartedCombat;
        public string CombatId;
        public bool NodeCompleted;
        public bool ExpeditionOver;      // completed or failed after applying effects
        public bool QuestTurned;
        public string Text => Exp.Loc(Ru, En);
        public string Ru, En;

        public bool Any => Toasts.Count > 0 || Clues.Count > 0 || Check != null || StartedCombat || NodeCompleted || ExpeditionOver;
    }

    public sealed class InteractionInfo
    {
        public InteractionDef Def;
        public ExpObjectInstance Object;
        public bool Enabled;
        public string DisabledReason;      // localized
        public string Preview;             // check preview or null
    }

    /// <summary>Future full COMBAT mode can register here; expedition falls back to the
    /// built-in mini-combat when no bridge claims the request (spec §72 extensibility).</summary>
    public interface ICombatBridge
    {
        bool TryStartCombat(ExpeditionRuntime rt, CombatRequest request);
    }

    public sealed class CombatRequest
    {
        public CombatDef Definition;
        public List<KeyValuePair<string, int>> Enemies = new List<KeyValuePair<string, int>>();   // overrides def list when non-empty
        public string ReturnTo;                            // expedition | novel
        public string ContextId;                           // encounter/combat id for outcome effects
        public string Ru, En;                              // brief text
    }

    public static class ExpeditionRuntimeStatics
    {
        public static ICombatBridge Bridge;
    }

    // ============================================================
    //  ExpeditionRuntime — one active expedition. All mutations go
    //  through here; UI never edits fields directly.
    // ============================================================
    public sealed partial class ExpeditionRuntime
    {
        public readonly ExpeditionLibrary Lib;
        public readonly ExpeditionConfig Cfg;
        public ulong Seed;
        public ExpStage Stage = ExpStage.Initializing;
        public int TimeUnits;
        public int Noise, Alert;
        public string CurrentNodeId;
        public string PendingCombatId, PendingCombatReturnTo, PendingCombatContext;
        public List<string> PendingCombatEnemies = new List<string>(); // "ENEMY_x:count"
        public List<string> PendingCombatPartyIds = new List<string>(); // v2 §3: combat participants — the revive rule applies to them
        public CombatInstance Combat;
        /// <summary>Full grid battle owned by the ICombatBridge (Этап 5). When non-null the view
        /// draws the tactical map instead of the mini-combat; its snapshot rides in ExportState.</summary>
        public Resonance.Combat.BattleState FullBattle;

        public CombatInstance GetOrCreateCombat()
        {
            if (Combat != null) return Combat;
            var req = new CombatRequest { ContextId = PendingCombatContext, ReturnTo = PendingCombatReturnTo, Enemies = new List<KeyValuePair<string, int>>() };
            if (PendingCombatId != null && Lib.Combats.TryGetValue(PendingCombatId, out var cd)) req.Definition = cd;
            foreach (var s in PendingCombatEnemies)
            {
                var p = s.Split(':');
                int c = 1;
                if (p.Length == 2) int.TryParse(p[1], out c);
                req.Enemies.Add(new KeyValuePair<string, int>(p[0], c));
            }
            if (req.Definition == null && req.Enemies.Count == 0 && req.ContextId != null && Lib.Encounters.TryGetValue(req.ContextId, out var enc))
                req.Enemies = enc.Enemies;
            Combat = new CombatInstance(this, req);
            return Combat;
        }
        public string ResultSummaryRu, ResultSummaryEn;

        public List<ExpNode> Nodes = new List<ExpNode>();
        public List<ExpCharacter> Party = new List<ExpCharacter>();
        public List<ExpItemStack> Inventory = new List<ExpItemStack>();
        public Dictionary<string, object> Flags = new Dictionary<string, object>();
        public List<string> Clues = new List<string>();
        public List<ExpJournalEntry> Journal = new List<ExpJournalEntry>();
        public Dictionary<string, ExpQuestState> Quests = new Dictionary<string, ExpQuestState>();
        public List<QueuedEvent> Queue = new List<QueuedEvent>();
        /// <summary>Flags the novel will receive on return (novel flag name -> value).</summary>
        public Dictionary<string, string> NovelReturnFlags = new Dictionary<string, string>();

        ExpRng _rng;
        public ExpRng Rng => _rng;              // shared deterministic stream (combat included)
        public BalanceProfile Balance => _balance;
        BalanceProfile _balance;
        readonly Dictionary<string, string> _novelFlagsAtStart = new Dictionary<string, string>();

        public event Action OnChanged;
        public event Action<CombatRequest> OnCombatRequested;

        public sealed class QueuedEvent
        {
            public string EventId; public int DueAt; public string NodeId; public Conditions Cond;
        }

        public ExpNode Current => Find(CurrentNodeId);
        public ExpNode Find(string id) { foreach (var n in Nodes) if (n.Id == id) return n; return null; }
        public string EndNodeId { get; private set; }

        public ExpeditionRuntime(ExpeditionLibrary lib, ExpeditionConfig cfg, ulong seed,
            IReadOnlyDictionary<string, object> novelFlags)
        {
            Lib = lib; Cfg = cfg; Seed = seed;
            lib.Balance.TryGetValue(cfg.DifficultyProfile ?? "normal", out _balance);
            var gen = ExpeditionGenerator.Generate(lib, cfg, seed);
            Nodes = gen.Nodes;
            CurrentNodeId = gen.StartNodeId;
            EndNodeId = gen.EndNodeId;
            _rng = new ExpRng(seed ^ 0xA5A5A5A5A5A5A5A5UL);
            foreach (var n in Nodes) ResolveRoomRefs(n);

            // party from definitions (shared character data — spec §3.1)
            foreach (var pid in cfg.PartyIds)
                if (lib.Characters.TryGetValue(pid, out var cd))
                {
                    var ch = new ExpCharacter { Id = cd.Id, Def = cd, HpMax = cd.HpMax, Hp = cd.HpMax, WeaponId = cd.DefaultWeaponId };
                    foreach (var kv in cd.Stats) ch.BaseStats[kv.Key] = kv.Value;
                    Party.Add(ch);
                }
            if (Party.Count == 0)
                foreach (var cd in lib.Characters.Values)
                {
                    if (!cd.SkillTags.Contains("expeditionary")) continue;
                    var ch = new ExpCharacter { Id = cd.Id, Def = cd, HpMax = cd.HpMax, Hp = cd.HpMax, WeaponId = cd.DefaultWeaponId };
                    foreach (var kv in cd.Stats) ch.BaseStats[kv.Key] = kv.Value;
                    Party.Add(ch);
                    if (Party.Count >= 3) break;
                }

            // starting items
            foreach (var s in cfg.StartingItems)
            {
                var parts = s.Split(':');
                int n = parts.Length > 1 ? int.TryParse(parts[1], out int c) ? c : 1 : 1;
                AddItem(parts[0], n, silent: true);
            }

            // novel flags copy-through (only the whitelist the contract passes)
            if (novelFlags != null)
                foreach (var kv in novelFlags)
                {
                    if (kv.Value is string sv) _novelFlagsAtStart[kv.Key] = sv;
                    Flags[kv.Key] = kv.Value;
                }

            // quests
            foreach (var qid in cfg.ObjectiveQuestIds)
                if (lib.Quests.TryGetValue(qid, out var q))
                    Quests[qid] = new ExpQuestState { QuestId = qid, Def = q, State = "active" };

            Stage = ExpStage.Active;
            var st = Current;
            if (st != null) EnterNode(st, first: true);
            JournalAdd("system", Exp.Loc("Экспедиция началась", "Expedition started"), st?.Room?.Def?.Name);
        }

        void ResolveRoomRefs(ExpNode n)
        {
            if (n.Room != null)
                foreach (var o in n.Room.Objects)
                {
                    if (o.Def == null && !string.IsNullOrEmpty(o.DefId)) Lib.Objects.TryGetValue(o.DefId, out o.Def);
                    if (o.State == null) o.State = o.Def?.InitialState ?? "available";
                }
            if (n.Event != null && string.IsNullOrEmpty(n.Event.EventId)) n.Event = null;
        }

        // ================= movement =================

        public List<InteractionInfo> MovableEdges()
        {
            var list = new List<InteractionInfo>();
            var cur = Current; if (cur == null) return list;
            foreach (var e in cur.Edges)
            {
                var to = Find(e.To);
                if (to == null || to.State == NodeState.Blocked || to.State == NodeState.Consumed) continue;
                bool ok = !e.Blocked && (e.Condition == null || Eval(e.Condition, BestActor(), null, to));
                list.Add(new InteractionInfo
                {
                    Def = new InteractionDef { Id = "MOVE:" + e.To, Type = "move", NameRu = to.Room?.Def?.Name ?? to.Id, NameEn = to.Room?.Def?.Name ?? to.Id },
                    Object = null,
                    Enabled = ok,
                    DisabledReason = ok ? null : Exp.Loc("Путь закрыт", "Path blocked"),
                    Preview = e.TimeCost + " ед. времени" + (e.NoiseCost > 0 ? ", шум +" + e.NoiseCost : ""),
                });
            }
            return list;
        }

        public bool TryMove(string nodeId, out Outcome outcome)
        {
            outcome = null;
            var cur = Current; if (cur == null || Stage != ExpStage.Active) return false;
            var edge = cur.EdgeTo(nodeId);
            var to = Find(nodeId);
            if (edge == null || to == null || to.State == NodeState.Blocked || edge.Blocked) return false;
            if (edge.Condition != null && !Eval(edge.Condition, BestActor(), null, to)) return false;

            AdvanceTime(edge.TimeCost, edge.NoiseCost);
            edge.Traversed = true;
            cur.State = NodeState.Visited;
            cur.VisitedBy.Add("move");
            outcome = new Outcome();

            // noise escalation: high noise may force an ambush on the road;
            // an alerted zone (spec §19 threats outside combat) hunts the party even when quiet
            int interceptChance = Math.Min(40, Noise * 4) + (Alert >= 6 ? (Alert - 5) * 6 : 0);
            if ((Noise >= 6 || Alert >= 6) && _rng.Chance(interceptChance))
                if (TryInjectNoiseEncounter(to, outcome)) { OnChanged?.Invoke(); return true; }

            // deliver queued events scheduled for this node/time
            DeliverQueue(to, outcome);

            EnterNode(to, first: false);
            OnChanged?.Invoke();
            return true;
        }

        void EnterNode(ExpNode n, bool first)
        {
            CurrentNodeId = n.Id;
            if (n.State != NodeState.Visited) n.State = NodeState.Available;
            var cur = n;
            // spec §13 «repeat»: an unlimited event re-arms on re-entry after a cooldown,
            // with a fresh roll so the reprise can differ (auto-effect events re-charge,
            // choice events reopen — rewards inside must be one-shot to avoid farming)
            if (!first && n.Event != null && n.Event.Resolved && n.Event.Def != null
                && n.Event.Def.RepeatPolicy == "unlimited" && TimeUnits - n.Event.ResolvedAtTurn >= 8
                && _rng.Chance(60))
            {
                n.Event.Resolved = false;
                n.Event.RollSeed = _rng.Next(100000);
            }
            // reveal neighbors
            foreach (var e in cur.Edges) { var to = Find(e.To); if (to != null && to.State == NodeState.Locked) to.SetAvailable(); }

            if (!first && n.Room != null && !n.Room.Entered)
            {
                n.Room.Entered = true;
                if (n.Room.Def.AudioAmbience != null) { /* audio cue consumed by view */ }
            }

            if (n.Type == NodeType.Encounter && n.AuthoredEncounter != null)
            {
                Stage = ExpStage.Encounter;
                JournalAdd("event", Exp.Loc("Встреча на маршруте", "Encounter on the route"), n.Id);
                return;
            }
            if (n.Event != null && n.Event.Def != null && !n.Event.Resolved)
            {
                var def = n.Event.Def;
                if (def.AutoEffects.Count > 0 && def.Choices.Count == 0)
                {
                    var o = new Outcome();
                    ApplyEffects(def.AutoEffects, o, BestActor(), null, n);
                    n.Event.Resolved = true;
                    n.Event.ResolvedAtTurn = TimeUnits;
                    Stage = ExpStage.Active;
                    CheckQuests();
                    return;
                }
                Stage = ExpStage.Event;
                return;
            }
            // plain room node: check the end condition
            if (n.Id == EndNodeId && n.Type == NodeType.StoryNode && (n.Event == null || n.Event.Resolved))
                TryFinish();
        }

        bool TryInjectNoiseEncounter(ExpNode to, Outcome outcome)
        {
            var pool = new List<EncounterDef>();
            foreach (var e in Lib.Encounters.Values)
                if (e.Tags.Contains("road")) pool.Add(e);
            if (pool.Count == 0) return false;
            var enc = pool[_rng.Next(pool.Count)];
            to.QueuedEvents.Add(new ExpEventInstance { EventId = "ENC:" + enc.Id, RollSeed = _rng.Next(100000) });
            to.PendingEncounterId = enc.Id;
            outcome.Toasts.Add(Exp.Loc("Вас перехватили на подходе!", "You are intercepted on approach!"));
            Stage = ExpStage.Encounter;
            return true;
        }

        void DeliverQueue(ExpNode to, Outcome outcome)
        {
            for (int i = Queue.Count - 1; i >= 0; i--)
            {
                var q = Queue[i];
                if (q.DueAt > TimeUnits) continue;
                if (q.Cond != null && !Eval(q.Cond, BestActor(), null, to)) continue;
                Queue.RemoveAt(i);
                if (!Lib.Events.TryGetValue(q.EventId, out var def)) continue;
                if (q.NodeId == to.Id || q.NodeId == "current")
                {
                    to.QueuedEvents.Add(new ExpEventInstance { EventId = def.Id, Def = def, RollSeed = _rng.Next(100000) });
                    Stage = ExpStage.Event;
                }
                else
                {
                    var n = Find(q.NodeId);
                    if (n != null) n.QueuedEvents.Add(new ExpEventInstance { EventId = def.Id, Def = def });
                }
            }
        }

        // ================= time / noise / alert =================

        public void AdvanceTime(int units, int noiseAdd = 0)
        {
            if (units <= 0 && noiseAdd <= 0) return;
            TimeUnits += units;
            Noise += noiseAdd;
            // decay
            int decayN = _balance?.NoiseDecayUnits ?? 3;
            int decayA = _balance?.AlertDecayUnits ?? 6;
            if (decayN > 0) Noise = Math.Max(0, Noise - units / decayN);
            if (decayA > 0) Alert = Math.Max(0, Alert - units / decayA);
            // status ticks
            foreach (var ch in Party)
                for (int i = ch.Statuses.Count - 1; i >= 0; i--)
                {
                    var s = ch.Statuses[i];
                    if (s.Def != null && Math.Abs(s.Def.HpPerTick) > 0 && units > 0)
                    {
                        s.Def = Lib.Statuses.TryGetValue(s.StatusId, out var sd) ? sd : s.Def;
                        var o = new Outcome();
                        ApplyHp(ch, s.Def.HpPerTick * units, o, "истощение");
                    }
                    if (s.RemainingUnits > 0)
                    {
                        s.RemainingUnits -= units;
                        if (s.RemainingUnits <= 0) ch.Statuses.RemoveAt(i);
                    }
                }
            // background triggers: the world moves while the party moves (spec §13)
            if (units > 0 && Stage == ExpStage.Active) BackgroundTick(units);
            // time-limit story beat
            if (Cfg.TimeProfile == "limited" && Cfg.TimeBudgetUnits > 0 && TimeUnits >= Cfg.TimeBudgetUnits)
            {
                var o = new Outcome();
                if (Lib.Events.TryGetValue("EVT_TIME_LIMIT", out var te) && !EventAlreadyResolvedGlobally(te.Id))
                {
                    Current?.QueuedEvents.Add(new ExpEventInstance { EventId = te.Id, Def = te });
                    Stage = ExpStage.Event;
                }
                o.Toasts.Add(Exp.Loc("Время вышло — придётся уходить.", "Time is up — you have to leave."));
                FailExpedition(Exp.Loc("Вышли за рамки времени", "Overran the time budget"), o);
                OnChanged?.Invoke();
            }
        }

        bool EventAlreadyResolvedGlobally(string eventId)
        {
            foreach (var n in Nodes)
                if (n.Event != null && n.Event.EventId == eventId && n.Event.Resolved) return true;
            return false;
        }

        /// <summary>Spec §13 «background»: time ticks may surface world events (patrol shifts,
        /// weather, distant sounds). Weighted pick, condition-gated, never over an open dialog,
        /// and once-policy events fire at most per expedition.</summary>
        void BackgroundTick(int units)
        {
            var cand = new List<EventDef>(); var w = new List<int>();
            foreach (var e in Lib.Events.Values)
            {
                if (e.Trigger != "background") continue;
                if (e.RepeatPolicy != "unlimited" && BackgroundFired(e.Id)) continue;
                if (e.Condition != null && !Eval(e.Condition, BestActor(), null, Current)) continue;
                cand.Add(e); w.Add(Math.Max(1, e.Weight));
            }
            if (cand.Count == 0) return;
            if (!_rng.Chance(Math.Min(60, units * 3))) return;
            var def = cand[_rng.Weighted(w)];
            Current?.QueuedEvents.Add(new ExpEventInstance { EventId = def.Id, Def = def, RollSeed = _rng.Next(100000) });
            Stage = ExpStage.Event;
            JournalAdd("event", Exp.Loc("Слышно: ", "Heard: ") + def.Name, Current?.Id);
        }

        bool BackgroundFired(string eventId)
        {
            foreach (var n in Nodes)
            {
                if (n.Event != null && n.Event.EventId == eventId && n.Event.Resolved) return true;
                foreach (var q in n.QueuedEvents) if (q.EventId == eventId) return true;
            }
            return false;
        }

        // ================= interactions =================

        public List<InteractionInfo> Interactions(string objectInstanceId, string actorId)
        {
            var list = new List<InteractionInfo>();
            var n = Current; if (n?.Room == null) return list;
            var obj = n.Room.Find(objectInstanceId);
            if (obj?.Def == null) return list;
            var actor = FindCharacter(actorId) ?? BestActor();
            foreach (var i in obj.Def.Interactions)
            {
                bool stateOk = i.RequireObjectStates.Count == 0 || i.RequireObjectStates.Contains(obj.State);
                bool condOk = i.Condition == null || Eval(i.Condition, actor, obj, n);
                // spec §1.3: a one-shot interaction must not become a repeatable reward farm
                bool onceOk = i.Repeatable || !obj.InteractionsDone.Contains(i.Id);
                bool usesOk = i.MaxUses <= 0 || !obj.Counter.TryGetValue(i.Id, out int used) || used < i.MaxUses;
                string reason = null;
                if (!stateOk) reason = Exp.Loc("Сейчас недоступно", "Not available now");
                else if (!onceOk) reason = Exp.Loc("Уже сделано", "Already done");
                else if (!usesOk) reason = Exp.Loc("Ресурс исчерпан", "Used up");
                else if (!condOk) reason = Exp.Loc(i.DisabledReasonRu ?? "Нужны другие средства", i.DisabledReasonEn ?? "Missing equipment");
                list.Add(new InteractionInfo
                {
                    Def = i,
                    Object = obj,
                    Enabled = stateOk && condOk && onceOk && usesOk,
                    DisabledReason = reason,
                    Preview = i.Check != null && !i.Check.Hidden
                        ? Exp.Loc(i.Check.Stat + ", сложность " + DifficultyLabel(i.Check), i.Check.Stat + ", difficulty " + DifficultyLabel(i.Check))
                        : null,
                });
            }
            return list;
        }

        public static string DifficultyLabel(CheckDef c)
        {
            int d = c.Difficulty;
            return Exp.Loc(d <= 1 ? "тривиально" : d == 2 ? "легко" : d == 3 ? "средне" : d == 4 ? "сложно" : "очень сложно",
                           d <= 1 ? "trivial" : d == 2 ? "easy" : d == 3 ? "moderate" : d == 4 ? "hard" : "very hard");
        }

        public Outcome DoInteraction(string objectInstanceId, string interactionId, string actorId)
        {
            var outcome = new Outcome();
            var n = Current; if (n?.Room == null || Stage != ExpStage.Active) { outcome.ExpeditionOver = IsOver; return outcome; }
            var obj = n.Room.Find(objectInstanceId);
            if (obj?.Def == null) return outcome;
            InteractionDef def = null;
            foreach (var i in obj.Def.Interactions) if (i.Id == interactionId) { def = i; break; }
            if (def == null) return outcome;
            // server-side guard: the UI already disables these, but saves/replays must not double-reward
            if (!def.Repeatable && obj.InteractionsDone.Contains(def.Id))
            { outcome.Toasts.Add(Exp.Loc("Это уже сделано.", "Already done.")); return outcome; }
            if (def.MaxUses > 0 && obj.Counter.TryGetValue(def.Id, out int used0) && used0 >= def.MaxUses)
            { outcome.Toasts.Add(Exp.Loc("Ресурс исчерпан.", "Used up.")); return outcome; }
            var actor = FindCharacter(actorId) ?? BestActor();

            if (def.Cost != null && def.Cost.Count > 0)
            {
                // cost first; abort if unaffordable
                foreach (var c in def.Cost)
                    if (c.Kind == "item_remove" && CountItem(c.Id) < Math.Max(1, c.Count))
                    {
                        outcome.Toasts.Add(Exp.Loc("Нет: " + ItemName(c.Id), "Missing: " + ItemName(c.Id)));
                        return outcome;
                    }
                ApplyEffects(def.Cost, outcome, actor, obj, n);
            }

            if (def.Check != null)
            {
                var res = ResolveCheck(def.Check, actor, obj, n, outcome);
                outcome.Check = res;
                var effs = PickEffects(res, def.OnSuccess, def.OnPartial, def.OnCritical, def.OnFailure, def.Check);
                ApplyEffects(effs, outcome, actor, obj, n);
                // spec §12.1: each check outcome may drive the object to its own state
                string to = res.Success ? def.NewObjectState : res.Partial ? def.StateOnPartial : def.StateOnFailure;
                if (to != null) obj.State = to;
                if (res.Success && def.OnSuccess.Count == 0 && def.NewObjectState != null) outcome.Toasts.Add(Exp.Loc("Готово.", "Done."));
            }
            else
            {
                ApplyEffects(def.NoCheckEffects, outcome, actor, obj, n);
                if (def.NewObjectState != null) obj.State = def.NewObjectState;
            }

            if (def.TimeCost > 0) AdvanceTime(def.TimeCost, def.Tags.Contains("loud") ? 1 : 0);
            obj.InteractionsDone.Add(def.Id);
            obj.Counter[def.Id] = obj.Counter.TryGetValue(def.Id, out int u) ? u + 1 : 1;
            AdvanceNodeProgress(n, outcome);
            CheckQuests();
            if (def.TriggeredEvents != null)
                foreach (var eid in def.TriggeredEvents) TriggerEventById(eid, n, outcome);
            OnChanged?.Invoke();
            return outcome;
        }

        // ================= checks =================

        public CheckResult ResolveCheck(CheckDef c, ExpCharacter actor, ExpObjectInstance obj, ExpNode node, Outcome outcome)
        {
            // roller overrides the requested actor (spec §14: character-specific / best-of-party checks)
            if (!string.IsNullOrEmpty(c.Roller) && c.Roller != "actor")
            {
                const string charPrefix = "character:";
                if (c.Roller.StartsWith(charPrefix, StringComparison.Ordinal)) actor = FindCharacter(c.Roller.Substring(charPrefix.Length));
                else if (c.Roller == "best_party" || c.Roller == "any") actor = BestAt(c.Stat);
            }
            var res = new CheckResult { Performed = true, StatName = c.Stat };
            if (actor == null) { res.Total = 0; }
            else
            {
                res.ActorId = actor.Id;
                res.StatBonus = (int)Math.Round(actor.Stat(c.Stat, this));
            }
            foreach (var m in c.Modifiers)
            {
                double add = m.Add;
                bool applies = false;
                switch (m.Source)
                {
                    case "item":
                        applies = HasItemAny(m.Id);
                        if (applies && actor != null)
                        {
                            // tool bonus vs check tags is stronger than the generic +add
                            add = Math.Max(add, ToolBonusFor(actor, node, m.Id));
                        }
                        break;
                    case "status": applies = actor != null && actor.FindStatus(m.Id) != null; break;
                    case "character": applies = actor != null && actor.Id == m.Id; break;
                    case "preparation": case "flag": applies = FlagTruthy(m.Id); break;
                    case "object_state": applies = obj != null && obj.State == m.Id; break;
                }
                if (applies)
                {
                    res.ModBonus += (int)Math.Round(add);
                    res.ModLines.Add((add >= 0 ? "+" : "") + (int)Math.Round(add) + " " + ModifierLabel(m));
                }
            }
            if (_balance != null) res.ModBonus -= _balance.CheckDifficultyShift;

            int diffShift = Stage == ExpStage.Active && Alert >= 5 ? 1 : 0; // alerted zone: everything is harder
            res.Target = 5 + c.Difficulty + diffShift;
            res.PartialTarget = c.PartialAt > 0 ? res.Target - c.PartialAt : res.Target - 2;
            int flat = res.StatBonus + res.ModBonus;

            if (!string.IsNullOrEmpty(c.Opposed))
            {
                // opposed (spec §14): one contested roll; a rival answers with its own stat.
                // "character:<id>" uses that character's OpposedStat; anything else is a trained baseline.
                double oppBonus = 2;
                int colon = c.Opposed.IndexOf(':');
                if (colon >= 0)
                {
                    var rival = FindCharacter(c.Opposed.Substring(colon + 1));
                    if (rival != null) oppBonus = Math.Round(rival.Stat(string.IsNullOrEmpty(c.OpposedStat) ? c.Stat : c.OpposedStat, this));
                }
                res.OpponentId = c.Opposed;
                res.StagesTotal = 1;
                res.Die = 1 + _rng.Next(6);
                res.Total = res.Die + flat;
                res.OpponentTotal = (1 + _rng.Next(6)) + (int)oppBonus + c.Difficulty;
                res.Target = res.OpponentTotal;
                res.PartialTarget = res.OpponentTotal;      // a tie is a partial success
                res.Success = res.Total > res.OpponentTotal;
                res.Partial = !res.Success && res.Total == res.OpponentTotal;
                res.Critical = res.Die == 1 || res.Total < c.CriticalFailBelow;
            }
            else
            {
                res.StagesTotal = Math.Max(1, c.Stages);
                int needed = c.StagesNeeded > 0 ? c.StagesNeeded : res.StagesTotal;
                int rollSum = 0, firstDie = 0; bool allOne = true;
                for (int st = 0; st < res.StagesTotal; st++)
                {
                    int die = 1 + _rng.Next(6);
                    if (st == 0) firstDie = die;
                    if (die != 1) allOne = false;
                    rollSum += die;
                    if (die + flat >= res.Target) res.Successes++;
                }
                res.Die = firstDie;
                res.Total = rollSum + flat * res.StagesTotal;   // identical to the single-roll formula when Stages==1
                if (res.StagesTotal == 1)
                {
                    res.Critical = res.Die == 1 || res.Total < c.CriticalFailBelow;
                    res.Success = res.Total >= res.Target;
                    res.Partial = !res.Success && res.Total >= res.PartialTarget;
                }
                else
                {
                    // multi-stage: successes decide; half progress (rounded up) is a partial result
                    res.Success = res.Successes >= needed;
                    res.Critical = allOne;
                    res.Partial = !res.Success && res.Successes >= Math.Max(1, needed / 2);
                }
            }
            if (c.TimeCost > 0) AdvanceTime(c.TimeCost, 0);
            return res;
        }

        public CheckResult ResolveCheckPublic(CheckDef c, ExpCharacter actor, ExpObjectInstance obj, ExpNode node)
            => ResolveCheck(c, actor, obj, node, null);

        /// <summary>Outcome effects: outer lists first; when empty, fall back to the check-level lists
        /// so both authoring styles (check.on_success and interaction.on_success) work.</summary>
        static List<Effect> PickEffects(CheckResult res, List<Effect> ok, List<Effect> part, List<Effect> crit, List<Effect> fail, CheckDef c)
        {
            List<Effect> outer = res.Success ? ok : res.Partial ? part : res.Critical ? crit : fail;
            if (outer != null && outer.Count > 0) return outer;
            if (c == null) return outer ?? new List<Effect>();
            return res.Success ? c.OnSuccess : res.Partial ? c.OnPartial : res.Critical ? c.OnCritical : c.OnFailure;
        }

        string ModifierLabel(CheckModifier m)
        {
            switch (m.Source)
            {
                case "item": return Exp.Loc("предмет: ", "item: ") + ItemName(m.Id);
                case "status": return Lib.Statuses.TryGetValue(m.Id, out var s) ? Exp.Loc(s.NameRu, s.NameEn) : m.Id;
                case "character": return CharName(m.Id);
                case "object_state": return Exp.Loc("состояние объекта", "object state");
                default: return m.Id;
            }
        }

        double ToolBonusFor(ExpCharacter actor, ExpNode node, string itemId)
        {
            if (!Lib.Items.TryGetValue(itemId, out var it) || it.Tool == null) return 0;
            double bonus = it.Tool.Bonus;
            return bonus;
        }

        // ================= events =================

        public ExpEventInstance ActiveEvent()
        {
            var n = Current; if (n == null) return null;
            if (n.Event != null && !n.Event.Resolved) return n.Event;
            foreach (var q in n.QueuedEvents) if (!q.Resolved) return q;
            return null;
        }

        public List<InteractionInfo> EventChoices()
        {
            var list = new List<InteractionInfo>();
            var ev = ActiveEvent(); if (ev?.Def == null) return list;
            foreach (var ch in ev.Def.Choices)
            {
                bool used = ev.UsedChoices.Contains(ch.Id);
                bool ok = !used && (ch.Condition == null || Eval(ch.Condition, BestActor(), null, Current));
                list.Add(new InteractionInfo
                {
                    Def = new InteractionDef { Id = ch.Id, Type = "choice", NameRu = ch.TextRu, NameEn = ch.TextEn, TimeCost = ch.TimeCost },
                    Enabled = ok,
                    DisabledReason = used ? Exp.Loc("Уже выбрано", "Already chosen") : Exp.Loc(ch.DisabledReasonRu ?? "Не сейчас", ch.DisabledReasonEn ?? "Not now"),
                    Preview = ch.Check != null && !ch.Check.Hidden ? Exp.Loc(ch.Check.Stat + ", " + DifficultyLabel(ch.Check), ch.Check.Stat + ", " + DifficultyLabel(ch.Check)) : null,
                });
            }
            return list;
        }

        public Outcome ChooseEventOption(string choiceId, string actorId)
        {
            var outcome = new Outcome();
            var ev = ActiveEvent();
            var n = Current;
            if (ev?.Def == null || n == null || Stage != ExpStage.Event) return outcome;
            EventChoice ch = null;
            foreach (var c in ev.Def.Choices) if (c.Id == choiceId) { ch = c; break; }
            if (ch == null || ev.UsedChoices.Contains(choiceId)) return outcome;
            var actor = FindCharacter(actorId) ?? BestActor();
            ev.UsedChoices.Add(choiceId);
            if (ch.Cost != null) ApplyEffects(ch.Cost, outcome, actor, null, n);
            if (ch.Check != null)
            {
                outcome.Check = ResolveCheck(ch.Check, actor, null, n, outcome);
                outcome.NodeCompleted = true;
                ApplyEffects(PickEffects(outcome.Check, ch.OnSuccess, ch.OnPartial, ch.OnCritical, ch.OnFailure, ch.Check), outcome, actor, null, n);
            }
            else if (ch.Direct.Count > 0)
            {
                ApplyEffects(ch.Direct, outcome, actor, null, n);
                outcome.NodeCompleted = true;
            }
            if (ch.TimeCost > 0) AdvanceTime(ch.TimeCost, ch.Check != null && ch.Check.Stat == "сила" ? 1 : 0);
            if (!string.IsNullOrEmpty(ch.ResultTextRu)) outcome.Ru = ch.ResultTextRu;
            if (!string.IsNullOrEmpty(ch.ResultTextEn)) outcome.En = ch.ResultTextEn;

            if (outcome.NodeCompleted)
            {
                ev.Resolved = true;
                ev.ResolvedAtTurn = TimeUnits;
                bool more = false;
                foreach (var q in n.QueuedEvents) if (!q.Resolved) more = true;
                if (!more)
                {
                    n.State = NodeState.Completed;
                    Stage = ExpStage.Active;
                    if (n.Id == EndNodeId) TryFinish();
                }
                // remaining choices disabled — event resolved
            }
            else if (ch.Check != null && !ch.Check.AllowRetry)
            {
                ev.Resolved = true;
                ev.ResolvedAtTurn = TimeUnits;
                n.State = NodeState.Completed;
                Stage = ExpStage.Active;
            }
            if (ev.Def.DelayedEffects.Count > 0 && ev.Resolved)
                foreach (var de in ev.Def.DelayedEffects)
                {
                    if (de.Condition != null && !Eval(de.Condition, actor, null, n)) continue;
                    Queue.Add(new QueuedEvent { EventId = de.EventId, DueAt = TimeUnits + de.AfterUnits, NodeId = de.TargetNode, Cond = null });
                }
            CheckQuests();
            OnChanged?.Invoke();
            return outcome;
        }

        public void TriggerEventById(string eventId, ExpNode node, Outcome outcome)
        {
            if (!Lib.Events.TryGetValue(eventId, out var def)) return;
            node.QueuedEvents.Add(new ExpEventInstance { EventId = def.Id, Def = def, RollSeed = _rng.Next(100000) });
            Stage = ExpStage.Event;
        }

        // ================= encounters =================

        public EncounterDef ActiveEncounter()
        {
            var n = Current;
            if (n == null || Stage != ExpStage.Encounter) return null;
            string id = n.AuthoredEncounter;
            if (id == null && n.PendingEncounterId != null) id = n.PendingEncounterId;
            return id != null && Lib.Encounters.TryGetValue(id, out var e) ? e : null;
        }

        public List<InteractionInfo> EncounterOptions()
        {
            var list = new List<InteractionInfo>();
            var enc = ActiveEncounter(); if (enc == null) return list;
            foreach (var o in enc.Options)
            {
                bool ok = o.Condition == null || Eval(o.Condition, BestActor(), null, Current);
                list.Add(new InteractionInfo
                {
                    Def = new InteractionDef { Id = o.Kind, Type = o.Kind, NameRu = o.TextRu, NameEn = o.TextEn, TimeCost = o.TimeCost },
                    Enabled = ok,
                    DisabledReason = Exp.Loc("Недоступно", "Unavailable"),
                    Preview = o.Check != null && !o.Check.Hidden ? Exp.Loc(o.Check.Stat + ", " + DifficultyLabel(o.Check), o.Check.Stat + ", " + DifficultyLabel(o.Check)) : null,
                });
            }
            return list;
        }

        public Outcome ChooseEncounterOption(string kindIdx, string actorId)
        {
            var outcome = new Outcome();
            var enc = ActiveEncounter(); var n = Current;
            if (enc == null || n == null || Stage != ExpStage.Encounter) return outcome;
            EncounterOption opt = null;
            foreach (var o in enc.Options) if (o.Kind == kindIdx || o.TextRu == kindIdx) { opt = o; break; }
            if (opt == null) return outcome;
            var actor = FindCharacter(actorId) ?? BestActor();

            if (opt.Kind == "fight")
            {
                BeginCombat(enc, opt, outcome);
                OnChanged?.Invoke();
                return outcome;
            }
            if (opt.Check != null)
            {
                outcome.Check = ResolveCheck(opt.Check, actor, null, n, outcome);
                outcome.NodeCompleted = true;
                var effs = PickEffects(outcome.Check, opt.OnSuccess, opt.OnPartial, opt.OnCritical, opt.OnFailure, opt.Check);
                ApplyEffects(effs, outcome, actor, null, n);
                // failed negotiation may escalate into combat
                if ((outcome.Check.Critical || (!outcome.Check.Success && !outcome.Check.Partial)) && effs.Exists(e => e.Kind == "combat_start"))
                { /* applied via effects */ }
            }
            else ApplyEffects(opt.OnSuccess, outcome, actor, null, n);
            if (opt.TimeCost > 0) AdvanceTime(opt.TimeCost, opt.Kind == "fight" ? 2 : 1);
            if (!string.IsNullOrEmpty(opt.ResultTextRu)) outcome.Ru = opt.ResultTextRu;
            if (!string.IsNullOrEmpty(opt.ResultTextEn)) outcome.En = opt.ResultTextEn;
            if (outcome.StartedCombat) { OnChanged?.Invoke(); return outcome; }

            n.State = NodeState.Completed;
            n.AuthoredEncounter = null;
            n.PendingEncounterId = null;
            Stage = ExpStage.Active;
            if (n.Id == EndNodeId) TryFinish();
            CheckQuests();
            OnChanged?.Invoke();
            return outcome;
        }

        public void BeginCombat(EncounterDef enc, EncounterOption opt, Outcome outcome)
        {
            var req = new CombatRequest { ContextId = enc?.Id, ReturnTo = "expedition" };
            if (enc != null)
            {
                req.Enemies = enc.Enemies;
                req.Ru = enc.TextRu; req.En = enc.TextEn;
            }
            if (!string.IsNullOrEmpty(opt?.CombatId) && Lib.Combats.TryGetValue(opt.CombatId, out var cd)) req.Definition = cd;
            StartCombat(req, outcome);
        }

        public void StartCombat(CombatRequest req, Outcome outcome)
        {
            outcome.StartedCombat = true;
            outcome.CombatId = req.Definition?.Id ?? req.ContextId;
            Stage = ExpStage.Combat;
            PendingCombatId = outcome.CombatId;
            PendingCombatReturnTo = req.ReturnTo;
            PendingCombatContext = req.ContextId;
            if (req.Definition != null)
                foreach (var kv in req.Definition.Enemies) PendingCombatEnemies.Add(kv.Key + ":" + kv.Value);
            if (req.Enemies != null)
                foreach (var kv in req.Enemies) PendingCombatEnemies.Add(kv.Key + ":" + kv.Value);
            // v2 §3: roster of the living at request time = exactly the set that can "fall in combat"
            PendingCombatPartyIds.Clear();
            foreach (var ch in Party) if (ch.InParty && ch.Hp > 0) PendingCombatPartyIds.Add(ch.Id);
            var handler = OnCombatRequested;
            if (handler != null) { handler(req); return; }
            if (ExpeditionRuntimeStatics.Bridge != null && ExpeditionRuntimeStatics.Bridge.TryStartCombat(this, req)) return;
            // built-in mini-combat lives in ExpeditionCombat; view drives it
        }

        /// <summary>Called when combat resolves (mini-combat or external bridge).</summary>
        public Outcome CombatFinished(string result, Dictionary<string, object> extras)
        {
            var outcome = new Outcome();
            var n = Current;
            CombatDef cd = null;
            if (PendingCombatId != null) Lib.Combats.TryGetValue(PendingCombatId, out cd);
            EncounterDef enc = null;
            if (PendingCombatContext != null) Lib.Encounters.TryGetValue(PendingCombatContext, out enc);
            if (extras != null && extras.TryGetValue("victor", out object v) && (v as string) == "party")
            {
                if (cd != null) ApplyEffects(cd.OnVictory, outcome, null, null, n);
                else if (enc != null)
                {
                    var opt = enc.Options.Find(o => o.Kind == "fight");
                    if (opt != null) ApplyEffects(opt.OnSuccess, outcome, null, null, n);
                }
                if (cd != null && cd.OnObjectiveMet.Count > 0 && extras.TryGetValue("objective_met", out object om) && om is bool omb && omb)
                    ApplyEffects(cd.OnObjectiveMet, outcome, null, null, n);
                outcome.Toasts.Add(Exp.Loc("Победа.", "Victory."));
            }
            else if (result == "retreat")
            {
                if (cd != null) ApplyEffects(cd.OnRetreat, outcome, null, null, n);
                outcome.Toasts.Add(Exp.Loc("Отступление.", "Retreat."));
                AdvanceTime(2, 2);
            }
            else if (result == "negotiated")
            {
                outcome.Toasts.Add(Exp.Loc("Уладилось без крови.", "Resolved without blood."));
            }
            else
            {
                if (cd != null) ApplyEffects(cd.OnDefeat, outcome, null, null, n);
                else if (enc != null)
                {
                    var opt = enc.Options.Find(o => o.Kind == "fight");
                    if (opt != null) ApplyEffects(opt.OnFailure, outcome, null, null, n);
                }
                outcome.Toasts.Add(Exp.Loc("Вас скрутили.", "You were overpowered."));
            }
            // v2 §3: a fallen ally returns from this combat with 1 HP (any completed outcome).
            ReviveFallenAfterCombat(outcome);
            if (cd != null && cd.ReturnTo == "novel") { FinishToNovel(outcome); }
            PendingCombatId = null; PendingCombatEnemies.Clear();
            Combat = null;
            FullBattle = null;
            if (Stage == ExpStage.Combat) Stage = ExpStage.Active;
            if (n != null && n.State != NodeState.Completed)
            {
                n.State = NodeState.Completed;
                n.AuthoredEncounter = null; n.PendingEncounterId = null;
            }
            if (result == "defeat") CheckPartyStatus();
            if (n != null && n.Id == EndNodeId && Stage == ExpStage.Active) TryFinish();
            CheckQuests();
            OnChanged?.Invoke();
            return outcome;
        }

        /// <summary>
        /// Spec v2 §3: anyone from this combat's participant roster who ended at HP<=0 gets up with
        /// exactly 1 HP — not a full heal, not the survivors, not the allies who were already down
        /// when the combat started. Runs for every completed outcome (victory/defeat/retreat/negotiated).
        /// </summary>
        void ReviveFallenAfterCombat(Outcome outcome)
        {
            var ids = PendingCombatPartyIds;
            bool scoped = ids != null && ids.Count > 0;
            foreach (var ch in Party)
            {
                if (!ch.InParty || ch.Hp > 0) continue;
                if (scoped && !ids.Contains(ch.Id)) continue;
                ch.Hp = 1;
                ch.Down = false;
                string nm = Exp.Loc(ch.Def != null ? ch.Def.NameRu : ch.Id, ch.Def != null ? ch.Def.NameEn : ch.Id);
                outcome.Toasts.Add(Exp.Loc(nm + ": пришёл в себя (1 HP).", nm + ": comes to (1 HP)."));
                JournalAdd("combat", nm, Exp.Loc("восстановлен после боя (1 HP)", "revived after combat (1 HP)"));
            }
            if (PendingCombatPartyIds != null) PendingCombatPartyIds.Clear();
        }

        // ================= inventory =================

        public int CountItem(string itemId)
        {
            int c = 0;
            foreach (var s in Inventory) if (s.ItemId == itemId) c += s.Count;
            return c;
        }

        public bool HasItemAny(string itemId) => CountItem(itemId) > 0;

        public string ItemName(string itemId)
            => Lib.Items.TryGetValue(itemId, out var it) ? it.Name : itemId;

        public string CharName(string id)
        {
            foreach (var ch in Party) if (ch.Id == id) return Exp.Loc(ch.Def?.NameRu, ch.Def?.NameEn) ?? id;
            return id;
        }

        public void AddItem(string itemId, int count, bool silent = false, Outcome outcome = null)
        {
            if (!Lib.Items.TryGetValue(itemId, out var def)) { if (!silent) outcome?.Toasts.Add("? " + itemId); return; }
            for (int i = 0; i < Inventory.Count && count > 0; i++)
            {
                var s = Inventory[i];
                if (s.ItemId != itemId || def.IsUnique || def.IsQuestItem) continue;
                int room = Math.Max(0, def.StackLimit * s.Def.SlotLimit - s.Count);
                int take = Math.Min(room, count);
                s.Count += take; count -= take;
            }
            if (count > 0)
            {
                var st = new ExpItemStack { ItemId = itemId, Def = def, Count = count, UsesLeft = def.Tool?.Uses ?? -1 };
                Inventory.Add(st);
            }
            if (!silent)
            {
                string line = def.Name + " x" + count;
                outcome?.Toasts.Add(Exp.Loc("Найдено: ", "Found: ") + line);
                LogLoot(itemId, count);
            }
            JournalAdd("loot", Exp.Loc("Находка", "Find"), def.Name);
        }

        public bool RemoveItem(string itemId, int count)
        {
            for (int i = Inventory.Count - 1; i >= 0 && count > 0; i--)
            {
                var s = Inventory[i];
                if (s.ItemId != itemId) continue;
                int take = Math.Min(s.Count, count);
                s.Count -= take; count -= take;
                if (s.Count <= 0) Inventory.RemoveAt(i);
            }
            return count == 0;
        }

        void LogLoot(string itemId, int count) { /* loot history for telemetry/tests */ _lootLog.Add(itemId + "x" + count); }
        readonly List<string> _lootLog = new List<string>();
        public IReadOnlyList<string> LootLog => _lootLog;

        public Outcome UseItem(string itemId, string actorId, string objectInstanceId)
        {
            var outcome = new Outcome();
            var stack = Inventory.Find(s => s.ItemId == itemId);
            if (stack?.Def == null) { outcome.Toasts.Add(Exp.Loc("Нет предмета", "No item")); return outcome; }
            if (!stack.Def.UsableInExpedition) { outcome.Toasts.Add(Exp.Loc("Здесь это бесполезно", "Useless here")); return outcome; }
            var actor = FindCharacter(actorId) ?? BestActor();
            ExpObjectInstance obj = null;
            if (objectInstanceId != null) obj = Current?.Room?.Find(objectInstanceId);
            bool used = false;
            if (stack.Def.TargetType == "character" && actor != null)
            {
                ApplyEffects(stack.Def.UseEffects, outcome, actor, obj, Current);
                used = true;
            }
            else if (stack.Def.TargetType == "object" && obj != null)
            {
                // apply via matching interaction if any, else generic effects
                InteractionDef best = null;
                if (obj.Def != null)
                    foreach (var i in obj.Def.Interactions)
                        if (i.Tags.Contains("item:" + itemId) && (i.Condition == null || Eval(i.Condition, actor, obj, Current)))
                        { best = i; break; }
                if (best != null) return DoInteraction(obj.InstanceId, best.Id, actorId);
                ApplyEffects(stack.Def.UseEffects, outcome, actor, obj, Current);
                used = true;
            }
            else
            {
                ApplyEffects(stack.Def.UseEffects, outcome, actor, obj, Current);
                used = true;
            }
            if (used)
            {
                if (stack.Def.ConsumptionRule != "never")
                {
                    if (stack.Def.Tool != null && stack.Def.Tool.Uses > 0 && stack.UsesLeft > 0) stack.UsesLeft--;
                    else RemoveItem(itemId, 1);
                }
                if (stack.Def.UseTime > 0) AdvanceTime(stack.Def.UseTime, 0);
                outcome.Toasts.Add(Exp.Loc("Использовано: " + stack.Def.NameRu, "Used: " + stack.Def.NameEn));
                CheckQuests();
                OnChanged?.Invoke();
            }
            return outcome;
        }

        /// <summary>§2.3: equipping physically moves the item — out of the shared pack, and the
        /// displaced piece goes back into it. Returns null on success, otherwise the localized
        /// reason the equip was refused; a refusal never touches inventory or character state.</summary>
        public string Equip(string actorId, string itemId)
        {
            var ch = FindCharacter(actorId);
            if (ch == null) return Exp.Loc("Кому надеть — не выбрано.", "No actor selected.");
            if (!ch.IsAlive) return Exp.Loc(CharName(ch.Id) + " без сознания — снаряжение не надеть.", CharName(ch.Id) + " is down — cannot equip.");
            if (Stage != ExpStage.Active) return Exp.Loc("Сейчас идёт событие — инвентарь закрыт.", "An event has the floor — the pack is closed.");
            var stack = Inventory.Find(s => s.ItemId == itemId && s.Count > 0);
            if (stack?.Def == null) return Exp.Loc("Такой вещи нет в рюкзаке.", "That item is not in the pack.");
            string slot = stack.Def.Category == "weapon" ? "weapon" : stack.Def.Category == "armor" ? "armor" : null;
            if (slot == null) return Exp.Loc("Это не надевается.", "This is not wearable.");
            string curId = slot == "weapon" ? ch.WeaponId : ch.ArmorId;
            if (curId == itemId) return Exp.Loc("Уже надето: " + stack.Def.NameRu, "Already equipped: " + stack.Def.NameEn);
            if (!RemoveItem(itemId, 1)) return Exp.Loc("Не удалось достать вещь из рюкзака.", "Could not take it out of the pack.");
            if (!string.IsNullOrEmpty(curId)) AddItem(curId, 1, true);   // the displaced item returns to the pile
            if (slot == "weapon") ch.WeaponId = itemId; else ch.ArmorId = itemId;
            JournalAdd("gear", Exp.Loc("Снаряжение", "Gear"), CharName(ch.Id) + ": " + Exp.Loc(stack.Def.NameRu, stack.Def.NameEn));
            OnChanged?.Invoke();
            return null;
        }

        /// <summary>Take the slot's item back into the pack (spec §2.3 replacement rules, manual part).</summary>
        public string Unequip(string actorId, string slot)
        {
            var ch = FindCharacter(actorId);
            if (ch == null) return Exp.Loc("Кто снимает — не выбрано.", "No actor selected.");
            if (Stage != ExpStage.Active) return Exp.Loc("Сейчас идёт событие — инвентарь закрыт.", "An event has the floor — the pack is closed.");
            string curId = slot == "weapon" ? ch.WeaponId : slot == "armor" ? ch.ArmorId : null;
            if (string.IsNullOrEmpty(curId)) return Exp.Loc("Слот пуст.", "Slot is empty.");
            if (slot == "weapon") ch.WeaponId = null; else ch.ArmorId = null;
            AddItem(curId, 1, true);
            OnChanged?.Invoke();
            return null;
        }

        // ================= party helpers =================

        public ExpCharacter FindCharacter(string id)
        {
            if (id == null) return null;
            foreach (var ch in Party) if (ch.Id == id) return ch;
            return null;
        }

        public ExpCharacter BestActor()
        {
            ExpCharacter best = null;
            foreach (var ch in Party) { if (!ch.InParty || !ch.IsAlive) continue; if (best == null || ch.Hp > best.Hp) best = ch; }
            return best ?? (Party.Count > 0 ? Party[0] : null);
        }

        public ExpCharacter BestAt(string stat)
        {
            ExpCharacter best = null; double bv = double.MinValue;
            foreach (var ch in Party)
            {
                if (!ch.InParty || !ch.IsAlive) continue;
                double v = ch.Stat(stat, this);
                if (v > bv) { bv = v; best = ch; }
            }
            return best;
        }

        public void CheckPartyStatus()
        {
            bool allDown = true;
            foreach (var ch in Party)
            {
                if (!ch.InParty) continue;
                if (ch.Down) continue;
                if (ch.Hp <= 0)
                {
                    ch.Down = true;
                    JournalAdd("story", Exp.Loc(ch.Def != null ? ch.Def.NameRu : ch.Id, ch.Def != null ? ch.Def.NameEn : ch.Id), Exp.Loc("без сознания", "is down"));
                    // protagonist never dies outright unless balance allows
                    bool isLead = Party.IndexOf(ch) == 0;
                    if (isLead && _balance != null && !_balance.AllowProtagonistDeath && ch.WoundLevel == "none")
                    {
                        ch.WoundLevel = "severe";
                        ch.Hp = 1;
                        ch.Down = false;
                        AddStatus(ch, "STATUS_WOUND_SEVERE");
                    }
                }
                if (!ch.Down && ch.Hp > 0) allDown = false;
            }
            if (allDown && Party.Exists(p => p.InParty))
            {
                var o = new Outcome();
                FailExpedition(Exp.Loc("Группа выведена из строя. Эвакуация.", "Party incapacitated. Evacuating."), o);
                OnChanged?.Invoke();
            }
        }

        public void AddStatus(ExpCharacter ch, string statusId)
        {
            if (ch == null || !Lib.Statuses.TryGetValue(statusId, out var def)) return;
            var ex = ch.FindStatus(statusId);
            if (ex != null) { ex.RemainingUnits = def.DurationUnits; return; }
            ch.Statuses.Add(new ExpStatusInstance { StatusId = statusId, Def = def, RemainingUnits = def.DurationUnits, Source = "expedition" });
        }

        // ================= conditions =================

        public bool FlagTruthy(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            Flags.TryGetValue(name, out object v);
            if (v == null) return false;
            if (v is bool b) return b;
            if (v is double d) return d != 0;
            if (v is string s) return !(string.IsNullOrEmpty(s) || s == "false" || s == "0");
            return true;
        }

        public bool Eval(Conditions c, ExpCharacter actor, ExpObjectInstance obj, ExpNode node)
        {
            if (c == null) return true;
            foreach (var f in c.Flags) if (!f.Evaluate(FlagsView)) return false;
            foreach (var ir in c.ItemsRequired)
            {
                bool ok = false;
                foreach (var alt in ir.Split('|')) if (CountItem(alt.Trim()) > 0) { ok = true; break; }
                if (!ok) return false;
            }
            foreach (var ifb in c.ItemsForbidden) if (CountItem(ifb) > 0) return false;
            foreach (var cp in c.CharactersPresent)
            {
                bool ok = false;
                foreach (var ch in Party) if (ch.InParty && ch.Id == cp) { ok = true; break; }
                if (!ok) return false;
            }
            foreach (var sp in c.StatusesPresent)
            {
                bool ok = false;
                foreach (var ch in Party) if (ch.FindStatus(sp) != null) { ok = true; break; }
                if (!ok) return false;
            }
            foreach (var sf in c.StatusesForbidden)
                foreach (var ch in Party) if (ch.FindStatus(sf) != null) return false;
            foreach (var os in c.ObjectsInState)
            {
                var parts = os.Split(':');
                bool ok = false;
                foreach (var n in Nodes)
                {
                    var o = n.Room?.Find(parts[0]);
                    if (o != null && (parts.Length < 2 || o.State == parts[1])) { ok = true; break; }
                }
                if (!ok) return false;
            }
            int visited = VisitedCount();
            if (visited < c.MinNodesVisited || visited > c.MaxNodesVisited) return false;
            if (!string.IsNullOrEmpty(c.NodeVisited) && (Find(c.NodeVisited)?.State != NodeState.Visited && Find(c.NodeVisited)?.State != NodeState.Completed)) return false;
            if (!string.IsNullOrEmpty(c.NodeNotVisited) && (Find(c.NodeNotVisited)?.State == NodeState.Visited || Find(c.NodeNotVisited)?.State == NodeState.Completed)) return false;
            return true;
        }

        Dictionary<string, object> FlagsView => Flags;

        public int VisitedCount()
        {
            int n = 0;
            foreach (var nd in Nodes) if (nd.State == NodeState.Visited || nd.State == NodeState.Completed) n++;
            return n;
        }

        public IReadOnlyDictionary<string, string> NovelFlagsAtStart => _novelFlagsAtStart;

        // ================= effects =================

        public void ApplyEffects(List<Effect> effects, Outcome outcome, ExpCharacter actor, ExpObjectInstance obj, ExpNode node)
        {
            if (effects == null) return;
            foreach (var e in effects)
            {
                if (e.Condition != null && !Eval(e.Condition, actor, obj, node)) continue;
                switch (e.Kind)
                {
                    case "item_add":
                        AddItem(e.Id, Math.Max(1, e.Count), e.Hidden, outcome); break;
                    case "item_remove": case "item_consume":
                        if (e.Kind == "item_consume" && e.Target != null)
                        {
                            var st = Inventory.Find(s => s.ItemId == e.Id);
                            if (st != null && st.UsesLeft > 0 && --st.UsesLeft <= 0) RemoveItem(e.Id, 1);
                        }
                        else RemoveItem(e.Id, Math.Max(1, e.Count)); break;
                    case "status_add":
                        {
                            var target = e.Scope == "party" ? null : actor ?? BestActor();
                            if (e.Scope == "party") { foreach (var ch in Party) if (ch.InParty && ch.IsAlive) AddStatus(ch, e.Id); }
                            else AddStatus(target, e.Id);
                        }
                        break;
                    case "status_remove":
                        {
                            foreach (var ch in Party)
                            {
                                var ex = ch.FindStatus(e.Id);
                                if (ex != null) ch.Statuses.Remove(ex);
                            }
                        }
                        break;
                    case "hp": case "heal": case "damage":
                        {
                            double amt = e.Amount;
                            if (e.Kind == "heal") amt = Math.Abs(amt);
                            if (e.Kind == "damage") amt = -Math.Abs(amt);
                            if (e.Scope == "party") { foreach (var ch in Party) if (ch.InParty && ch.IsAlive) ApplyHp(ch, amt, outcome, e.Kind); }
                            else ApplyHp(actor ?? BestActor(), amt, outcome, e.Kind);
                        }
                        break;
                    case "wound":
                        {
                            var ch = actor ?? BestActor();
                            if (ch != null)
                            {
                                ch.WoundLevel = e.Id == "severe" ? "severe" : "light";
                                AddStatus(ch, e.Id == "severe" ? "STATUS_WOUND_SEVERE" : "STATUS_WOUND_LIGHT");
                            }
                        }
                        break;
                    case "flag":
                        SetFlag(e.Target, e.Value != null ? (object)e.Value : (e.Amount != 0 ? (object)e.Amount : true)); break;
                    case "novel_flag":
                        if (e.Target != null) NovelReturnFlags[e.Target] = e.Value ?? "true"; break;
                    case "clue":
                        {
                            string text = Exp.Loc(e.TextRu, e.TextEn) ?? e.Id;
                            if (!Clues.Contains(text)) Clues.Add(text);
                            if (!e.Hidden) outcome?.Toasts.Add(Exp.Loc("Улика: ", "Clue: ") + text);
                            JournalAdd("clue", Exp.Loc("Улика", "Clue"), text);
                        }
                        break;
                    case "journal":
                        JournalAdd("story", Exp.Loc(e.TextRu, e.Id) ?? "", Exp.Loc(e.TextEn, null)); break;
                    case "toast":
                        outcome?.Toasts.Add(Exp.Loc(e.TextRu, e.TextEn)); break;
                    case "object_state":
                        {
                            foreach (var n in Nodes)
                            {
                                var o = n.Room?.Find(e.Target);
                                if (o != null)
                                {
                                    o.State = e.Id ?? e.Value;
                                    // an event altering an object reveals it (hidden tier 2, spec §12.1)
                                    o.Discovered = true;
                                    break;
                                }
                            }
                        }
                        break;
                    case "node_reveal":
                        {
                            var n = Find(e.Target);
                            if (n != null) n.SetAvailable();
                        }
                        break;
                    case "route_unlock":
                        {
                            var parts = (e.Target ?? string.Empty).Split('>');
                            if (parts.Length == 2)
                            {
                                var a = Find(parts[0].Trim());
                                var b = Find(parts[1].Trim());
                                if (a != null && b != null)
                                {
                                    string link = ExpeditionGenerator.LinkKey(a.Id, b.Id);
                                    if (a.EdgeTo(b.Id) == null) a.Edges.Add(new ExpEdge { To = b.Id, LinkId = link, TimeCost = _balance?.MoveTimeCost ?? 1 });
                                    if (b.EdgeTo(a.Id) == null) b.Edges.Add(new ExpEdge { To = a.Id, LinkId = link, IsBack = true, TimeCost = _balance?.MoveTimeCost ?? 1 });
                                    SetLinkBlocked(link, false, null, null);
                                    b.State = b.State == NodeState.Locked || b.State == NodeState.Blocked ? NodeState.Available : b.State;
                                }
                            }
                        }
                        break;
                    case "route_block":
                        {
                            var parts = (e.Target ?? string.Empty).Split('>');
                            if (parts.Length == 2)
                            {
                                var a = Find(parts[0].Trim());
                                var b = Find(parts[1].Trim());
                                if (a != null && b != null)
                                {
                                    SetLinkBlocked(ExpeditionGenerator.LinkKey(a.Id, b.Id), true, e.TextRu, e.TextEn);
                                    EnsureNotStranded();
                                }
                            }
                        }
                        break;
                    case "noise": Noise = Math.Max(0, Noise + (int)e.Amount); break;
                    case "alert": Alert = Math.Max(0, Alert + (int)e.Amount); Noise = Math.Max(Noise, 3); break;
                    case "time": AdvanceTime((int)e.Amount, 0); break;
                    case "combat_start":
                        {
                            if (Lib.Combats.TryGetValue(e.Id, out var cd))
                            {
                                var req = new CombatRequest { Definition = cd, ReturnTo = cd.ReturnTo, ContextId = cd.Id };
                                StartCombat(req, outcome);
                            }
                        }
                        break;
                    case "event_queue":
                        Queue.Add(new QueuedEvent { EventId = e.Id, DueAt = TimeUnits + (e.Amount > 0 ? (int)e.Amount : 1), NodeId = e.Target ?? "current" }); break;
                    case "event_now":
                        TriggerEventById(e.Id, node ?? Current, outcome); break;
                    case "loot":
                        {
                            foreach (var kv in RollLoot(e.Id, e.Count)) AddItem(kv.Key, kv.Value, e.Hidden, outcome);
                        }
                        break;
                    case "resource":
                        SetFlag(e.Target, FlagNumber(e.Target) + e.Amount); break;
                    case "objective":
                        {
                            if (Quests.TryGetValue(e.Target, out var qs)) { qs.State = e.Id ?? "active"; outcome.QuestTurned = true; }
                        }
                        break;
                    case "move_party":
                        {
                            var t = Find(e.Target);
                            if (t != null && t.State != NodeState.Blocked) { CurrentNodeId = t.Id; t.State = t.State == NodeState.Locked ? NodeState.Available : t.State; }
                        }
                        break;
                }
            }
        }

        /// <summary>Block/unblock a route in both directions (edges share LinkId after mirroring).</summary>
        void SetLinkBlocked(string link, bool blocked, string reasonRu, string reasonEn)
        {
            if (string.IsNullOrEmpty(link)) return;
            foreach (var n in Nodes)
                foreach (var ed in n.Edges)
                    if (ed.LinkId == link)
                    {
                        ed.Blocked = blocked;
                        ed.BlockedReasonRu = blocked ? reasonRu : null;
                        ed.BlockedReasonEn = blocked ? reasonEn : null;
                    }
        }

        /// <summary>Spec §22 softlock guard: when sealed routes leave no unblocked path to the
        /// extraction point, the run resolves on the spot instead of wandering until the timer.
        /// Conditions are ignored in the walk — a door you could still unlock counts as a route.</summary>
        /// <summary>Spec §22 softlock guard, Этап 4 constraint #2: forced withdrawal is the LAST
        /// insurance, not routing logic. When sealed routes leave no unblocked path to extraction,
        /// the runtime first looks for ways to resolve the situation — an openable (condition-gated)
        /// route still exists, unresolved content here can change the world, an enabled interaction
        /// can break through. Only when nothing remains does the run resolve on the spot.</summary>
        void EnsureNotStranded()
        {
            if (Stage != ExpStage.Active || Current == null) return;
            var seen = new HashSet<string>();
            var stack = new Stack<string>();
            stack.Push(Current.Id);
            bool openableRouteExists = false;
            while (stack.Count > 0)
            {
                string id = stack.Pop();
                if (!seen.Add(id)) continue;
                if (id == EndNodeId) return;
                var n = Find(id);
                if (n == null) continue;
                foreach (var e in n.Edges)
                {
                    if (e.Blocked) continue;
                    if (e.Condition != null) openableRouteExists = true;   // gated, not gone
                    var t = Find(e.To);
                    if (t != null && t.State != NodeState.Blocked && !seen.Contains(t.Id)) stack.Push(t.Id);
                }
            }
            if (openableRouteExists) return;
            if (HasResolutionMeans())
            {
                Journal.Add(new ExpJournalEntry { Turn = TimeUnits, Kind = "alert",
                    Title = Exp.Loc("Отрезаны", "Cut off"),
                    Text = Exp.Loc("Прямых путей к выходу нет — но ситуация ещё разрешима, ищите решение на месте.",
                                   "No direct route to the extraction — but the situation is still solvable; work it here."),
                    NodeId = Current.Id });
                return;
            }
            var o = new Outcome();
            o.Toasts.Add(Exp.Loc("Путь к точке выхода отрезан — уходим как есть.", "Route to the extraction point is cut — falling back."));
            FailExpedition(Exp.Loc("Отрезаны: вынужденный отход", "Cut off: forced withdrawal"), o);
        }

        /// <summary>Anything that can still change the situation from where we stand: a pending
        /// encounter, unresolved events here, or an enabled interaction in the current room.</summary>
        bool HasResolutionMeans()
        {
            var cur = Current;
            if (cur == null) return false;
            if (cur.PendingEncounterId != null) return true;
            if (cur.Event != null && !cur.Event.Resolved) return true;
            foreach (var q in cur.QueuedEvents) if (!q.Resolved) return true;
            if (cur.Room != null)
                foreach (var obj in cur.Room.Objects)
                {
                    if (!obj.Discovered) continue;
                    foreach (var actor in Party)
                    {
                        if (!actor.InParty || actor.Down) continue;
                        var list = Interactions(obj.InstanceId, actor.Id);
                        if (list == null) continue;
                        foreach (var info in list) if (info.Enabled) return true;
                    }
                }
            return false;
        }

        double FlagNumber(string name)
        {
            Flags.TryGetValue(name, out object v);
            if (v is double d) return d;
            if (v is string s && double.TryParse(s, out double p)) return p;
            return 0;
        }

        public void SetFlag(string name, object value)
        {
            if (string.IsNullOrEmpty(name)) return;
            Flags[name] = value;
            OnFlagChanged?.Invoke(name, value);
        }

        public event Action<string, object> OnFlagChanged;

        void ApplyHp(ExpCharacter ch, double amount, Outcome outcome, string cause)
        {
            if (ch == null) return;
            ch.Hp = Math.Min(ch.HpMax, Math.Max(0, ch.Hp + amount));
            if (amount < 0 && ch.Hp <= 0 && outcome != null)
                outcome.Toasts.Add(Exp.Loc((ch.Def != null ? ch.Def.NameRu : ch.Id) + " без сознания", (ch.Def != null ? ch.Def.NameEn : ch.Id) + " is down"));
            CheckPartyStatus();
        }

        public List<KeyValuePair<string, int>> RollLoot(string tableId, int rolls)
        {
            var result = new List<KeyValuePair<string, int>>();
            if (!Lib.LootTables.TryGetValue(tableId, out var t)) return result;
            for (int r = 0; r < Math.Max(1, rolls); r++)
            {
                int total = 0;
                foreach (var en in t.Entries) if (en.Weight > 0 && Eval(en.Condition, BestActor(), null, Current)) total += en.Weight;
                if (total <= 0) continue;
                int roll = _rng.Next(total);
                foreach (var en in t.Entries)
                {
                    if (en.Weight <= 0 || !Eval(en.Condition, BestActor(), null, Current)) continue;
                    if (roll < en.Weight)
                    {
                        if (en.ItemId != "NO_THING" && en.ItemId != "NOTHING")
                        {
                            int n = en.Min >= en.Max ? en.Min : _rng.Next(en.Min, en.Max);
                            result.Add(new KeyValuePair<string, int>(en.ItemId, n));
                        }
                        break;
                    }
                    roll -= en.Weight;
                }
            }
            return result;
        }

        // ================= quests =================

        void CheckQuests()
        {
            foreach (var qs in Quests.Values)
            {
                var def = qs.Def;
                if (def == null) continue;
                if (qs.State == "locked" && def.Activate != null && Eval(def.Activate, BestActor(), null, Current))
                { qs.State = "active"; JournalAdd("story", Exp.Loc("Новая цель: ", "New objective: ") + Exp.Loc(def.NameRu, def.NameEn), null); }
                if (qs.State == "active")
                {
                    if (def.Complete != null && Eval(def.Complete, BestActor(), null, Current))
                    {
                        qs.State = "complete";
                        var o = new Outcome();
                        ApplyEffects(def.Rewards, o, null, null, Current);
                        JournalAdd("story", Exp.Loc("Цель выполнена: ", "Objective done: ") + Exp.Loc(def.NameRu, def.NameEn), null);
                    }
                    else if (def.Fail != null && Eval(def.Fail, BestActor(), null, Current))
                    {
                        qs.State = "failed";
                        ApplyEffects(def.OnFail, new Outcome(), null, null, Current);
                        JournalAdd("story", Exp.Loc("Цель сорвана: ", "Objective failed: ") + Exp.Loc(def.NameRu, def.NameEn), null);
                    }
                }
            }
        }

        void AdvanceNodeProgress(ExpNode n, Outcome o)
        {
            n.TimeSpent += 1;
            // node completes when its event is resolved or its room has no unresolved content
            if (n.Type == NodeType.Loot && n.Event != null && n.Event.Resolved) n.State = NodeState.Completed;
        }

        // ================= finish =================

        public bool IsOver => Stage == ExpStage.Completed || Stage == ExpStage.Failed;

        public void RequestEvacuate()
        {
            if (Stage == ExpStage.Completed || Stage == ExpStage.Failed) return;
            Stage = ExpStage.Evacuating;
            var o = new Outcome();
            CompleteExpedition(o, Exp.Loc("Эвакуация по вашему решению.", "Evacuation by your decision."), partial: !AllPrimaryDone());
            OnChanged?.Invoke();
        }

        bool AllPrimaryDone()
        {
            foreach (var q in Quests.Values)
                if (q.Def != null && q.Def.Type == "primary" && q.State != "complete") return false;
            return true;
        }

        void TryFinish()
        {
            var n = Current;
            if (n == null || n.Id != EndNodeId) return;
            bool storyDone = n.Type == NodeType.StoryNode && (n.Event == null || n.Event.Resolved);
            if (storyDone || AllPrimaryDone())
            {
                var o = new Outcome();
                CompleteExpedition(o, Exp.Loc("Маршрут пройден до точки эвакуации.", "Route completed to the extraction point."), partial: !AllPrimaryDone());
            }
        }

        void CompleteExpedition(Outcome outcome, string summary, bool partial)
        {
            ApplyEffects(Cfg.CompletionRewards, outcome, null, null, Current);
            Stage = ExpStage.Completed;
            ResultSummaryRu = summary; ResultSummaryEn = summary;
            if (partial) JournalAdd("system", Exp.Loc("Завершено частично", "Partially completed"), null);
            BuildReturnFlags();
            outcome.ExpeditionOver = true;
        }

        void FailExpedition(string summary, Outcome outcome)
        {
            if (Stage == ExpStage.Completed || Stage == ExpStage.Failed) return;
            Stage = ExpStage.Failed;
            ResultSummaryRu = summary; ResultSummaryEn = summary;
            ApplyEffects(Cfg.OnFail, outcome ?? new Outcome(), null, null, Current);
            BuildReturnFlags();
            if (outcome != null) outcome.ExpeditionOver = true;
        }

        void FinishToNovel(Outcome outcome)
        {
            FailExpedition(Exp.Loc("Экспедиция прервана.", "Expedition interrupted."), outcome);
        }

        public void BuildReturnFlags()
        {
            NovelReturnFlags.Clear();
            foreach (var kv in Cfg.ReturnFlags)
            {
                Flags.TryGetValue(kv.Key, out object v);
                string s;
                if (v == null) s = string.Empty;
                else if (v is bool b) s = b ? "true" : "false";
                else if (v is double d) s = d.ToString(System.Globalization.CultureInfo.InvariantCulture);
                else s = v.ToString();
                if (string.IsNullOrEmpty(s)) s = FlagTruthy(kv.Key) ? "true" : "false";
                NovelReturnFlags[kv.Value] = s;
            }
            NovelReturnFlags[(Cfg.Id ?? "EXP_X") + "_RESULT"] = Stage == ExpStage.Completed ? (AllPrimaryDone() ? "full" : "partial") : "failed";
            if (Clues.Count > 0) NovelReturnFlags[(Cfg.Id ?? "EXP_X") + "_CLUES"] = string.Join("|", Clues);
        }

        // ================= journal =================

        public void JournalAdd(string kind, string title, string text)
        {
            if (string.IsNullOrEmpty(title) && string.IsNullOrEmpty(text)) return;
            Journal.Add(new ExpJournalEntry { Turn = TimeUnits, Kind = kind, Title = title, Text = text });
            if (Journal.Count > 200) Journal.RemoveAt(0);
        }

        // ================= discovery visibility =================

        public bool ObjectVisible(ExpObjectInstance o)
        {
            if (o == null) return false;
            if (o.MinRankForVisibility >= 1 && !o.Discovered) return false;
            if (o.ShowIfFlag != null && !FlagTruthy(o.ShowIfFlag)) return false;
            if (o.HideIfFlag != null && FlagTruthy(o.HideIfFlag)) return false;
            return true;
        }

        public void DiscoverObject(ExpObjectInstance o) { if (o != null) o.Discovered = true; }

        /// <summary>Search the whole room: reveals rank-1 objects on a check.</summary>
        public Outcome SearchRoom(string actorId)
        {
            var outcome = new Outcome();
            var n = Current; if (n?.Room == null) return outcome;
            if (n.Room.Searched)
            {   // v2 §11: protection lives in the Runtime, not in the UI
                outcome.Toasts.Add(Exp.Loc("Помещение уже осмотрено — второй раз тех же глаз не даёт.",
                                           "The room has already been searched."));
                return outcome;
            }
            var actor = FindCharacter(actorId) ?? BestActor();
            var fakeCheck = new CheckDef { Stat = "наблюдательность", Difficulty = 2, AllowRetry = true };
            var res = ResolveCheck(fakeCheck, actor, null, n, outcome);
            outcome.Check = res;
            if (res.Success || res.Partial)
            {
                n.Room.Searched = true;     // the search was performed: no second reward roll, no second time cost
                int found = 0;
                foreach (var o in n.Room.Objects)
                    if (!o.Discovered && o.MinRankForVisibility == 1) { o.Discovered = true; found++; }
                outcome.Toasts.Add(found > 0
                    ? Exp.Loc("Вы нашли: " + found + " скрытых объектов", "Found: " + found + " hidden objects")
                    : Exp.Loc("Ничего нового.", "Nothing new."));
                if (found > 0) n.State = NodeState.Visited;
            }
            else outcome.Toasts.Add(Exp.Loc("Ничего не заметно при беглом осмотре.", "Nothing stands out at a glance."));
            AdvanceTime(1, 0);
            OnChanged?.Invoke();
            return outcome;
        }
    }
}
