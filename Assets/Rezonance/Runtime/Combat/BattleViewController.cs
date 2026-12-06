using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Resonance.Expedition;
using Resonance.State;

namespace Resonance.Combat
{
    /// <summary>
    /// Full tactical battle screen (spec §13, Darkest Dungeon posture §0):
    /// ONE shared view for both hosts — novel overlay (CombatSession) and expedition.
    /// Layout: two horizontal bands meeting at the centre — party ranks IV..I left→right
    /// (front rank I at the centre), enemy ranks I..IV left→right (front rank I at the centre).
    /// Targeting: pick a skill → all legal targets light up → clicking a lit unit APPLIES
    /// the skill immediately (no separate confirm button; ОД still spends only on this commit,
    /// cancelled/impossible picks never spend — spec §3). Hovering a lit unit (or cycling the
    /// selection with ←/→, A/D, gamepad D-pad / left stick) shows the per-unit skill info line:
    /// hit%, crit, damage range, effects, ОД cost. Enter / gamepad A applies to the cycled
    /// unit; Esc / B cancels. BLOCKING modals for items/prep/journal (X + Escape, nothing
    /// leaks behind). Retreat only when the scenario allows. Visuals are temp (flat colors;
    /// sfx/anim ids ride on BattleFx for later wiring). Input via the Input System package —
    /// the project runs with active input handling = Input System ONLY.
    /// </summary>
    public sealed class BattleViewController
    {
        static readonly Color TextColor = new Color32(226, 232, 240, 255);
        static readonly Color Muted = new Color32(176, 180, 192, 255);
        static readonly Color Danger = new Color32(224, 115, 107, 255);
        static readonly Color Accent = new Color32(127, 209, 255, 255);
        static readonly Color Good = new Color32(143, 214, 148, 255);
        static readonly Color Gold = new Color32(255, 209, 102, 255);

        GameObject _dim;
        RectTransform _layer;
        TMPro.TMP_FontAsset _font;
        Action _onFinished;
        ExpeditionRuntime _rtOverride;          // expedition host; null -> novel (CombatSession)
        string _modal;                          // null | items | loadout | journal  (always blocking)
        string _loadoutChar;
        string _pendingItem;                    // items modal: chosen item, awaiting target
        readonly List<BattleFx> _fx = new List<BattleFx>();   // temp vfx feed drained from the engine
        KeyWatcher _keys;
        bool _open;
        int _cycle = -1;                        // keyboard/gamepad cursor into the legal-target list
        string _hover;                          // unit under the mouse while a skill is armed
        TMPro.TMP_Text _info;                   // live info line (hover updates it without rebuild)

        public bool IsOpen => _open;
        /// <summary>Expedition host hook: fired on every rebuild so the host autosaves mid-battle
        /// (novel path uses CombatSession.SaveBattleSidecar directly).</summary>
        public Action OnAction;

        public void Open(Transform parent, TMPro.TMP_FontAsset font, Action onFinished)
        { Open(parent, font, onFinished, null); }

        public void Open(Transform parent, TMPro.TMP_FontAsset font, Action onFinished, ExpeditionRuntime rtOverride)
        {
            if (_open) return;
            _font = font; _onFinished = onFinished; _rtOverride = rtOverride;
            _dim = new GameObject("TacticalBattle", typeof(RectTransform));
            _dim.transform.SetParent(parent, false);
            _layer = (RectTransform)_dim.transform;
            _layer.anchorMin = Vector2.zero; _layer.anchorMax = Vector2.one;
            _layer.offsetMin = Vector2.zero; _layer.offsetMax = Vector2.zero;
            _dim.AddComponent<Image>().color = new Color(0.03f, 0.04f, 0.055f, 0.985f);
            _keys = _dim.AddComponent<KeyWatcher>();
            _keys.OnEscape = OnEscape;
            _keys.OnLeft = () => Nav(-1);
            _keys.OnRight = () => Nav(+1);
            _keys.OnActivate = Activate;
            _modal = null; _pendingItem = null; _fx.Clear();
            _cycle = -1; _hover = null; _info = null;
            _open = true;
            Rebuild();
        }

        public void Close()
        {
            if (_dim != null) UnityEngine.Object.Destroy(_dim);
            _dim = null; _layer = null; _open = false; _modal = null; _pendingItem = null; _keys = null;
            _info = null; _hover = null; _cycle = -1;
        }

        BattleState B => _rtOverride != null ? _rtOverride.FullBattle : CombatSession.Battle;
        ExpeditionRuntime Rt => _rtOverride ?? CombatSession.Host;

        void OnEscape()
        {
            if (!_open) return;
            var b = B;
            if (_modal != null) { _modal = null; _pendingItem = null; Rebuild(); return; }
            if (b != null && b.UiPhase != "idle") { b.CancelSelection(); _cycle = -1; _hover = null; Rebuild(); return; }
        }

        // ================= targeting flow (DD: click a lit unit = apply) =================

        // left→right display order of the currently legal targets (front rank nearest the centre)
        List<string> OrderedLegal(BattleState b)
        {
            var list = b.CurrentLegalTargets();
            if (list == null) return new List<string>();
            list.Sort((x, y) => DispX(b.Find(x)).CompareTo(DispX(b.Find(y))));
            return list;
        }

        static float DispX(BattleUnit u)
        {
            if (u == null) return 99f;
            return u.Side == "party" ? -u.Rank : u.Rank;   // party IV..I, enemy I..IV — both left→right
        }

        string MarkId(BattleState b)
        {
            if (_hover != null) return _hover;
            if (b == null || b.UiPhase != "target") return null;
            var ord = OrderedLegal(b);
            if (ord.Count == 0) return null;
            int i = _cycle < 0 ? 0 : ((_cycle % ord.Count) + ord.Count) % ord.Count;
            return ord[i];
        }

        void Nav(int dir)
        {
            var b = B;
            if (!_open || _modal != null || b == null) return;
            if (b.UiPhase != "target") return;
            var ord = OrderedLegal(b);
            if (ord.Count == 0) return;
            _cycle = (((_cycle < 0 ? (dir > 0 ? 0 : -1) : _cycle) + dir) % ord.Count + ord.Count) % ord.Count;
            _hover = null;
            Rebuild();
        }

        void Activate()
        {
            var b = B;
            if (!_open || _modal != null || b == null) return;
            var au = b.ActiveUnit;
            if (au == null || au.Side != "party" || b.Status != "active") return;
            if (b.UiPhase == "target")
            {
                var ord = OrderedLegal(b);
                if (ord.Count == 0) return;
                int i = _cycle < 0 ? 0 : ((_cycle % ord.Count) + ord.Count) % ord.Count;
                ApplyTarget(b, au, ord[i]);
            }
        }

        // click on a lit unit: select (multi-target skills accumulate) and, once the
        // selection is complete, commit straight away — this click IS the confirmation
        void ApplyTarget(BattleState b, BattleUnit au, string targetId)
        {
            if (b.UiPhase != "target") return;
            b.ToggleTarget(au.Id, targetId);
            if (b.UiPhase == "confirm" && TryAutoCommit(b, au)) _cycle = -1;
            Rebuild();
        }

        // commit as soon as the engine has a full, legal selection; ОД spends here, never before
        bool TryAutoCommit(BattleState b, BattleUnit au)
        {
            if (b == null || au == null || b.UiSkillId == null) return false;
            var sk = b.Lib.Skill(b.UiSkillId);
            if (sk == null) return false;
            bool autoSide = sk.TargetSide == "self" || sk.TargetSide == "ally_all" || sk.TargetSide == "enemy_all";
            bool full = b.UiTargets.Count >= Math.Max(1, sk.MaxTargets);
            if (!autoSide && !full) return false;
            var pv = b.Preview(au.Id, b.UiSkillId, b.UiTargets);
            if (!pv.Ok) return false;
            return b.ConfirmSelection(au.Id);
        }

        void OnSkillClick(BattleState b, BattleUnit au, string sid)
        {
            if (b.UiPhase != "idle")
            {
                bool same = b.UiSkillId == sid;
                b.CancelSelection();
                _cycle = -1; _hover = null;
                if (same) { Rebuild(); return; }          // second click on the same skill = disarm
            }
            b.SelectSkill(au.Id, sid);
            if (b.UiPhase == "confirm" && TryAutoCommit(b, au)) _cycle = -1;   // self / whole-row skills fire on click
            else _cycle = 0;
            Rebuild();
        }

        // ================= layout =================

        public void Rebuild()
        {
            if (!_open) return;
            for (int i = _layer.childCount - 1; i >= 0; i--) UnityEngine.Object.Destroy(_layer.GetChild(i).gameObject);
            var b = B; var rt = Rt;
            if (b == null || rt == null) { Finish(); return; }
            if (_rtOverride == null) CombatSession.SaveBattleSidecar();   // every visible action is durable
            else if (OnAction != null) OnAction();
            foreach (var f in b.DrainFx()) { _fx.Add(f); if (_fx.Count > 7) _fx.RemoveAt(0); }
            var sc = b.Sc;
            var au = b.ActiveUnit;
            bool mine = au != null && au.Side == "party" && b.Status == "active";

            // ---- top panel: name, round, objective, initiative queue, active ----
            var title = Text("title", 24, TextAlignmentOptions.TopLeft, Danger);
            title.fontStyle = FontStyles.Bold;
            Place(title.rectTransform, V(0.025f, 0.935f), V(0.46f, 0.99f));
            string objective = sc.WinCondition == "survive"
                ? Exp.Loc(b.ObjectiveMet ? "цель удержана" : "удержать до раунда " + (sc.WinRounds + 1),
                          b.ObjectiveMet ? "objective held" : "hold until round " + (sc.WinRounds + 1))
                : Exp.Loc("выбить противника", "rout the enemy");
            title.text = Exp.Loc(sc.NameRu, sc.NameEn) + "  ·  " + Exp.Loc("раунд", "round") + " " + b.Round
                       + "/" + sc.RoundLimit + "  ·  " + objective;

            var queue = Text("queue", 15, TextAlignmentOptions.TopRight, Muted);
            queue.richText = true;
            Place(queue.rectTransform, V(0.47f, 0.945f), V(0.975f, 0.99f));
            var qs = new StringBuilder("<color=#7FD1FF>" + Exp.Loc("ПОРЯДОК", "ORDER") + "</color>  ");
            for (int q = b.QueuePos; q < b.Queue.Count && q < b.QueuePos + 9; q++)
            {
                var qu = b.Find(b.Queue[q]);
                if (qu == null) continue;
                string col = qu.Side == "party" ? "8FD694" : "E0736B";
                qs.Append("<color=#").Append(col).Append('>')
                  .Append(qu.Alive ? (string.IsNullOrEmpty(qu.RefId) ? "?" : InitialOf(qu)) : "✕").Append("</color>");
                if (q == b.QueuePos) qs.Append("<color=#FFD166>◀</color>");
                else qs.Append(' ');
            }
            if (au != null) qs.Append("   ·  " + Exp.Loc("сейчас", "now") + ": <b>" + au.Name + "</b>");
            queue.text = qs.ToString();

            // ---- DD boards: two horizontal bands, front ranks meet at the centre line ----
            var divider = Panel("divider", V(0.4975f, 0.455f), V(0.5025f, 0.905f));
            divider.GetComponent<Image>().color = new Color(0.30f, 0.32f, 0.38f, 150);
            DrawRow(b, "party", 0.03f, 0.49f, 0.455f, 0.655f, Good, au, mine);
            DrawRow(b, "enemy", 0.51f, 0.97f, 0.70f, 0.90f, Danger, au, mine);

            // ---- skill strip (5 slots, one horizontal bar) ----
            BuildSkillStrip(b, au, mine);

            // ---- unit card + temp vfx feed ----
            BuildCard(b, au, mine);

            // ---- live info line + cancel (hover/cycle updates the text in place) ----
            var infoP = Panel("info", V(0.025f, 0.135f), V(0.845f, 0.198f));
            _info = TextIn(infoP, "it", 13, TextAlignmentOptions.Left, Accent);
            _info.richText = true;
            _info.text = InfoText(b, au, mine, MarkId(b));
            if (mine && b.UiPhase != "idle")
            {
                var cancel = Btn("cancel", Exp.Loc("ОТМЕНА", "CANCEL"), V(0.86f, 0.135f), V(0.975f, 0.198f));
                cancel.GetComponent<Image>().color = new Color(Danger.r, Danger.g, Danger.b, 0.20f);
                cancel.onClick.AddListener(() => { b.CancelSelection(); _cycle = -1; _hover = null; Rebuild(); });
            }

            // ---- actions strip ----
            float ax = 0.025f;
            ActBtn(ref ax, Exp.Loc("ПОЗИЦИЯ ▲", "SHIFT ▲"), mine && au.Ap >= sc.MoveOd && au.Rank > 1,
                () => b.CommitMoveRank(au.Id, -1));
            ActBtn(ref ax, Exp.Loc("ПОЗИЦИЯ ▼", "SHIFT ▼"), mine && au.Ap >= sc.MoveOd && au.Rank < sc.Ranks,
                () => b.CommitMoveRank(au.Id, +1));
            ActBtn(ref ax, Exp.Loc("ВЕЩИ", "ITEMS"), mine, () => { _modal = "items"; _pendingItem = null; });
            ActBtn(ref ax, Exp.Loc("ПОДГОТОВКА", "PREP"), mine, () => { _modal = "loadout"; if (_loadoutChar == null) _loadoutChar = au.RefId; });
            ActBtn(ref ax, Exp.Loc("ЖУРНАЛ", "JOURNAL"), true, () => { _modal = "journal"; });
            ActBtn(ref ax, Exp.Loc("ОТХОД", "RETREAT"), mine && sc.AllowRetreat, () => b.AttemptRetreat());
            ActBtn(ref ax, Exp.Loc("ЗАВЕРШИТЬ АКТИВ", "END TURN"), mine && b.Status == "active", () => { b.CancelSelection(); b.EndActivation(au.Id); });

            // ---- battle end ----
            if (b.Status != "active")
            {
                var res = Text("result", 26, TextAlignmentOptions.Center, b.Status == "victory" ? Good : Danger);
                Place(res.rectTransform, V(0.30f, 0.52f), V(0.70f, 0.60f));
                res.text = b.Status == "victory" ? Exp.Loc("ПОБЕДА", "VICTORY") : b.Status == "retreat" ? Exp.Loc("ОТХОД УДАЛСЯ", "WITHDRAWN")
                       : b.Status == "stalemate" ? Exp.Loc("НИЧЬЯ", "STANDSTILL") : Exp.Loc("ПОРАЖЕНИЕ", "DEFEAT");
                var done = Btn("finish", Exp.Loc("ЗАВЕРШИТЬ БОЙ", "FINISH COMBAT"), V(0.40f, 0.44f), V(0.60f, 0.505f));
                done.GetComponent<Image>().color = new Color(Accent.r, Accent.g, Accent.b, 0.22f);
                done.onClick.AddListener(Finish);
            }

            // ---- BLOCKING modals on top of everything ----
            if (_modal == "items") BuildItemsModal(b, rt, au, mine);
            else if (_modal == "loadout") BuildLoadoutModal(b, rt, au);
            else if (_modal == "journal") BuildJournalModal(b, rt);
        }

        bool IsMisreading(BattleState b, BattleUnit u)
            => u != null && u.Broken && string.Equals(u.BreakKind ?? "", "misperception", StringComparison.OrdinalIgnoreCase);

        // ---- one side as a horizontal band: rank slots along X, front rank nearest the centre ----
        void DrawRow(BattleState b, string side, float x0, float x1, float y0, float y1, Color sideColor, BattleUnit au, bool mine)
        {
            var head = Text(side + "_h", 15, TextAlignmentOptions.Center, sideColor);
            head.fontStyle = FontStyles.Bold;
            Place(head.rectTransform, V(x0, y1 + 0.010f), V(x1, y1 + 0.040f));
            head.text = side == "party"
                ? Exp.Loc("ГРУППА · I у центра ▸", "PARTY · I to the centre ▸")
                : Exp.Loc("◂ ПРОТИВНИК · I у центра", "◂ ENEMY · I to the centre");

            var legal = mine && b.UiPhase == "target" ? new HashSet<string>(b.CurrentLegalTargets()) : null;
            string markId = MarkId(b);
            // real units per rank (over-capped edge cases stack inside one slot)
            var byRank = new Dictionary<int, List<BattleUnit>>();
            foreach (var u in b.Units) if (u.Side == side)
            {
                if (!byRank.TryGetValue(u.Rank, out var lst)) { lst = new List<BattleUnit>(); byRank[u.Rank] = lst; }
                lst.Add(u);
            }
            int ranks = b.Sc.Ranks;
            float cw = (x1 - x0) / ranks;
            // enemy display permutation: slot i may show a different real enemy's face/name (§11.4)
            var shownEnemies = new List<BattleUnit>();
            if (side == "enemy") foreach (var u in b.Enemies) shownEnemies.Add(u);

            for (int r = 1; r <= ranks; r++)
            {
                // party: rank IV leftmost … rank I at the centre; enemy: rank I at the centre … IV right
                int idx = side == "party" ? (ranks - r) : (r - 1);
                float sx0 = x0 + idx * cw;
                List<BattleUnit> slot;
                if (!byRank.TryGetValue(r, out slot)) slot = new List<BattleUnit>();
                if (slot.Count == 0)
                {
                    var empty = BtnRaw("slot" + side + r, V(sx0 + 0.002f, y0), V(sx0 + cw - 0.002f, y1), new Color(0.07f, 0.085f, 0.11f, 190));
                    var lt = TextIn(null, "l", 13, TextAlignmentOptions.Center, new Color(0.35f, 0.38f, 0.44f));
                    lt.transform.SetParent(empty.transform, false);
                    var lrt = lt.rectTransform; lrt.anchorMin = Vector2.zero; lrt.anchorMax = Vector2.one; lrt.offsetMin = Vector2.zero; lrt.offsetMax = Vector2.zero;
                    lrt.sizeDelta = Vector2.zero;
                    lt.text = BattleState.Roman(r);
                    empty.interactable = false;
                    continue;
                }
                for (int k = 0; k < slot.Count; k++)
                {
                    var u = slot[k];
                    float kh = (y1 - y0) / slot.Count;
                    float ky0 = y0 + k * kh;
                    bool active = b.ActiveUnitId == u.Id;
                    bool targetable = legal != null && legal.Contains(u.Id);
                    bool selected = b.UiTargets.Contains(u.Id);
                    bool marked = targetable && markId == u.Id;        // hovered or keyboard-cycled
                    Color col;
                    if (!u.Alive) col = new Color(0.16f, 0.12f, 0.13f);
                    else if (targetable && selected) col = new Color(0.20f, 0.45f, 0.62f);
                    else if (targetable) col = new Color(0.16f, 0.60f, 0.30f);
                    else if (active) col = new Color(0.42f, 0.33f, 0.14f);
                    else if (u.Side == "party") col = new Color(0.15f, 0.31f, 0.21f);
                    else col = new Color(0.36f, 0.16f, 0.16f);
                    if (marked) col = Color.Lerp(col, new Color(0.95f, 0.78f, 0.25f), 0.42f);
                    var cell = BtnRaw("u_" + u.Id, V(sx0 + 0.002f, ky0 + 0.002f), V(sx0 + cw - 0.002f, ky0 + kh - 0.002f), col);
                    if (marked) cell.GetComponent<Image>().sprite = null;
                    var fxdot = FxColor(u.Id);
                    if (fxdot.HasValue) cell.GetComponent<Image>().color = Color.Lerp(cell.GetComponent<Image>().color, fxdot.Value, 0.45f);

                    // displayed identity — enemies can be shuffled/duplicated while ГГ misreads
                    string dispName = u.Name;
                    if (side == "enemy" && b.DisplayPermutation.Count > 0)
                    {
                        int slotIdx = shownEnemies.IndexOf(u);
                        int realIdx = b.DisplayedEnemyIndex(slotIdx);
                        if (realIdx >= 0 && realIdx < shownEnemies.Count) dispName = shownEnemies[realIdx].Name;
                    }

                    var t = TextIn(null, "g", 12, TextAlignmentOptions.TopLeft, TextColor);
                    t.transform.SetParent(cell.transform, false);
                    var rt2 = t.rectTransform; rt2.anchorMin = Vector2.zero; rt2.anchorMax = Vector2.one;
                    rt2.offsetMin = new Vector2(5, 2); rt2.offsetMax = new Vector2(-3, -2);
                    rt2.sizeDelta = Vector2.zero;
                    t.richText = true;
                    var sb = new StringBuilder();
                    sb.Append(active ? "<b>▶ " : "<b>");
                    sb.Append(EscRich(dispName));
                    sb.Append("</b>  ").Append(BattleState.Roman(u.Rank)).Append('\n');
                    sb.Append("<size>80%\">").Append((int)Math.Round(Math.Max(0, u.Hp))).Append('/').Append((int)Math.Round(u.HpMax));
                    sb.Append(" · ");
                    sb.Append(u.Alive ? StatusTags(u) : Exp.Loc("выбыл", "down"));
                    if (!u.Alive && u.Escaped) sb.Append(Exp.Loc(" ушёл", " gone"));
                    if (u.Broken) sb.Append("  ⚠").Append(BreakTag(u.BreakKind));
                    sb.Append("</size>");
                    t.text = sb.ToString();

                    if (targetable)
                    {
                        string uid = u.Id;
                        cell.onClick.AddListener(() => { if (B != null) ApplyTarget(B, B.ActiveUnit, uid); });
                        var et = cell.gameObject.AddComponent<EventTrigger>();
                        AddTrip(et, EventTriggerType.PointerEnter, () =>
                        {
                            _hover = uid;
                            if (_info != null && B != null) _info.text = InfoText(B, B.ActiveUnit, true, uid);
                        });
                        AddTrip(et, EventTriggerType.PointerExit, () =>
                        {
                            _hover = null;
                            var bb = B;
                            if (_info != null && bb != null) _info.text = InfoText(bb, bb.ActiveUnit, true, MarkId(bb));
                        });
                    }
                    cell.interactable = targetable;
                }
            }
        }

        static void AddTrip(EventTrigger et, EventTriggerType type, Action act)
        {
            var e = new EventTrigger.Entry();
            e.eventID = type;
            e.callback.AddListener(x => act());
            et.triggers.Add(e);
        }

        string StatusTags(BattleUnit u)
        {
            if (u.Statuses.Count == 0) return "—";
            var sb = new StringBuilder();
            foreach (var s in u.Statuses)
            {
                var def = FindStatusDef(u, s);
                if (def != null && def.Kind == "buff" && s.StatusId == "STATUS_GUARD") sb.Append("🛡 ");
                sb.Append(def != null ? InitialOf(def.NameRu) + (s.ActivationsLeft > 1 ? s.ActivationsLeft.ToString() : "") + " " : s.StatusId + " ");
            }
            if (u.MomentAmmo > 0) sb.Append("◎");
            return sb.ToString().Trim();
        }

        static StatusDef FindStatusDef(BattleUnit u, BattleStatusInstance s)
        { return u.State != null ? u.State.Def(s.StatusId) : null; }

        string BreakTag(string kind)
        {
            switch (kind)
            {
                case "stupor": return Exp.Loc("ступор", "stupor");
                case "aggression": return Exp.Loc("агрессия", "aggression");
                case "misperception": return Exp.Loc("спутал", "misread");
                case "flee": return Exp.Loc("паника", "panic");
                default: return "";
            }
        }

        Color? FxColor(string unitId)
        {
            for (int i = _fx.Count - 1; i >= 0; i--)
            {
                var f = _fx[i];
                if (f.UnitId != unitId && f.TargetId != unitId) continue;
                if (string.IsNullOrEmpty(f.Color)) return new Color(0.9f, 0.9f, 0.9f);
                if (ColorUtility.TryParseHtmlString("#" + f.Color, out var c)) return c;
                return null;
            }
            return null;
        }

        static string InitialOf(BattleUnit u)
        { return string.IsNullOrEmpty(u.Name) ? "?" : u.Name.Substring(0, 1).ToUpperInvariant(); }
        static string InitialOf(string name)
        { return string.IsNullOrEmpty(name) ? "?" : name.Substring(0, 1).ToUpperInvariant(); }

        static string EscRich(string s) { return s == null ? "" : s.Replace("<", "").Replace(">", ""); }

        // ---- info line: what the armed skill would do to this exact unit ----
        string InfoText(BattleState b, BattleUnit au, bool mine, string uid)
        {
            if (!mine)
            {
                string last = b.Log.Count > 0 ? b.Log[b.Log.Count - 1] : "";
                return Exp.Loc("Ходит противник…  ", "Enemy acting…  ") + EscRich(last);
            }
            if (_modal != null) return Exp.Loc("Модальное окно — поле заблокировано.", "Modal open — board is blocked.");
            if (b.UiPhase == "idle")
            {
                var pre = new StringBuilder();
                if (au != null && IsMisreading(b, au))
                    pre.Append("<color=#E8B84B>⚠ " + Exp.Loc("распознавание сбито — лица плывут", "recognition is failing — faces swim") + "</color>  ");
                var lastLine = b.Log.Count > 0 ? b.Log[b.Log.Count - 1] : Exp.Loc("ваш ход", "your move");
                pre.Append(EscRich(lastLine));
                return pre.ToString();
            }
            var sk = b.Lib.Skill(b.UiSkillId);
            string nm = sk != null ? Exp.Loc(sk.NameRu, sk.NameEn) : b.UiSkillId;
            if (uid == null || au == null)
                return nm + " — " + Exp.Loc("цель: подсвеченные · клик = применить · ←→/DPAD выбор · Enter/A = применить · Esc = отмена",
                    "target: lit units · click applies · ←→/DPAD to move · Enter/A applies · Esc cancels");
            var one = new List<string> { uid };
            var pv = b.Preview(au.Id, b.UiSkillId, one);
            var tu = b.Find(uid);
            if (!pv.Ok) return nm + " → " + (tu != null ? tu.Name : "?") + " — " + (pv.Reason ?? "—");
            var sb = new StringBuilder();
            sb.Append("<b>").Append(nm).Append("</b> → <b>").Append(EscRich(tu != null ? tu.Name : "?")).Append("</b>  ");
            sb.Append("<color=#7FD1FF>").Append(Exp.Loc("вероятность", "hit")).Append("</color> ").Append((int)Math.Round(pv.HitChance)).Append('%');
            if (pv.CritChance > 0) sb.Append(" · <color=#E8B84B>" + Exp.Loc("крит", "crit") + "</color> ~" + (int)Math.Round(pv.CritChance) + '%');
            if (pv.DmgAvg > 0)
                sb.Append(" · <color=#E0736B>" + Exp.Loc("урон", "dmg") + "</color> ").Append((int)Math.Round(pv.DmgMin))
                  .Append('–').Append((int)Math.Round(pv.DmgMax)).Append(" (~").Append((int)Math.Round(pv.DmgAvg)).Append(')');
            if (sk != null && sk.Effects != null && sk.Effects.Count > 0)
            {
                var eff = new List<string>();
                foreach (var e in sk.Effects)
                    eff.Add(sd0(b, e.Status) + " " + (int)Math.Round(e.Chance * 100) + "%·" + e.Rounds);
                if (eff.Count > 0) sb.Append(" · <color=#8FD694>" + Exp.Loc("эффект", "effect") + "</color> ").Append(string.Join(", ", eff.ToArray()));
            }
            sb.Append(" · <color=#FFD166>").Append(pv.Cost).Append(" ОД</color>");
            if (sk != null && sk.MaxTargets > 1)
                sb.Append("  ·  " + Exp.Loc("выбрано", "picked") + " " + b.UiTargets.Count + "/" + sk.MaxTargets);
            if (pv.Hits.Count > one.Count)
                sb.Append("  ·  " + Exp.Loc("заодно заденет", "also catches") + " " + (pv.Hits.Count - one.Count));
            return sb.ToString();
        }

        string sd0(BattleState b, string statusId)
        {
            var d = b != null ? b.Def(statusId) : null;
            return d != null ? Exp.Loc(d.NameRu, d.NameEn) : statusId;
        }

        // ---- active unit card + temp vfx feed ----
        void BuildCard(BattleState b, BattleUnit au, bool mine)
        {
            var card = Panel("card", V(0.025f, 0.205f), V(0.60f, 0.32f));
            var ct = TextIn(card, "ct", 12, TextAlignmentOptions.TopLeft, TextColor);
            ct.richText = true;
            var sb = new StringBuilder();
            if (au == null) sb.Append(mine ? "" : Exp.Loc("…", "…"));
            else
            {
                sb.Append("<size>115%\"><b>").Append(EscRich(au.Name)).Append("</b></size>  ").Append(BattleState.Roman(au.Rank)).Append('\n');
                if (mine)
                {
                    sb.Append("<color=#FFD166>ОД</color> ");
                    for (int i = 0; i < b.Sc.ApPerActivation; i++) sb.Append(i < au.Ap ? "●" : "○");
                    sb.Append(' ').Append(au.Ap).Append('/').Append(b.Sc.ApPerActivation);
                    sb.Append("   <color=#E8B84B>" + Exp.Loc("напряжение", "tension") + "</color> ").Append((int)Math.Round(au.Stress)).Append('/').Append((int)Math.Round(BreakLine(b, au)));
                    if (au.Broken) sb.Append("  <color=#C05050>⚠ ").Append(BreakTag(au.BreakKind)).Append("</color>");
                    sb.Append('\n');
                    if (au.ImpetusReady) sb.Append("<color=#E0736B>" + Exp.Loc("Напор готов", "Impetus ready") + "</color>  ");
                    if (!string.IsNullOrEmpty(au.Passive))
                    {
                        var ps = b.Lib.Skill(au.Passive);
                        if (ps != null) sb.Append("<color=#7FD1FF>" + Exp.Loc(ps.NameRu, ps.NameEn) + "</color>: ").Append(EscRich(Exp.Loc(ps.DescRu, ps.DescEn ?? "")).Replace("\n", " ")).Append('\n');
                    }
                    var cds = new List<string>();
                    foreach (var kv in au.Cooldowns)
                    {
                        var sk = b.Lib.Skill(kv.Key);
                        cds.Add((sk != null ? InitialOf(sk.NameRu) : kv.Key) + ":" + kv.Value);
                    }
                    if (cds.Count > 0) sb.Append("<color=#B0B4C0>" + Exp.Loc("перезарядки", "cooldowns") + "</color> ").Append(string.Join(" ", cds.ToArray())).Append("  ");
                    if (au.Statuses.Count > 0) sb.Append("<color=#B0B4C0>" + Exp.Loc("состояния", "states") + "</color> ").Append(StatusTags(au)).Append('\n');
                }
            }
            ct.text = sb.ToString();

            // temp vfx feed (extension point: the same list carries sfx/anim ids for real assets)
            var fxp = Panel("fxp", V(0.615f, 0.205f), V(0.975f, 0.32f));
            var ft = TextIn(fxp, "ft", 11, TextAlignmentOptions.TopRight, Muted);
            var fxs = new StringBuilder();
            for (int i = Math.Max(0, _fx.Count - 6); i < _fx.Count; i++)
                fxs.Append(_fx[i].Kind).Append(_fx[i].Sfx != null ? "(" + _fx[i].Sfx + ")" : "").Append('\n');
            ft.text = fxs.ToString();
        }

        // ---- 5-skill bar, DD style: one row, front of the bottom UI ----
        void BuildSkillStrip(BattleState b, BattleUnit au, bool mine)
        {
            if (!mine) return;
            var strip = Panel("skills", V(0.025f, 0.33f), V(0.975f, 0.42f));
            var head = TextIn(strip, "sh", 11, TextAlignmentOptions.TopLeft, Muted);
            head.rectTransform.anchorMin = V(0.005f, 0.80f); head.rectTransform.anchorMax = V(0.4f, 1f);
            head.rectTransform.offsetMin = new Vector2(4, 0); head.rectTransform.offsetMax = new Vector2(-4, -1);
            head.text = Exp.Loc("НАВЫКИ (клик → подсветка целей → клик по цели = применить)", "SKILLS (click → lit targets → click a target = apply)");
            float x = 0.012f;
            var avail = b.AvailableSkills(au.Id);
            foreach (var a in avail)
            {
                var btn = BtnIn(strip, "", V(x, 0.06f), V(x + 0.182f, 0.78f));
                x += 0.197f;
                var lbl = btn.GetComponentInChildren<TextMeshProUGUI>();
                string nm = a.Skill != null ? Exp.Loc(a.Skill.NameRu, a.Skill.NameEn) : a.SkillId;
                bool armed = b.UiSkillId == a.SkillId;
                if (a.Usable)
                {
                    lbl.text = nm + "\n<size>80%\">" + a.Skill.Od + " ОД</size>";
                    lbl.color = armed ? Gold : TextColor;
                    btn.GetComponent<Image>().color = armed ? new Color(0.45f, 0.36f, 0.14f) : new Color32(40, 48, 62, 255);
                    btn.interactable = true;
                }
                else
                {
                    lbl.text = nm + "\n<size>72%\">" + a.Reason + "</size>";
                    lbl.color = Muted;
                    btn.interactable = false;
                }
                string sid = a.SkillId;
                btn.onClick.AddListener(() => { var bb = B; var aa = bb != null ? bb.ActiveUnit : null; if (bb != null && aa != null) OnSkillClick(bb, aa, sid); });
            }
            if (avail.Count == 0)
            {
                var none = TextIn(strip, "none", 13, TextAlignmentOptions.Center, Muted);
                none.rectTransform.anchorMin = V(0.02f, 0.05f); none.rectTransform.anchorMax = V(0.98f, 0.78f);
                none.text = Exp.Loc("нет снаряжённых навыков — откройте ПОДГОТОВКУ", "no equipped skills — open PREP");
            }
        }

        double BreakLine(BattleState b, BattleUnit au) { return b.Sc.Stress.Threshold; }

        // ================= BLOCKING modals (full-screen backdrop swallows every click behind it) =================

        void ModalChrome(string titleRu, string titleEn, Action onClose, out GameObject page)
        {
            var back = BtnRaw("modal_back", V(0, 0), V(1, 1), new Color(0.01f, 0.015f, 0.02f, 225));
            back.onClick.AddListener(() => { });          // eating stray clicks IS the blocking
            var panel = Panel("modal", V(0.24f, 0.12f), V(0.76f, 0.86f));
            panel.AddComponent<Image>().sprite = null;
            var head = TextIn(panel, "mh", 18, TextAlignmentOptions.Left, Accent);
            head.fontStyle = FontStyles.Bold;
            Place(head.rectTransform, V(0.03f, 0.90f), V(0.82f, 0.99f));
            head.text = Exp.Loc(titleRu, titleEn);
            var x = BtnIn(panel, "✕", V(0.88f, 0.90f), V(0.98f, 0.99f));
            x.onClick.AddListener(() => { _modal = null; _pendingItem = null; Rebuild(); });
            page = panel;
            if (onClose != null) { }   // X handled above; Escape handled in OnEscape
        }

        void BuildItemsModal(BattleState b, ExpeditionRuntime rt, BattleUnit au, bool mine)
        {
            GameObject page;
            ModalChrome("Предметы", "Items", null, out page);
            var body = new GameObject("body", typeof(RectTransform));
            body.transform.SetParent(page.transform, false);
            var brt = (RectTransform)body.transform;
            brt.anchorMin = V(0.02f, 0.06f); brt.anchorMax = V(0.98f, 0.885f); brt.offsetMin = Vector2.zero; brt.offsetMax = Vector2.zero;

            if (!mine)
            {
                var wait = TextIn(body, "wait", 15, TextAlignmentOptions.Center, Muted);
                wait.text = Exp.Loc("Сейчас ходит не ваш персонаж — вернитесь к выбору.", "It is not your character's activation — back to the board.");
                return;
            }
            float y = 0.95f;
            if (_pendingItem == null)
            {
                var hint = TextIn(body, "hint", 13, TextAlignmentOptions.TopLeft, Muted);
                hint.text = Exp.Loc("Применение стоит " + b.Sc.ItemOd + " ОД; списание — после выбора цели.",
                                    "Using costs " + b.Sc.ItemOd + " ОД; spent only after the target is picked.");
                hint.rectTransform.anchorMin = V(0.0f, 0.86f); hint.rectTransform.anchorMax = V(1.0f, 1.0f);
                hint.rectTransform.offsetMin = new Vector2(4, 0); hint.rectTransform.offsetMax = new Vector2(-4, -2);
                y = 0.84f;
                foreach (var s in rt.Inventory)
                {
                    if (s.Def == null || !s.Def.UsableInCombat || s.Count <= 0 || y < 0.06f) continue;
                    var btn = BtnIn(body, Exp.Loc(s.Def.NameRu, s.Def.NameEn) + " ×" + s.Count + "  —  " + b.Sc.ItemOd + " ОД", V(0.02f, y - 0.13f), V(0.98f, y));
                    y -= 0.15f;
                    string iid = s.ItemId;
                    btn.onClick.AddListener(() => { _pendingItem = iid; Rebuild(); });
                }
                if (y > 0.75f)
                {
                    var none = TextIn(body, "none", 15, TextAlignmentOptions.Center, Muted);
                    none.text = Exp.Loc("Нет предметов, пригодных в бою.", "Nothing usable in combat.");
                }
            }
            else
            {
                var head = TextIn(body, "ph", 15, TextAlignmentOptions.TopLeft, Accent);
                head.rectTransform.anchorMin = V(0, 0.85f); head.rectTransform.anchorMax = V(1, 1);
                head.rectTransform.offsetMin = new Vector2(4, 0); head.rectTransform.offsetMax = new Vector2(-4, -2);
                head.text = Exp.Loc("Кому применить?", "On whom?");
                y = 0.82f;
                foreach (var u in b.Party)
                {
                    if (!u.Alive || y < 0.1f) continue;
                    var btn = BtnIn(body, u.Name + "  " + (int)Math.Round(u.Hp) + "/" + (int)Math.Round(u.HpMax), V(0.02f, y - 0.14f), V(0.98f, y));
                    y -= 0.16f;
                    string uid = u.Id; string iid = _pendingItem;
                    btn.onClick.AddListener(() => { _modal = null; _pendingItem = null; b.CommitUseItem(au.Id, iid, uid); Rebuild(); });
                }
                var back = BtnIn(body, Exp.Loc("← назад к списку", "← back to list"), V(0.02f, 0.01f), V(0.45f, 0.11f));
                back.onClick.AddListener(() => { _pendingItem = null; Rebuild(); });
            }
        }

        void BuildLoadoutModal(BattleState b, ExpeditionRuntime rt, BattleUnit au)
        {
            GameObject page;
            ModalChrome("Подготовка навыков", "Skill preparation", null, out page);
            var body = new GameObject("body", typeof(RectTransform));
            body.transform.SetParent(page.transform, false);
            var brt = (RectTransform)body.transform;
            brt.anchorMin = V(0.02f, 0.03f); brt.anchorMax = V(0.98f, 0.885f); brt.offsetMin = Vector2.zero; brt.offsetMax = Vector2.zero;

            // character chips
            float cx = 0.0f;
            foreach (var u in b.Party)
            {
                if (u.Ch == null || u.Cd == null) continue;
                bool sel = u.Ch.Id == _loadoutChar;
                var chip = BtnIn(body, u.Name, V(cx, 0.86f), V(cx + 0.24f, 0.99f));
                chip.GetComponent<Image>().color = sel ? new Color(Accent.r, Accent.g, Accent.b, 0.35f) : new Color(0.16f, 0.19f, 0.26f);
                cx += 0.25f;
                string cid = u.Ch.Id;
                chip.onClick.AddListener(() => { _loadoutChar = cid; Rebuild(); });
            }
            if (string.IsNullOrEmpty(_loadoutChar)) { foreach (var u in b.Party) if (u.Ch != null) { _loadoutChar = u.Ch.Id; break; } }
            BattleUnit cur = null;
            foreach (var u in b.Party) if (u.Ch != null && u.Ch.Id == _loadoutChar) { cur = u; break; }
            if (cur == null)
            {
                var none = TextIn(body, "none", 15, TextAlignmentOptions.Center, Muted);
                none.text = Exp.Loc("В этом бою нет ваших персонажей.", "No owned characters in this battle.");
                return;
            }
            var note = TextIn(body, "note", 12, TextAlignmentOptions.TopLeft, Muted);
            note.rectTransform.anchorMin = V(0, 0.80f); note.rectTransform.anchorMax = V(1, 0.86f);
            note.rectTransform.offsetMin = new Vector2(4, 0); note.rectTransform.offsetMax = new Vector2(-4, -2);
            note.text = Exp.Loc("до 5 активных навыков, только изученные, без повторов; пассив — отдельно. Сохраняется между боями.",
                                "up to 5 actives, unlocked only, no duplicates; the passive is separate. Persists between battles.");

            float y = 0.78f;
            var pool = cur.Cd.SkillPool ?? new List<string>();
            foreach (var sid in pool)
            {
                if (y < 0.05f) break;
                var sk = b.Lib.Skill(sid);
                if (sk == null || sk.Passive) continue;
                bool on = cur.Loadout.Contains(sid);
                var btn = BtnIn(body, "", V(0.01f, y - 0.13f), V(0.99f, y));
                y -= 0.15f;
                var lbl = btn.GetComponentInChildren<TextMeshProUGUI>();
                lbl.richText = true;
                lbl.text = (on ? "<color=#8FD694>✓ </color>" : "<color=#5A5F6A>○ </color>")
                         + Exp.Loc(sk.NameRu, sk.NameEn) + "  <size>78%\">" + sk.Od + " ОД · " + EscRich(Exp.Loc(sk.DescRu, sk.DescEn ?? "")) + "</size>";
                btn.GetComponent<Image>().color = on ? new Color(0.14f, 0.30f, 0.20f, 255) : new Color(0.14f, 0.16f, 0.22f, 255);
                btn.onClick.AddListener(() => { ToggleLoadout(b, cur, sid); });
            }
            if (!string.IsNullOrEmpty(cur.Passive))
            {
                var ps = b.Lib.Skill(cur.Passive);
                var pt = TextIn(body, "passive", 12, TextAlignmentOptions.BottomLeft, Accent);
                pt.rectTransform.anchorMin = V(0, 0); pt.rectTransform.anchorMax = V(1, 0.07f);
                pt.rectTransform.offsetMin = new Vector2(6, 2); pt.rectTransform.offsetMax = new Vector2(-4, -2);
                pt.text = "◆ " + Exp.Loc(ps.NameRu, ps.NameEn) + " — " + Exp.Loc(ps.DescRu, ps.DescEn ?? "");
            }
        }

        void ToggleLoadout(BattleState b, BattleUnit u, string sid)
        {
            var list = GameStateMeta.GetLoadout(u.RefId);
            if (list == null) list = new List<string>(u.Loadout);
            if (list.Contains(sid)) list.Remove(sid);
            else
            {
                if (list.Count >= 5) return;                       // 5 slots, no duplicates
                if (u.Cd != null && u.Cd.SkillPool != null && !u.Cd.SkillPool.Contains(sid)) return;  // only unlocked
                list.Add(sid);
            }
            GameStateMeta.SetLoadout(u.RefId, list);
            GameStateMeta.Save();
            u.Loadout = list;
            if (b.ActiveUnitId == u.Id) b.CancelSelection();
            Rebuild();
        }

        void BuildJournalModal(BattleState b, ExpeditionRuntime rt)
        {
            GameObject page;
            ModalChrome("Журнал", "Journal", null, out page);
            var jt = TextIn(page, "jt", 14, TextAlignmentOptions.TopLeft, TextColor);
            jt.richText = true;
            Place(jt.rectTransform, V(0.03f, 0.02f), V(0.97f, 0.89f));
            var sb = new StringBuilder();
            sb.Append("<color=#FFD166>" + Exp.Loc("БОЙ", "COMBAT LOG") + "</color>\n");
            int from = Math.Max(0, b.Log.Count - 26);
            for (int i = from; i < b.Log.Count; i++) sb.Append(b.Log[i]).Append('\n');
            if (rt.Journal != null && rt.Journal.Count > 0)
            {
                sb.Append("\n<color=#7FD1FF>" + Exp.Loc("ГРУППА", "PARTY JOURNAL") + "</color>\n");
                int jf = Math.Max(0, rt.Journal.Count - 14);
                for (int i = jf; i < rt.Journal.Count; i++)
                {
                    var e = rt.Journal[i];
                    sb.Append("<size>88%\">[").Append(e.Turn).Append("] ").Append(EscRich(e.Title)).Append(" — ").Append(EscRich(e.Text ?? "")).Append("</size>\n");
                }
            }
            jt.text = sb.ToString();
        }

        // ================= flow =================

        void Finish()
        {
            if (_rtOverride != null)
            {
                var cb = _onFinished;
                Close();
                cb?.Invoke();
                return;
            }
            CombatSession.FinishAndReturn();
            if (CombatSession.Battle != null) { Rebuild(); return; }   // still active after EnsureFinished
            var cb2 = _onFinished;
            Close();
            cb2?.Invoke();
        }

        // ================= widgets =================

        static Vector2 V(float x, float y) => new Vector2(x, y);

        void Place(RectTransform rt, Vector2 a, Vector2 b)
        { rt.anchorMin = a; rt.anchorMax = b; rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero; }

        TextMeshProUGUI Text(string name, int size, TextAlignmentOptions align, Color col)
        {
            var t = TextIn(null, name, size, align, col);
            t.transform.SetParent(_layer, false);
            return t;
        }

        TextMeshProUGUI TextIn(GameObject panel, string name, int size, TextAlignmentOptions align, Color col)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(panel != null ? panel.transform : _layer, false);
            var t = go.AddComponent<TextMeshProUGUI>();
            if (_font != null) t.font = _font;
            t.fontSize = size; t.alignment = align; t.color = col;
            t.textWrappingMode = TMPro.TextWrappingModes.Normal;
            t.overflowMode = TextOverflowModes.Ellipsis;
            t.raycastTarget = false;
            if (panel != null) { var rt = t.rectTransform; rt.anchorMin = V(0.02f, 0.02f); rt.anchorMax = V(0.98f, 0.98f); rt.offsetMin = new Vector2(8, 4); rt.offsetMax = new Vector2(-8, -4); }
            return t;
        }

        GameObject Panel(string name, Vector2 a, Vector2 b)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(_layer, false);
            Place((RectTransform)go.transform, a, b);
            go.AddComponent<Image>().color = new Color32(16, 20, 27, 240);
            return go;
        }

        Button Btn(string name, string label, Vector2 a, Vector2 b)
        {
            var btn = BtnRaw(name, a, b, new Color32(40, 48, 62, 255));
            var t = TextIn(null, "l", 15, TextAlignmentOptions.Center, TextColor);
            t.transform.SetParent(btn.transform, false);
            var rt = t.rectTransform; rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            rt.sizeDelta = Vector2.zero;
            t.richText = true;
            t.text = label;
            return btn;
        }

        Button BtnIn(GameObject panel, string label, Vector2 a, Vector2 b)
        {
            var go = new GameObject("btn", typeof(RectTransform));
            go.transform.SetParent(panel.transform, false);
            Place((RectTransform)go.transform, a, b);
            var btn = go.AddComponent<Button>();
            go.AddComponent<Image>().color = new Color32(40, 48, 62, 255);
            var t = TextIn(go, "l", 13, TextAlignmentOptions.Center, TextColor);
            t.richText = true;
            t.text = label;
            return btn;
        }

        Button BtnRaw(string name, Vector2 a, Vector2 b, Color col)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(_layer, false);
            Place((RectTransform)go.transform, a, b);
            go.AddComponent<Image>().color = col;
            return go.AddComponent<Button>();
        }

        void ActBtn(ref float x, string label, bool enabled, Action onClick)
        {
            float w = 0.130f;
            var btn = Btn("act", label, V(x, 0.045f), V(x + w, 0.125f));
            btn.interactable = enabled;
            var l = btn.GetComponentInChildren<TextMeshProUGUI>();
            l.fontSize = enabled ? 12 : 10;
            x += w + 0.0064f;
            btn.onClick.AddListener(() => { onClick?.Invoke(); Rebuild(); });
        }

        // Input System ONLY (legacy UnityEngine.Input throws with this Player Settings).
        sealed class KeyWatcher : MonoBehaviour
        {
            public Action OnEscape, OnLeft, OnRight, OnActivate;
            bool _stickLatch;
            void Update()
            {
                var kb = UnityEngine.InputSystem.Keyboard.current;
                if (kb != null)
                {
                    if (OnEscape != null && kb.escapeKey.wasPressedThisFrame) OnEscape();
                    if (OnLeft != null && (kb.aKey.wasPressedThisFrame || kb.leftArrowKey.wasPressedThisFrame)) OnLeft();
                    if (OnRight != null && (kb.dKey.wasPressedThisFrame || kb.rightArrowKey.wasPressedThisFrame)) OnRight();
                    if (OnActivate != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame)) OnActivate();
                }
                var gp = UnityEngine.InputSystem.Gamepad.current;
                if (gp != null)
                {
                    if (OnEscape != null && gp.buttonEast.wasPressedThisFrame) OnEscape();
                    if (OnLeft != null && gp.dpad.left.wasPressedThisFrame) OnLeft();
                    if (OnRight != null && gp.dpad.right.wasPressedThisFrame) OnRight();
                    if (OnActivate != null && gp.buttonSouth.wasPressedThisFrame) OnActivate();
                    var v = gp.leftStick.ReadValue();
                    bool on = v.x < -0.55f || v.x > 0.55f;
                    if (on && !_stickLatch)
                    {
                        if (v.x < 0 && OnLeft != null) OnLeft();
                        else if (v.x > 0 && OnRight != null) OnRight();
                    }
                    _stickLatch = on;
                }
            }
        }
    }
}
