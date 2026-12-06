using System;
using System.Collections.Generic;
using System.Text;

namespace Resonance.Expedition
{
    /// <summary>
    /// Turns an ItemDef into concrete, data-driven UI lines (07.12 UI spec §2.1): the player
    /// must see WHAT an item does — numbers from the definitions, never invented at UI level.
    /// statusName maps STATUS_* ids to readable names (each host passes its own resolver).
    /// </summary>
    public static class ItemInfo
    {
        public static string CategoryLabel(string category)
        {
            switch (category)
            {
                case "medical": return Exp.Loc("медикамент", "medical");
                case "tool": return Exp.Loc("инструмент", "tool");
                case "weapon": return Exp.Loc("оружие", "weapon");
                case "ammo": return Exp.Loc("боеприпас", "ammo");
                case "armor": return Exp.Loc("броня", "armor");
                case "consumable": return Exp.Loc("расходник", "consumable");
                case "quest": return Exp.Loc("особый предмет", "quest item");
                case "info": return Exp.Loc("улика/информация", "information");
                case "resource": return Exp.Loc("ресурс", "resource");
                case "key": return Exp.Loc("ключ-предмет", "key item");
                default: return Exp.Loc("предмет", "misc item");
            }
        }

        /// <summary>One human line per mechanical fact of the item. Empty list = the item has
        /// no direct use at all (the UI must then say so instead of offering a dead button).</summary>
        public static List<string> Lines(ItemDef d, Func<string, string> statusName)
        {
            var lines = new List<string>();
            if (d == null) return lines;
            if (d.Weapon != null)
                lines.Add(Exp.Loc("в бою: атака +" + Fmt(d.Weapon.Attack) + ", точность +" + Fmt(d.Weapon.Accuracy),
                                  "in combat: attack +" + Fmt(d.Weapon.Attack) + ", accuracy +" + Fmt(d.Weapon.Accuracy))
                        + (d.Weapon.Range > 1 ? " · " + Exp.Loc("дальность " + (int)d.Weapon.Range, "reach " + (int)d.Weapon.Range) : "")
                        + (d.Weapon.Armor > 0 ? " · " + Exp.Loc("защита +" + Fmt(d.Weapon.Armor), "armor pierce +" + Fmt(d.Weapon.Armor)) : ""));
            if (d.Armor != null)
                lines.Add(Exp.Loc("в бою: защита +" + Fmt(d.Armor.Defense), "in combat: defense +" + Fmt(d.Armor.Defense)));
            if (d.Tool != null && d.Tool.Bonus != 0)
                lines.Add(Exp.Loc("проверки " + Tags(d.Tool.AgainstTags) + ": +" + Fmt(d.Tool.Bonus),
                                  "checks vs " + string.Join("/", d.Tool.AgainstTags.ToArray()) + ": +" + Fmt(d.Tool.Bonus))
                        + (d.Tool.Uses > 0 ? " · " + Exp.Loc(d.Tool.Uses + " использований", d.Tool.Uses + " uses")
                                           : " · " + Exp.Loc("не ограничено", "unlimited")));
            foreach (var e in d.UseEffects ?? new List<Effect>())
            {
                if (e == null || e.Kind == null) continue;
                switch (e.Kind)
                {
                    case "hp":
                    case "heal":
                        lines.Add(Exp.Loc("+" + (int)e.Amount + " здоровья" + (e.Scope == "party" ? " всем" : ""),
                                          "+" + (int)e.Amount + " HP" + (e.Scope == "party" ? " to all" : ""))); break;
                    case "damage":
                        lines.Add(Exp.Loc((int)Math.Abs(e.Amount) + " урона", (int)Math.Abs(e.Amount) + " damage")); break;
                    case "status_remove":
                        lines.Add(Exp.Loc("снимает: ", "removes: ") + (statusName != null ? statusName(e.Id) : e.Id)); break;
                    case "status_add":
                        lines.Add(Exp.Loc("добавляет: ", "adds: ") + (statusName != null ? statusName(e.Id) : e.Id)); break;
                    case "wound":
                        lines.Add(Exp.Loc("лечит ранение", "mends a wound")); break;
                    default:
                        lines.Add(Exp.Loc("особый эффект", "special effect")); break;
                }
            }
            return lines;
        }

        /// <summary>Where/how it can be applied + economy facts (§2.1: consumable? who can use?).</summary>
        public static string Limits(ItemDef d, int useTime)
        {
            var sb = new StringBuilder();
            sb.Append(d.UsableInCombat ? Exp.Loc("в бою", "in combat") : "");
            if (d.UsableInCombat && d.UsableInExpedition) sb.Append(" · ");
            if (d.UsableInExpedition) sb.Append(Exp.Loc("в приключении", "on expedition"));
            if (!d.UsableInCombat && !d.UsableInExpedition) sb.Append(Exp.Loc("применить нельзя", "cannot be used directly"));
            if (useTime > 1) sb.Append(" · ").Append(Exp.Loc(useTime + " ед. времени", useTime + " time units"));
            sb.Append(" · ").Append(d.ConsumptionRule == "never"
                ? Exp.Loc("не расходуется", "not consumed")
                : Exp.Loc("расходуется", "consumed"));
            return sb.ToString();
        }

        static string Tags(List<string> tags)
        {
            if (tags == null || tags.Count == 0) return "";
            return Exp.Loc("проверок: ", "checks vs ") + string.Join("/", tags.ToArray());
        }

        static string Fmt(double v) { return v == Math.Round(v) ? ((int)v).ToString() : v.ToString("0.#"); }
    }
}
