using System;
using System.Collections.Generic;
using Resonance.Scenario;
using Resonance.Expedition;

namespace Resonance.Combat
{
    /// <summary>
    /// BattleLibrary — registry for the COMBAT data sections (abilities / ai_archetypes /
    /// battle_scenarios) found inside the same Resources/Rezonance/expedition files.
    /// Keeping it separate from ExpeditionLibrary means expedition code never references combat.
    /// </summary>
    public sealed class BattleLibrary
    {
        public Dictionary<string, BattleScenarioDef> Scenarios = new Dictionary<string, BattleScenarioDef>();
        public Dictionary<string, AbilityDef> Abilities = new Dictionary<string, AbilityDef>();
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
            var ab = root.GetArray("abilities");
            if (ab != null) foreach (var v in ab)
                { var d = AbilityDef.Parse(v); if (d.Id != null && !Abilities.ContainsKey(d.Id)) Abilities[d.Id] = d; }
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
        public AbilityDef Ability(string id)
            => id != null && Abilities.TryGetValue(id, out var a) ? a : null;
    }

    /// <summary>Round-scoped status on a battle unit (suppression, rally...). Persistent wounds
    /// live on the shared ExpCharacter model, never here.</summary>
    public sealed class BattleStatusInstance
    {
        public string StatusId;
        public int RoundsLeft;
        public List<KeyValuePair<string, double>> Mods = new List<KeyValuePair<string, double>>();
    }

    public sealed class BattleUnit
    {
        public string Id, Side, RefId;          // side: party | enemy
        public ExpCharacter Ch;                 // party members: SHARED state, no parallel copy
        public EnemyDef Ed;                     // enemy definition, null for party
        public ItemDef Weapon;
        public string ArchetypeId;
        public AiArchetypeDef Ai = AiArchetypeDef.Fallback();
        public List<string> AbilityIds = new List<string>();

        public int X, Y;
        public double Hp, HpMax, Atk, Def, Agi;
        public int Reach = 1, ApCost = 1;       // from weapon data (weapon_rules fallback)
        public double DamageAdd, Accuracy;
        public int Ap;
        public bool Aiming, Guarding, Down, Escaped, Yielded;
        public int Init;
        public int OppRound = -1;               // opportunity fire already spent this round (per mover handled locally)
        public Dictionary<string, int> Cooldowns = new Dictionary<string, int>();
        public List<BattleStatusInstance> Statuses = new List<BattleStatusInstance>();

        public bool Alive => !Down && !Escaped && !Yielded;
        public double HpFrac => HpMax > 0 ? Hp / HpMax : 0;
        public string Name => Ch != null
            ? Exp.Loc(Ch.Def != null ? Ch.Def.NameRu : Ch.Id, Ch.Def != null ? Ch.Def.NameEn : Ch.Id)
            : Exp.Loc(Ed != null ? Ed.NameRu : RefId, Ed != null ? Ed.NameEn : RefId);

        public double Mod(string key)
        {
            double m = 0;
            foreach (var s in Statuses)
                foreach (var kv in s.Mods) if (kv.Key == key) m += kv.Value;
            return m;
        }
        public double AtkNow => Atk + Mod("atk");
        public double DefNow => Def + Mod("def") + (Guarding ? 2 : 0);
        public double AgiNow => Agi + Mod("agi");
    }

    /// <summary>
    /// Grid tactical engine (Этап 4). Ruleset, consistent by construction (constraint #6):
    ///  - distance & movement & range all use Chebyshev (8-neighbour) metric;
    ///  - cells: block/full block line of sight, block is impassable, half = −2 to hit,
    ///    hazard burns whoever stands on it at activation start, exit = leaving the battle;
    ///  - one unit per cell; initiative queue d6+Agi, AP per activation from scenario data;
    ///  - shot: 1d6 + agi/3 + accuracy + aim(3) − rangePen − cover ≥ 3 + targetAgi/2;
    ///    damage = max(1, round((1+1d6+Atk−Def)*0.8)) — same formula as the old mini-combat;
    ///  - moving out of an armed enemy's reach-1 neighbourhood triggers one free shot (−2)
    ///    against the mover, for BOTH sides;
    ///  - party HP/wounds/items are the shared ExpCharacter objects — battle writes them through.
    /// Everything tunable (AP, move cost, weapon rules, AI weights, win conditions) is scenario data.
    /// </summary>
    public sealed class BattleState
    {
        public readonly BattleScenarioDef Sc;
        public readonly BattleLibrary Lib;
        public readonly ExpeditionRuntime Rt;       // host for shared state; null only for enemy-only smoke tests
        public readonly List<BattleUnit> Units = new List<BattleUnit>();
        public readonly List<string> Log = new List<string>();
        public List<string> Queue = new List<string>();
        public int QueuePos;
        public int Round = 1;
        public int RoundsHeld;
        public string Status = "active";            // active | victory | defeat | retreat | stalemate
        public string ContextId, ReturnTo = "expedition";
        public string ActiveUnitId;
        public ulong Seed;
        ExpRng _rng;

        int _w, _h;
        string[,] _terrain; string[,] _zone;

        public bool IsFinished => Status != "active";
        public BattleUnit ActiveUnit => Find(ActiveUnitId);
        public IEnumerable<BattleUnit> Party
        { get { foreach (var u in Units) if (u.Side == "party") yield return u; } }
        public IEnumerable<BattleUnit> Enemies
        { get { foreach (var u in Units) if (u.Side == "enemy") yield return u; } }

        public BattleUnit Find(string id)
        { foreach (var u in Units) if (u.Id == id) return u; return null; }

        // ---------------- construction ----------------

        public BattleState(BattleLibrary lib, BattleScenarioDef sc, ExpeditionRuntime rt, ulong seed)
        {
            Lib = lib; Sc = sc; Rt = rt; Seed = seed;
            _rng = new ExpRng(seed == 0 ? 0xA17E55D0UL : seed);
            InitGrid();
            BuildUnits();
            RollInitiative();
            BuildQueue();
            Log.Add(Exp.Loc("Бой: " + (sc.NameRu ?? sc.Id), "Battle: " + (sc.NameEn ?? sc.Id)));
            AdvanceToNextActor();
        }

        BattleState(BattleLibrary lib, BattleScenarioDef sc, ExpeditionRuntime rt, bool bare)
        {
            Lib = lib; Sc = sc; Rt = rt;   // bare: grid only, everything else imported from the save
            _rng = new ExpRng(1);
            InitGrid();
        }

        void InitGrid()
        {
            _w = Math.Max(4, Sc.Width); _h = Math.Max(4, Sc.Height);
            _terrain = new string[_w, _h]; _zone = new string[_w, _h];
            for (int x = 0; x < _w; x++) for (int y = 0; y < _h; y++) _terrain[x, y] = "open";
            foreach (var c in Sc.Cells)
                if (c.X >= 0 && c.X < _w && c.Y >= 0 && c.Y < _h)
                {
                    _terrain[c.X, c.Y] = c.Terrain ?? "open";
                    if (!string.IsNullOrEmpty(c.Zone)) _zone[c.X, c.Y] = c.Zone;
                }
        }

        void BuildUnits()
        {
            var elib = Rt != null ? Rt.Lib : null;
            var taken = new HashSet<string>();
            int pi = 0;
            var pool = new List<ExpCharacter>();
            if (Rt != null) foreach (var ch in Rt.Party) if (ch.InParty) pool.Add(ch);

            foreach (var s in Sc.Party)
            {
                for (int n = 0; n < Math.Max(1, s.Count); n++)
                {
                    ExpCharacter ch = null;
                    if (!string.IsNullOrEmpty(s.RefId) && Rt != null) ch = Rt.FindCharacter(s.RefId);
                    else if (pi < pool.Count) ch = pool[pi++];
                    if (ch == null) continue;
                    var u = MakeUnit("P" + ch.Id + (s.Count > 1 ? "#" + (n + 1) : ""), "party", ch.Id, s.X, s.Y, taken);
                    u.Ch = ch;
                    u.HpMax = Math.Max(1, ch.HpMax);
                    u.Hp = Math.Max(1, ch.Hp);
                    double strength = ch.Stat("сила", Rt), agility = ch.Stat("ловкость", Rt);
                    var wid = s.WeaponId ?? ch.WeaponId;
                    ItemDef wi = null;
                    if (wid != null && elib != null && elib.Items.TryGetValue(wid, out var it) && it.Weapon != null) wi = it;
                    double wAtk = 0;
                    if (wi != null) { wAtk = wi.Weapon.Attack + wi.Weapon.Accuracy; u.Accuracy = wi.Weapon.Accuracy; }
                    u.Atk = 2 + strength * 0.5 + wAtk;                 // mini-combat parity
                    u.Def = 1 + agility * 0.5;
                    if (ch.ArmorId != null && elib != null && elib.Items.TryGetValue(ch.ArmorId, out var ar) && ar.Armor != null)
                        u.Def += ar.Armor.Defense;
                    u.Agi = agility;
                    u.Weapon = wi;
                    ApplyWeaponRules(u, wi, s);
                    if (Sc.PartyAbilities != null) u.AbilityIds.AddRange(Sc.PartyAbilities);
                    if (s.Abilities != null) u.AbilityIds.AddRange(s.Abilities);
                    Units.Add(u);
                }
            }

            foreach (var s in Sc.Enemies)
            {
                for (int n = 0; n < Math.Max(1, s.Count); n++)
                {
                    EnemyDef ed = null;
                    if (elib != null) elib.Enemies.TryGetValue(s.RefId, out ed);
                    var u = MakeUnit("E" + s.RefId + "#" + (n + 1), "enemy", s.RefId, s.X, s.Y, taken);
                    u.Ed = ed;
                    double hs = Rt?.Balance?.EnemyHpScale ?? 1, as_ = Rt?.Balance?.EnemyAtkScale ?? 1;
                    u.HpMax = Math.Max(1, (ed?.Hp ?? 10) * hs); u.Hp = u.HpMax;
                    u.Atk = (ed?.Attack ?? 3) * as_;
                    u.Def = ed?.Defense ?? 1;
                    u.Agi = ed?.Agility ?? 2;
                    ItemDef wi = null;
                    var wid = s.WeaponId ?? ed?.WeaponId;
                    if (wid != null && elib != null && elib.Items.TryGetValue(wid, out var it) && it.Weapon != null) wi = it;
                    if (wi != null) { u.Atk += wi.Weapon.Attack; u.Accuracy += wi.Weapon.Accuracy; }
                    u.Weapon = wi;
                    u.ArchetypeId = s.Archetype ?? "brute";
                    u.Ai = Lib.Archetype(u.ArchetypeId);
                    ApplyWeaponRules(u, wi, s);
                    if (s.Abilities != null) u.AbilityIds.AddRange(s.Abilities);
                    Units.Add(u);
                }
            }
        }

        void ApplyWeaponRules(BattleUnit u, ItemDef wi, SpawnDef s)
        {
            if (wi != null)
            {
                WeaponRule rule = null;
                var kind = wi.Weapon.Kind ?? "melee";
                // scenario rules may name the specific kind ("pistol") or the generic band ("ranged");
                // fall back ranged -> melee before dropping to the weapon's own numbers
                if (!Sc.WeaponRules.TryGetValue(kind, out rule) && !Sc.WeaponRules.TryGetValue("ranged", out rule))
                    Sc.WeaponRules.TryGetValue("melee", out rule);
                u.Reach = wi.Weapon.Reach > 0 ? wi.Weapon.Reach : (rule?.Reach ?? 1);
                u.ApCost = wi.Weapon.Ap > 0 ? wi.Weapon.Ap : (rule?.Ap ?? 1);
                u.DamageAdd = rule?.DamageAdd ?? 0;
            }
            else
            {
                u.Reach = u.Ai.DefaultReach; u.ApCost = 1;
            }
        }

        BattleUnit MakeUnit(string id, string side, string refId, int x, int y, HashSet<string> taken)
        {
            var u = new BattleUnit { Id = id, Side = side, RefId = refId };
            u.X = Clamp(x, 0, _w - 1); u.Y = Clamp(y, 0, _h - 1);
            PlaceFree(u, taken);
            taken.Add(u.X + "," + u.Y);
            return u;
        }

        void PlaceFree(BattleUnit u, HashSet<string> taken)
        {
            if (Occupied(u.X, u.Y, u) == null && Passable(u.X, u.Y) && !taken.Contains(u.X + "," + u.Y)) return;
            for (int r = 1; r <= _w + _h; r++)
                for (int dy = -r; dy <= r; dy++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r) continue;
                        int nx = u.X + dx, ny = u.Y + dy;
                        if (nx < 0 || ny < 0 || nx >= _w || ny >= _h) continue;
                        if (!Passable(nx, ny) || taken.Contains(nx + "," + ny) || Occupied(nx, ny, u) != null) continue;
                        u.X = nx; u.Y = ny; return;
                    }
        }

        static int Clamp(int v, int lo, int hi) => v < lo ? lo : v > hi ? hi : v;

        void RollInitiative()
        {
            foreach (var u in Units)
                u.Init = 1 + _rng.Next(6) + (int)Math.Round(u.Agi);
            Units.Sort((a, b) => { int c = b.Init.CompareTo(a.Init); return c != 0 ? c : string.CompareOrdinal(a.Id, b.Id); });
        }

        void BuildQueue()
        {
            Queue = new List<string>();
            foreach (var u in Units) if (u.Alive) Queue.Add(u.Id);
            QueuePos = 0;
        }

        // ---------------- grid helpers ----------------

        bool InBounds(int x, int y) => x >= 0 && y >= 0 && x < _w && y < _h;
        public string Terrain(int x, int y) => InBounds(x, y) ? _terrain[x, y] : "block";
        string Zone(int x, int y) => InBounds(x, y) ? _zone[x, y] : null;
        bool Passable(int x, int y) { var t = Terrain(x, y); return t != "block"; }

        BattleUnit Occupied(int x, int y, BattleUnit except)
        {
            foreach (var u in Units)
                if (u != except && u.Alive && u.X == x && u.Y == y) return u;
            return null;
        }

        static int Cheb(int ax, int ay, int bx, int by) => Math.Max(Math.Abs(ax - bx), Math.Abs(ay - by));
        public static int Distance(BattleUnit a, BattleUnit b) => Cheb(a.X, a.Y, b.X, b.Y);

        /// <summary>Bresenham line of sight; strictly-between cells with block/full terrain block it.
        /// Adjacent (dist==1) is always clear — melee ignores cover geometry.</summary>
        public bool HasLos(int ax, int ay, int bx, int by)
        {
            int dx = Math.Abs(bx - ax), dy = Math.Abs(by - ay);
            int sx = ax < bx ? 1 : -1, sy = ay < by ? 1 : -1;
            int err = dx - dy, x = ax, y = ay, guard = 0;
            while (guard++ < 4 * (_w + _h) + 8)
            {
                int e2 = 2 * err;
                if (e2 > -dy) { err -= dy; x += sx; }
                if (e2 < dx) { err += dx; y += sy; }
                if (x == bx && y == by) return true;
                var t = Terrain(x, y);
                if (t == "block" || t == "full") return false;
            }
            return false;
        }

        /// <summary>Half cover: terrain cell directly between shooter and target, adjacent to the
        /// target, gives −2. Full/block are line-of-sight blockers instead — one rule, no overlap.</summary>
        int CoverMod(int sx, int sy, BattleUnit t)
        {
            int dx = Math.Sign(sx - t.X), dy = Math.Sign(sy - t.Y);
            if (dx == 0 && dy == 0) return 0;
            if (Cheb(sx, sy, t.X, t.Y) <= 1) return 0;
            var c = Terrain(t.X + dx, t.Y + dy);
            return c == "half" ? 2 : 0;
        }

        int RangePen(BattleUnit s, BattleUnit t)
        {
            int d = Distance(s, t);
            int half = Math.Max(1, s.Reach / 2);
            return Math.Max(0, d - half);
        }

        Dictionary<int, int> ReachableSteps(BattleUnit u)   // key = y*_w+x, value = BFS steps
        {
            var dist = new Dictionary<int, int>();
            var q = new Queue<int>();
            int start = u.Y * _w + u.X;
            dist[start] = 0; q.Enqueue(start);
            while (q.Count > 0)
            {
                int c = q.Dequeue(), cx = c % _w, cy = c / _w, d = dist[c];
                for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dy == 0) continue;
                    int nx = cx + dx, ny = cy + dy;
                    if (!InBounds(nx, ny) || !Passable(nx, ny)) continue;
                    var occ = Occupied(nx, ny, u);
                    if (occ != null && Terrain(nx, ny) != "exit") continue;   // exit tiles can be entered only if free, too
                    int k = ny * _w + nx;
                    if (dist.ContainsKey(k)) continue;
                    dist[k] = d + 1; q.Enqueue(k);
                }
            }
            return dist;
        }

        List<(int x, int y)> PathTo(BattleUnit u, Dictionary<int, int> dist, int tx, int ty)
        {
            var path = new List<(int, int)>();
            if (!dist.ContainsKey(ty * _w + tx)) return null;
            int cx = tx, cy = ty;
            while (!(cx == u.X && cy == u.Y))
            {
                path.Add((cx, cy));
                int cd = dist[cy * _w + cx];
                bool moved = false;
                for (int dy = -1; dy <= 1 && !moved; dy++) for (int dx = -1; dx <= 1 && !moved; dx++)
                {
                    if (dx == 0 && dy == 0) continue;
                    int nx = cx + dx, ny = cy + dy;
                    if (!dist.ContainsKey(ny * _w + nx)) continue;
                    if (dist[ny * _w + nx] == cd - 1) { cx = nx; cy = ny; moved = true; }
                }
                if (!moved) return null;
            }
            path.Reverse();
            return path;
        }

        // ---------------- turn cycle ----------------

        void AdvanceToNextActor()
        {
            while (Status == "active")
            {
                if (QueuePos >= Queue.Count) { if (!StartNextRound()) return; continue; }
                var id = Queue[QueuePos++];
                var u = Find(id);
                if (u == null || !u.Alive) continue;
                u.Ap = Sc.ApPerActivation;
                u.Guarding = false;                       // guard lasts through exactly one enemy cycle
                ActivationHazard(u);
                if (!u.Alive) { if (CheckEnd()) continue; }
                if (u.Side == "enemy")
                {
                    RunEnemyTurn(u);
                    if (CheckEnd()) continue;
                    continue;
                }
                ActiveUnitId = u.Id;
                return;                                   // wait for player/UI actions + EndActivation()
            }
        }

        void ActivationHazard(BattleUnit u)
        {
            if (Terrain(u.X, u.Y) == "hazard")
            {
                double dmg = 1 + _rng.Next(6);
                Log.Add(Exp.Loc(u.Name + " попадает в опасную зону: " + (int)dmg, u.Name + " is caught in the hazard: " + (int)dmg));
                ApplyDamage(u, dmg, null);
            }
        }

        bool StartNextRound()
        {
            Round++;
            foreach (var u in Units)
            {
                for (int i = u.Statuses.Count - 1; i >= 0; i--)
                    if (--u.Statuses[i].RoundsLeft <= 0) u.Statuses.RemoveAt(i);
                foreach (var kv in new List<KeyValuePair<string, int>>(u.Cooldowns))
                    if (kv.Value <= 1) u.Cooldowns.Remove(kv.Key); else u.Cooldowns[kv.Key] = kv.Value - 1;
            }

            if (Sc.WinCondition == "hold" || !string.IsNullOrEmpty(Sc.ObjectiveZone))
            {
                bool allyIn = false, enemyIn = false;
                foreach (var u in Units) if (u.Alive && Sc.ObjectiveZone == Zone(u.X, u.Y))
                { if (u.Side == "party") allyIn = true; else enemyIn = true; }
                if (allyIn && !enemyIn)
                {
                    RoundsHeld++;
                    Log.Add(Exp.Loc("Позиция удержана (" + RoundsHeld + "/" + Math.Max(1, Sc.HoldRounds) + ").",
                                    "Objective held (" + RoundsHeld + "/" + Math.Max(1, Sc.HoldRounds) + ")."));
                    if (Sc.WinCondition == "hold" && Sc.HoldRounds > 0 && RoundsHeld >= Sc.HoldRounds)
                        return !Finish("victory", Exp.Loc("Задача выполнена — позиция удержана.", "Objective complete — the position is held."));
                }
                else if (allyIn && enemyIn)
                    Log.Add(Exp.Loc("Позиция оспаривается — счёт не растёт.", "Objective contested — no progress."));
            }

            if (Sc.WinCondition == "survive" && Sc.WinRounds > 0 && Round > Sc.WinRounds)
                return !Finish("victory", Exp.Loc("Вы продержались столько, сколько нужно.", "You held out long enough."));
            if (Round > Sc.RoundLimit && Sc.WinCondition != "survive")
            {
                // author's tiebreak (constraint #8): "attrition" gives a stalled firefight a judged end —
                // whoever still holds more of its force wins. Without it the stall stays a true stalemate.
                if (Sc.Tiebreak == "attrition")
                {
                    double pf = 0, pm = 0, ef = 0, em = 0;
                    foreach (var u in Party) { pm += u.HpMax; if (u.Alive) pf += Math.Max(0, u.Hp); }
                    foreach (var u in Enemies) { em += u.HpMax; if (u.Alive) ef += Math.Max(0, u.Hp); }
                    double pr = pm > 0 ? pf / pm : 0, er = em > 0 ? ef / em : 0;
                    if (Math.Abs(pr - er) > 0.001)
                        return !Finish(pr > er ? "victory" : "defeat",
                            Exp.Loc("Бой выдохся — по остатку сил победа " + (pr > er ? "за вами." : "не за вами."),
                                    "The fight burns out — on remaining strength the win goes " + (pr > er ? "to you." : "against you.")));
                }
                return !Finish("stalemate", Exp.Loc("Силы равны — бой заходит в тупик.", "Neither side can win — the fight stalls."));
            }

            SpawnReinforcements();
            if (CheckEnd()) return Status == "active";
            BuildQueue();
            return true;
        }

        void SpawnReinforcements()
        {
            var elib = Rt != null ? Rt.Lib : null;
            var taken = new HashSet<string>();
            foreach (var u in Units) taken.Add(u.X + "," + u.Y);
            foreach (var r in Sc.Reinforcements)
            {
                if (r.Round != Round) continue;
                for (int n = 0; n < Math.Max(1, r.Count); n++)
                {
                    BattleUnit u;
                    if (r.Side == "party")
                    {
                        var ch = Rt != null ? Rt.FindCharacter(r.RefId) : null;
                        if (ch == null) continue;
                        u = MakeUnit("P" + ch.Id + "*" + Round, "party", ch.Id, r.X, r.Y, taken);
                        u.Ch = ch;
                        u.HpMax = Math.Max(1, ch.HpMax); u.Hp = Math.Max(1, ch.Hp);
                        double st = ch.Stat("сила", Rt), ag = ch.Stat("ловкость", Rt);
                        u.Atk = 2 + st * 0.5; u.Def = 1 + ag * 0.5; u.Agi = ag;
                        ch.Hp = u.Hp;
                        u.ArchetypeId = "player";
                    }
                    else
                    {
                        EnemyDef ed = null;
                        if (elib != null) elib.Enemies.TryGetValue(r.RefId, out ed);
                        u = MakeUnit("E" + r.RefId + "*" + Round + "#" + (n + 1), "enemy", r.RefId, r.X, r.Y, taken);
                        u.Ed = ed;
                        double hs = Rt?.Balance?.EnemyHpScale ?? 1, as_ = Rt?.Balance?.EnemyAtkScale ?? 1;
                        u.HpMax = Math.Max(1, (ed?.Hp ?? 10) * hs); u.Hp = u.HpMax;
                        u.Atk = (ed?.Attack ?? 3) * as_; u.Def = ed?.Defense ?? 1; u.Agi = ed?.Agility ?? 2;
                        u.ArchetypeId = r.Archetype ?? "brute";
                        u.Ai = Lib.Archetype(u.ArchetypeId);
                        u.Reach = u.Ai.DefaultReach;
                    }
                    Units.Add(u);
                    Log.Add(Exp.Loc("Подмога: " + u.Name + " входит в бой.", "Reinforcement: " + u.Name + " enters the fight."));
                    taken.Add(u.X + "," + u.Y);
                }
            }
            // re-insert into initiative order for this round
            Units.Sort((a, b) => { int c = b.Init.CompareTo(a.Init); return c != 0 ? c : string.CompareOrdinal(a.Id, b.Id); });
            RollQueuePreserving();
        }

        void RollQueuePreserving()
        {
            var fresh = new List<string>();
            foreach (var u in Units) if (u.Alive && !Queue.Contains(u.Id)) fresh.Add(u.Id);
            // newcomers act after everyone already queued this cycle
            foreach (var id in fresh) Queue.Add(id);
        }

        bool CheckEnd()
        {
            if (Status != "active") return true;
            bool anyEnemy = false, anyParty = false;
            foreach (var u in Units) if (u.Alive) { if (u.Side == "enemy") anyEnemy = true; else anyParty = true; }
            if (!anyEnemy)
                return Finish("victory", Exp.Loc("Угроза нейтрализована.", "The threat is neutralized."));
            if (!anyParty)
            {
                bool wiped = false;
                foreach (var p in Party) if (p.Down) wiped = true;
                return wiped
                    ? Finish("defeat", Exp.Loc("Группа не может продолжать бой.", "The team can no longer fight."))
                    : Finish("retreat", Exp.Loc("Группа покинула поле боя.", "The team has left the battlefield."));
            }
            return false;
        }

        bool Finish(string status, string msg)
        {
            if (Status != "active") return true;
            Status = status;
            ActiveUnitId = null;
            Log.Add(msg);
            var fx = status == "victory" ? Sc.OnVictory : status == "defeat" ? Sc.OnDefeat
                   : status == "retreat" ? Sc.OnRetreat : Sc.OnStalemate;
            if (Rt != null && fx != null && fx.Count > 0)
                Rt.ApplyEffects(fx, new Outcome(), null, null, Rt.Current);
            return true;
        }

        // ---------------- player actions ----------------

        bool CanAct(string unitId)
            => Status == "active" && ActiveUnitId == unitId;

        public string ActMove(string unitId, int tx, int ty)
        {
            var u = Find(unitId);
            if (u == null || !CanAct(unitId)) return "!";
            if (!InBounds(tx, ty) || !Passable(tx, ty)) return Exp.Loc("Туда нельзя.", "No way through there.");
            if (Occupied(tx, ty, u) != null) return Exp.Loc("Клетка занята.", "Cell is occupied.");
            var dist = ReachableSteps(u);
            int k = ty * _w + tx;
            if (!dist.ContainsKey(k)) return Exp.Loc("Маршрут заблокирован.", "Route is blocked.");
            int steps = dist[k];
            int cost = steps * Math.Max(1, Sc.MoveAp);
            if (cost > u.Ap) return Exp.Loc("Не хватает AP.", "Not enough AP.");
            var path = PathTo(u, dist, tx, ty);
            if (path == null) return "!";

            foreach (var step in path)
            {
                int ox = u.X, oy = u.Y;
                u.X = step.x; u.Y = step.y;
                OpportunityFire(u, ox, oy);
                if (!u.Alive || Status != "active") return Log[Log.Count - 1];
                if (Terrain(u.X, u.Y) == "exit")
                {
                    u.Escaped = true; u.Ap = 0; u.Aiming = false;
                    Log.Add(Exp.Loc(u.Name + " покидает поле боя.", u.Name + " leaves the battlefield."));
                    EndActivation();
                    return Log[Log.Count - 1];
                }
            }
            u.Ap -= cost;
            u.Aiming = false;
            return Exp.Loc(u.Name + " смещается.", u.Name + " repositions.");
        }

        /// <summary>Free defensive fire: enemies adjacent to the cell the mover just left.</summary>
        void OpportunityFire(BattleUnit mover, int ox, int oy)
        {
            foreach (var e in Units)
            {
                if (!e.Alive || e.Side == mover.Side || e.OppRound == Round) continue;
                if (Cheb(e.X, e.Y, ox, oy) > 1) continue;
                if (!HasLos(e.X, e.Y, ox, oy)) continue;
                e.OppRound = Round;   // one free shot per unit per round keeps AP semantics honest
                // shot at the vacated cell only lands if the mover is still reachable from there —
                // in practice the mover just arrived next door; shoot the CURRENT position, −2.
                ResolveShot(e, mover, -2, false);
                if (!mover.Alive || Status != "active") return;
            }
        }

        public string ActAttack(string unitId, string targetId)
        {
            var u = Find(unitId); var t = Find(targetId);
            if (u == null || t == null || !CanAct(unitId) || !t.Alive || t.Side == u.Side) return "!";
            if (u.Ap < u.ApCost) return Exp.Loc("Не хватает AP.", "Not enough AP.");
            if (Distance(u, t) > u.Reach) return Exp.Loc("Слишком далеко.", "Out of range.");
            if (!HasLos(u.X, u.Y, t.X, t.Y)) return Exp.Loc("Нет линии огня.", "No line of fire.");
            u.Ap -= u.ApCost;
            string line = ResolveShot(u, t, 0, true);
            u.Aiming = false;
            CheckEnd();
            return line;
        }

        public string ActAim(string unitId)
        {
            var u = Find(unitId);
            if (u == null || !CanAct(unitId) || u.Ap < 1) return "!";
            u.Ap -= 1; u.Aiming = true; u.Guarding = false;
            Log.Add(Exp.Loc(u.Name + " прицеливается.", u.Name + " takes aim."));
            return Log[Log.Count - 1];
        }

        public string ActGuard(string unitId)
        {
            var u = Find(unitId);
            if (u == null || !CanAct(unitId)) return "!";
            u.Guarding = true; u.Ap = 0; u.Aiming = false;
            Log.Add(Exp.Loc(u.Name + " уходит в оборону.", u.Name + " braces defensively."));
            EndActivation();
            return Log[Log.Count - 1];
        }

        public string ActAbility(string unitId, string abilityId, string targetId)
        {
            var u = Find(unitId);
            if (u == null || !CanAct(unitId)) return "!";
            var a = Lib.Ability(abilityId);
            if (a == null) return "!";
            if (u.Cooldowns.ContainsKey(abilityId)) return Exp.Loc("Способность ещё не готова.", "Ability is still recovering.");
            if (u.Ap < a.Ap) return Exp.Loc("Не хватает AP.", "Not enough AP.");
            if (!AbilityRequiresOk(u, a)) return Exp.Loc("Условие не выполнено.", "Requirement not met.");

            u.Ap -= a.Ap;
            u.Cooldowns[abilityId] = Math.Max(1, a.Cooldown);

            if (a.Target == "self" || a.Reach == 0)
            {
                ApplyAbilityOn(u, u, a);
                return Log[Log.Count - 1];
            }
            var t = Find(targetId);
            if (t == null || !t.Alive) return "!";
            bool ally = t.Side == u.Side;
            if (a.Target == "enemy" && ally) return "!";
            if (a.Target == "ally" && !ally) return "!";
            if (Distance(u, t) > Math.Max(1, a.Reach)) return Exp.Loc("Вне зоны действия.", "Out of range.");
            if (!HasLos(u.X, u.Y, t.X, t.Y)) return Exp.Loc("Нет линии действия.", "No line of effect.");
            if (ally && t.Hp >= t.HpMax && a.HealAmount > 0 && a.StatusId == null)
                return Exp.Loc("Цель не нуждается в помощи.", "Target is fine.");

            if (a.Radius > 0)
            {
                foreach (var v in Units)
                {
                    if (!v.Alive || v.Side == u.Side) continue;
                    if (Cheb(v.X, v.Y, t.X, t.Y) > a.Radius) continue;
                    ApplyAbilityOn(u, v, a);
                }
            }
            else ApplyAbilityOn(u, t, a);
            CheckEnd();
            return Log[Log.Count - 1];
        }

        bool AbilityRequiresOk(BattleUnit u, AbilityDef a)
        {
            if (string.IsNullOrEmpty(a.Requires)) return true;
            if (a.Requires == "aiming") return u.Aiming;
            if (a.Requires == "guarding") return u.Guarding;
            if (a.Requires.StartsWith("hp_below:"))
            {
                double f; double.TryParse(a.Requires.Substring(9), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out f);
                return u.HpFrac <= f;
            }
            return true;
        }

        void ApplyAbilityOn(BattleUnit src, BattleUnit tgt, AbilityDef a)
        {
            if (a.HealAmount > 0)
            {
                double before = tgt.Hp;
                tgt.Hp = Math.Min(tgt.HpMax, tgt.Hp + a.HealAmount);
                if (tgt.Ch != null) tgt.Ch.Hp = tgt.Hp;
                if (tgt.Down && tgt.Hp > 0) { tgt.Down = false; if (tgt.Ch != null) tgt.Ch.Down = false; }
                Log.Add(Exp.Loc(src.Name + " лечит " + tgt.Name + ": +" + (int)(tgt.Hp - before),
                                src.Name + " heals " + tgt.Name + ": +" + (int)(tgt.Hp - before)));
            }
            if (a.FlatDamage > 0 || a.PowerBonus != 0 || a.RollBonus != 0 || a.StatusId != null)
            {
                if (tgt.Side != src.Side && (a.FlatDamage > 0 || a.PowerBonus != 0))
                {
                    ResolveShot(src, tgt, (int)a.RollBonus, false, a.PowerBonus, a.FlatDamage);
                    tgt.Ap = Math.Max(0, tgt.Ap);   // suppression-style effects may also tax AP via status mods elsewhere
                }
                if (a.StatusId != null)
                {
                    AddBattleStatus(tgt, a.StatusId, Math.Max(1, a.StatusRounds));
                    if (a.Persist && tgt.Ch != null && Rt != null) Rt.AddStatus(tgt.Ch, a.StatusId);   // persistent mirror into shared model
                    Log.Add(Exp.Loc(tgt.Name + ": " + a.NameRu, tgt.Name + ": " + (a.NameEn ?? a.Id)));
                }
                if (a.HealAmount <= 0 && a.FlatDamage <= 0 && a.PowerBonus == 0 && a.StatusId == null)
                    Log.Add(Exp.Loc(src.Name + " применяет " + a.NameRu + " к " + tgt.Name,
                                    src.Name + " uses " + (a.NameEn ?? a.Id) + " on " + tgt.Name));
            }
            else if (a.HealAmount <= 0 && a.StatusId == null)
                Log.Add(Exp.Loc(src.Name + " применяет " + a.NameRu + " к " + tgt.Name,
                                src.Name + " uses " + (a.NameEn ?? a.Id) + " on " + tgt.Name));
        }

        void AddBattleStatus(BattleUnit u, string statusId, int rounds)
        {
            foreach (var s in u.Statuses) if (s.StatusId == statusId) { s.RoundsLeft = Math.Max(s.RoundsLeft, rounds); return; }
            var st = new BattleStatusInstance { StatusId = statusId, RoundsLeft = rounds };
            var elib = Rt?.Lib;
            if (elib != null && elib.Statuses.TryGetValue(statusId, out var sd) && sd.StatMods != null)
                foreach (var kv in sd.StatMods) st.Mods.Add(kv);
            u.Statuses.Add(st);
        }

        public string ActUseItem(string unitId, string itemId, string targetUnitId)
        {
            var u = Find(unitId);
            if (u == null || !CanAct(unitId) || Rt == null) return "!";
            if (u.Ap < 1) return Exp.Loc("Не хватает AP.", "Not enough AP.");
            var t = Find(targetUnitId) ?? u;
            if (t.Ch == null) return Exp.Loc("Нельзя применить к этому юниту.", "Cannot use that on this unit.");
            if (!Rt.Lib.Items.TryGetValue(itemId, out var it) || !it.UsableInCombat) return line("!");
            bool owns = false;
            foreach (var s in Rt.Inventory) if (s.ItemId == itemId && s.Count > 0) owns = true;
            if (!owns) return line("!");
            u.Ap -= 1;
            var o = new Outcome();
            Rt.ApplyEffects(it.UseEffects, o, t.Ch, null, Rt.Current);
            if (it.ConsumptionRule != "never") Rt.RemoveItem(itemId, 1);
            t.Hp = Math.Max(0, Math.Min(t.HpMax, t.Ch.Hp));
            if (t.Ch.Hp > 0 && t.Down) { t.Down = false; t.Ch.Down = false; }
            Log.Add(Exp.Loc(u.Name + " использует " + it.NameRu, u.Name + " uses " + (it.NameEn ?? it.Id)));
            foreach (var toast in o.Toasts) Log.Add(toast);
            CheckEnd();
            return Log[Log.Count - 1];
        }

        public string AttemptRetreat()
        {
            if (Status != "active" || !Sc.AllowRetreat) return "!";
            double best = 0;
            if (Rt != null)
                foreach (var p in Party) if (p.Alive && p.Ch != null) best = Math.Max(best, p.Ch.Stat("ловкость", Rt));
            int roll = 1 + _rng.Next(6) + (int)Math.Floor(best / 2.0);
            if (roll >= Sc.RetreatDifficulty)
            {
                foreach (var p in Party) if (p.Alive) { p.Escaped = true; if (p.Ch != null) p.Ch.Hp = Math.Max(0, p.Hp); }
                Finish("retreat", Exp.Loc("Отход прошёл успешно — вы уходите с поля.", "The withdrawal succeeds — you break away."));
                return Log[Log.Count - 1];
            }
            Log.Add(Exp.Loc("Отход сорвался! Вас накрывают огнём.", "The retreat collapses! They open fire."));
            foreach (var e in Enemies)
            {
                if (!e.Alive) continue;
                BattleUnit t = null; double bd = double.MaxValue;
                foreach (var p in Party) if (p.Alive) { double d = Distance(e, p); if (d < bd) { bd = d; t = p; } }
                if (t != null && HasLos(e.X, e.Y, t.X, t.Y)) ResolveShot(e, t, -2, false);
            }
            CheckEnd();
            return Log[Log.Count - 1];
        }

        public void EndActivation()
        {
            ActiveUnitId = null;
            if (CheckEnd()) return;
            AdvanceToNextActor();
        }

        /// <summary>Auto-play every remaining party activation with basic logic — used by
        /// harness simulations and headless balance runs.</summary>
        public void AutoPlayParty(int maxActivations = 200)
        {
            int guard = 0;
            while (Status == "active" && ActiveUnitId != null && guard++ < maxActivations)
            {
                var u = ActiveUnit;
                if (u == null) break;
                bool acted = false;
                BattleUnit best = null; double bd = double.MaxValue;
                foreach (var e in Enemies) if (e.Alive) { double d = Distance(u, e); if (d < bd && HasLos(u.X, u.Y, e.X, e.Y) && d <= u.Reach) { bd = d; best = e; } }
                if (best != null && u.Ap >= u.ApCost) { ActAttack(u.Id, best.Id); acted = true; }
                else
                {
                    // step toward nearest enemy
                    var dist = ReachableSteps(u);
                    int tx = -1, ty = -1, bestD = int.MaxValue;
                    foreach (var e in Enemies) if (e.Alive)
                        foreach (var kv in dist)
                        {
                            int cx = kv.Key % _w, cy = kv.Key / _w;
                            if (Occupied(cx, cy, u) != null) continue;
                            if (kv.Value * Math.Max(1, Sc.MoveAp) > u.Ap) continue;
                            int d = Cheb(cx, cy, e.X, e.Y);
                            if (d < bestD) { bestD = d; tx = cx; ty = cy; }
                        }
                    if (tx >= 0) ActMove(u.Id, tx, ty);
                }
                if (Status == "active" && ActiveUnitId == u.Id) { if (!acted) ActGuard(u.Id); else EndActivation(); }
            }
        }

        string line(string s) => s;

        /// <summary>
        /// Reference competent policy for the party: takes cover, aims before shooting, uses
        /// medic/rally/support abilities, never steps into hazards or off exits. Built only from
        /// the public action API, so it exercises exactly the same rules a human player does.
        /// Used by the mass-balance harness; AutoPlayParty stays the simple greedy bot.
        /// </summary>
        public void SmartPlayParty(int maxActivations = 200)
        {
            var foes = new List<BattleUnit>();
            foreach (var e in Enemies) if (e.Alive) foes.Add(e);
            if (foes.Count == 0) return;
            var botAi = Lib.Archetype("leader");   // support-capable, cover-aware default for the bot brain
            int guard = 0;
            while (Status == "active" && ActiveUnitId != null && guard++ < maxActivations)
            {
                var u = ActiveUnit;
                if (u == null) break;
                if (!u.Alive) { EndActivation(); continue; }
                bool did = false;
                var savedAi = u.Ai; u.Ai = botAi;

                // 0) a healing item from the shared run inventory — stabilizing the DOWNED comes first
                if (Rt != null && u.Ap >= 1)
                {
                    BattleUnit hurt = null;
                    foreach (var p in Party)
                    {
                        if (p.Ch == null || p.Escaped || p.Yielded) continue;
                        if (!p.Down && p.HpFrac >= 0.6) continue;
                        if (hurt == null || (p.Down && !hurt.Down) || (p.Down == hurt.Down && p.HpFrac < hurt.HpFrac)) hurt = p;
                    }
                    if (hurt != null)
                    {
                        foreach (var slot in Rt.Inventory)
                        {
                            if (slot.Count <= 0) continue;
                            if (!Rt.Lib.Items.TryGetValue(slot.ItemId, out var it) || !it.UsableInCombat) continue;
                            if (!Heals(hurt, it)) continue;
                            ActUseItem(u.Id, slot.ItemId, hurt.Id);
                            did = true; break;
                        }
                    }
                    if (did) { u.Ai = savedAi; if (Status == "active" && ActiveUnitId == u.Id) EndActivation(); continue; }
                }

                // 1) support: heal the most wounded ally / buff — same side-agnostic logic as enemy AI
                if (TrySupportAlly(u)) did = true;

                // 2) ranged unit with spare AP and no line already put up: spend the activation aiming
                if (!did && !u.Aiming && u.Ap >= u.ApCost + 1 && u.Reach > 1)
                {
                    BattleUnit tt = PickShot(u, foes);
                    if (tt != null && Cheb(u.X, u.Y, tt.X, tt.Y) > 1) { ActAim(u.Id); did = true; }
                }

                // 3) shoot (bonus applies while Aiming)
                if (!did && u.Ap >= u.ApCost)
                {
                    BattleUnit tt = PickShot(u, foes);
                    if (tt != null) { ActAttack(u.Id, tt.Id); did = true; }
                }

                // 4) damage abilities on a target in reach
                if (!did)
                {
                    foreach (var aid in u.AbilityIds)
                    {
                        var a = Lib.Ability(aid);
                        if (a == null || u.Cooldowns.ContainsKey(aid) || a.Ap > u.Ap || a.Target != "enemy") continue;
                        foreach (var t in foes)
                        {
                            if (!t.Alive || Cheb(u.X, u.Y, t.X, t.Y) > Math.Max(1, a.Reach) || !HasLos(u.X, u.Y, t.X, t.Y)) continue;
                            ActAbility(u.Id, aid, t.Id); did = true; break;
                        }
                        if (did) break;
                    }
                }

                // 5) reposition: best scored AP-feasible cell (establishes fire, cover, low threat)
                if (!did)
                {
                    var dist = ReachableSteps(u);
                    int bx = -1, by = -1, bsc = int.MinValue;
                    // centre of mass of the living foes: a unit without a shot converges on the mass
                    // instead of chasing one kiting target — this is what breaks turtle standoffs
                    int ecx = 0, ecy = 0, en = 0;
                    foreach (var t in foes) if (t.Alive) { ecx += t.X; ecy += t.Y; en++; }
                    if (en > 0) { ecx = (ecx + en / 2) / en; ecy = (ecy + en / 2) / en; }
                    foreach (var kv in dist)
                    {
                        int cx = kv.Key % _w, cy = kv.Key / _w, steps = kv.Value;
                        if (steps == 0 || Occupied(cx, cy, u) != null) continue;
                        var terr = Terrain(cx, cy);
                        if (terr == "hazard" || terr == "exit") continue;
                        int cost = steps * Math.Max(1, Sc.MoveAp);
                        if (cost > u.Ap) continue;
                        int sc = CoverQuality(cx, cy, u) * 3;
                        if (u.Ap - cost >= u.ApCost) sc += 2;            // still able to shoot after the move
                        bool canShoot = false; int dn = int.MaxValue;
                        foreach (var t in foes)
                        {
                            if (!t.Alive) continue;
                            int d = Cheb(cx, cy, t.X, t.Y);
                            dn = Math.Min(dn, d);
                            if (d <= u.Reach && HasLos(cx, cy, t.X, t.Y) && !canShoot)
                            { sc += 8 + (d >= botAi.PreferredMin && d <= botAi.PreferredMax ? 6 : 0); canShoot = true; }
                        }
                        int dnNow = int.MaxValue;
                        foreach (var t in foes) if (t.Alive) dnNow = Math.Min(dnNow, Cheb(u.X, u.Y, t.X, t.Y));
                        if (!canShoot)
                        {
                            if (dn < dnNow) sc += 4;                        // keep closing, never turtle
                            if (en > 0)                                     // march toward the enemy mass, stop at own reach
                                sc -= Math.Max(0, Cheb(cx, cy, ecx, ecy) - Math.Max(2, u.Reach)) * 2;
                        }
                        sc -= ThreatsFrom(foes, cx, cy) * 2;
                        if (!string.IsNullOrEmpty(Sc.ObjectiveZone))
                            sc += Sc.ObjectiveZone == _zone[cx, cy] ? 14 : -Math.Min(14, NearestZoneDist(cx, cy) * 2);
                        if (sc > bsc) { bsc = sc; bx = cx; by = cy; }
                    }
                    if (bx >= 0) ActMove(u.Id, bx, by);
                }

                u.Ai = savedAi;
                if (Status == "active" && ActiveUnitId == u.Id) { if (!did) ActGuard(u.Id); else EndActivation(); }
            }
        }

        /// <summary>Pick the best shootable foe: finish a killable target, else the wounded/threatening one.</summary>
        BattleUnit PickShot(BattleUnit u, List<BattleUnit> foes)
        {
            BattleUnit best = null; int bs = int.MinValue;
            foreach (var t in foes)
            {
                if (!t.Alive || Cheb(u.X, u.Y, t.X, t.Y) > Math.Max(1, u.Reach) || !HasLos(u.X, u.Y, t.X, t.Y)) continue;
                int sc = 0;
                if (DmgEst(u, t) >= t.Hp) sc += 40;                      // finisher
                sc -= (int)(t.HpFrac * 20);
                sc -= CoverQuality(t.X, t.Y, t);                         // discourage dug-in targets
                sc += Cheb(u.X, u.Y, t.X, t.Y) > 1 ? 0 : (u.Reach > 1 ? 2 : 0);
                if (sc > bs) { bs = sc; best = t; }
            }
            return best;
        }

        /// <summary>How many listed foes could bring fire to bear on the cell — party-side mirror of ThreatsAt.</summary>
        int ThreatsFrom(List<BattleUnit> foes, int cx, int cy)
        {
            int n = 0;
            foreach (var f in foes)
            {
                if (!f.Alive) continue;
                if (Cheb(f.X, f.Y, cx, cy) <= Math.Max(1, f.Reach) && HasLos(f.X, f.Y, cx, cy)) n++;
            }
            return n;
        }

        bool PartyOnObjective()
        {
            foreach (var p in Party) if (p.Alive && Sc.ObjectiveZone == _zone[p.X, p.Y]) return true;
            return false;
        }

        /// <summary>Does this item's effect list actually restore hit points for the target?</summary>
        static bool Heals(BattleUnit t, ItemDef it)
        {
            if (it == null || it.UseEffects == null) return false;
            double net = 0;
            foreach (var e in it.UseEffects)
            {
                if (e == null) continue;
                if (e.Kind == "heal") net += Math.Abs(e.Amount);
                else if (e.Kind == "hp") net += e.Amount;
                else if (e.Kind == "damage") net -= Math.Abs(e.Amount);
            }
            if (net < 2) return false;
            return t.Down || (t.Ch != null && t.Ch.Hp < t.Ch.HpMax);
        }

        // ---------------- shot resolution (single damage path for all actions) ----------------

        string ResolveShot(BattleUnit s, BattleUnit t, int hitMod, bool canCrit, double powerBonus = 0, double flatFloor = 0)
        {
            int d6 = 1 + _rng.Next(6);
            int aim = s.Aiming && canCrit ? 3 : 0;
            int acc = (int)Math.Round(s.Accuracy);
            int pen = canCrit ? RangePen(s, t) : (Distance(s, t) > 1 ? RangePen(s, t) : 0);
            int cover = CoverMod(s.X, s.Y, t);
            int roll = d6 + (int)Math.Floor(s.AgiNow / 3.0) + acc + aim + hitMod - pen - cover;
            int need = 3 + (int)Math.Floor(t.AgiNow / 2.0);
            if (roll < need)
                return Add(Exp.Loc(s.Name + " промахивается по " + t.Name, s.Name + " misses " + t.Name));
            bool crit = canCrit && _rng.Next(20) == 0;
            double dmg = 1 + (1 + _rng.Next(6)) + s.AtkNow + powerBonus + s.DamageAdd - t.DefNow;
            dmg = Math.Max(1, Math.Round(dmg * 0.8, MidpointRounding.AwayFromZero));
            if (flatFloor > 0) dmg = Math.Max(dmg, flatFloor);
            if (crit) dmg *= 2;
            ApplyDamage(t, dmg, s);
            return Add(Exp.Loc(s.Name + (crit ? " наносит точный удар по " : " бьёт ") + t.Name + ": " + (int)dmg,
                               s.Name + (crit ? " lands a precise hit on " : " hits ") + t.Name + " for " + (int)dmg));
        }

        string Add(string s) { Log.Add(s); return s; }

        void ApplyDamage(BattleUnit t, double dmg, BattleUnit src)
        {
            t.Hp = Math.Max(0, t.Hp - dmg);
            if (t.Ch != null) t.Ch.Hp = t.Hp;                 // SHARED model — no parallel hp
            if (t.Hp <= 0)
            {
                t.Down = true;
                if (t.Ch != null) t.Ch.Down = true;
                Log.Add(Exp.Loc(t.Name + " выбывает из боя.", t.Name + " goes down."));
                return;
            }
            if (t.Ch != null && Rt != null)
            {
                int lightPct = Rt.Balance?.WoundHpThresholdPct ?? 25;
                double frac = t.HpFrac * 100.0;
                if (frac < 10 && t.Ch.WoundLevel != "severe")
                {
                    t.Ch.WoundLevel = "severe";
                    Rt.AddStatus(t.Ch, "STATUS_WOUND_SEVERE");
                    Log.Add(Exp.Loc((t.Ch.Def != null ? t.Ch.Def.NameRu : t.Name) + " тяжело ранен!",
                                    t.Name + " is severely wounded!"));
                }
                else if (frac < lightPct && t.Ch.WoundLevel == "none")
                {
                    t.Ch.WoundLevel = "light";
                    Rt.AddStatus(t.Ch, "STATUS_WOUND_LIGHT");
                    Log.Add(Exp.Loc(t.Name + " ранен.", t.Name + " is wounded."));
                }
            }
        }

        // ---------------- enemy AI ----------------

        /// <summary>Utility AI: every archetype scores the same candidate set with its own data
        /// weights (band, cover, threat, objective, focus, flee thresholds). A candidate is only
        /// scored when it is actually executable with current AP, range, LOS and occupancy, so the
        /// AI can never pick an action it cannot complete.</summary>
        void RunEnemyTurn(BattleUnit u)
        {
            if (!u.Alive || Status != "active") return;

            if (TryFleeOrYield(u)) return;
            if (TrySupportAlly(u)) return;

            var dist = ReachableSteps(u);
            var targets = new List<BattleUnit>();
            foreach (var p in Party) if (p.Alive) targets.Add(p);
            if (targets.Count == 0) return;

            int bestScore = int.MinValue;
            string bestMove = null;      // candidate cell key string "x,y"
            BattleUnit bestTarget = null;
            int bestSteps = 0;

            foreach (var kv in dist)
            {
                int cx = kv.Key % _w, cy = kv.Key / _w;
                int steps = kv.Value;
                bool stay = steps == 0;
                if (!stay && Occupied(cx, cy, u) != null && Terrain(cx, cy) != "exit") continue;

                foreach (var t in targets)
                {
                    int reach = Math.Max(u.Reach, 1);
                    int d = Cheb(cx, cy, t.X, t.Y);
                    if (d > reach) continue;
                    if (!PathFireClear(u, dist, cx, cy, t)) continue;
                    int moveCost = steps * Math.Max(1, Sc.MoveAp);
                    if (moveCost + u.ApCost > u.Ap) continue;

                    int score = ShotScore(u, cx, cy, t);
                    if (score > bestScore) { bestScore = score; bestMove = cx + "," + cy; bestTarget = t; bestSteps = steps; }
                }

                // ability candidates from this cell (heal/buff handled in TrySupportAlly; damage abilities here)
                foreach (var aid in u.AbilityIds)
                {
                    var a = Lib.Ability(aid);
                    if (a == null || a.Target == "self" || u.Cooldowns.ContainsKey(aid)) continue;
                    if (a.HealAmount > 0 || a.Target == "ally") continue;
                    int moveCost = steps * Math.Max(1, Sc.MoveAp);
                    if (moveCost + a.Ap > u.Ap) continue;
                    foreach (var t in targets)
                    {
                        if (Cheb(cx, cy, t.X, t.Y) > Math.Max(1, a.Reach)) continue;
                        if (!PathFireClear(u, dist, cx, cy, t)) continue;
                        int score = ShotScore(u, cx, cy, t) + 4 + (int)(a.PowerBonus + a.FlatDamage) * 2;
                        if (score > bestScore) { bestScore = score; bestMove = "A" + aid + "@" + cx + "," + cy; bestTarget = t; bestSteps = steps; }
                    }
                }
            }

            // no executable attack right now: reposition (approach / keep band), constraint #5 —
            // a unit whose plan needs range it lacks must CLOSE, not phantom-guard in place
            if (bestTarget == null || bestMove == null)
            {
                if (TryAdvance(u, dist, targets)) return;
                u.Guarding = true;
                Log.Add(Exp.Loc(u.Name + " выжидает за укрытием.", u.Name + " holds behind cover."));
                return;
            }

            bool ability = bestMove.StartsWith("A");
            string cell = ability ? bestMove.Substring(bestMove.IndexOf('@') + 1) : bestMove;
            var cp = cell.Split(',');
            int tx = int.Parse(cp[0]), ty = int.Parse(cp[1]);

            if (bestSteps > 0)
            {
                var path = PathTo(u, dist, tx, ty);
                if (path == null) { u.Guarding = true; return; }
                foreach (var step in path)
                {
                    int ox = u.X, oy = u.Y;
                    u.X = step.x; u.Y = step.y;
                    OpportunityFireAgainstParty(u, ox, oy);
                    if (!u.Alive || Status != "active") return;
                    if (Terrain(u.X, u.Y) == "exit") { u.Escaped = true; return; }
                }
                u.Ap -= bestSteps * Math.Max(1, Sc.MoveAp);
            }

            if (ability)
            {
                string aid = bestMove.Substring(1, bestMove.IndexOf('@') - 1);
                var a = Lib.Ability(aid);
                if (a != null && u.Ap >= a.Ap && u.Hp > 0 && !u.Cooldowns.ContainsKey(aid))
                {
                    u.Ap -= a.Ap; u.Cooldowns[aid] = Math.Max(1, a.Cooldown);
                    ApplyAbilityOn(u, bestTarget, a);
                    return;
                }
            }
            else if (u.Ap >= u.ApCost)
            {
                bool wantAim = u.Ai.AimBias > 0 && !u.Aiming && HitMarginEst(u, tx, ty, bestTarget) < 0
                               && u.Ap >= u.ApCost + 1 && Distance(u, bestTarget) > u.Reach / 2;
                if (wantAim) { u.Ap -= 1; u.Aiming = true; Log.Add(Exp.Loc(u.Name + " прицеливается.", u.Name + " takes aim.")); }
                ResolveShot(u, bestTarget, 0, true);
                u.Ap -= u.ApCost;
                u.Aiming = false;
            }
        }

        /// <summary>Fallback when zero attack candidates are executable: reposition toward the
        /// archetype's preferred band (close on out-of-range targets, back off if pinned inside it),
        /// spending the same data weights as shot scoring. Only AP-feasible cells are considered, and
        /// a shot is taken afterwards solely if range and AP actually allow it.</summary>
        bool TryAdvance(BattleUnit u, Dictionary<int, int> dist, List<BattleUnit> targets)
        {
            var ai = u.Ai;
            int moveAp = Math.Max(1, Sc.MoveAp);
            int bestScore = int.MinValue;
            int bx = -1, by = -1, bSteps = 0;

            foreach (var kv in dist)
            {
                int cx = kv.Key % _w, cy = kv.Key / _w;
                int steps = kv.Value;
                if (steps == 0) continue;                       // staying = guard, handled by caller
                if (Occupied(cx, cy, u) != null || Terrain(cx, cy) == "exit") continue;
                if (steps * moveAp > u.Ap) continue;            // no AP left to fire after moving

                int dmin = int.MaxValue;
                foreach (var t in targets)
                {
                    int d = Cheb(cx, cy, t.X, t.Y);
                    if (d < dmin) dmin = d;
                }
                if (dmin == int.MaxValue) continue;

                int score = 0;
                if (dmin >= ai.PreferredMin && dmin <= ai.PreferredMax) score += 12;
                else score -= 4 * Math.Min(6, Math.Abs(dmin < ai.PreferredMin ? ai.PreferredMin - dmin : dmin - ai.PreferredMax));
                if (steps == 1 && dmin == 1) score += ai.MeleeBonus / 2;
                score += CoverQuality(cx, cy, u) * ai.CoverValue;
                score -= ThreatsAt(u, cx, cy) * ai.ThreatWeight;
                if (ai.ObjectiveWeight > 0 && !string.IsNullOrEmpty(Sc.ObjectiveZone))
                    score -= Math.Min(20, NearestZoneDist(cx, cy)) * ai.ObjectiveWeight / 10;
                // prefer cells that put a target into fire next activation
                foreach (var t in targets)
                    if (Cheb(cx, cy, t.X, t.Y) <= Math.Max(u.Reach, 1) && HasLos(cx, cy, t.X, t.Y)) { score += 5; break; }
                score -= steps;

                if (score > bestScore) { bestScore = score; bx = cx; by = cy; bSteps = steps; }
            }

            if (bx < 0) return false;
            var path = PathTo(u, dist, bx, by);
            if (path == null) return false;
            foreach (var step in path)
            {
                int ox = u.X, oy = u.Y;
                u.X = step.x; u.Y = step.y;
                OpportunityFireAgainstParty(u, ox, oy);
                if (!u.Alive || Status != "active") return true;
            }
            u.Ap -= bSteps * moveAp;

            if (u.Ap >= u.ApCost)
            {
                BattleUnit shoot = null; int bd = int.MaxValue;
                foreach (var t in targets)
                {
                    int d = Cheb(u.X, u.Y, t.X, t.Y);
                    if (d <= Math.Max(u.Reach, 1) && d < bd && HasLos(u.X, u.Y, t.X, t.Y)) { bd = d; shoot = t; }
                }
                if (shoot != null)
                {
                    Log.Add(Exp.Loc(u.Name + " выходит на позицию.", u.Name + " moves into position."));
                    ResolveShot(u, shoot, 0, true);
                    u.Ap -= u.ApCost;
                    return true;
                }
            }
            u.Guarding = u.Ap >= u.ApCost;   // spent AP moving — stay alert in place
            return true;
        }

        /// <summary>Feasibility: the shot from candidate cell needs clear LOS (straight line, unaffected
        /// by the move path), otherwise the candidate is dropped.</summary>
        bool PathFireClear(BattleUnit u, Dictionary<int, int> dist, int cx, int cy, BattleUnit t)
            => cx == u.X && cy == u.Y ? HasLos(u.X, u.Y, t.X, t.Y) : HasLos(cx, cy, t.X, t.Y);

        void OpportunityFireAgainstParty(BattleUnit mover, int ox, int oy)
        {
            foreach (var p in Units)
            {
                if (!p.Alive || p.Side != "party" || p.OppRound == Round) continue;
                if (Cheb(p.X, p.Y, ox, oy) > 1) continue;
                if (!HasLos(p.X, p.Y, ox, oy)) continue;
                p.OppRound = Round;
                ResolveShot(p, mover, -2, false);
                if (!mover.Alive || Status != "active") return;
            }
        }

        bool TryFleeOrYield(BattleUnit u)
        {
            var ai = u.Ai;
            if (ai.FleeHpFrac <= 0 && ai.SurrenderHpFrac <= 0) return false;
            bool wounded = u.HpFrac < Math.Max(ai.FleeHpFrac, ai.SurrenderHpFrac);
            if (!wounded) return false;

            int exit = -1;
            var dist = ReachableSteps(u);
            int bestExit = int.MaxValue;
            foreach (var kv in dist)
                if (Terrain(kv.Key % _w, kv.Key / _w) == "exit" && kv.Value < bestExit)
                { bestExit = kv.Value; exit = kv.Key; }

            if (ai.SurrenderHpFrac > 0 && u.HpFrac <= ai.SurrenderHpFrac && u.Ed != null && u.Ed.CanTalk && exit < 0)
            {
                u.Yielded = true;
                Log.Add(Exp.Loc(u.Name + " поднимает руки — сдаётся.", u.Name + " throws up their hands and yields."));
                return true;
            }
            if (ai.FleeHpFrac > 0 && u.HpFrac < ai.FleeHpFrac && exit >= 0 &&
                (u.Ed == null || u.Ed.CanFlee))
            {
                var path = PathTo(u, dist, exit % _w, exit / _w);
                if (path == null) return false;
                int budget = u.Ap / Math.Max(1, Sc.MoveAp);        // flee obeys the same AP rules
                int taken = 0;
                foreach (var step in path)
                {
                    if (taken >= budget) break;
                    taken++;
                    int ox = u.X, oy = u.Y;
                    u.X = step.x; u.Y = step.y;
                    OpportunityFireAgainstParty(u, ox, oy);
                    if (!u.Alive || Status != "active") return true;
                    if (Terrain(u.X, u.Y) == "exit")
                    {
                        u.Escaped = true;
                        Log.Add(Exp.Loc(u.Name + " убегает с поля боя.", u.Name + " flees the battlefield."));
                        return true;
                    }
                }
                u.Ap -= taken * Math.Max(1, Sc.MoveAp);
                if (taken > 0) Log.Add(Exp.Loc(u.Name + " отступает к выходу.", u.Name + " pulls back toward the exit."));
                return true;
            }
            return false;
        }

        bool TrySupportAlly(BattleUnit u)
        {
            if (u.AbilityIds.Count == 0 || u.Ai.SupportBias <= 0) return false;
            foreach (var aid in u.AbilityIds)
            {
                var a = Lib.Ability(aid);
                if (a == null || u.Cooldowns.ContainsKey(aid) || a.Ap > u.Ap) continue;
                bool isSupport = a.Target == "ally" || a.HealAmount > 0 ||
                                 (a.Target == "self" && a.StatusId != null && a.HealAmount <= 0 && a.FlatDamage <= 0 && a.PowerBonus <= 0);
                if (!isSupport) continue;
                if (a.Target == "self")
                {
                    if (a.Requires != null && !AbilityRequiresOk(u, a)) continue;
                    u.Ap -= a.Ap; u.Cooldowns[aid] = Math.Max(1, a.Cooldown);
                    ApplyAbilityOn(u, u, a);
                    return true;
                }
                BattleUnit best = null; double worst = double.MaxValue;
                foreach (var ally in Units)
                {
                    if (!ally.Alive || ally.Side != u.Side || ally == u) continue;
                    if (ally.HpFrac >= 0.95 && a.HealAmount > 0 && a.StatusId == null) continue;
                    if (Cheb(u.X, u.Y, ally.X, ally.Y) > Math.Max(1, a.Reach)) continue;
                    if (!HasLos(u.X, u.Y, ally.X, ally.Y)) continue;
                    if (ally.HpFrac < worst) { worst = ally.HpFrac; best = ally; }
                }
                if (best != null)
                {
                    u.Ap -= a.Ap; u.Cooldowns[aid] = Math.Max(1, a.Cooldown);
                    ApplyAbilityOn(u, best, a);
                    return true;
                }
            }
            return false;
        }

        int HitMarginEst(BattleUnit s, int cx, int cy, BattleUnit t)
        {
            int d = Cheb(cx, cy, t.X, t.Y);
            int half = Math.Max(1, s.Reach / 2);
            int pen = Math.Max(0, d - half);
            int cover = Cheb(cx, cy, t.X, t.Y) <= 1 ? 0 : CoverMod(cx, cy, t);
            double avgRoll = 3.5 + Math.Floor(s.AgiNow / 3.0) + s.Accuracy + 0;
            if (s.Ai.AimBias > 0) avgRoll += 1;
            int need = 3 + (int)Math.Floor(t.AgiNow / 2.0);
            return (int)Math.Round(avgRoll - pen - cover - need);
        }

        double DmgEst(BattleUnit s, BattleUnit t)
            => Math.Max(1, Math.Round((1 + 3.5 + s.AtkNow + s.DamageAdd - t.DefNow) * 0.8));

        int ShotScore(BattleUnit u, int cx, int cy, BattleUnit t)
        {
            var ai = u.Ai;
            int margin = HitMarginEst(u, cx, cy, t);
            int chance = Math.Max(5, Math.Min(95, 50 + margin * 10));
            double dmg = DmgEst(u, t);
            int score = (int)(chance * dmg / 10.0);
            if (dmg >= t.Hp) score += 60;                                   // lethal finish

            int d = Cheb(cx, cy, t.X, t.Y);
            if (d >= ai.PreferredMin && d <= ai.PreferredMax) score += 12;
            else score -= 4 * Math.Min(6, Math.Abs(d < ai.PreferredMin ? ai.PreferredMin - d : d - ai.PreferredMax));
            if (d == 1) score += ai.MeleeBonus;

            if (ai.FocusWeight > 0 && t.HpFrac < 0.6) score += (int)(ai.FocusWeight * (1 - t.HpFrac));

            score += CoverQuality(cx, cy, u) * ai.CoverValue;
            score -= ThreatsAt(u, cx, cy) * ai.ThreatWeight;

            if (ai.ObjectiveWeight > 0 && !string.IsNullOrEmpty(Sc.ObjectiveZone))
            {
                int z = NearestZoneDist(cx, cy);
                score -= Math.Min(20, z) * ai.ObjectiveWeight / 10;
            }

            if (ai.FlankBias > 0 && CoverMod(cx, cy, t) > 0) score += ai.FlankBias;   // shooting around cover edge
            return score;
        }

        /// <summary>0..3 — how well terrain around the cell shields it from the party's fire directions.</summary>
        int CoverQuality(int cx, int cy, BattleUnit self)
        {
            int q = 0;
            for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++)
            {
                if (dx == 0 && dy == 0) continue;
                var t = Terrain(cx + dx, cy + dy);
                if (t == "half") q = Math.Max(q, 1);
                else if (t == "full") q = Math.Max(q, 3);
                else if (t == "block") q = Math.Max(q, 2);
            }
            return q;
        }

        int ThreatsAt(BattleUnit self, int cx, int cy)
        {
            int n = 0;
            foreach (var p in Party)
            {
                if (!p.Alive) continue;
                if (Cheb(p.X, p.Y, cx, cy) <= Math.Max(1, p.Reach) && HasLos(p.X, p.Y, cx, cy)) n++;
            }
            return n;
        }

        int NearestZoneDist(int cx, int cy)
        {
            int best = int.MaxValue;
            for (int x = 0; x < _w; x++) for (int y = 0; y < _h; y++)
                if (Sc.ObjectiveZone == _zone[x, y]) best = Math.Min(best, Cheb(cx, cy, x, y));
            return best == int.MaxValue ? 0 : best;
        }

        // ---------------- mid-battle save / load (constraint #4) ----------------

        public string Export()
        {
            var w = new JsonW();
            w.Begin();
            w.Num("v", 1).Str("sc", Sc.Id).Str("ctx", ContextId).Str("ret", ReturnTo);
            w.Str("seed", Seed.ToString(System.Globalization.CultureInfo.InvariantCulture));
            w.Str("rng", _rng.State.ToString(System.Globalization.CultureInfo.InvariantCulture));
            w.Num("round", Round).Num("held", RoundsHeld).Str("status", Status);
            w.StrArr("queue", Queue);
            w.Num("qpos", QueuePos).Str("act", ActiveUnitId ?? "");
            w.BeginArr("units");
            foreach (var u in Units)
            {
                w.Begin();
                w.Str("id", u.Id).Str("side", u.Side).Str("ref", u.RefId)
                 .Num("x", u.X).Num("y", u.Y).Num("hp", u.Hp).Num("hpm", u.HpMax)
                 .Num("atk", u.Atk).Num("def", u.Def).Num("agi", u.Agi)
                 .Num("reach", u.Reach).Num("apc", u.ApCost).Num("acc", u.Accuracy).Num("dadd", u.DamageAdd)
                 .Num("ap", u.Ap).Num("init", u.Init)
                 .Bool("down", u.Down).Bool("esc", u.Escaped).Bool("yield", u.Yielded)
                 .Bool("aim", u.Aiming).Bool("grd", u.Guarding).Num("opp", u.OppRound)
                 .Str("arch", u.ArchetypeId ?? "")
                 .Str("wl", u.Ch != null ? u.Ch.WoundLevel ?? "" : "");
                w.Begin("cd"); foreach (var kv in u.Cooldowns) w.Num(kv.Key, kv.Value); w.End();
                w.BeginArr("st");
                foreach (var st in u.Statuses)
                {
                    w.Begin(); w.Str("s", st.StatusId).Num("r", st.RoundsLeft);
                    w.BeginArr("m");
                    foreach (var m in st.Mods) { w.Begin(); w.Str("k", m.Key).Num("v", m.Value); w.End(); }
                    w.EndArr();
                    w.End();
                }
                w.EndArr();
                w.End();
            }
            w.EndArr();
            w.BeginArr("log");
            // full log: the loaded battle must continue exactly as if it never paused (constraint #4)
            for (int i = 0; i < Log.Count; i++) { w.Begin(); w.Str("l", Log[i]); w.End(); }
            w.EndArr();
            w.End();
            return w.ToString();
        }

        /// <summary>Rebuild an exact battle from a save. Party units re-attach to the runtime's
        /// current ExpCharacter objects; everything else (positions, AP, queue, AI state, RNG) is
        /// restored verbatim — the battle continues as if never interrupted.</summary>
        public static BattleState FromSave(BattleLibrary lib, ExpeditionRuntime rt, string json)
        {
            JsonValue root;
            try { root = JsonValue.Parse(json); } catch { return null; }
            if (root == null || Exp.Int(root.Get("v"), 0) != 1) return null;
            var scId = root.GetString("sc");
            if (scId == null || !lib.Scenarios.TryGetValue(scId, out var sc)) return null;

            var b = new BattleState(lib, sc, rt, bare: true);
            ulong.TryParse(root.GetString("seed", "1"), System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture, out ulong seed);
            b.Seed = seed;
            b.ContextId = root.GetString("ctx");
            b.ReturnTo = root.GetString("ret", "expedition");
            b.Round = Exp.Int(root.Get("round"), 1);
            b.RoundsHeld = Exp.Int(root.Get("held"), 0);
            b.Status = root.GetString("status", "active");
            var q = root.GetArray("queue");
            if (q != null) { b.Queue = new List<string>(); foreach (var v in q) if (v.Str != null) b.Queue.Add(v.Str); }
            b.QueuePos = Exp.Int(root.Get("qpos"), 0);
            b.ActiveUnitId = root.GetString("act");
            if (string.IsNullOrEmpty(b.ActiveUnitId)) b.ActiveUnitId = null;

            var units = root.GetArray("units");
            var elib = rt?.Lib;
            if (units != null)
                foreach (var uv in units)
                {
                    var u = new BattleUnit
                    {
                        Id = uv.GetString("id"), Side = uv.GetString("side"), RefId = uv.GetString("ref"),
                        X = Exp.Int(uv.Get("x")), Y = Exp.Int(uv.Get("y")),
                        Hp = Exp.Num(uv.Get("hp")), HpMax = Exp.Num(uv.Get("hpm"), 20),
                        Atk = Exp.Num(uv.Get("atk"), 3), Def = Exp.Num(uv.Get("def"), 1), Agi = Exp.Num(uv.Get("agi"), 2),
                        Reach = Exp.Int(uv.Get("reach"), 1), ApCost = Exp.Int(uv.Get("apc"), 1),
                        Accuracy = Exp.Num(uv.Get("acc")), DamageAdd = Exp.Num(uv.Get("dadd")),
                        Ap = Exp.Int(uv.Get("ap")), Init = Exp.Int(uv.Get("init")),
                        Down = Exp.Bool(uv.Get("down")), Escaped = Exp.Bool(uv.Get("esc")),
                        Yielded = Exp.Bool(uv.Get("yield")), Aiming = Exp.Bool(uv.Get("aim")),
                        Guarding = Exp.Bool(uv.Get("grd")), OppRound = Exp.Int(uv.Get("opp"), -1),
                        ArchetypeId = uv.GetString("arch"),
                    };
                    u.Ai = lib.Archetype(u.ArchetypeId);
                    if (u.Side == "party" && rt != null)
                    {
                        var ch = rt.FindCharacter(u.RefId);
                        if (ch != null)
                        {
                            u.Ch = ch;
                            ch.Hp = u.Hp;          // the save is authoritative mid-battle; party model syncs to it
                            ch.Down = u.Down;
                            string wl = uv.GetString("wl");
                            if (!string.IsNullOrEmpty(wl)) ch.WoundLevel = wl;  // wound logs replay identically
                        }
                    }
                    else if (u.Side == "enemy" && elib != null && elib.Enemies.TryGetValue(u.RefId, out var ed))
                        u.Ed = ed;
                    var cd = uv.Get("cd");
                    if (cd != null && cd.Kind == JsonKind.Object)
                        foreach (var kv in cd.Obj) u.Cooldowns[kv.Key] = Exp.Int(kv.Value, 1);
                    var sts = uv.GetArray("st");
                    if (sts != null)
                        foreach (var sv in sts)
                        {
                            var st = new BattleStatusInstance { StatusId = sv.GetString("s"), RoundsLeft = Exp.Int(sv.Get("r"), 1) };
                            var mods = sv.GetArray("m");
                            if (mods != null)
                                foreach (var m in mods) st.Mods.Add(new KeyValuePair<string, double>(m.GetString("k"), Exp.Num(m.Get("v"))));
                            u.Statuses.Add(st);
                        }
                    b.Units.Add(u);
                }

            var lg = root.GetArray("log");
            if (lg != null) foreach (var v in lg) if (v.GetString("l") != null) b.Log.Add(v.GetString("l"));

            ulong.TryParse(root.GetString("rng", "1"), System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture, out ulong rngState);
            b._rng.Restore(rngState);
            return b;
        }
    }
}
