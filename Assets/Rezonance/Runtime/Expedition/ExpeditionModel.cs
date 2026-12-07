using System.Collections.Generic;
using Resonance.Scenario;

namespace Resonance.Expedition
{
    // ============================================================
    //  Runtime instances: a generated expedition is data, not code.
    //  Everything here is serializable into the expedition save.
    // ============================================================

    public enum NodeState { Locked, Available, Visited, Completed, Blocked, Consumed }
    public enum NodeType { Location, Event, Loot, Hazard, Encounter, StoryNode }

    public static class NodeTypes
    {
        public static NodeType Parse(string s)
        {
            switch ((s ?? string.Empty).ToUpperInvariant())
            {
                case "EVENT": return NodeType.Event;
                case "LOOT": return NodeType.Loot;
                case "HAZARD": return NodeType.Hazard;
                case "ENCOUNTER": return NodeType.Encounter;
                case "STORY_NODE": return NodeType.StoryNode;
                default: return NodeType.Location;
            }
        }
        public static string Name(NodeType t)
        {
            switch (t)
            {
                case NodeType.Event: return "EVENT";
                case NodeType.Loot: return "LOOT";
                case NodeType.Hazard: return "HAZARD";
                case NodeType.Encounter: return "ENCOUNTER";
                case NodeType.StoryNode: return "STORY_NODE";
                default: return "LOCATION";
            }
        }
        public static string LabelRu(NodeType t)
        {
            switch (t)
            {
                case NodeType.Event: return "СОБЫТИЕ";
                case NodeType.Loot: return "НАХОДКА";
                case NodeType.Hazard: return "ОПАСНОСТЬ";
                case NodeType.Encounter: return "ВСТРЕЧА";
                case NodeType.StoryNode: return "СЮЖЕТ";
                default: return "ПОМЕЩЕНИЕ";
            }
        }
    }

    public sealed class ExpEdge
    {
        public string To;
        public int TimeCost = 1;
        public int NoiseCost;
        public Conditions Condition;        // traversal gate (e.g. needs tool)
        public bool Blocked;                // hard block from effects (route_block) — serializable
        public string BlockedReasonRu, BlockedReasonEn;
        public bool Traversed;
        public string LabelRu, LabelEn;
        public string LinkId;               // shared by the two directions of one route (spec §1.2: back edges)
        public bool IsBack;                 // true for the mirrored reverse half of a link
        public bool OneWay;                 // authored: no reverse passage (collapse, one-way door, story gate)
    }

    public sealed class ExpObjectInstance
    {
        public string InstanceId;           // OBJ_ id unique within the node
        public string DefId;
        public ObjectDef Def;               // resolved from library at instantiation
        public string State;                // current state from def's allowed set
        public bool Discovered;             // hidden objects start false
        public int MinRankForVisibility;    // 0 visible, 1 needs search-discovery, 2 needs event reveal
        public string ShowIfFlag, HideIfFlag;
        public Dictionary<string, int> Counter = new Dictionary<string, int>(); // per-interaction use counts
        public float X, Y, W, H;
        public List<string> InteractionsDone = new List<string>();
    }

    public sealed class ExpRoomInstance
    {
        public string RoomId;
        public RoomDef Def;
        public List<ExpObjectInstance> Objects = new List<ExpObjectInstance>();
        public bool Entered;
        public bool Searched;               // v2 §11: whole-room search happened once — serializable

        public ExpObjectInstance Find(string instanceId)
        {
            foreach (var o in Objects) if (o.InstanceId == instanceId) return o;
            return null;
        }
    }

    public sealed class ExpEventInstance
    {
        public string EventId;
        public EventDef Def;
        public bool Resolved;
        public HashSet<string> UsedChoices = new HashSet<string>();
        public int RollSeed;                // per-instance flavor variant
        public int ResolvedAtTurn;          // time stamp, drives the «unlimited» repeat policy
    }

    public sealed class ExpNode
    {
        public string Id;                   // NODE_...
        public NodeType Type;
        public NodeState State = NodeState.Locked;
        public string RoomId;               // for LOCATION/LOOT/HAZARD/ENCOUNTER/STORY
        public ExpRoomInstance Room;        // instantiated once, persists
        public ExpEventInstance Event;      // primary event of the node (may be null)
        public List<ExpEventInstance> QueuedEvents = new List<ExpEventInstance>(); // chained/delayed arrivals
        public List<ExpEdge> Edges = new List<ExpEdge>();
        public List<string> VisitedBy = new List<string>();
        public int TimeSpent;               // resolved action time at this node
        public bool Mandatory;
        public bool IsStart, IsEnd;
        public float MapX, MapY;            // 0..1 layout for the map screen
        public string AuthoredId;           // FixedNodeDef id if author-placed
        public string AuthoredEncounter;    // ENC_ id for ENCOUNTER nodes
        public string PendingEncounterId;   // road ambush delivered at this node
        public string DiscoverHint;         // flag name that reveals this node early

        public void SetAvailable() { if (State == NodeState.Locked) State = NodeState.Available; }

        public ExpEdge EdgeTo(string other)
        {
            foreach (var e in Edges) if (e.To == other) return e;
            return null;
        }

        public string DisplayLabel(ExpeditionRuntime rt)
        {
            if (!string.IsNullOrEmpty(Room?.Def?.Name)) return Room.Def.Name;
            if (Event?.Def != null) return Event.Def.Name;
            return Id;
        }
    }

    public sealed class ExpCharacter
    {
        public string Id;
        public PartyCharacterDef Def;
        public double Hp, HpMax;
        public Dictionary<string, double> BaseStats = new Dictionary<string, double>();
        public List<ExpStatusInstance> Statuses = new List<ExpStatusInstance>();
        public string WeaponId;             // equipped
        public string ArmorId;              // equipped
        public bool InParty = true;
        public bool Down;                   // incapacitated, needs stabilization
        public string WoundLevel = "none";  // none | light | severe

        public bool IsAlive => !Down && Hp > 0;

        public double Stat(string name, ExpeditionRuntime rt)
        {
            BaseStats.TryGetValue(name, out double basev);
            foreach (var s in Statuses)
                if (s.Def != null)
                    foreach (var m in s.Def.StatMods)
                        if (m.Key == name) basev += m.Value;
            return basev;
        }

        public ExpStatusInstance FindStatus(string statusId)
        {
            foreach (var s in Statuses) if (s.StatusId == statusId) return s;
            return null;
        }

        public bool HasBlock(string block)
        {
            foreach (var s in Statuses)
                if (s.Def != null && s.Def.Blocks.Contains(block)) return true;
            return false;
        }
    }

    public sealed class ExpStatusInstance
    {
        public string StatusId;
        public StatusDef Def;
        public int RemainingUnits = -1;     // decremented by time ticks
        public int CombatRounds = -1;
        public string Source;
    }

    public sealed class ExpItemStack
    {
        public string ItemId;
        public ItemDef Def;
        public int Count;
        public int UsesLeft = -1;           // for tools with uses
    }

    public sealed class ExpJournalEntry
    {
        public int Turn;                    // time units
        public string Kind;                 // event | clue | story | system | combat | loot
        public string Title;
        public string Text;
        public string NodeId;
    }

    public sealed class ExpQuestState
    {
        public string QuestId;
        public QuestDef Def;
        public string State = "locked";     // locked | active | complete | failed
    }
}
