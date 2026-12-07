using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using Resonance.Scenario;

namespace Resonance.Expedition
{
    /// <summary>
    /// Full-state serialization (spec §44: seed + complete runtime model, no re-roll on load).
    /// Round-trip is covered by selftest case «save/load identity».
    /// </summary>
    public sealed partial class ExpeditionRuntime
    {
        public const int SaveVersion = 1;

        public string ExportState()
        {
            var w = new JsonW();
            w.Begin();
            w.Num("v", SaveVersion);
            w.Str("cfg", Cfg.Id);
            w.Str("seed", Seed.ToString(CultureInfo.InvariantCulture));
            w.Str("stage", Stage.ToString());
            w.Num("t", TimeUnits);
            w.Num("noise", Noise);
            w.Num("alert", Alert);
            w.Str("cur", CurrentNodeId);
            w.Str("end", EndNodeId);
            w.Str("rng", _rng.State.ToString(CultureInfo.InvariantCulture));
            w.Str("resRu", ResultSummaryRu);
            w.Str("resEn", ResultSummaryEn);

            w.Begin("flags");
            foreach (var kv in Flags)
            {
                if (kv.Value is bool b) w.Bool(kv.Key, b);
                else if (kv.Value is double d) w.Num(kv.Key, d);
                else w.Str(kv.Key, kv.Value as string ?? string.Empty);
            }
            w.End();

            w.StrArr("clues", Clues);

            w.BeginArr("inv");
            foreach (var s in Inventory)
            {
                w.Begin(); w.Str("i", s.ItemId).Num("c", s.Count).Num("u", s.UsesLeft); w.End();
            }
            w.EndArr();

            w.BeginArr("party");
            foreach (var ch in Party)
            {
                w.Begin();
                w.Str("id", ch.Id).Num("hp", ch.Hp).Num("hpmax", ch.HpMax)
                 .Str("w", ch.WeaponId).Str("a", ch.ArmorId)
                 .Bool("down", ch.Down).Str("wound", ch.WoundLevel).Bool("in", ch.InParty);
                w.BeginArr("st");
                foreach (var st in ch.Statuses)
                { w.Begin(); w.Str("s", st.StatusId).Num("r", st.RemainingUnits); w.End(); }
                w.EndArr();
                w.End();
            }
            w.EndArr();

            w.BeginArr("nodes");
            foreach (var n in Nodes)
            {
                w.Begin();
                w.Str("id", n.Id).Str("type", NodeTypes.Name(n.Type)).Str("state", n.State.ToString())
                 .Str("auth", n.AuthoredId).Str("enc", n.AuthoredEncounter).Str("pend", n.PendingEncounterId)
                 .Num("ts", n.TimeSpent).Num("mx", n.MapX).Num("my", n.MapY);
                if (n.Room != null)
                {
                    w.Begin("room");
                    w.Str("id", n.Room.RoomId).Bool("ent", n.Room.Entered).Bool("srch", n.Room.Searched);
                    w.BeginArr("objs");
                    foreach (var o in n.Room.Objects)
                    {
                        w.Begin();
                        w.Str("id", o.InstanceId).Str("def", o.DefId).Str("st", o.State).Bool("dsc", o.Discovered);
                        w.Begin("cnt"); foreach (var kv in o.Counter) w.Num(kv.Key, kv.Value); w.End();
                        w.StrArr("done", o.InteractionsDone);
                        w.End();
                    }
                    w.EndArr();
                    w.End();
                }
                if (n.Event != null)
                {
                    w.Begin("ev");
                    w.Str("id", n.Event.EventId).Bool("res", n.Event.Resolved).Num("roll", n.Event.RollSeed).Num("rat", n.Event.ResolvedAtTurn);
                    var used = new List<string>(n.Event.UsedChoices);
                    w.StrArr("used", used);
                    w.End();
                }
                w.BeginArr("q");
                foreach (var q in n.QueuedEvents)
                { w.Begin(); w.Str("id", q.EventId).Bool("res", q.Resolved); w.End(); }
                w.EndArr();
                w.BeginArr("edges");
                foreach (var e in n.Edges)
                {
                    w.Begin();
                    w.Str("to", e.To).Num("t", e.TimeCost).Num("n", e.NoiseCost)
                     .Bool("trav", e.Traversed).Bool("blk", e.Blocked)
                     .Bool("ow", e.OneWay)
                     .Bool("cond", e.Condition != null);   // authored conditional edges are not persisted (none in v1 content)
                    w.End();
                }
                w.EndArr();
                w.End();
            }
            w.EndArr();

            w.BeginArr("queue");
            foreach (var q in Queue)
            { w.Begin(); w.Str("e", q.EventId).Num("d", q.DueAt).Str("n", q.NodeId); w.End(); }
            w.EndArr();

            w.Begin("quests");
            foreach (var kv in Quests) w.Str(kv.Key, kv.Value.State);
            w.End();

            w.StrMap("novel", NovelReturnFlags);
            w.StrArr("pendE", PendingCombatEnemies);
            w.StrArr("pendP", PendingCombatPartyIds);
            w.Str("pendC", PendingCombatId);
            w.Str("pendR", PendingCombatReturnTo);
            w.Str("pendX", PendingCombatContext);
            if (Combat != null) w.Raw("combat", Combat.Export());
            if (FullBattle != null) w.Str("battle", FullBattle.Export());

            w.BeginArr("journal");
            int from = Journal.Count > 60 ? Journal.Count - 60 : 0;
            for (int i = from; i < Journal.Count; i++)
            {
                var j = Journal[i];
                w.Begin(); w.Num("t", j.Turn).Str("k", j.Kind).Str("a", j.Title).Str("b", j.Text).Str("n", j.NodeId); w.End();
            }
            w.EndArr();

            w.End();
            return w.ToString();
        }

        /// <summary>Rebuilds the full runtime from a saved JSON. Returns null on version/config mismatch.</summary>
        public static ExpeditionRuntime ImportState(ExpeditionLibrary lib, string json)
        {
            JsonValue root;
            try { root = JsonValue.Parse(json); } catch { return null; }
            if (root == null || Exp.Int(root.Get("v"), 0) != SaveVersion) return null;
            string cfgId = root.GetString("cfg");
            if (cfgId == null || !lib.Expeditions.TryGetValue(cfgId, out var cfg)) return null;

            // Bare shell — no generation pass; state is filled from the save (no re-roll, spec §44).
            var rt = new ExpeditionRuntime(lib, cfg, 0, null, bare: true);
            ulong.TryParse(root.GetString("seed", "0"), NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong seed);
            rt.Seed = seed;
            rt._rng = new ExpRng(0);
            ulong.TryParse(root.GetString("rng", "0"), NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong rs);
            rt._rng.Restore(rs);
            int.TryParse(root.GetString("t"), out int t); rt.TimeUnits = t;
            int.TryParse(root.GetString("noise"), out int noise); rt.Noise = noise;
            int.TryParse(root.GetString("alert"), out int alert); rt.Alert = alert;
            rt.CurrentNodeId = root.GetString("cur");
            rt.EndNodeId = root.GetString("end");
            rt.ResultSummaryRu = root.GetString("resRu");
            rt.ResultSummaryEn = root.GetString("resEn");
            System.Enum.TryParse(root.GetString("stage", "Active"), out ExpStage stage);
            rt.Stage = stage;

            var fl = root.Get("flags");
            if (fl != null && fl.Kind == JsonKind.Object)
                foreach (var kv in fl.Obj)
                    rt.Flags[kv.Key] = kv.Value.Kind == JsonKind.Bool ? (object)kv.Value.Bool
                        : kv.Value.Kind == JsonKind.Number ? kv.Value.Number : kv.Value.Str;
            var cl = root.GetArray("clues");
            if (cl != null) foreach (var c in cl) if (c.Str != null) rt.Clues.Add(c.Str);

            var inv = root.GetArray("inv");
            if (inv != null)
                foreach (var s in inv)
                {
                    if (!lib.Items.TryGetValue(s.GetString("i"), out var def)) continue;
                    rt.Inventory.Add(new ExpItemStack { ItemId = def.Id, Def = def, Count = Exp.Int(s.Get("c"), 1), UsesLeft = Exp.Int(s.Get("u"), -1) });
                }

            var party = root.GetArray("party");
            if (party != null)
                foreach (var p in party)
                {
                    lib.Characters.TryGetValue(p.GetString("id"), out var cd);
                    var ch = new ExpCharacter
                    {
                        Id = p.GetString("id"),
                        Def = cd,
                        Hp = Exp.Num(p.Get("hp"), cd != null ? cd.HpMax : 20),
                        HpMax = Exp.Num(p.Get("hpmax"), cd != null ? cd.HpMax : 20),
                        WeaponId = p.GetString("w"),
                        ArmorId = p.GetString("a"),
                        Down = Exp.Bool(p.Get("down"), false),
                        WoundLevel = p.GetString("wound", "none"),
                        InParty = Exp.Bool(p.Get("in"), true),
                    };
                    if (cd != null) foreach (var kv in cd.Stats) ch.BaseStats[kv.Key] = kv.Value;
                    var sts = p.GetArray("st");
                    if (sts != null)
                        foreach (var s in sts)
                            if (lib.Statuses.TryGetValue(s.GetString("s"), out var sd))
                                ch.Statuses.Add(new ExpStatusInstance { StatusId = sd.Id, Def = sd, RemainingUnits = Exp.Int(s.Get("r"), -1) });
                    rt.Party.Add(ch);
                }

            var nodes = root.GetArray("nodes");
            if (nodes != null)
                foreach (var nd in nodes)
                {
                    var n = new ExpNode
                    {
                        Id = nd.GetString("id"),
                        Type = NodeTypes.Parse(nd.GetString("type")),
                        AuthoredId = nd.GetString("auth"),
                        AuthoredEncounter = nd.GetString("enc"),
                        PendingEncounterId = nd.GetString("pend"),
                    };
                    System.Enum.TryParse(nd.GetString("state", "Locked"), out NodeState ns); n.State = ns;
                    n.TimeSpent = Exp.Int(nd.Get("ts"));
                    n.MapX = (float)Exp.Num(nd.Get("mx"), 0.5f);
                    n.MapY = (float)Exp.Num(nd.Get("my"), 0.5f);
                    var room = nd.Get("room");
                    if (room != null && lib.Rooms.TryGetValue(room.GetString("id"), out var rdef))
                    {
                        n.RoomId = rdef.Id;
                        n.Room = new ExpRoomInstance { RoomId = rdef.Id, Def = rdef, Entered = Exp.Bool(room.Get("ent")), Searched = Exp.Bool(room.Get("srch")) };
                        var objs = room.GetArray("objs");
                        if (objs != null)
                            foreach (var o in objs)
                            {
                                lib.Objects.TryGetValue(o.GetString("def"), out var od);
                                var oi = new ExpObjectInstance
                                {
                                    InstanceId = o.GetString("id"),
                                    DefId = o.GetString("def"),
                                    Def = od,
                                    State = o.GetString("st", "available"),
                                    Discovered = Exp.Bool(o.Get("dsc")),
                                    MinRankForVisibility = rdef.FindPlacementRank(o.GetString("id")),
                                };
                                var cnt = o.Get("cnt");
                                if (cnt != null && cnt.Kind == JsonKind.Object)
                                    foreach (var kv in cnt.Obj) oi.Counter[kv.Key] = Exp.Int(kv.Value);
                                var done = o.GetArray("done");
                                if (done != null) foreach (var d in done) if (d.Str != null) oi.InteractionsDone.Add(d.Str);
                                n.Room.Objects.Add(oi);
                            }
                    }
                    var evj = nd.Get("ev");
                    if (evj != null)
                    {
                        lib.Events.TryGetValue(evj.GetString("id"), out var edef);
                        var ei = new ExpEventInstance { EventId = evj.GetString("id"), Def = edef, Resolved = Exp.Bool(evj.Get("res")), RollSeed = Exp.Int(evj.Get("roll")), ResolvedAtTurn = Exp.Int(evj.Get("rat")) };
                        var used = evj.GetArray("used");
                        if (used != null) foreach (var u in used) if (u.Str != null) ei.UsedChoices.Add(u.Str);
                        n.Event = ei;
                    }
                    var qj = nd.GetArray("q");
                    if (qj != null)
                        foreach (var qq in qj)
                        {
                            lib.Events.TryGetValue(qq.GetString("id"), out var edef);
                            n.QueuedEvents.Add(new ExpEventInstance { EventId = qq.GetString("id"), Def = edef, Resolved = Exp.Bool(qq.Get("res")) });
                        }
                    var edges = nd.GetArray("edges");
                    if (edges != null)
                        foreach (var e in edges)
                            n.Edges.Add(new ExpEdge
                            {
                                To = e.GetString("to"),
                                TimeCost = Exp.Int(e.Get("t"), 1),
                                NoiseCost = Exp.Int(e.Get("n")),
                                Traversed = Exp.Bool(e.Get("trav")),
                                Blocked = Exp.Bool(e.Get("blk")),
                                OneWay = Exp.Bool(e.Get("ow")),
                            });
                    rt.Nodes.Add(n);
                }

            var queue = root.GetArray("queue");
            if (queue != null)
                foreach (var q in queue)
                    rt.Queue.Add(new QueuedEvent { EventId = q.GetString("e"), DueAt = Exp.Int(q.Get("d")), NodeId = q.GetString("n", "current") });

            var quests = root.Get("quests");
            if (quests != null && quests.Kind == JsonKind.Object)
                foreach (var kv in quests.Obj)
                {
                    lib.Quests.TryGetValue(kv.Key, out var qd);
                    rt.Quests[kv.Key] = new ExpQuestState { QuestId = kv.Key, Def = qd, State = kv.Value.Str ?? "active" };
                }

            var nov = root.Get("novel");
            if (nov != null && nov.Kind == JsonKind.Object)
                foreach (var kv in nov.Obj) rt.NovelReturnFlags[kv.Key] = kv.Value.Str ?? kv.Value.ToScalarString();

            rt.PendingCombatId = root.GetString("pendC");
            rt.PendingCombatReturnTo = root.GetString("pendR", "expedition");
            rt.PendingCombatContext = root.GetString("pendX");
            var pe = root.GetArray("pendE");
            if (pe != null) foreach (var s in pe) if (s.Str != null) rt.PendingCombatEnemies.Add(s.Str);
            var pp = root.GetArray("pendP");
            if (pp != null) foreach (var s in pp) if (s.Str != null) rt.PendingCombatPartyIds.Add(s.Str);
            var combatJson = root.Get("combat");
            if (combatJson != null)
            {
                var c = rt.GetOrCreateCombat();
                c.Import(combatJson);
            }
            // mid-battle snapshot of the full COMBAT (Этап 5): the fight must resume seamlessly
            var battleJson = root.GetString("battle");
            if (!string.IsNullOrEmpty(battleJson))
                try
                {
                    var blib = Resonance.Combat.FullCombatBridge.BattleLib();
                    rt.FullBattle = Resonance.Combat.BattleState.FromSave(blib, rt, battleJson);
                }
                catch (Exception e) { Debug.LogWarning("[Expedition] battle restore failed: " + e.Message); }

            var jr = root.GetArray("journal");
            if (jr != null)
                foreach (var j in jr)
                    rt.Journal.Add(new ExpJournalEntry { Turn = Exp.Int(j.Get("t")), Kind = j.GetString("k"), Title = j.GetString("a"), Text = j.GetString("b"), NodeId = j.GetString("n") });

            // LinkId is derived, not stored: recompute it for every edge (v1 saves included),
            // so route_block/route_unlock keep working after load.
            foreach (var n in rt.Nodes)
                foreach (var ed in n.Edges)
                    if (string.IsNullOrEmpty(ed.LinkId)) ed.LinkId = ExpeditionGenerator.LinkKey(n.Id, ed.To);

            return rt;
        }

        // bare ctor used by ImportState
        ExpeditionRuntime(ExpeditionLibrary lib, ExpeditionConfig cfg, ulong seed, IReadOnlyDictionary<string, object> novelFlags, bool bare)
        {
            Lib = lib; Cfg = cfg; Seed = seed;
            lib.Balance.TryGetValue(cfg.DifficultyProfile ?? "normal", out _balance);
        }
    }

    static class RoomDefExt
    {
        public static int FindPlacementRank(this RoomDef def, string instanceId)
        {
            foreach (var p in def.Objects) if (p.InstanceId == instanceId || p.DefId == instanceId) return p.MinDiscoveredRank;
            return 0;
        }
    }
}
