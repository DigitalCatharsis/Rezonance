using System;
using System.Collections.Generic;

namespace Resonance.Expedition
{
    public sealed class GeneratedExpedition
    {
        public List<ExpNode> Nodes = new List<ExpNode>();
        public string StartNodeId, EndNodeId;
        public ulong Seed;
        public List<string> Warnings = new List<string>();

        public ExpNode Find(string id)
        {
            foreach (var n in Nodes) if (n.Id == id) return n;
            return null;
        }
    }

    /// <summary>
    /// Deterministic route generator (spec §20–§31 pipeline, condensed):
    /// spine A→B, author-fixed nodes pinned, free slots typed by rhythm profile,
    /// rooms/events/encounters drawn from filtered pools with cooldowns,
    /// optional side branches merged back, then reachability is verified and
    /// repaired (guarantee: never a deadlock, never a softlock).
    /// </summary>
    public static class ExpeditionGenerator
    {
        static readonly Dictionary<string, string[]> CategoryByType = new Dictionary<string, string[]>
        {
            { "EVENT", new[] { "discovery", "social", "technical", "medical", "story", "dilemma", "timed", "ambience", "random" } },
            { "LOOT", new[] { "loot" } },
            { "HAZARD", new[] { "hazard", "technical" } },
            { "STORY_NODE", new[] { "story" } },
        };

        public static GeneratedExpedition Generate(ExpeditionLibrary lib, ExpeditionConfig cfg, ulong seed)
        {
            var g = new GeneratedExpedition { Seed = seed };
            var rng = new ExpRng(seed * 0x2545F4914F6CDD1DUL ^ (ulong)(cfg.Id?.GetHashCode() ?? 0));
            lib.Regions.TryGetValue(cfg.RegionId ?? string.Empty, out var region);

            int spineLen = rng.Next(cfg.SizeMin, Math.Max(cfg.SizeMin, cfg.SizeMax));
            var rhythm = ResolveRhythm(lib, cfg);
            var balance = ResolveBalance(lib, cfg);

            // ---- 1. slots on the spine: progress 0..1, start and end pinned ----
            var slots = new List<Slot>();
            for (int i = 0; i < spineLen; i++)
                slots.Add(new Slot { Index = i, Progress = spineLen <= 1 ? 0 : (float)i / (spineLen - 1) });

            // ---- 2. author-fixed nodes ----
            var authoredByIndex = new Dictionary<int, FixedNodeDef>();
            var extraFixed = new List<FixedNodeDef>();
            foreach (var fn in cfg.FixedNodes)
            {
                if (fn.Id == cfg.StartNode || fn.Id == cfg.EndNode) continue; // handled via slots[0]/[last]
                int idx = SlotIndexFor(fn, slots, authoredByIndex);
                if (idx >= 0 && idx < slots.Count && !authoredByIndex.ContainsKey(idx))
                {
                    authoredByIndex[idx] = fn;
                    slots[idx].OwnerId = fn.Id;
                }
                else extraFixed.Add(fn);
            }

            // Start/end authored nodes
            FixedNodeDef startDef = null, endDef = null;
            foreach (var fn in cfg.FixedNodes)
            {
                if (fn.Id == cfg.StartNode) startDef = fn;
                if (fn.Id == cfg.EndNode) endDef = fn;
            }

            // ---- 3. type assignment for free slots ----
            foreach (var s in slots)
            {
                if (authoredByIndex.ContainsKey(s.Index)) { s.Type = NodeTypes.Parse(authoredByIndex[s.Index].Type); continue; }
                if (startDef != null && s.Index == 0) { s.Type = NodeTypes.Parse(startDef.Type); continue; }
                if (endDef != null && s.Index == spineLen - 1) { s.Type = NodeTypes.Parse(endDef.Type); continue; }
                s.Type = PickType(rng, rhythm, s.Progress, cfg);
                s.Free = true;
            }
            // First slot must be safe-ish LOCATION unless authored; last is end.
            if (slots.Count > 0 && startDef == null && slots[0].Type != NodeType.Location && slots[0].Type != NodeType.StoryNode)
                slots[0].Type = NodeType.Location;
            if (slots.Count > 1 && endDef == null && slots[spineLen - 1].Type == NodeType.Encounter)
                slots[spineLen - 1].Type = NodeType.StoryNode;

            // ---- 4. pools ----
            var roomPool = CollectRooms(lib, region, cfg);
            var eventPool = CollectEvents(lib, region, cfg);
            var encPool = CollectEncounters(lib, region, cfg);
            if (roomPool.Count == 0) { g.Warnings.Add("empty room pool — using any room"); foreach (var r in lib.Rooms.Values) roomPool.Add(r); }
            if (eventPool.Count == 0) { g.Warnings.Add("empty event pool"); foreach (var e in lib.Events.Values) eventPool.Add(e); }

            var roomCooldown = new Dictionary<string, int>();
            var eventCooldown = new Dictionary<string, int>();
            int combatUsed = 0;

            // ---- 5. build nodes ----
            var nodes = new List<ExpNode>();
            for (int i = 0; i < slots.Count; i++)
            {
                var s = slots[i];
                authoredByIndex.TryGetValue(s.Index, out var fn);
                var node = new ExpNode
                {
                    Type = s.Type,
                    Mandatory = fn?.Mandatory == true || i == 0 || i == spineLen - 1,
                    AuthoredId = fn?.Id,
                    IsStart = i == 0,
                    IsEnd = i == spineLen - 1,
                    MapX = 0.08f + 0.84f * (slots.Count <= 1 ? 0.5f : (float)i / (slots.Count - 1)),
                    MapY = 0.5f,
                };
                node.Id = !string.IsNullOrEmpty(fn?.Id) ? fn.Id : "NODE_" + ShortId(cfg.Id) + "_" + (i + 1).ToString("D2");
                AssignContent(lib, cfg, rng, node, fn, region, roomPool, eventPool, encPool,
                    roomCooldown, eventCooldown, s.Progress, balance, ref combatUsed, g);
                nodes.Add(node);
                TickCooldown(roomCooldown);
                TickCooldown(eventCooldown);
            }

            // ---- 6. extra fixed nodes (pure author graph): append after start ----
            foreach (var fn in extraFixed)
            {
                if (nodes.Exists(n => n.Id == fn.Id)) continue;
                var node = new ExpNode { Type = NodeTypes.Parse(fn.Type), AuthoredId = fn.Id, Mandatory = fn.Mandatory, MapY = 0.25f };
                node.Id = fn.Id;
                AssignContent(lib, cfg, rng, node, fn, region, roomPool, eventPool, encPool,
                    roomCooldown, eventCooldown, 0.5f, balance, ref combatUsed, g);
                int at = Clamp(FindSlotIndex(nodes, fn.PlaceBetween?.Split(';')[0]) + 1, 1, nodes.Count - 1);
                nodes.Insert(at, node);
            }

            // ---- 7. spine edges ----
            for (int i = 0; i + 1 < nodes.Count; i++)
            {
                float prog = nodes.Count <= 2 ? 0.5f : (float)i / (nodes.Count - 1);
                nodes[i].Edges.Add(MakeEdge(nodes[i + 1].Id, nodes[i + 1], cfg, balance, prog));
            }

            // author links_from: explicit edges; one_way_from: explicit edges without a return half
            foreach (var fn in cfg.FixedNodes)
            {
                var from = nodes.Find(n => n.Id == fn.Id);
                if (from == null) continue;
                if (fn.LinksFrom != null)
                    foreach (var toId in fn.LinksFrom)
                    {
                        var to = nodes.Find(n => n.Id == toId);
                        if (to == null || from.EdgeTo(toId) != null) continue;
                        from.Edges.Add(MakeEdge(to.Id, to, cfg, balance, 0.5f));
                    }
                if (fn.OneWayLinksFrom != null)
                    foreach (var toId in fn.OneWayLinksFrom)
                    {
                        var to = nodes.Find(n => n.Id == toId);
                        if (to == null || from.EdgeTo(toId) != null) continue;
                        var ed = MakeEdge(to.Id, to, cfg, balance, 0.5f);
                        ed.OneWay = true;
                        from.Edges.Add(ed);
                    }
            }

            // ---- 8. optional side branches ----
            int maxBranches = Math.Max(1, nodes.Count / 3);
            // ExpRng.Next(min,max) (ExpeditionRng.cs) is inclusive on BOTH ends — unlike
            // System.Random. With a 2-node route (synthetic battle hosts use SizeMin=SizeMax=1)
            // the old upper clamp Math.Max(2, ...) could return at==nodes.Count.
            int branches = nodes.Count >= 2 ? rng.Next(0, maxBranches) : 0;
            for (int b = 0; b < branches; b++)
            {
                int at = rng.Next(1, Math.Max(1, nodes.Count - 1));
                var a = nodes[at - 1]; var c = nodes[at];
                if (a.AuthoredId != null || c.AuthoredId != null) continue;
                var branch = new ExpNode
                {
                    Id = "NODE_" + ShortId(cfg.Id) + "_B" + (b + 1),
                    Type = rng.Chance(50) ? NodeType.Loot : NodeType.Event,
                    MapX = (a.MapX + c.MapX) * 0.5f,
                    MapY = rng.Chance(50) ? 0.22f : 0.78f,
                };
                AssignContent(lib, cfg, rng, branch, null, region, roomPool, eventPool, encPool,
                    roomCooldown, eventCooldown, (a.MapX + c.MapX) * 0.5f, balance, ref combatUsed, g);
                nodes.Add(branch);
                a.Edges.Add(MakeEdge(branch.Id, branch, cfg, balance, 0.5f));
                branch.Edges.Add(MakeEdge(c.Id, c, cfg, balance, 0.5f));
            }

            g.Nodes = nodes;
            g.StartNodeId = nodes.Count > 0 ? nodes[0].Id : null;
            g.EndNodeId = nodes.Count > 0 ? nodes[nodes.Count - 1].Id : null;

            // ---- 9. reachability + guarantee repair ----
            RepairReachability(g, lib, cfg, balance);

            // ---- 10. bidirectional routes (spec §1.2: the party must be able to retrace) ----
            MirrorBackEdges(g, balance);

            // start available, neighbours of start unlocked
            foreach (var n in g.Nodes) n.State = NodeState.Locked;
            var startNode = g.Find(g.StartNodeId);
            if (startNode != null)
            {
                startNode.State = NodeState.Available;
                foreach (var e in startNode.Edges) g.Find(e.To)?.SetAvailable();
            }
            return g;
        }

        // ================= content assignment =================

        class Slot { public int Index; public float Progress; public NodeType Type; public bool Free = true; public string OwnerId; }

        static void AssignContent(ExpeditionLibrary lib, ExpeditionConfig cfg, ExpRng rng, ExpNode node,
            FixedNodeDef fn, RegionProfile region, List<RoomDef> roomPool, List<EventDef> eventPool,
            List<EncounterDef> encPool, Dictionary<string, int> roomCd, Dictionary<string, int> eventCd,
            float progress, BalanceProfile balance, ref int combatUsed, GeneratedExpedition g)
        {
            // Authored node: take authored refs; else random from pools
            RoomDef room = null; EventDef ev = null; EncounterDef enc = null;

            if (fn != null)
            {
                if (!string.IsNullOrEmpty(fn.RoomId)) lib.Rooms.TryGetValue(fn.RoomId, out room);
                if (!string.IsNullOrEmpty(fn.EventId)) lib.Events.TryGetValue(fn.EventId, out ev);
                if (!string.IsNullOrEmpty(fn.EncounterId)) lib.Encounters.TryGetValue(fn.EncounterId, out enc);
            }

            switch (node.Type)
            {
                case NodeType.Encounter:
                    if (enc == null) enc = PickEncounter(encPool, rng, progress, cfg, ref combatUsed);
                    if (enc != null)
                    {
                        node.AuthoredEncounter = enc.Id;
                        combatUsed++;
                    }
                    else node.Type = NodeType.Event;   // pool exhausted — degrade, never deadlock
                    break;

                case NodeType.Loot:
                case NodeType.Event:
                case NodeType.Hazard:
                case NodeType.StoryNode:
                    if (ev == null) ev = PickEvent(eventPool, node.Type, rng, eventCd, cfg);
                    if (ev == null && node.Type == NodeType.StoryNode)
                    { ev = PickEvent(eventPool, NodeType.Event, rng, eventCd, cfg); node.Type = NodeType.Event; }
                    if (ev != null)
                    {
                        node.Event = new ExpEventInstance { EventId = ev.Id, Def = ev, RollSeed = rng.Next(100000) };
                        eventCd[ev.Id] = cfg.RepeatCooldownEvents;
                    }
                    break;
            }

            // Every node sits in a room (event rooms may be "virtual": use its room field or pool)
            if (room == null)
            {
                if (ev != null)
                {
                    // event's own room hint via room_tags
                    room = PickRoom(roomPool, rng, roomCd, cfg, ev.RoomTags);
                    if (room == null) room = FallbackRoom(lib, ev, node, g);
                }
                else room = PickRoom(roomPool, rng, roomCd, cfg, null);
                if (room == null) room = FallbackRoom(lib, ev, node, g);
            }
            if (room != null)
            {
                node.RoomId = room.Id;
                node.Room = InstantiateRoom(lib, room, node.Id, rng);
                roomCd[room.Id] = cfg.RepeatCooldownRooms;
            }
        }

        static ExpRoomInstance InstantiateRoom(ExpeditionLibrary lib, RoomDef def, string nodeId, ExpRng rng)
        {
            var room = new ExpRoomInstance { RoomId = def.Id, Def = def };
            foreach (var p in def.Objects)
            {
                if (p.DefId == null) continue;
                lib.Objects.TryGetValue(p.DefId, out var objDef);
                var obj = new ExpObjectInstance
                {
                    InstanceId = string.IsNullOrEmpty(p.InstanceId) ? p.DefId : p.InstanceId,
                    DefId = p.DefId,
                    Def = objDef,
                    State = p.InitialState ?? objDef?.InitialState,
                    X = p.X, Y = p.Y, W = p.W, H = p.H,
                    MinRankForVisibility = p.MinDiscoveredRank,
                    ShowIfFlag = p.ShowIfFlag,
                    HideIfFlag = p.HideIfFlag,
                };
                if (obj.State == null) obj.State = "available";
                room.Objects.Add(obj);
            }
            return room;
        }

        // ================= pools & picks =================

        static List<RoomDef> CollectRooms(ExpeditionLibrary lib, RegionProfile region, ExpeditionConfig cfg)
        {
            var list = new List<RoomDef>();
            foreach (var r in lib.Rooms.Values)
            {
                if (r.Id == "ROOM_GEN_FALLBACK") continue;
                bool regionOk = region == null || r.RegionTags.Count == 0 || HasAny(r.RegionTags, new List<string> { region.Id })
                    || HasAny(r.RegionTags, region.RoomTags);
                bool filterOk = cfg.RoomTagFilter.Count == 0 || HasAny(r.RoomTags, cfg.RoomTagFilter);
                if (regionOk && filterOk) list.Add(r);
            }
            return list;
        }

        static List<EventDef> CollectEvents(ExpeditionLibrary lib, RegionProfile region, ExpeditionConfig cfg)
        {
            var list = new List<EventDef>();
            foreach (var e in lib.Events.Values)
            {
                if (e.Trigger == "system") continue;
                bool regionOk = e.RegionTags.Count == 0 || region == null || HasAny(e.RegionTags, new List<string> { region.Id });
                bool filterOk = cfg.EventTagFilter.Count == 0 || HasAny(e.Tags, cfg.EventTagFilter);
                if (regionOk && filterOk) list.Add(e);
            }
            return list;
        }

        static List<EncounterDef> CollectEncounters(ExpeditionLibrary lib, RegionProfile region, ExpeditionConfig cfg)
        {
            var list = new List<EncounterDef>();
            foreach (var e in lib.Encounters.Values)
            {
                bool regionOk = e.RegionTags.Count == 0 || region == null || HasAny(e.RegionTags, new List<string> { region.Id });
                bool filterOk = cfg.EncounterTagFilter.Count == 0 || HasAny(e.Tags, cfg.EncounterTagFilter);
                if (regionOk && filterOk) list.Add(e);
            }
            return list;
        }

        static NodeType PickType(ExpRng rng, RhythmProfile rhythm, float progress, ExpeditionConfig cfg)
        {
            var weights = new List<int>(); var types = new List<string>();
            if (rhythm != null)
                foreach (var band in rhythm.Bands)
                {
                    if (progress < band.From || progress > band.To) continue;
                    foreach (var kv in band.TypeWeights)
                        if (cfg.AllowedTypes.Contains(kv.Key)) { types.Add(kv.Key); weights.Add(kv.Value); }
                }
            if (types.Count == 0)
                foreach (var t in cfg.AllowedTypes)
                    if (t != "STORY_NODE" && t != "ENCOUNTER") { types.Add(t); weights.Add(t == "EVENT" ? 3 : t == "LOCATION" ? 4 : 1); }
            int idx = rng.Weighted(weights);
            return idx < 0 ? NodeType.Location : NodeTypes.Parse(types[idx]);
        }

        static EventDef PickEvent(List<EventDef> pool, NodeType type, ExpRng rng, Dictionary<string, int> cd, ExpeditionConfig cfg)
        {
            CategoryByType.TryGetValue(NodeTypes.Name(type), out var cats);
            var cand = new List<int>(); var w = new List<int>();
            for (int i = 0; i < pool.Count; i++)
            {
                var e = pool[i];
                if (cd.TryGetValue(e.Id, out int left) && left > 0) continue;
                if (e.Trigger != "interaction" && e.Trigger != "random_pool" && e.Trigger != "auto_enter" && e.Trigger != "conditional") continue;
                if (cats != null && !Array.Exists(cats, c => c == e.Category)) continue;
                cand.Add(i); w.Add(Math.Max(1, e.Weight));
            }
            if (cand.Count == 0)
            {
                // relax cooldowns before giving up — content variety beats strictness, never null if pool non-empty
                for (int i = 0; i < pool.Count; i++)
                {
                    var e = pool[i];
                    if (cats != null && !Array.Exists(cats, c => c == e.Category)) continue;
                    cand.Add(i); w.Add(Math.Max(1, e.Weight));
                }
            }
            if (cand.Count == 0) return null;
            return pool[cand[rng.Weighted(w)]];
        }

        static RoomDef PickRoom(List<RoomDef> pool, ExpRng rng, Dictionary<string, int> cd, ExpeditionConfig cfg, List<string> preferredTags)
        {
            var cand = new List<int>(); var w = new List<int>();
            for (int i = 0; i < pool.Count; i++)
            {
                var r = pool[i];
                if (cd.TryGetValue(r.Id, out int left) && left > 0) continue;
                int weight = r.Weight;
                if (preferredTags != null && HasAny(r.RoomTags, preferredTags)) weight *= 3;
                cand.Add(i); w.Add(Math.Max(1, weight));
            }
            if (cand.Count == 0)
                for (int i = 0; i < pool.Count; i++) { cand.Add(i); w.Add(Math.Max(1, pool[i].Weight)); }
            if (cand.Count == 0) return null;
            return pool[cand[rng.Weighted(w)]];
        }

        static EncounterDef PickEncounter(List<EncounterDef> pool, ExpRng rng, float progress, ExpeditionConfig cfg, ref int combatUsed)
        {
            bool combatAllowed = combatUsed < cfg.MaxCombatEncounters;
            var cand = new List<int>(); var w = new List<int>();
            foreach (var e in pool)
            {
                bool hasFight = e.Options.Exists(o => o.Kind == "fight") || e.Enemies.Count > 0;
                if (hasFight && !combatAllowed) continue;
                // guarantee: an encounter must always have a non-combat path
                bool nonCombat = false;
                foreach (var o in e.Options) if (o.Kind != "fight") { nonCombat = true; break; }
                if (!nonCombat) continue;
                cand.Add(pool.IndexOf(e));
                int ww = Math.Max(1, e.Weight);
                if (hasFight) ww = (int)(ww * (0.6 + progress * 1.4));   // harder later
                else ww = (int)(ww * (1.4 - progress * 0.6));            // social earlier
                w.Add(ww);
            }
            if (cand.Count == 0) return null;
            return pool[cand[rng.Weighted(w)]];
        }

        static RoomDef FallbackRoom(ExpeditionLibrary lib, EventDef ev, ExpNode node, GeneratedExpedition g)
        {
            if (lib.Rooms.TryGetValue("ROOM_GEN_FALLBACK", out var fb))
            {
                g.Warnings.Add(node.Id + ": fallback room");
                return fb;
            }
            return null;
        }

        // ================= edges & repair =================

        /// <summary>Deterministic key shared by both halves of one route.</summary>
        public static string LinkKey(string a, string b)
            => string.CompareOrdinal(a, b) <= 0 ? a + "|" + b : b + "|" + a;

        /// <summary>Spec §1.2 + Этап 4 constraint #1: a traversal edge normally gets its reverse half
        /// sharing one LinkId, so route_block/route_unlock act on the route in both directions.
        /// The mirror is NOT a blanket rule: one_way authored links have no return at all, and the
        /// back half inherits the forward edge's condition — a collapsed or gated passage behaves
        /// the same both ways. Anti-softlock is the runtime's job (EnsureNotStranded), authored
        /// route logic stays intact.</summary>
        static void MirrorBackEdges(GeneratedExpedition g, BalanceProfile balance)
        {
            foreach (var a in g.Nodes)
            {
                var forward = new List<ExpEdge>(a.Edges);
                foreach (var e in forward)
                {
                    e.LinkId = LinkKey(a.Id, e.To);
                    var b = g.Find(e.To);
                    if (b == null) continue;
                    var back = b.EdgeTo(a.Id);
                    if (back == null)
                    {
                        if (e.OneWay) continue;         // authored: there is no way back
                        b.Edges.Add(new ExpEdge
                        {
                            To = a.Id,
                            LinkId = e.LinkId,
                            IsBack = true,
                            Condition = e.Condition,    // same world state both directions
                            TimeCost = Math.Max(1, balance?.MoveTimeCost ?? 1),
                            NoiseCost = e.NoiseCost / 2,
                        });
                    }
                    else back.LinkId = e.LinkId;
                }
            }
        }

        static ExpEdge MakeEdge(string toId, ExpNode to, ExpeditionConfig cfg, BalanceProfile balance, float progress)
        {
            int t = balance?.MoveTimeCost ?? 1;
            int noise = 0;
            switch (to.Type)
            {
                case NodeType.Encounter: t += 2; noise = 2; break;
                case NodeType.Hazard: t += 1; noise = 1; break;
                case NodeType.Loot: t += 1; break;
                case NodeType.StoryNode: t += 1; break;
            }
            return new ExpEdge { To = toId, TimeCost = t, NoiseCost = noise };
        }

        /// <summary>Every mandatory node and the end must be reachable from start.
        /// If a condition gates that, the gate is stripped (conditions move to content,
        /// never to the graph's backbone) and the fix is logged.</summary>
        static void RepairReachability(GeneratedExpedition g, ExpeditionLibrary lib, ExpeditionConfig cfg, BalanceProfile balance)
        {
            for (int pass = 0; pass < 4; pass++)
            {
                var reach = new HashSet<string>();
                var stack = new Stack<string>();
                if (g.StartNodeId == null) return;
                stack.Push(g.StartNodeId);
                while (stack.Count > 0)
                {
                    string id = stack.Pop();
                    if (!reach.Add(id)) continue;
                    var n = g.Find(id);
                    if (n == null) continue;
                    foreach (var e in n.Edges)
                        if (e.Condition == null && !reach.Contains(e.To)) stack.Push(e.To);
                }
                bool broken = false;
                foreach (var n in g.Nodes)
                {
                    if (!n.Mandatory && n.Id != g.EndNodeId) continue;
                    if (reach.Contains(n.Id)) continue;
                    // attach to nearest reachable predecessor with an unconditional edge
                    ExpNode best = null; float bestD = float.MaxValue;
                    foreach (var r in reach)
                    {
                        var rn = g.Find(r);
                        if (rn == null) continue;
                        float d = Math.Abs(rn.MapX - n.MapX);
                        if (d < bestD) { bestD = d; best = rn; }
                    }
                    if (best != null && best.EdgeTo(n.Id) == null)
                    {
                        best.Edges.Add(MakeEdge(n.Id, n, cfg, balance, n.MapX));
                        g.Warnings.Add("reachability repair: " + best.Id + " -> " + n.Id);
                        broken = true;
                    }
                    else if (best == null)
                    {
                        // graph entirely unreachable (shouldn't happen) — linearize
                        for (int i = 0; i + 1 < g.Nodes.Count; i++)
                            if (g.Nodes[i].EdgeTo(g.Nodes[i + 1].Id) == null)
                                g.Nodes[i].Edges.Add(MakeEdge(g.Nodes[i + 1].Id, g.Nodes[i + 1], cfg, balance, 0.5f));
                        g.Warnings.Add("reachability repair: linearized");
                        broken = true;
                    }
                }
                if (!broken) break;
            }
            // strip entry conditions from mandatory/end nodes — softlock protection
            foreach (var n in g.Nodes)
            {
                if (!n.Mandatory && n.Id != g.EndNodeId) continue;
                foreach (var e in g.Nodes)
                    foreach (var ed in e.Edges)
                        if (ed.To == n.Id && ed.Condition != null)
                        {
                            ed.Condition = null;
                            g.Warnings.Add("gate moved off mandatory node: " + e.Id + " -> " + n.Id);
                        }
            }
        }

        // ================= helpers =================

        static int SlotIndexFor(FixedNodeDef fn, List<Slot> slots, Dictionary<int, FixedNodeDef> placed)
        {
            if (fn.MinProgress >= 0)
            {
                int best = -1; double bd = double.MaxValue;
                for (int i = 0; i < slots.Count; i++)
                {
                    if (placed.ContainsKey(i)) continue;
                    double d = Math.Abs(slots[i].Progress - fn.MinProgress);
                    if (d < bd) { bd = d; best = i; }
                }
                return best;
            }
            if (!string.IsNullOrEmpty(fn.PlaceBetween))
            {
                var parts = fn.PlaceBetween.Split(';');
                if (parts.Length == 2)
                {
                    int ai = slots.FindIndex(s => s.OwnerId == parts[0].Trim());
                    int bi = slots.FindIndex(s => s.OwnerId == parts[1].Trim());
                    if (ai >= 0 && bi > ai)
                    {
                        for (int i = (ai + bi) / 2; i < bi; i++) if (!placed.ContainsKey(i)) return i;
                        for (int i = ai + 1; i <= (ai + bi) / 2; i++) if (!placed.ContainsKey(i)) return i;
                    }
                }
            }
            // last resort: first free slot
            for (int i = 1; i < slots.Count - 1; i++) if (!placed.ContainsKey(i)) return i;
            return -1;
        }

        static int FindSlotIndex(List<ExpNode> nodes, string authoredId)
        {
            if (string.IsNullOrEmpty(authoredId)) return -1;
            return nodes.FindIndex(n => n.AuthoredId == authoredId || n.Id == authoredId);
        }

        static RhythmProfile ResolveRhythm(ExpeditionLibrary lib, ExpeditionConfig cfg)
        {
            lib.Rhythms.TryGetValue(cfg.RhythmProfile, out var r);
            if (r == null && lib.Rhythms.Count > 0)
                foreach (var v in lib.Rhythms.Values) if (v.Id == "standard") r = v;
            return r;
        }

        static BalanceProfile ResolveBalance(ExpeditionLibrary lib, ExpeditionConfig cfg)
        {
            lib.Balance.TryGetValue(cfg.DifficultyProfile, out var b);
            return b;
        }

        static bool HasAny(List<string> a, List<string> b)
        {
            foreach (var x in a) if (b.Contains(x)) return true;
            return false;
        }

        static void TickCooldown(Dictionary<string, int> cd)
        {
            var keys = new List<string>(cd.Keys);
            foreach (var k in keys) { if (--cd[k] <= 0) cd.Remove(k); }
        }

        static int Clamp(int v, int lo, int hi) => v < lo ? lo : v > hi ? hi : v;

        static string ShortId(string cfgId)
            => !string.IsNullOrEmpty(cfgId) && cfgId.StartsWith("EXP_") ? cfgId.Substring(4) : (cfgId ?? "X");
    }
}
