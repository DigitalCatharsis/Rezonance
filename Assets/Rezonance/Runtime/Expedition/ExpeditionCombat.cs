using System;
using System.Collections.Generic;

namespace Resonance.Expedition
{
    public sealed class CombatUnit
    {
        public bool IsEnemy;
        public string Id;                 // party char id or "ENEMY_x#2"
        public string EnemyDefId;
        public double Hp, HpMax, Atk, Def, Agi;
        public int Lane;                    // 0 front, 1 back
        public bool Down;
        public bool Guarding;
        public ExpCharacter Ch;             // non-null for party members
        public EnemyDef Ed;                 // non-null for enemies
        public string WeaponNameRu, WeaponNameEn;
    }

    /// <summary>
    /// Built-in mini-combat (spec: outcomes victory/defeat/retreat/negotiation/stalemate).
    /// Deliberately small and self-contained — the full COMBAT mode will replace it through
    /// ICombatBridge without touching expedition logic.
    /// </summary>
    public sealed class CombatInstance
    {
        public readonly List<CombatUnit> Units = new List<CombatUnit>();
        public int Round;
        public int RoundLimit = 10;
        public string Status = "active";    // active | victory | defeat | retreat | negotiated | stalemate
        public string ObjectiveRu, ObjectiveEn;
        public bool ObjectiveMet = true;    // e.g. stayed quiet
        public readonly List<string> Log = new List<string>();
        public string ContextId;

        readonly ExpeditionRuntime _rt;
        int _guardUntilRound;

        public IEnumerable<CombatUnit> Party => Enumerate(false);
        public IEnumerable<CombatUnit> Enemies => Enumerate(true);
        IEnumerable<CombatUnit> Enumerate(bool enemy)
        {
            foreach (var u in Units) if (u.IsEnemy == enemy) yield return u;
        }

        public bool IsFinished => Status != "active";

        public CombatInstance(ExpeditionRuntime rt, CombatRequest req)
        {
            _rt = rt;
            ContextId = req.ContextId;
            var balance = rt.Balance;
            RoundLimit = req.Definition?.RoundLimit ?? 10;
            if (req.Definition != null)
            {
                ObjectiveRu = req.Definition.ObjectiveRu; ObjectiveEn = req.Definition.ObjectiveEn;
            }

            foreach (var ch in rt.Party)
            {
                if (!ch.InParty) continue;
                var u = new CombatUnit { IsEnemy = false, Id = ch.Id, Ch = ch, Hp = Math.Max(1, ch.Hp), HpMax = ch.HpMax, Lane = 0 };
                string wname;
                double watk = WeaponAttack(ch, out wname);
                u.Atk = 2 + ch.Stat("сила", rt) * 0.5 + watk;
                u.WeaponNameRu = wname;
                ch.Hp = u.Hp;
                u.Def = 1 + ch.Stat("ловкость", rt) * 0.5;
                u.Agi = ch.Stat("ловкость", rt);
                Units.Add(u);
            }

            var pairs = req.Enemies;
            if ((pairs == null || pairs.Count == 0) && req.Definition != null) pairs = req.Definition.Enemies;
            if (pairs != null)
            foreach (var kv in pairs)
            {
                for (int i = 0; i < kv.Value; i++)
                {
                    if (!rt.Lib.Enemies.TryGetValue(kv.Key, out var ed)) continue;
                    var u = new CombatUnit
                    {
                        IsEnemy = true,
                        Id = kv.Key + "#" + (i + 1),
                        EnemyDefId = kv.Key,
                        Ed = ed,
                        HpMax = ed.Hp * (balance?.EnemyHpScale ?? 1),
                        Hp = ed.Hp * (balance?.EnemyHpScale ?? 1),
                        Atk = ed.Attack * (balance?.EnemyAtkScale ?? 1),
                        Def = ed.Defense,
                        Agi = ed.Agility,
                        Lane = i == 0 ? 0 : 1,
                    };
                    if (ed.WeaponId != null && rt.Lib.Items.TryGetValue(ed.WeaponId, out var wi) && wi.Weapon != null)
                        u.Atk += wi.Weapon.Attack;
                    Units.Add(u);
                }
            }
        }

        double WeaponAttack(ExpCharacter ch, out string nameRu)
        {
            nameRu = Exp.Loc("кулаки", "fists");
            if (ch.WeaponId != null && _rt.Lib.Items.TryGetValue(ch.WeaponId, out var it) && it.Weapon != null)
            {
                nameRu = it.Name;
                return it.Weapon.Attack + it.Weapon.Accuracy;
            }
            return 0;
        }

        // ---------------- player actions ----------------

        public string PlayerAttack(string unitId, string targetId)
        {
            if (Status != "active") return "!";
            var u = Find(unitId); var t = Find(targetId);
            if (u == null || t == null || t.Down || u.Down) return "!";
            bool crit = _rt.Rng.Next(20) == 0;
            double dmg = RollDamage(u.Atk, t.Def) * (crit ? 2 : 1);
            t.Hp = Math.Max(0, t.Hp - dmg);
            if (t.Ch != null) t.Ch.Hp = t.Hp;
            string line = Exp.Loc(name(u) + (crit ? " наносит точный удар: " : " бьёт: ") + (int)dmg,
                                  name(u) + (crit ? " lands a precise hit: " : " hits for ") + (int)dmg);
            Log.Add(line);
            if (t.Hp <= 0) { t.Down = true; if (t.Ch != null) t.Ch.Down = true; Log.Add(Exp.Loc(name(t) + " выбывает.", name(t) + " is down.")); }
            EndPlayerAction();
            return line;
        }

        public string PlayerGuard(string unitId)
        {
            var u = Find(unitId); if (u == null || Status != "active") return line("!");
            u.Guarding = true;
            Log.Add(Exp.Loc(name(u) + " занимает оборонительную позицию.", name(u) + " takes a defensive stance."));
            EndPlayerAction();
            return Log[Log.Count - 1];
        }

        public string PlayerUseItem(string unitId, string itemId, string targetId)
        {
            var u = Find(unitId); var t = Find(targetId) ?? u;
            if (u == null || t == null || Status != "active") return line("!");
            if (!_rt.Lib.Items.TryGetValue(itemId, out var it)) return line("!");
            var o = new Outcome();
            // reuse expedition effect application, targeting the party character of t
            _rt.ApplyEffects(it.UseEffects, o, t.Ch, null, _rt.Current);
            if (it.ConsumptionRule != "never") _rt.RemoveItem(itemId, 1);
            t.Hp = Math.Max(0, Math.Min(t.HpMax, t.Ch != null ? t.Ch.Hp : t.Hp));
            Log.Add(Exp.Loc(name(u) + " использует " + it.Name, name(u) + " uses " + it.Name));
            foreach (var toast in o.Toasts) Log.Add(toast);
            EndPlayerAction();
            return Log[Log.Count - 1];
        }

        public string PlayerTalk()
        {
            if (Status != "active") return line("!");
            bool anyTalk = false;
            foreach (var e in Enemies) if (!e.Down && e.Ed != null && e.Ed.CanTalk) anyTalk = true;
            if (!anyTalk) { Log.Add(Exp.Loc("Их не пронять словами.", "Words won't work on them.")); return Log[Log.Count - 1]; }
            var speaker = _rt.BestAt("контакт");
            var check = new CheckDef { Stat = "контакт", Difficulty = 3 };
            var res = _rt.ResolveCheckPublic(check, speaker, null, _rt.Current);
            if (res.Success || res.Partial)
            {
                Status = "negotiated";
                Log.Add(Exp.Loc("Удалось договориться — они расходятся.", "You talked them down — they withdraw."));
            }
            else
            {
                Log.Add(Exp.Loc("Переговоры провалены, бой продолжается.", "Negotiations failed, combat continues."));
                EnemyPhase();
            }
            return Log[Log.Count - 1];
        }

        public string PlayerRetreat()
        {
            if (Status != "active") return line("!");
            var check = new CheckDef { Stat = "ловкость", Difficulty = 3 };
            var res = _rt.ResolveCheckPublic(check, _rt.BestAt("ловкость"), null, _rt.Current);
            if (res.Success || res.Partial)
            {
                Status = "retreat";
                Log.Add(Exp.Loc("Вы уходите, прикрывая друг друга.", "You fall back under cover."));
            }
            else
            {
                Log.Add(Exp.Loc("Отход не удался — вас накрывают!", "The retreat fails — they pin you down!"));
                EnemyPhase();
            }
            return Log[Log.Count - 1];
        }

        // ---------------- turn cycle ----------------

        void EndPlayerAction()
        {
            if (CheckEnd()) return;
            EnemyPhase();
            Round++;
            if (Round >= RoundLimit && Status == "active")
            {
                Status = "stalemate";
                Log.Add(Exp.Loc("Никто не может взять верх. Разойдётесь?", "Nobody gains the upper hand. Call it even?"));
            }
            // loud fight raises alert after half the limit
            if (Round == RoundLimit / 2 && ObjectiveMet)
            {
                ObjectiveMet = false;
                _rt.Alert = Math.Min(10, _rt.Alert + 2);
                Log.Add(Exp.Loc("Шум боя привлек внимание. Тишь была нарушена.", "The noise drew attention. Silence is broken."));
            }
            CheckEnd();
        }

        void EnemyPhase()
        {
            foreach (var e in Enemies)
            {
                if (e.Down) continue;
                var targets = new List<CombatUnit>();
                foreach (var p in Party) if (!p.Down) targets.Add(p);
                if (targets.Count == 0) break;
                // pick front lane target, else any; noise-driven aggression from def
                CombatUnit t = null;
                foreach (var p in targets) if (p.Lane == 0) { t = p; break; }
                if (t == null) t = targets[_rt.Rng.Next(targets.Count)];
                double atk = e.Atk;
                if (t.Guarding) atk *= 0.5;
                double def = t.Def + (t.Ch != null && t.Ch.ArmorId != null && _rt.Lib.Items.TryGetValue(t.Ch.ArmorId, out var ar) && ar.Armor != null ? ar.Armor.Defense : 0);
                double dmg = RollDamage(atk, def);
                t.Hp = Math.Max(0, t.Hp - dmg);
                if (t.Ch != null) t.Ch.Hp = t.Hp;
                Log.Add(Exp.Loc(name(e) + " бьёт " + name(t) + ": " + (int)dmg, name(e) + " hits " + name(t) + " for " + (int)dmg));
                if (t.Hp <= 0)
                {
                    t.Down = true;
                    if (t.Ch != null) { t.Ch.Down = true; t.Ch.Hp = 0; }
                    Log.Add(Exp.Loc(name(t) + " падает!", name(t) + " goes down!"));
                }
                else if (t.Ch != null && t.Ch.HpMax > 0 && t.Hp / t.Ch.HpMax < (_rt.Balance?.WoundHpThresholdPct ?? 25) / 100.0 && t.Ch.WoundLevel == "none")
                {
                    t.Ch.WoundLevel = "light";
                    _rt.AddStatus(t.Ch, "STATUS_WOUND_LIGHT");
                    Log.Add(Exp.Loc(name(t) + " ранен.", name(t) + " is wounded."));
                }
            }
            foreach (var p in Party) p.Guarding = false;
            foreach (var e in Enemies) e.Guarding = false;
        }

        double RollDamage(double atk, double def)
        {
            double roll = 1 + _rt.Rng.Next(6) + atk - def;
            return Math.Max(1, Math.Round(roll * 0.8, MidpointRounding.AwayFromZero));
        }

        bool CheckEnd()
        {
            if (Status != "active") return true;
            bool anyEnemy = false;
            foreach (var e in Enemies) if (!e.Down) anyEnemy = true;
            bool anyParty = false;
            foreach (var p in Party) if (!p.Down) anyParty = true;
            if (!anyEnemy) { Status = "victory"; Log.Add(Exp.Loc("Угроза нейтрализована — бой окончен.", "Threat neutralized — combat over.")); return true; }
            if (!anyParty) { Status = "defeat"; Log.Add(Exp.Loc("Сопротивление сломлено.", "Resistance broken.")); return true; }
            return false;
        }

        CombatUnit Find(string id)
        {
            foreach (var u in Units) if (u.Id == id) return u;
            return null;
        }

        string name(CombatUnit u) => u.Ch != null
            ? Exp.Loc(u.Ch.Def != null ? u.Ch.Def.NameRu : u.Ch.Id, u.Ch.Def != null ? u.Ch.Def.NameEn : u.Ch.Id)
            : Exp.Loc(u.Ed != null ? u.Ed.NameRu : u.Id, u.Ed != null ? u.Ed.NameEn : u.Id);

        string line(string s) => s;

        // ---------------- snapshot for saves ----------------

        public string Export()
        {
            var w = new JsonW();
            w.Begin();
            w.Str("ctx", ContextId).Num("round", Round).Num("limit", RoundLimit).Str("status", Status).Bool("obj", ObjectiveMet);
            w.BeginArr("units");
            foreach (var u in Units)
            { w.Begin(); w.Str("id", u.Id).Num("hp", u.Hp).Bool("down", u.Down); w.End(); }
            w.EndArr();
            w.BeginArr("log");
            int from = Log.Count > 30 ? Log.Count - 30 : 0;
            for (int i = from; i < Log.Count; i++) { w.Begin(); w.Str("l", Log[i]); w.End(); }
            w.EndArr();
            w.End();
            return w.ToString();
        }

        public void Import(Resonance.Scenario.JsonValue root)
        {
            if (root == null) return;
            Round = Exp.Int(root.Get("round"), Round);
            RoundLimit = Exp.Int(root.Get("limit"), RoundLimit);
            Status = root.GetString("status", Status);
            ObjectiveMet = Exp.Bool(root.Get("obj"), ObjectiveMet);
            ContextId = root.GetString("ctx", ContextId);
            var units = root.GetArray("units");
            if (units != null)
                foreach (var uv in units)
                {
                    var u = Find(uv.GetString("id"));
                    if (u == null) continue;
                    u.Hp = Exp.Num(uv.Get("hp"), u.Hp);
                    u.Down = Exp.Bool(uv.Get("down"), u.Down);
                    if (u.Ch != null) { u.Ch.Hp = u.Hp; u.Ch.Down = u.Down; }
                }
            var log = root.GetArray("log");
            if (log != null)
                foreach (var l in log) if (l.GetString("l") != null) Log.Add(l.GetString("l"));
        }
    }
}
