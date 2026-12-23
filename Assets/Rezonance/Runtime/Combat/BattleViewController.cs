using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Resonance.Art;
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
        // spec v2 §4 — every color comes from the single Signalis palette (UiPalette); no neon.
        static readonly Color TextColor = UiPalette.Text;
        static readonly Color Muted = UiPalette.TextDim;
        static readonly Color Danger = UiPalette.Danger;
        static readonly Color Accent = UiPalette.AllyPick;
        static readonly Color Good = UiPalette.Ok;
        static readonly Color Gold = UiPalette.Caution;

        GameObject _dim;
        RectTransform _layer;
        TMPro.TMP_FontAsset _font;
        Action _onFinished;
        ExpeditionRuntime _rtOverride;          // expedition host; null -> novel (CombatSession)
        string _modal;                          // null | items | loadout | journal | defeat  (always blocking)
        // §70 (07.12): death in combat must not silently pour defeat flags into the story —
        // the editor gets a choice: retry from the last autosave, open LOAD, or accept the scripted path.
        public Action OnDefeatRetry;            // set by VnView: rollback to autosave (sidecar keeps the battle replayable)
        public Action OnDefeatLoad;             // set by VnView: open the novel LOAD screen
        bool _defeatAccepted;                   // «по сценарию» pressed — Finish() then runs the normal path
        string _loadoutChar;
        string _pendingItem;                    // items modal: chosen item, awaiting target
        string _moveSel;                        // §1.3 (07.12 UI spec): unit id while the swap picker is open
        List<BattleState.MoveOption> _moveOpts; // candidates of the open picker (adjacent allies)
        string _moveWhyNone;                    // why the picker could not open / nothing is swappable
        readonly List<BattleFx> _fx = new List<BattleFx>();   // temp vfx feed drained from the engine
        KeyWatcher _keys;
        bool _open;
        int _cycle = -1;                        // keyboard/gamepad cursor into the legal-target list
        string _hover;                          // unit under the mouse while a skill is armed
        TMPro.TMP_Text _info;                   // live info line (hover updates it without rebuild)
        GameObject _tip;                        // cursor-following skill tooltip (§5.2)
        TMPro.TMP_Text _tipText;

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
            // §6: the battle must sit ABOVE every novel UI layer. Some novel elements
            // (placeholder background, MainMenu canvas) are nested canvases that can paint
            // over a plain sibling Image, so the battle root gets its own sorting order.
            var bcv = _dim.AddComponent<Canvas>();
            bcv.overrideSorting = true; bcv.sortingOrder = 100;
            // a nested overrideSorting canvas is NOT raycast by the parent GraphicRaycaster —
            // without its own raycaster the whole battle screen was visible but unclickable
            _dim.AddComponent<UnityEngine.UI.GraphicRaycaster>();
            // alpha=1: the battle is a full-screen mode; any novel UI behind must not bleed through
            _dim.AddComponent<Image>().color = new Color(UiPalette.BgDeep.r, UiPalette.BgDeep.g, UiPalette.BgDeep.b, 1f);
            _keys = _dim.AddComponent<KeyWatcher>();
            _keys.OnEscape = OnEscape;
            _keys.OnLeft = () => Nav(-1);
            _keys.OnRight = () => Nav(+1);
            _keys.OnActivate = Activate;
            _keys.OnPointerMove = pos => MoveTip(pos, PointerCam());
            _modal = null; _pendingItem = null; _fx.Clear();
            _defeatAccepted = false;
            _moveSel = null; _moveOpts = null; _moveWhyNone = null;
            _cycle = -1; _hover = null; _info = null;
            _open = true;
            Rebuild();
            Resonance.Scenario.VnPerf.MarkOnce("battle_view_open");
        }

        public void Close()
        {
            if (_dim != null) UnityEngine.Object.Destroy(_dim);
            _dim = null; _layer = null; _open = false; _modal = null; _pendingItem = null; _keys = null;
            _info = null; _hover = null; _cycle = -1;
            _rtOverride = null;
            _onFinished = null;
            _moveSel = null; _moveOpts = null; _moveWhyNone = null;
        }

        BattleState B => _rtOverride != null ? _rtOverride.FullBattle : CombatSession.Battle;
        ExpeditionRuntime Rt => _rtOverride ?? CombatSession.Host;

        void OnEscape()
        {
            if (!_open) return;
            var b = B;
            if (_modal != null) { _modal = null; _pendingItem = null; Rebuild(); return; }
            if (_moveSel != null) { _moveSel = null; _moveOpts = null; _moveWhyNone = null; Rebuild(); return; }   // §1.3.8: cancel costs nothing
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
            if (b == null || b.UiPhase == "idle") return null;
            var ord = OrderedLegal(b);
            if (ord.Count == 0) return null;
            int i = _cycle < 0 ? 0 : ((_cycle % ord.Count) + ord.Count) % ord.Count;
            return ord[i];
        }

        void Nav(int dir)
        {
            var b = B;
            if (!_open || _modal != null || b == null) return;
            if (b.UiPhase == "idle") return;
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
            if (_moveSel != null)
            {
                // Enter/A on the picker: swap with the first legal ally, otherwise explain
                if (_moveOpts != null) foreach (var o in _moveOpts) if (o.Ok) { b.CommitMoveWith(_moveSel, o.Ally.Id); break; }
                _moveSel = null; _moveOpts = null; _cycle = -1; _hover = null; Rebuild(); return;
            }
            if (b.UiPhase == "confirm")
            {
                if (b.UiSkillId != null && b.Preview(au.Id, b.UiSkillId, b.UiTargets).Ok && b.ConfirmSelection(au.Id)) _cycle = -1;
                Rebuild();
                return;
            }
            if (b.UiPhase == "target")
            {
                var ord = OrderedLegal(b);
                if (ord.Count == 0) return;
                int i = _cycle < 0 ? 0 : ((_cycle % ord.Count) + ord.Count) % ord.Count;
                ApplyTarget(b, au, ord[i]);
            }
        }

        // click on a lit unit: select (multi-target skills accumulate) and, once the
        // selection is usable, commit straight away — this click IS the confirmation.
        // §3.6/§10.2: the maximum is never demanded — re-clicking an already picked target
        // means "apply with these now", and a skill is auto-committed when no other
        // legal target remains to add.
        void ApplyTarget(BattleState b, BattleUnit au, string targetId)
        {
            if (b == null || au == null || b.Status != "active" || b.UiPhase == "idle") return;
            var sk = b.Lib.Skill(b.UiSkillId);
            if (sk == null) return;
            if (sk.MaxTargets > 1 && b.UiPhase == "confirm" && b.UiTargets.Contains(targetId))
            {
                if (b.Preview(au.Id, b.UiSkillId, b.UiTargets).Ok && b.ConfirmSelection(au.Id)) _cycle = -1;
                Rebuild();
                return;
            }
            if (sk.MaxTargets <= 1 && b.UiPhase != "target") return;   // single picks always closed the step
            b.ToggleTarget(au.Id, targetId);
            if (b.UiPhase == "confirm" && TryAutoCommit(b, au)) _cycle = -1;
            Rebuild();
        }

        // commit as soon as the engine has a complete, legal selection; ОД spends here, never before
        bool TryAutoCommit(BattleState b, BattleUnit au)
        {
            if (b == null || au == null || b.UiSkillId == null) return false;
            var sk = b.Lib.Skill(b.UiSkillId);
            if (sk == null) return false;
            bool autoSide = sk.TargetSide == "self" || sk.TargetSide == "ally_all" || sk.TargetSide == "enemy_all";
            bool full = b.UiTargets.Count >= Math.Max(1, sk.MaxTargets);
            bool noMore = true;
            foreach (var tid in b.CurrentLegalTargets()) if (!b.UiTargets.Contains(tid)) { noMore = false; break; }
            if (!autoSide && !full && !noMore) return false;
            var pv = b.Preview(au.Id, b.UiSkillId, b.UiTargets);
            if (!pv.Ok) return false;
            return b.ConfirmSelection(au.Id);
        }

        void OnSkillClick(BattleState b, BattleUnit au, string sid)
        {
            _moveSel = null; _moveOpts = null; _moveWhyNone = null;   // arming a skill closes the swap picker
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
            _tip = null; _tipText = null;   // children die with the rebuild; tooltips recreate on demand
            var b = B; var rt = Rt;
            if (b == null || rt == null) { Finish(); return; }
            if (_rtOverride == null) CombatSession.SaveBattleSidecar();   // every visible action is durable
            else if (OnAction != null) OnAction();
            foreach (var f in b.DrainFx()) { _fx.Add(f); if (_fx.Count > 7) _fx.RemoveAt(0); }
            // Full-width industrial battlefield artwork sits behind the unit rows.
            // It is decorative only: raycasts pass through to the existing tactical controls.
            var battlefield = new GameObject("BattlefieldArt", typeof(RectTransform));
            battlefield.transform.SetParent(_layer, false);
            battlefield.transform.SetAsFirstSibling();
            Place((RectTransform)battlefield.transform, V(0.015f, 0.485f), V(0.985f, 0.94f));
            var battlefieldImage = battlefield.AddComponent<Image>();
            battlefieldImage.sprite = UiArt.Get("COMBAT_BG_INDUSTRIAL");
            battlefieldImage.type = Image.Type.Simple;
            battlefieldImage.preserveAspect = false;
            battlefieldImage.color = Color.white;
            battlefieldImage.raycastTarget = false;

            var sc = b.Sc;
            var au = b.ActiveUnit;
            bool mine = au != null && au.Side == "party" && b.Status == "active";
            // the swap picker belongs to one activation only — a new actor disarms it (ОД untouched on refusal)
            if (_moveSel != null && (!mine || au == null || au.Id != _moveSel)) { _moveSel = null; _moveOpts = null; _moveWhyNone = null; }

            // ---- §6 (v2): top bar — name, round, objective, initiative queue on UI_TOP_BAR ----
            var topbar = Panel("topbar", V(0.02f, 0.94f), V(0.98f, 0.993f));
            var tbimg = topbar.GetComponent<Image>();
            tbimg.sprite = UiArt.Get("PANEL_CONTENT_HORIZONTAL_SPLIT_FRAME"); tbimg.type = Image.Type.Sliced; tbimg.color = Color.white;
            var title = Text("title", 20, TextAlignmentOptions.TopLeft, Danger);
            title.fontStyle = FontStyles.Bold;
            Place(title.rectTransform, V(0.03f, 0.943f), V(0.40f, 0.99f));
            string objective = sc.WinCondition == "survive"
                ? Exp.Loc(b.ObjectiveMet ? "цель удержана" : "удержать до раунда " + (sc.WinRounds + 1),
                          b.ObjectiveMet ? "objective held" : "hold until round " + (sc.WinRounds + 1))
                : Exp.Loc("выбить противника", "rout the enemy");
            title.text = Exp.Loc(sc.NameRu, sc.NameEn) + "  ·  " + Exp.Loc("раунд", "round") + " " + b.Round
                       + "/" + sc.RoundLimit + "  ·  " + objective;

            var queue = Text("queue", 15, TextAlignmentOptions.TopRight, Muted);
            queue.richText = true;
            Place(queue.rectTransform, V(0.42f, 0.943f), V(0.82f, 0.99f));
            var qs = new StringBuilder("<color=#5C7A9E>" + Exp.Loc("ПОРЯДОК", "ORDER") + "</color>  ");
            for (int q = b.QueuePos; q < b.Queue.Count && q < b.QueuePos + 9; q++)
            {
                var qu = b.Find(b.Queue[q]);
                if (qu == null) continue;
                string col = qu.Side == "party" ? "487A56" : "A62C30";
                qs.Append("<color=#").Append(col).Append('>')
                  .Append(qu.Alive ? (string.IsNullOrEmpty(qu.RefId) ? "?" : InitialOf(qu)) : "✕").Append("</color>");
                if (q == b.QueuePos) qs.Append("<color=#B08C4A>◀</color>");
                else qs.Append(' ');
            }
            if (au != null) qs.Append("   ·  " + Exp.Loc("сейчас", "now") + ": <b>" + au.Name + "</b>");
            queue.text = qs.ToString();

            // ---- DD boards: ONE horizontal line (§1.4 07.12 spec) — both sides share the same
            // vertical band; party ranks IV..I walk into the centre, enemy ranks I..IV mirror it.
            var divider = Panel("divider", V(0.4975f, 0.492f), V(0.5025f, 0.856f));
            divider.GetComponent<Image>().color = new Color(UiPalette.SteelHi.r, UiPalette.SteelHi.g, UiPalette.SteelHi.b, 120);
            const float rowY0 = 0.492f, rowY1 = 0.83f;      // one system of positioning, not per-avatar nudges
            DrawRow(b, "party", 0.03f, 0.49f, rowY0, rowY1, Good, au, mine);
            DrawRow(b, "enemy", 0.51f, 0.97f, rowY0, rowY1, Danger, au, mine);

            // ---- §6 (v2): party portraits along the top, nothing else lives there ----
            BuildPartyStrip(b, au);

            // ---- live info line + cancel + temp vfx feed (hover/cycle updates the text in place) ----
            var infoP = Panel("info", V(0.025f, 0.447f), V(0.70f, 0.489f));
            _info = TextIn(infoP, "it", 12, TextAlignmentOptions.Left, Accent);
            _info.richText = true;
            _info.text = InfoText(b, au, mine, MarkId(b));
            var fxp = Panel("fxp", V(0.705f, 0.447f), V(0.855f, 0.489f));
            var ft = TextIn(fxp, "ft", 9, TextAlignmentOptions.TopRight, Muted);
            var fxs = new StringBuilder();
            for (int i = Math.Max(0, _fx.Count - 3); i < _fx.Count; i++)
                fxs.Append(_fx[i].Kind).Append(_fx[i].Sfx != null ? "(" + _fx[i].Sfx + ")" : "").Append(' ');
            ft.text = fxs.ToString();
            if (mine && b.UiPhase != "idle")
            {
                var cancel = Btn("cancel", Exp.Loc("ОТМЕНА", "CANCEL"), V(0.865f, 0.447f), V(0.975f, 0.489f));
                cancel.GetComponent<Image>().color = new Color(Danger.r, Danger.g, Danger.b, 0.20f);
                cancel.onClick.AddListener(() => { b.CancelSelection(); _cycle = -1; _hover = null; Rebuild(); });
            }

            // ---- §6 (v2): the bottom deck = active character's command panel ----
            BuildBottomPanel(b, rt, au, mine);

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
            // §1.1.8: chrome (backdrop + ✕) is created BEFORE the body and the body runs in
            // try/catch — a broken builder must never leave an uncloseable grey screen.
            if (_modal == "items") OpenModal("Предметы", "Items", p => BuildItemsBody(b, rt, au, mine, p));
            else if (_modal == "loadout") OpenModal("Подготовка навыков", "Skill preparation", p => BuildLoadoutBody(b, rt, au, p));
            else if (_modal == "journal") OpenModal("Журнал", "Journal", p => BuildJournalBody(b, rt, p));
            else if (_modal == "defeat") OpenModal("Поражение", "Defeat", p => BuildDefeatBody(p));

            // Keep the exit above blocking modals so a player can always leave the mode.
            var menu = Btn("main_menu", Exp.Loc("ГЛАВНОЕ МЕНЮ", "MAIN MENU"), V(0.84f, 0.944f), V(0.975f, 0.988f));
            menu.GetComponent<Image>().color = new Color(Danger.r, Danger.g, Danger.b, 0.24f);
            menu.onClick.AddListener(ReturnToMainMenu);
        }

        // §70: the defeat choice screen. Retry/load never run FinishAndReturn, so the defeat
        // flags stay out of the novel and the battle sidecar stays replayable.
        void BuildDefeatBody(GameObject page)
        {
            var body = new GameObject("body", typeof(RectTransform));
            body.transform.SetParent(page.transform, false);
            var brt = (RectTransform)body.transform;
            brt.anchorMin = V(0.03f, 0.05f); brt.anchorMax = V(0.97f, 0.90f);
            brt.offsetMin = Vector2.zero; brt.offsetMax = Vector2.zero;

            var head = TextIn(body, "dh", 15, TextAlignmentOptions.TopLeft, Muted);
            head.rectTransform.anchorMin = V(0, 0.74f); head.rectTransform.anchorMax = V(1, 1);
            head.rectTransform.offsetMin = new Vector2(4, 0); head.rectTransform.offsetMax = new Vector2(-4, -2);
            head.richText = true;
            head.text = Exp.Loc("Отряд выбит. Сценарные последствия поражения ещё не применены — выберите, что делать.",
                                "The party is down. The scripted consequences of defeat are NOT applied yet — choose.");

            if (OnDefeatRetry != null)
            {
                var retry = BtnIn(body, Exp.Loc("↺ ПОВТОРИТЬ С ПОСЛЕДНЕЙ ТОЧКИ (автосейв)", "↺ RETRY FROM LAST AUTOSAVE"), V(0.02f, 0.50f), V(0.98f, 0.70f));
                retry.GetComponent<Image>().color = new Color(Good.r, Good.g, Good.b, 0.18f);
                retry.onClick.AddListener(() => { var h = OnDefeatRetry; Close(); h?.Invoke(); });
            }
            if (OnDefeatLoad != null)
            {
                var load = BtnIn(body, Exp.Loc("ЗАГРУЗИТЬ СОХРАНЕНИЕ", "LOAD A SAVE"), V(0.02f, 0.28f), V(0.98f, 0.46f));
                load.onClick.AddListener(() => { var h = OnDefeatLoad; Close(); h?.Invoke(); });
            }
            var scripted = BtnIn(body, Exp.Loc("ПРОДОЛЖИТЬ ПО СЦЕНАРИЮ", "CONTINUE AS WRITTEN"), V(0.02f, 0.02f), V(0.98f, 0.20f));
            scripted.onClick.AddListener(() => { _defeatAccepted = true; _modal = null; Finish(); });
        }

        bool IsMisreading(BattleState b, BattleUnit u)
            => u != null && u.Broken && string.Equals(u.BreakKind ?? "", "misperception", StringComparison.OrdinalIgnoreCase);

        // ---- one side as a horizontal band: rank slots along X, front rank nearest the centre ----
        void DrawRow(BattleState b, string side, float x0, float x1, float y0, float y1, Color sideColor, BattleUnit au, bool mine)
        {
            var head = Text(side + "_h", 15, TextAlignmentOptions.Center, sideColor);
            head.fontStyle = FontStyles.Bold;
            Place(head.rectTransform, V(x0, y1 + 0.005f), V(x1, y1 + 0.030f));
            head.text = side == "party"
                ? Exp.Loc("ГРУППА · I у центра ▸", "PARTY · I to the centre ▸")
                : Exp.Loc("◂ ПРОТИВНИК · I у центра", "◂ ENEMY · I to the centre");

            var legal = mine && b.UiPhase != "idle" ? new HashSet<string>(b.CurrentLegalTargets()) : null;
            // already-picked units stay clickable: for multi-target skills a second click on
            // a picked unit means "apply with these now" (§3.6 — the maximum is never forced)
            if (legal != null) foreach (var sid in b.UiTargets) legal.Add(sid);
            // §1.3: while the swap picker is open, adjacent allies of the active unit are the picks
            List<BattleState.MoveOption> mopts = _moveSel != null && side == "party" && b.ActiveUnitId == _moveSel ? _moveOpts : null;
            string markId = MarkId(b);
            // real units per rank (over-capped edge cases stack inside one slot)
            var byRank = new Dictionary<int, List<BattleUnit>>();
            foreach (var u in b.Units) if (u.Side == side && u.Alive)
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
                    const float cardGap = 0.008f;
                    float bandHeight = y1 - y0;
                    float kh = Mathf.Min(0.31f, (bandHeight - cardGap * (slot.Count - 1)) / slot.Count);
                    float blockHeight = kh * slot.Count + cardGap * (slot.Count - 1);
                    float ky0 = y0 + (bandHeight - blockHeight) * 0.5f + k * (kh + cardGap);
                    bool active = b.ActiveUnitId == u.Id;
                    bool targetable = legal != null && legal.Contains(u.Id);
                    BattleState.MoveOption mov = null;
                    if (mopts != null) foreach (var o in mopts) if (o.Ally.Id == u.Id) { mov = o; break; }
                    if (mov != null) targetable = true;      // swap candidates are clickable
                    bool selected = b.UiTargets.Contains(u.Id);
                    bool marked = targetable && markId == u.Id;        // hovered or keyboard-cycled
                    Color col;
                    // §4/§8 (v2): Signalis palette — yellow marks the initiator, blue marks legal picks
                    if (!u.Alive) col = new Color(0.16f, 0.12f, 0.13f);
                    else if (mov != null && mov.Ok) col = UiPalette.AllyPick;                        // swappable ally — blue, not a target
                    else if (mov != null) col = Color.Lerp(UiPalette.Caution, UiPalette.Bg, 0.55f);  // blocked ally — dim amber, explained on the card
                    else if (targetable && selected) col = Color.Lerp(UiPalette.AllyPick, Color.white, 0.18f);
                    else if (targetable) col = UiPalette.Ok;
                    else if (active) col = UiPalette.Caution;
                    else if (u.Side == "party") col = UiPalette.Ok * 0.62f;
                    else col = UiPalette.Danger * 0.72f;
                    if (marked) col = Color.Lerp(col, new Color(0.85f, 0.72f, 0.34f), 0.45f);
                    var cell = BtnRaw("u_" + u.Id, V(sx0 + 0.002f, ky0 + 0.002f), V(sx0 + cw - 0.002f, ky0 + kh - 0.002f), col);
                    // Keep rank cards translucent so the battlefield remains visible between actors.
                    float cardAlpha = marked ? 0.62f : targetable ? 0.48f : (side == "party" ? 0.22f : 0.30f);
                    var cellImage = cell.GetComponent<Image>();
                    cellImage.color = new Color(col.r, col.g, col.b, cardAlpha);
                    // Party units use their existing character art in the tactical rank cards.
                    // Enemy art is intentionally not guessed: without a verified enemy portrait
                    // the original threat-color card remains in place.
                    if (side == "party" && u.Ch != null)
                    {
                        var portrait = new GameObject("unit_portrait", typeof(RectTransform));
                        portrait.transform.SetParent(cell.transform, false);
                        Place((RectTransform)portrait.transform, V(0.06f, 0.22f), V(0.94f, 0.97f));
                        var portraitImage = portrait.AddComponent<Image>();
                        portraitImage.sprite = UiArt.PortraitFor(u.Ch.Id);
                        portraitImage.preserveAspect = true;
                        portraitImage.raycastTarget = false;
                        portraitImage.color = u.Alive ? new Color(1f, 1f, 1f, 0.88f) : new Color(0.42f, 0.40f, 0.43f, 0.72f);
                    }
                    if (marked) cell.GetComponent<Image>().sprite = null;
                    var fxdot = FxColor(u.Id);
                    if (fxdot.HasValue) cell.GetComponent<Image>().color = Color.Lerp(cell.GetComponent<Image>().color, fxdot.Value, 0.45f);
                    if (targetable)
                    {
                        var marker = new GameObject(marked ? "selected_target_marker" : "target_marker", typeof(RectTransform));
                        marker.transform.SetParent(cell.transform, false);
                        Place((RectTransform)marker.transform, V(0.82f, 0.72f), V(0.98f, 0.98f));
                        var markerImage = marker.AddComponent<Image>();
                        markerImage.sprite = marked ? UiArt.Get("MARKER_RADAR_RED") : UiArt.Get("ICON_TILE_CROSSHAIR");
                        markerImage.preserveAspect = true;
                        markerImage.raycastTarget = false;
                        markerImage.color = marked ? Color.white : new Color(0.72f, 0.82f, 0.90f, 0.82f);
                    }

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
                    var rt2 = t.rectTransform; rt2.anchorMin = V(0.02f, 0.015f); rt2.anchorMax = V(0.98f, side == "party" ? 0.25f : 0.98f);
                    rt2.offsetMin = new Vector2(5, 2); rt2.offsetMax = new Vector2(-3, -2);
                    rt2.sizeDelta = Vector2.zero;
                    t.richText = true;
                    var sb = new StringBuilder();
                    sb.Append(active ? "<b>▶ " : "<b>");
                    sb.Append(EscRich(dispName));
                    sb.Append("</b>  ").Append(BattleState.Roman(u.Rank)).Append('\n');
                    sb.Append("<size=80%>").Append((int)Math.Round(Math.Max(0, u.Hp))).Append('/').Append((int)Math.Round(u.HpMax));
                    sb.Append(" · ");
                    sb.Append(u.Alive ? StatusTags(u) : Exp.Loc("выбыл", "down"));
                    if (!u.Alive && u.Escaped) sb.Append(Exp.Loc(" ушёл", " gone"));
                    if (u.Broken) sb.Append("  ⚠").Append(BreakTag(u.BreakKind));
                    sb.Append("</size>");
                    t.text = sb.ToString();

                    if (mov != null)
                    {
                        // §1.3: this click IS the ally choice — swap on the legal one,
                        // an impossible one answers with a reason and spends nothing.
                        string aid = u.Id;
                        cell.onClick.AddListener(() =>
                        {
                            var bb = B; var sel = _moveSel;
                            if (bb == null || sel == null) return;
                            if (!bb.CommitMoveWith(sel, aid)) _moveWhyNone = mov.Reason ?? _moveWhyNone;
                            _moveSel = null; _moveOpts = null; _cycle = -1; _hover = null;
                            Rebuild();
                        });
                        if (!mov.Ok)
                        {
                            var lockT = TextIn(null, "why", 10, TextAlignmentOptions.Bottom, new Color(1f, 0.78f, 0.42f));
                            lockT.transform.SetParent(cell.transform, false);
                            var lrt = lockT.rectTransform; lrt.anchorMin = V(0.02f, 0f); lrt.anchorMax = V(0.98f, 0.30f);
                            lrt.offsetMin = Vector2.zero; lrt.offsetMax = Vector2.zero;
                            lockT.text = Exp.Loc("прижат", "pinned");
                        }
                    }
                    else if (targetable)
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

        static void AddTripData(EventTrigger et, EventTriggerType type, Action<BaseEventData> act)
        {
            var e = new EventTrigger.Entry();
            e.eventID = type;
            e.callback.AddListener(x => act(x));
            et.triggers.Add(e);
        }

        // ---- cursor-following skill tooltip (§5.2/§10.8) ----

        Vector2 PointerPos(BaseEventData ev)
        {
            var ped = ev as PointerEventData;
            if (ped != null) return ped.position;
            var m = UnityEngine.InputSystem.Mouse.current;
            return m != null ? m.position.ReadValue() : Vector2.zero;
        }

        Camera PointerCam()
        {
            var canvas = _layer != null ? _layer.GetComponentInParent<Canvas>() : null;
            return canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
        }

        void ShowTip(BattleState b, BattleUnit au, SkillAvailability a, BaseEventData ev)
        {
            if (_tip == null)
            {
                _tip = new GameObject("skill_tip", typeof(RectTransform));
                _tip.transform.SetParent(_layer, false);
                _tip.AddComponent<Image>().color = new Color(0.055f, 0.07f, 0.095f, 0.97f);
                _tipText = TextIn(_tip, "tt", 12, TextAlignmentOptions.TopLeft, TextColor);
                _tipText.richText = true;
            }
            _tipText.text = SkillTipHtml(b, au, a);
            _tip.transform.SetAsLastSibling();
            MoveTip(PointerPos(ev), PointerCam());
            _tip.SetActive(true);
        }

        void MoveTip(Vector2 screenPos, Camera cam)
        {
            if (_tip == null) return;
            Vector2 lp;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_layer, screenPos, cam, out lp)) return;
            Rect r = _layer.rect;
            if (r.width < 1f || r.height < 1f) return;
            const float w = 0.30f, h = 0.30f;
            float px = (lp.x - r.x) / r.width, py = (lp.y - r.y) / r.height;
            float fx = px + 0.016f, fy = py + 0.012f;
            if (fx + w > 0.99f) fx = px - w - 0.016f;
            if (fy + h > 0.99f) fy = py - h - 0.012f;
            fx = Mathf.Clamp(fx, 0.005f, 0.995f - w);
            fy = Mathf.Clamp(fy, 0.005f, 0.995f - h);
            var tr = _tip.GetComponent<RectTransform>();
            if (tr == null) return;
            Place(tr, V(fx, fy), V(fx + w, fy + h));
        }

        void HideTip() { if (_tip != null) _tip.SetActive(false); }

        string SkillTipHtml(BattleState b, BattleUnit au, SkillAvailability a)
        {
            var sk = a.Skill;
            if (sk == null) return EscRich(a.SkillId);
            var sb = new StringBuilder();
            sb.Append("<b>").Append(EscRich(Exp.Loc(sk.NameRu, sk.NameEn))).Append("</b>  <color=#B08C4A>").Append(sk.Od).Append(" ОД</color>\n");
            sb.Append("<size=86%>").Append(EscRich(Exp.Loc(sk.DescRu, sk.DescEn ?? "")).Replace("\n", " ")).Append("</size>\n");
            sb.Append("<color=#5C7A9E>").Append(Exp.Loc("исполнитель", "caster")).Append("</color> ");
            sb.Append(sk.CasterRanks.Count == 0 ? "I–IV" : RanksCsv(sk.CasterRanks));
            if (sk.Cooldown > 0)
            {
                int left = 0;
                if (au != null) au.Cooldowns.TryGetValue(sk.Id, out left);
                sb.Append(" · <color=#80858D>").Append(Exp.Loc("перезарядка", "cooldown")).Append("</color> ").Append(sk.Cooldown);
                if (left > 0) sb.Append(" (<color=#A62C30>+" + left + "</color>)");
            }
            sb.Append('\n');
            sb.Append("<color=#5C7A9E>").Append(Exp.Loc("цели", "targets")).Append("</color> ").Append(TargetSideWord(sk.TargetSide));
            if (sk.TargetRanks.Count > 0) sb.Append(" · ").Append(Exp.Loc("ранги", "ranks")).Append(' ').Append(RanksCsv(sk.TargetRanks));
            sb.Append(" · ×").Append(sk.MaxTargets);
            if (sk.RadiusRanks > 0) sb.Append(" (+").Append(sk.RadiusRanks).Append(")");
            if (sk.MaxTargets > 1)
                sb.Append("  <size=80%>" + Exp.Loc("достаточно одной цели; повторный клик по выбранному = применить", "one target suffices; re-click a pick to apply") + "</size>");
            sb.Append('\n');
            if (sk.Effects.Count > 0)
            {
                var eff = new List<string>();
                foreach (var e in sk.Effects)
                {
                    var d = b.Def(e.Status);
                    eff.Add((d != null ? Exp.Loc(d.NameRu, d.NameEn) : e.Status) + " " + (int)Math.Round(e.Chance * 100) + "%·" + e.Rounds + (e.On == "crit" ? "!" : ""));
                }
                sb.Append("<color=#487A56>").Append(Exp.Loc("эффекты", "effects")).Append("</color> ").Append(string.Join(", ", eff.ToArray())).Append('\n');
            }
            if (!string.IsNullOrEmpty(sk.RequiresItem))
            {
                ItemDef idef = null;
                if (Rt != null && Rt.Lib != null) Rt.Lib.Items.TryGetValue(sk.RequiresItem, out idef);
                int have = 0;
                if (sk.FromStock && au != null) au.Stocks.TryGetValue(sk.RequiresItem, out have);
                else if (Rt != null && Rt.Inventory != null)
                    foreach (var s in Rt.Inventory) if (s.ItemId == sk.RequiresItem) { have = s.Count; break; }
                sb.Append("<color=#B08C4A>").Append(sk.FromStock ? Exp.Loc("личный запас", "personal stock") : Exp.Loc("предмет", "item")).Append("</color> ")
                  .Append(idef != null ? Exp.Loc(idef.NameRu, idef.NameEn) : sk.RequiresItem)
                  .Append(sk.Consumes ? " ×" + sk.ConsumeCount : " · " + Exp.Loc("не расходуется", "not consumed"))
                  .Append(" · ").Append(Exp.Loc("есть", "have")).Append(' ').Append(have).Append('\n');
            }
            if (!a.Usable)
                sb.Append("<color=#A62C30>⛔ ").Append(EscRich(a.Reason ?? "")).Append("</color>");
            return sb.ToString();
        }

        static string RanksCsv(List<int> ranks)
        {
            var p = new List<string>();
            foreach (var r in ranks) p.Add(BattleState.Roman(r));
            return string.Join(",", p.ToArray());
        }

        static string TargetSideWord(string side)
        {
            switch (side)
            {
                case "self": return Exp.Loc("сам", "self");
                case "ally": return Exp.Loc("союзник", "ally");
                case "ally_all": return Exp.Loc("все союзники", "all allies");
                case "enemy": return Exp.Loc("противник", "enemy");
                case "enemy_all": return Exp.Loc("все противники", "all enemies");
                default: return Exp.Loc("любой", "any");
            }
        }

        string StatusTags(BattleUnit u)
        {
            if (u.Statuses.Count == 0) return "—";
            var sb = new StringBuilder();
            foreach (var s in u.Statuses)
            {
                var def = FindStatusDef(u, s);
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
            if (_moveSel != null)
            {
                var ms = new StringBuilder();
                ms.Append(Exp.Loc("Перестроение: клик по подсвеченному союзнику — обмен позициями (",
                                  "Reposition: click a lit ally to trade places ("))
                  .Append(b.Sc.MoveOd).Append(" ")
                  .Append(Exp.Loc("ОД)", " ОД)"))
                  .Append(" · ").Append(Exp.Loc("Esc — отмена без потерь", "Esc cancels, no ОД spent"));
                if (_moveOpts != null) foreach (var o in _moveOpts)
                    if (!o.Ok) ms.Append("\n· ").Append(EscRich(o.Ally.Name)).Append(": ").Append(EscRich(o.Reason ?? ""));
                if (!string.IsNullOrEmpty(_moveWhyNone)) ms.Append("\n· ").Append(EscRich(_moveWhyNone));
                return ms.ToString();
            }
            if (b.UiPhase == "idle")
            {
                var pre = new StringBuilder();
                if (au != null && IsMisreading(b, au))
                    pre.Append("<color=#B08C4A>⚠ " + Exp.Loc("распознавание сбито — лица плывут", "recognition is failing — faces swim") + "</color>  ");
                var lastLine = b.Log.Count > 0 ? b.Log[b.Log.Count - 1] : Exp.Loc("ваш ход", "your move");
                pre.Append(EscRich(lastLine));
                return pre.ToString();
            }
            var sk = b.Lib.Skill(b.UiSkillId);
            string nm = sk != null ? Exp.Loc(sk.NameRu, sk.NameEn) : b.UiSkillId;
            if (uid == null || au == null)
                return nm + " — " + Exp.Loc("цель: подсвеченные · клик = применить · повторный клик по выбранному = применить с выбранными · ←→/DPAD выбор · Enter/A = применить · Esc = отмена",
                    "target: lit units · click applies · re-click a picked one = apply with current picks · ←→/DPAD move · Enter/A applies · Esc cancels");
            var one = new List<string> { uid };
            var pv = b.Preview(au.Id, b.UiSkillId, one);
            var tu = b.Find(uid);
            if (!pv.Ok) return nm + " → " + (tu != null ? tu.Name : "?") + " — " + (pv.Reason ?? "—");
            var sb = new StringBuilder();
            sb.Append("<b>").Append(nm).Append("</b> → <b>").Append(EscRich(tu != null ? tu.Name : "?")).Append("</b>  ");
            sb.Append("<color=#5C7A9E>").Append(Exp.Loc("вероятность", "hit")).Append("</color> ").Append((int)Math.Round(pv.HitChance)).Append('%');
            if (pv.CritChance > 0) sb.Append(" · <color=#B08C4A>" + Exp.Loc("крит", "crit") + "</color> ~" + (int)Math.Round(pv.CritChance) + '%');
            if (pv.DmgAvg > 0)
                sb.Append(" · <color=#A62C30>" + Exp.Loc("урон", "dmg") + "</color> ").Append((int)Math.Round(pv.DmgMin))
                  .Append('–').Append((int)Math.Round(pv.DmgMax)).Append(" (~").Append((int)Math.Round(pv.DmgAvg)).Append(')');
            if (sk != null && sk.Effects != null && sk.Effects.Count > 0)
            {
                var eff = new List<string>();
                foreach (var e in sk.Effects)
                    eff.Add(sd0(b, e.Status) + " " + (int)Math.Round(e.Chance * 100) + "%·" + e.Rounds);
                if (eff.Count > 0) sb.Append(" · <color=#487A56>" + Exp.Loc("эффект", "effect") + "</color> ").Append(string.Join(", ", eff.ToArray()));
            }
            sb.Append(" · <color=#B08C4A>").Append(pv.Cost).Append(" ОД</color>");
            if (sk != null && sk.MaxTargets > 1)
            {
                sb.Append("  ·  " + Exp.Loc("выбрано", "picked") + " " + b.UiTargets.Count + "/" + sk.MaxTargets);
                if (b.UiTargets.Count >= 1) sb.Append("  ·  " + Exp.Loc("клик по выбранному = применить", "re-click a pick = apply"));
            }
            if (pv.Hits.Count > one.Count)
                sb.Append("  ·  " + Exp.Loc("заодно заденет", "also catches") + " " + (pv.Hits.Count - one.Count));
            return sb.ToString();
        }

        string sd0(BattleState b, string statusId)
        {
            var d = b != null ? b.Def(statusId) : null;
            return d != null ? Exp.Loc(d.NameRu, d.NameEn) : statusId;
        }

        // ---- §6 (v2): top strip — next units in initiative order, with generic enemy placeholders ----
        void BuildPartyStrip(BattleState b, BattleUnit au)
        {
            var units = new List<BattleUnit>();
            // Mirror the combat queue rather than showing only the party: this is the
            // initiative rail from the concept, and the active portrait is unambiguous.
            for (int i = b.QueuePos; i < b.Queue.Count && units.Count < 9; i++)
            {
                var queued = b.Find(b.Queue[i]);
                if (queued != null && !units.Contains(queued)) units.Add(queued);
            }
            // Defensive fallback for a just-created/empty initiative queue.
            if (units.Count < 4)
                foreach (var u in b.Units) if (!units.Contains(u) && units.Count < 9) units.Add(u);
            if (units.Count == 0) return;
            float n = units.Count;
            float w = (0.95f - 0.006f * (n - 1)) / n;
            float x = 0.025f;
            int order = 1;
            foreach (var u in units)
            {
                bool active = au != null && au.Id == u.Id;
                var frame = Panel("pf_" + u.Id, V(x, 0.866f), V(x + w, 0.938f));
                var fi = frame.GetComponent<Image>();
                fi.sprite = UiArt.Get("PANEL_CONTENT_HORIZONTAL_SPLIT_FRAME");
                fi.color = active ? Color.white : (u.Side == "party" ? new Color(0.68f, 0.71f, 0.74f) : new Color(0.68f, 0.43f, 0.45f));
                var por = new GameObject("por", typeof(RectTransform));
                por.transform.SetParent(frame.transform, false);
                Place((RectTransform)por.transform, V(0.05f, 0.12f), V(0.45f, 0.88f));
                var im = por.AddComponent<Image>();
                im.sprite = u.Side == "party" && u.Ch != null ? UiArt.PortraitFor(u.Ch.Id) : UiArt.Get("PORTRAIT_GENERIC");
                im.preserveAspect = true;
                im.raycastTarget = false;
                im.color = u.Alive ? Color.white : new Color(0.35f, 0.33f, 0.35f, 0.72f);
                Bar(frame, V(0.49f, 0.11f), V(0.94f, 0.19f), u.HpFrac, u.HpFrac < 0.25 ? Danger : (u.Side == "party" ? Good : Danger));
                var nm = TextIn(frame, "n", 9, TextAlignmentOptions.MidlineLeft, u.Alive ? TextColor : Danger);
                nm.rectTransform.anchorMin = V(0.48f, 0.25f); nm.rectTransform.anchorMax = V(0.97f, 0.78f);
                nm.rectTransform.offsetMin = Vector2.zero; nm.rectTransform.offsetMax = Vector2.zero;
                nm.text = u.Alive ? EscRich(u.Name) : "✕ " + EscRich(u.Name);
                var turn = TextIn(frame, "turn", 7, TextAlignmentOptions.TopRight, active ? Gold : Muted);
                turn.rectTransform.anchorMin = V(0.82f, 0.78f); turn.rectTransform.anchorMax = V(0.98f, 0.98f);
                turn.rectTransform.offsetMin = Vector2.zero; turn.rectTransform.offsetMax = Vector2.zero;
                turn.text = active ? "▶" : order.ToString("00");
                x += w + 0.008f;
                order++;
            }
        }

        // ---- §6 (v2): the deck — active character portrait/name/HP/«Напряжение»/ОД/stats,
        // skill tiles with ОД cost + lock + tooltip, 4 gear slots, compact actions, mini combat log.
        // All handlers are the ones the old action strip used; rules stay in BattleCore. ----
        void BuildBottomPanel(BattleState b, ExpeditionRuntime rt, BattleUnit au, bool mine)
        {
            var sc = b.Sc;
            var p = Panel("deck", V(0.015f, 0.015f), V(0.985f, 0.442f));
            var pimg = p.GetComponent<Image>();
            pimg.sprite = UiArt.Get("PANEL_CONTENT_LARGE_FRAME_A");
            pimg.type = Image.Type.Sliced;
            pimg.color = Color.white;

            // portrait of whoever acts (party member on your turn, enemy on theirs)
            var por = new GameObject("portrait", typeof(RectTransform));
            por.transform.SetParent(p.transform, false);
            Place((RectTransform)por.transform, V(0.01f, 0.04f), V(0.155f, 0.96f));
            var pim = por.AddComponent<Image>();
            pim.sprite = au != null ? UiArt.PortraitFor(au.Ch != null ? au.Ch.Id : au.RefId) : UiArt.Get("PORTRAIT_GENERIC");
            pim.preserveAspect = true;
            pim.raycastTarget = false;
            pim.color = au != null && au.Alive ? Color.white : new Color(0.42f, 0.4f, 0.43f, 230f);

            if (au != null)
            {
                var nm = TextAt(p, "nm", 16, TextAlignmentOptions.TopLeft, TextColor, V(0.165f, 0.865f), V(0.45f, 0.97f));
                nm.fontStyle = FontStyles.Bold;
                nm.richText = true;
                nm.text = EscRich(au.Name) + "  <size=70%><color=#80858D>" + BattleState.Roman(au.Rank)
                        + (au.Side == "party" ? "" : " · " + Exp.Loc("противник", "enemy")) + "</color></size>";

                var hp = TextAt(p, "hp", 11, TextAlignmentOptions.TopLeft, TextColor, V(0.165f, 0.745f), V(0.45f, 0.855f));
                hp.richText = true;
                hp.text = Exp.Loc("Здоровье", "HP") + "  <b>" + (int)Math.Round(Math.Max(0, au.Hp)) + "/" + (int)Math.Round(au.HpMax) + "</b>"
                        + (au.Broken ? "   <color=#A62C30>⚠ " + BreakTag(au.BreakKind) + "</color>" : "");
                Bar(p, V(0.165f, 0.695f), V(0.45f, 0.735f), au.HpFrac, au.HpFrac < 0.25 ? Danger : Good);

                double bl = BreakLine(b, au);
                var tn = TextAt(p, "tn", 11, TextAlignmentOptions.TopLeft, TextColor, V(0.165f, 0.565f), V(0.45f, 0.685f));
                tn.richText = true;
                tn.text = Exp.Loc("Напряжение", "Tension") + "  " + (int)Math.Round(au.Stress) + "/" + (int)Math.Round(bl);
                Bar(p, V(0.165f, 0.515f), V(0.45f, 0.555f), bl > 0 ? au.Stress / bl : 0, UiPalette.Accent, "METER_FRAME_HORIZONTAL_LONG_B");

                var od = TextAt(p, "od", 12, TextAlignmentOptions.TopLeft, TextColor, V(0.165f, 0.395f), V(0.45f, 0.505f));
                od.richText = true;
                var os = new StringBuilder("<color=#B08C4A>ОД</color> <b>" + au.Ap + "/" + sc.ApPerActivation + "</b>  ");
                for (int i = 0; i < sc.ApPerActivation; i++) os.Append(i < au.Ap ? "▮" : "▯");
                if (au.ImpetusReady) os.Append("  <color=#A62C30>" + Exp.Loc("Напор готов", "Impetus ready") + "</color>");
                od.text = os.ToString();

                var stt = TextAt(p, "st", 11, TextAlignmentOptions.TopLeft, Muted, V(0.165f, 0.285f), V(0.45f, 0.385f));
                stt.richText = true;
                stt.text = Exp.Loc("атака", "atk") + " " + (int)Math.Round(au.AtkNow)
                         + " · " + Exp.Loc("защита", "def") + " " + (int)Math.Round(au.DefNow)
                         + " · " + Exp.Loc("ловкость", "agi") + " " + (int)Math.Round(au.AgiNow)
                         + " · " + Exp.Loc("воля", "resolve") + " " + (int)Math.Round(au.Resolve);

                var cond = TextAt(p, "cond", 9, TextAlignmentOptions.TopLeft, Muted, V(0.165f, 0.02f), V(0.45f, 0.275f));
                cond.richText = true;
                var cs = new StringBuilder();
                if (!string.IsNullOrEmpty(au.Passive))
                {
                    var ps = b.Lib.Skill(au.Passive);
                    if (ps != null) cs.Append("<color=#5C7A9E>").Append(EscRich(Exp.Loc(ps.NameRu, ps.NameEn))).Append("</color>: ")
                        .Append(EscRich(Exp.Loc(ps.DescRu, ps.DescEn ?? "")).Replace("\n", " ")).Append('\n');
                }
                if (au.Statuses.Count > 0) cs.Append(Exp.Loc("состояния", "states") + ": ").Append(StatusTags(au)).Append('\n');
                var cds = new List<string>();
                foreach (var kv in au.Cooldowns)
                {
                    var ksk = b.Lib.Skill(kv.Key);
                    cds.Add((ksk != null ? InitialOf(ksk.NameRu) : kv.Key) + ":" + kv.Value);
                }
                if (cds.Count > 0) cs.Append(Exp.Loc("перезарядки", "cooldowns") + " ").Append(string.Join(" ", cds.ToArray()));
                cond.text = cs.ToString();
            }
            else
            {
                var wait = TextAt(p, "wait", 13, TextAlignmentOptions.TopLeft, Muted, V(0.165f, 0.4f), V(0.6f, 0.6f));
                wait.text = Exp.Loc("Идёт ход противника…", "The enemy is acting…");
            }

            // ---- skill tiles: icon, name, ОД cost; disabled ones keep the reason + lock; hover tooltip ----
            var sh = TextAt(p, "sh", 10, TextAlignmentOptions.TopLeft, Muted, V(0.462f, 0.9f), V(0.72f, 0.985f));
            sh.text = Exp.Loc("НАВЫКИ · цель выбирается на поле", "SKILLS · targets on the field");
            var avail = au != null && mine && au.Alive ? b.AvailableSkills(au.Id) : new List<SkillAvailability>();
            float sx = 0.462f;
            foreach (var a in avail)
            {
                if (sx > 0.67f) break;
                var tile = BtnIn(p, "", V(sx, 0.29f), V(sx + 0.049f, 0.885f));
                sx += 0.0525f;
                var icon = new GameObject("ic", typeof(RectTransform));
                icon.transform.SetParent(tile.transform, false);
                Place((RectTransform)icon.transform, V(0.12f, 0.40f), V(0.88f, 0.95f));
                var iim = icon.AddComponent<Image>();
                iim.sprite = a.Skill != null && string.Equals(a.Skill.Type, "defend", StringComparison.OrdinalIgnoreCase)
                    ? UiArt.Get("COMBAT_ACTION_DEFEND")
                    : a.Skill != null && string.Equals(a.Skill.Type, "attack", StringComparison.OrdinalIgnoreCase)
                        ? UiArt.Get("COMBAT_ACTION_TARGET")
                        : UiArt.SkillIcon(a.SkillId);
                iim.preserveAspect = true; iim.raycastTarget = false;
                bool armed = au != null && b.UiSkillId == a.SkillId;
                var tileImage = tile.GetComponent<Image>();
                tileImage.sprite = armed ? UiArt.Get("BUTTON_FRAME_SELECTED_RED") : UiArt.Get("BUTTON_FRAME_NEUTRAL_ROUNDED");
                tileImage.type = Image.Type.Sliced;
                tileImage.color = armed
                    ? new Color(UiPalette.Caution.r, UiPalette.Caution.g, UiPalette.Caution.b, 0.80f)
                    : new Color(UiPalette.Steel.r, UiPalette.Steel.g, UiPalette.Steel.b, 0.75f);
                var cap = tile.GetComponentInChildren<TextMeshProUGUI>();
                cap.richText = true;
                cap.fontSize = 9;
                string nm2 = a.Skill != null ? Exp.Loc(a.Skill.NameRu, a.Skill.NameEn) : a.SkillId;
                cap.text = a.Usable
                    ? EscRich(nm2) + "\n<size=80%>" + a.Skill.Od + " ОД</size>"
                    : EscRich(nm2) + "\n<size=70%>" + EscRich(a.Reason ?? "") + "</size>";
                if (!a.Usable)
                {
                    var lk = new GameObject("lock", typeof(RectTransform));
                    lk.transform.SetParent(tile.transform, false);
                    Place((RectTransform)lk.transform, V(0.74f, 0.74f), V(0.98f, 0.98f));
                    var lki = lk.AddComponent<Image>();
                    lki.sprite = UiArt.Get("COMBAT_ACTION_LOCKED"); lki.preserveAspect = true; lki.raycastTarget = false;
                }
                tile.interactable = a.Usable;
                string sid = a.SkillId;
                tile.onClick.AddListener(() => { HideTip(); var bb = B; var aa = bb != null ? bb.ActiveUnit : null; if (bb != null && aa != null) OnSkillClick(bb, aa, sid); });
                var et = tile.gameObject.AddComponent<EventTrigger>();
                SkillAvailability snap = a;
                AddTripData(et, EventTriggerType.PointerEnter, ev => { var bb = B; var aa = bb != null ? bb.ActiveUnit : null; if (bb != null && aa != null) ShowTip(bb, aa, snap, ev); });
                AddTripData(et, EventTriggerType.PointerExit, ev => HideTip());
            }
            if (mine && au != null && avail.Count == 0)
            {
                var none = TextAt(p, "sknone", 10, TextAlignmentOptions.TopLeft, Muted, V(0.462f, 0.32f), V(0.72f, 0.87f));
                none.text = Exp.Loc("нет снаряжённых навыков — откройте ПОДГОТОВКУ", "no equipped skills — open PREP");
            }

            // ---- gear: the two real slots (weapon/armor) + two honest empty frames ----
            var gh = TextAt(p, "gh", 10, TextAlignmentOptions.TopLeft, Muted, V(0.727f, 0.9f), V(0.855f, 0.985f));
            gh.text = Exp.Loc("СНАРЯЖЕНИЕ", "GEAR");
            var ch = au != null ? au.Ch : null;
            ItemDef wp = null, ar = null;
            if (rt != null && rt.Lib != null && ch != null)
            {
                if (!string.IsNullOrEmpty(ch.WeaponId)) rt.Lib.Items.TryGetValue(ch.WeaponId, out wp);
                if (!string.IsNullOrEmpty(ch.ArmorId)) rt.Lib.Items.TryGetValue(ch.ArmorId, out ar);
            }
            GearSlot(p, 0, wp != null ? UiArt.ItemIcon(ch.WeaponId, "weapon") : UiArt.Get("ICON_SLOT_WEAPON"),
                wp != null ? Exp.Loc(wp.NameRu, wp.NameEn) : Exp.Loc("без оружия", "unarmed"), wp != null);
            GearSlot(p, 1, ar != null ? UiArt.ItemIcon(ch.ArmorId, "armor") : UiArt.Get("ICON_SLOT_ARMOR"),
                ar != null ? Exp.Loc(ar.NameRu, ar.NameEn) : Exp.Loc("без брони", "no armor"), ar != null);
            GearSlot(p, 2, UiArt.Get("ICON_SLOT_ACCESSORY"), Exp.Loc("слот 3 — аксессуаров в правилах нет", "slot 3 — no accessory rules"), false);
            GearSlot(p, 3, UiArt.Get("ICON_SLOT_ACCESSORY"), Exp.Loc("слот 4 — аксессуаров в правилах нет", "slot 4 — no accessory rules"), false);

            // ---- compact actions (same handlers as the old strip) ----
            DeckBtn(p, 0, Exp.Loc("ИНВЕНТАРЬ", "INVENTORY"), mine, () => { _modal = "items"; _pendingItem = null; });
            DeckBtn(p, 1, _moveSel != null ? Exp.Loc("ОТМЕНА ПОЗИЦИИ", "CANCEL MOVE") : Exp.Loc("СМЕНА ПОЗИЦИИ", "CHANGE POSITION"),
                _moveSel != null || (mine && au != null && au.Alive && au.Ap >= sc.MoveOd && !au.HasBlock("move")),
                () =>
                {
                    if (_moveSel != null) { _moveSel = null; _moveOpts = null; _moveWhyNone = null; return; }
                    _moveOpts = b.MoveOptions(au.Id, out _moveWhyNone);
                    if (_moveOpts.Count == 0) { _moveOpts = null; return; }   // whyNone renders in the info line
                    _moveSel = au.Id; _cycle = -1; _hover = null;
                }, "COMBAT_ACTION_MOVE");
            DeckBtn(p, 2, Exp.Loc("ПОДГОТОВКА", "PREP"), mine, () => { _modal = "loadout"; if (_loadoutChar == null && au != null) _loadoutChar = au.RefId; });
            DeckBtn(p, 3, Exp.Loc("ЗАВЕРШИТЬ АКТИВ", "END TURN"), mine && b.Status == "active" && au != null, () => { b.CancelSelection(); b.EndActivation(au.Id); });
            DeckBtn(p, 4, Exp.Loc("ОТХОД", "RETREAT"), mine && sc.AllowRetreat, () => b.AttemptRetreat());
            DeckBtn(p, 5, Exp.Loc("ЖУРНАЛ", "JOURNAL"), true, () => { _modal = "journal"; });

            // ---- mini battle log: visible without the modal ----
            var jh = TextAt(p, "jh", 9, TextAlignmentOptions.TopLeft, Muted, V(0.462f, 0.25f), V(0.72f, 0.285f));
            jh.text = Exp.Loc("ЖУРНАЛ БОЯ", "COMBAT LOG");
            var jl = TextAt(p, "jl", 9, TextAlignmentOptions.TopLeft, Muted, V(0.462f, 0.02f), V(0.855f, 0.245f));
            jl.richText = true;
            var js = new StringBuilder();
            for (int i = Math.Max(0, b.Log.Count - 3); i < b.Log.Count; i++) js.Append(EscRich(b.Log[i])).Append('\n');
            jl.text = js.ToString();
        }

        // gear row inside the deck (icon left, name right)
        void GearSlot(GameObject p, int i, Sprite icon, string label, bool filled)
        {
            float y1 = 0.865f - i * 0.175f, y0 = y1 - 0.155f;
            var cell = PanelIn(p, "gear" + i, V(0.727f, y0), V(0.855f, y1));
            var ic = new GameObject("ic", typeof(RectTransform));
            ic.transform.SetParent(cell.transform, false);
            Place((RectTransform)ic.transform, V(0.05f, 0.12f), V(0.34f, 0.88f));
            var im = ic.AddComponent<Image>();
            im.sprite = icon; im.preserveAspect = true; im.raycastTarget = false;
            var t = TextIn(cell, "t", 9, TextAlignmentOptions.Left, filled ? TextColor : Muted);
            t.richText = true;
            t.rectTransform.anchorMin = V(0.38f, 0f); t.rectTransform.anchorMax = V(0.99f, 1f);
            t.rectTransform.offsetMin = new Vector2(2, 3); t.rectTransform.offsetMax = new Vector2(-3, -3);
            t.text = EscRich(label);
        }

        // action button in the deck's side column
        void DeckBtn(GameObject p, int i, string label, bool enabled, Action act, string iconKey = null)
        {
            float y1 = 0.985f - i * 0.164f, y0 = y1 - 0.14f;
            var btn = BtnIn(p, label, V(0.862f, y0), V(0.985f, y1));
            btn.interactable = enabled;
            var l = btn.GetComponentInChildren<TextMeshProUGUI>();
            l.fontSize = 10;
            btn.GetComponent<Image>().color = new Color(UiPalette.Steel.r, UiPalette.Steel.g, UiPalette.Steel.b, 0.75f);
            if (!string.IsNullOrEmpty(iconKey))
            {
                l.rectTransform.anchorMin = V(0.22f, 0f);
                l.rectTransform.anchorMax = V(0.98f, 1f);
                var glyph = new GameObject("action_glyph", typeof(RectTransform));
                glyph.transform.SetParent(btn.transform, false);
                Place((RectTransform)glyph.transform, V(0.035f, 0.12f), V(0.205f, 0.88f));
                var gi = glyph.AddComponent<Image>();
                gi.sprite = UiArt.Get(iconKey);
                gi.preserveAspect = true;
                gi.raycastTarget = false;
            }
            btn.onClick.AddListener(() => { act(); Rebuild(); });
        }

        // two-image horizontal bar inside a panel
        void Bar(GameObject parent, Vector2 a, Vector2 b, double frac, Color fill, string frameKey = "METER_FRAME_HORIZONTAL_LONG_A")
        {
            var back = new GameObject("bar", typeof(RectTransform));
            back.transform.SetParent(parent.transform, false);
            Place((RectTransform)back.transform, a, b);
            var bim = back.AddComponent<Image>();
            bim.sprite = UiArt.Get(frameKey);
            bim.type = Image.Type.Sliced;
            bim.color = Color.white; bim.raycastTarget = false;
            var fg = new GameObject("fill", typeof(RectTransform));
            fg.transform.SetParent(back.transform, false);
            Place((RectTransform)fg.transform, V(0f, 0f), V(Mathf.Clamp01((float)frac), 1f));
            var fimg = fg.AddComponent<Image>();
            fimg.color = fill; fimg.raycastTarget = false;
        }

        TextMeshProUGUI TextAt(GameObject parent, string name, int size, TextAlignmentOptions align, Color col, Vector2 a, Vector2 b)
        {
            var t = TextIn(parent, name, size, align, col);
            Place(t.rectTransform, a, b);
            return t;
        }

        GameObject PanelIn(GameObject parent, string name, Vector2 a, Vector2 b)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent.transform, false);
            Place((RectTransform)go.transform, a, b);
            var image = go.AddComponent<Image>();
            image.sprite = UiArt.Get("PANEL_SECTION_COMPACT_FRAME_A");
            image.type = Image.Type.Sliced;
            image.color = Color.white;
            return go;
        }

        double BreakLine(BattleState b, BattleUnit au) { return b.Sc.Stress.Threshold; }

        // ================= BLOCKING modals (full-screen backdrop swallows every click behind it) =================

        void ModalChrome(string titleRu, string titleEn, Action onClose, out GameObject page)
        {
            var back = BtnRaw("modal_back", V(0, 0), V(1, 1), new Color(0.01f, 0.015f, 0.02f, 225));
            back.onClick.AddListener(() => { });          // eating stray clicks IS the blocking
            var panel = Panel("modal", V(0.24f, 0.12f), V(0.76f, 0.86f));
            // Panel() already carries an Image — a second AddComponent<Image> returns NULL
            // (Graphic is DisallowMultipleComponent in this UI package), which NRE'd every
            // battle modal at mimg.sprite (live repro 07.12, ИНВЕНТАРЬ click).
            var mimg = panel.GetComponent<Image>();
            if (mimg == null) mimg = panel.AddComponent<Image>();
            mimg.sprite = UiArt.Get("UI_MODAL_FRAME"); mimg.color = Color.white;
            var head = TextIn(panel, "mh", 18, TextAlignmentOptions.Left, Accent);
            head.fontStyle = FontStyles.Bold;
            Place(head.rectTransform, V(0.03f, 0.90f), V(0.82f, 0.99f));
            head.text = Exp.Loc(titleRu, titleEn);
            var x = BtnIn(panel, "✕", V(0.88f, 0.90f), V(0.98f, 0.99f));
            x.onClick.AddListener(() => { _modal = null; _pendingItem = null; Rebuild(); });
            page = panel;
            if (onClose != null) { }   // X handled above; Escape handled in OnEscape
        }

        /// <summary>§1.1.8: chrome first (close controls exist no matter what the body does),
        /// body second inside try/catch; on failure the page shows the reason and stays closeable.</summary>
        void OpenModal(string titleRu, string titleEn, Action<GameObject> body)
        {
            GameObject page;
            ModalChrome(titleRu, titleEn, null, out page);
            try { body(page); }
            catch (Exception e)
            {
                var err = TextIn(page, "build_err", 14, TextAlignmentOptions.Center, Danger);
                err.text = Exp.Loc("Окно не достроено: ", "Window failed to build: ") + (e.Message ?? "?")
                         + "\n" + Exp.Loc("Закройте крестиком или Esc — бой продолжится.", "Close with the ✕ or Esc — the battle continues.");
            }
        }

        void BuildItemsBody(BattleState b, ExpeditionRuntime rt, BattleUnit au, bool mine, GameObject page)
        {
            var body = new GameObject("body", typeof(RectTransform));
            body.transform.SetParent(page.transform, false);
            var brt = (RectTransform)body.transform;
            brt.anchorMin = V(0.02f, 0.06f); brt.anchorMax = V(0.98f, 0.885f); brt.offsetMin = Vector2.zero; brt.offsetMax = Vector2.zero;

            if (!mine || au == null || !au.Alive)
            {
                var wait = TextIn(body, "wait", 15, TextAlignmentOptions.Center, Muted);
                wait.text = Exp.Loc("Сейчас не ваш ход — вернитесь к выбору.", "It is not your character's activation — back to the board.");
                return;
            }
            float y = 0.95f;
            if (_pendingItem == null)
            {
                var hint = TextIn(body, "hint", 13, TextAlignmentOptions.TopLeft, Muted);
                hint.text = Exp.Loc("Применение стоит " + b.Sc.ItemOd + " ОД; списание — только после выбора цели.",
                                    "Using costs " + b.Sc.ItemOd + " ОД; the item is spent only after the target is picked.");
                hint.rectTransform.anchorMin = V(0.0f, 0.86f); hint.rectTransform.anchorMax = V(1.0f, 1.0f);
                hint.rectTransform.offsetMin = new Vector2(4, 0); hint.rectTransform.offsetMax = new Vector2(-4, -2);
                y = 0.84f;
                foreach (var s in rt.Inventory)
                {
                    if (s.Def == null || !s.Def.UsableInCombat || s.Count <= 0 || y < 0.08f) continue;
                    // §2.1/§2.2: the row carries the REAL effect numbers from the item definition;
                    // a combat item with no direct effects (grenades live in skills) says so
                    // instead of offering a button that spends ОД for nothing.
                    var lines = ItemInfo.Lines(s.Def, sid =>
                    {
                        var sd = b.Def(sid);
                        return sd != null ? Exp.Loc(sd.NameRu, sd.NameEn ?? sid) : sid;
                    });
                    bool direct = lines.Count > 0;
                    bool afford = au.Ap >= b.Sc.ItemOd;
                    string label = Exp.Loc(s.Def.NameRu, s.Def.NameEn) + " ×" + s.Count
                        + "\n<size=75%>" + (direct ? string.Join(" · ", lines.ToArray())
                                                     : Exp.Loc("применяется через навык, не вручную", "used through a skill, not by hand"))
                                 + "  ·  " + (afford ? b.Sc.ItemOd + " ОД" : Exp.Loc("нужно ещё " + (b.Sc.ItemOd - au.Ap) + " ОД", "needs " + (b.Sc.ItemOd - au.Ap) + " more ОД"))
                                 + "</size>";
                    var btn = BtnIn(body, label, V(0.02f, y - 0.17f), V(0.98f, y));
                    y -= 0.19f;
                    btn.interactable = direct && afford;
                    if (!direct) btn.GetComponent<Image>().color = new Color32(34, 38, 48, 255);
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
                    btn.onClick.AddListener(() =>
                    {
                        var bb = B; var actor = bb != null ? bb.ActiveUnit : null;   // live actor — never a stale capture (§1.1)
                        _modal = null; _pendingItem = null;
                        if (bb != null && actor != null && actor.Side == "party") bb.CommitUseItem(actor.Id, iid, uid);
                        Rebuild();
                    });
                }
                var back = BtnIn(body, Exp.Loc("← назад к списку", "← back to list"), V(0.02f, 0.01f), V(0.45f, 0.11f));
                back.onClick.AddListener(() => { _pendingItem = null; Rebuild(); });
            }
        }

        void BuildLoadoutBody(BattleState b, ExpeditionRuntime rt, BattleUnit au, GameObject page)
        {
            var body = new GameObject("body", typeof(RectTransform));
            body.transform.SetParent(page.transform, false);
            var brt = (RectTransform)body.transform;
            brt.anchorMin = V(0.02f, 0.03f); brt.anchorMax = V(0.98f, 0.885f); brt.offsetMin = Vector2.zero; brt.offsetMax = Vector2.zero;

            // character chips — §1.1: a unit without a character record must not kill the page
            float cx = 0.0f;
            foreach (var u in b.Party)
            {
                if (u.Ch == null) continue;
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

            float y = 0.79f;
            var pool = cur.Cd != null && cur.Cd.SkillPool != null ? cur.Cd.SkillPool : new List<string>();
            foreach (var sid in pool)
            {
                if (y < 0.315f) break;
                var sk = b.Lib.Skill(sid);
                if (sk == null || sk.Passive) continue;
                bool on = cur.Loadout != null && cur.Loadout.Contains(sid);
                var btn = BtnIn(body, "", V(0.01f, y - 0.10f), V(0.99f, y));
                y -= 0.115f;
                var lbl = btn.GetComponentInChildren<TextMeshProUGUI>();
                lbl.richText = true;
                lbl.text = (on ? "<color=#487A56>✓ </color>" : "<color=#5A5F6A>○ </color>")
                         + Exp.Loc(sk.NameRu, sk.NameEn) + "  <size=78%>" + sk.Od + " ОД · " + EscRich(Exp.Loc(sk.DescRu, sk.DescEn ?? "")) + "</size>";
                btn.GetComponent<Image>().color = on ? new Color(0.14f, 0.30f, 0.20f, 255) : new Color(0.14f, 0.16f, 0.22f, 255);
                btn.onClick.AddListener(() => { ToggleLoadout(b, cur, sid); });
            }
            if (!string.IsNullOrEmpty(cur.Passive))
            {
                var ps = b.Lib.Skill(cur.Passive);
                if (ps != null)
                {
                    var pt = TextIn(body, "passive", 12, TextAlignmentOptions.BottomLeft, Accent);
                    pt.rectTransform.anchorMin = V(0, 0.25f); pt.rectTransform.anchorMax = V(1, 0.315f);
                    pt.rectTransform.offsetMin = new Vector2(6, 2); pt.rectTransform.offsetMax = new Vector2(-4, -2);
                    pt.text = "◆ " + Exp.Loc(ps.NameRu, ps.NameEn) + " — " + Exp.Loc(ps.DescRu, ps.DescEn ?? "");
                }
            }

            // §2.3 gear readout — what each character actually carries, with the numbers taken
            // from the item definitions. Changing gear happens between battles in the expedition.
            var gh = TextIn(body, "gear_h", 12, TextAlignmentOptions.BottomLeft, Accent);
            gh.rectTransform.anchorMin = V(0, 0.20f); gh.rectTransform.anchorMax = V(1, 0.25f);
            gh.rectTransform.offsetMin = new Vector2(6, 0); gh.rectTransform.offsetMax = new Vector2(-4, -2);
            gh.text = Exp.Loc("СНАРЯЖЕНИЕ · менять между боями (ВЕЩИ в экспедиции)", "GEAR · change between battles (ITEMS in the expedition)");
            var gt = TextIn(body, "gear", 11, TextAlignmentOptions.TopLeft, Muted);
            gt.richText = true;
            gt.rectTransform.anchorMin = V(0, 0.0f); gt.rectTransform.anchorMax = V(1, 0.20f);
            gt.rectTransform.offsetMin = new Vector2(6, 2); gt.rectTransform.offsetMax = new Vector2(-4, -2);
            var gs = new StringBuilder();
            foreach (var u in b.Party)
            {
                if (u.Ch == null) continue;
                gs.Append("<color=#A9B2BC>").Append(EscRich(u.Name)).Append(":</color> ");
                ItemDef wp; ItemDef ar;
                rt.Lib.Items.TryGetValue(u.Ch.WeaponId ?? "", out wp);
                rt.Lib.Items.TryGetValue(u.Ch.ArmorId ?? "", out ar);
                gs.Append(wp != null && wp.Weapon != null
                    ? EscRich(Exp.Loc(wp.NameRu, wp.NameEn)) + " (+" + wp.Weapon.Attack + " атк, +" + wp.Weapon.Accuracy + " точ"
                        + (wp.Weapon.Range > 1 ? ", дистанция " + wp.Weapon.Range : "") + ")"
                    : Exp.Loc("без оружия", "unarmed"));
                gs.Append(" · ");
                gs.Append(ar != null && ar.Armor != null
                    ? EscRich(Exp.Loc(ar.NameRu, ar.NameEn)) + " (+" + ar.Armor.Defense + " защ)"
                    : Exp.Loc("без брони", "no armor"));
                gs.Append('\n');
            }
            gt.text = gs.ToString();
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

        void BuildJournalBody(BattleState b, ExpeditionRuntime rt, GameObject page)
        {
            var jt = TextIn(page, "jt", 14, TextAlignmentOptions.TopLeft, TextColor);
            jt.richText = true;
            Place(jt.rectTransform, V(0.03f, 0.02f), V(0.97f, 0.89f));
            var sb = new StringBuilder();
            sb.Append("<color=#B08C4A>" + Exp.Loc("БОЙ", "COMBAT LOG") + "</color>\n");
            int from = Math.Max(0, b.Log.Count - 26);
            for (int i = from; i < b.Log.Count; i++) sb.Append(b.Log[i]).Append('\n');
            if (rt.Journal != null && rt.Journal.Count > 0)
            {
                sb.Append("\n<color=#5C7A9E>" + Exp.Loc("ГРУППА", "PARTY JOURNAL") + "</color>\n");
                int jf = Math.Max(0, rt.Journal.Count - 14);
                for (int i = jf; i < rt.Journal.Count; i++)
                {
                    var e = rt.Journal[i];
                    sb.Append("<size=88%>[").Append(e.Turn).Append("] ").Append(EscRich(e.Title)).Append(" — ").Append(EscRich(e.Text ?? "")).Append("</size>\n");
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
            // §70: defeat first goes to the choice screen — FinishAndReturn would already
            // pour the defeat flags into the novel and delete the replayable sidecar.
            var fb = CombatSession.Battle;
            if (!_defeatAccepted && fb != null && fb.Status == "defeat"
                && (OnDefeatRetry != null || OnDefeatLoad != null))
            {
                _modal = "defeat";
                Rebuild();
                return;
            }
            CombatSession.FinishAndReturn();
            if (CombatSession.Battle != null) { Rebuild(); return; }   // still active after EnsureFinished
            var cb2 = _onFinished;
            Close();
            cb2?.Invoke();
        }

        void ReturnToMainMenu()
        {
            if (!_open) return;
            if (_rtOverride != null)
            {
                // Keep the entire expedition (including an unfinished tactical battle) resumable.
                ExpeditionSession.Autosave();
                Close();
                ExpeditionView.ReturnToMainMenuFromBattle();
            }
            else
            {
                // A battle sidecar is already written on every rebuild; flush once more on exit.
                CombatSession.SaveBattleSidecar();
                var parent = _dim != null ? _dim.transform.parent : null;
                var font = _font;
                var finished = _onFinished;
                var ui = Resonance.Scenario.VnUi.Instance;
                if (ui != null)
                {
                    Resonance.Scenario.VnUi.MainMenuContinueOverride = () =>
                    {
                        if (!_open && parent != null) Open(parent, font, finished);
                    };
                    Resonance.Scenario.VnUi.MainMenuCancelOverride = CombatSession.AbandonFromMainMenu;
                }
                Close();
            }
            var menuUi = Resonance.Scenario.VnUi.Instance;
            if (menuUi != null) menuUi.OpenMainMenu();
            else Debug.LogError("[RESONANCE] Main menu UI is unavailable; battle state was saved.");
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
            t.overflowMode = TextOverflowModes.Truncate;
            t.raycastTarget = false;
            if (panel != null) { var rt = t.rectTransform; rt.anchorMin = V(0.02f, 0.02f); rt.anchorMax = V(0.98f, 0.98f); rt.offsetMin = new Vector2(8, 4); rt.offsetMax = new Vector2(-8, -4); }
            return t;
        }

        GameObject Panel(string name, Vector2 a, Vector2 b)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(_layer, false);
            Place((RectTransform)go.transform, a, b);
            var image = go.AddComponent<Image>();
            image.sprite = UiArt.Get("PANEL_CONTENT_LARGE_FRAME_A");
            image.type = Image.Type.Sliced;
            image.color = Color.white;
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
            var image = go.AddComponent<Image>();
            image.sprite = UiArt.Get("BUTTON_FRAME_NEUTRAL_ROUNDED");
            image.type = Image.Type.Sliced;
            image.color = Color.white;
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

        // Input System ONLY (legacy UnityEngine.Input throws with this Player Settings).
        sealed class KeyWatcher : MonoBehaviour
        {
            public Action OnEscape, OnLeft, OnRight, OnActivate;
            public Action<Vector2> OnPointerMove;   // EventTrigger has no PointerMove — poll the mouse instead
            Vector2 _lastMouse;
            bool _stickLatch;
            void Update()
            {
                var ms = UnityEngine.InputSystem.Mouse.current;
                if (ms != null && OnPointerMove != null)
                {
                    Vector2 p = ms.position.ReadValue();
                    if ((p - _lastMouse).sqrMagnitude > 0.25f) { _lastMouse = p; OnPointerMove(p); }
                }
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
