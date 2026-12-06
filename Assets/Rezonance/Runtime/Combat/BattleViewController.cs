using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Resonance.Expedition;

namespace Resonance.Combat
{
    /// <summary>
    /// Battle grid UI for novel-hosted COMBAT (Stage G2). Mirrors the expedition battle screen
    /// (ExpeditionView.BuildFullBattle) as an overlay inside the VN canvas: same BattleState API,
    /// same tile language, but its host is CombatSession.Host and finishing routes through
    /// CombatSession.FinishAndReturn instead of the expedition. Deliberately additive: the
    /// expedition path keeps its own renderer untouched (plan §5.2 — extract later if the two
    /// screens need to converge).
    /// </summary>
    public sealed class BattleViewController
    {
        static readonly Color TextColor = new Color32(226, 232, 240, 255);
        static readonly Color Muted = new Color32(176, 180, 192, 255);
        static readonly Color Danger = new Color32(224, 115, 107, 255);
        static readonly Color Accent = new Color32(127, 209, 255, 255);

        GameObject _dim;
        RectTransform _layer;
        Font _tmpFont;              // TMP legacy font ref unused; kept as object to appease older fields
        TMPro.TMP_FontAsset _font;
        Action _onFinished;
        bool _itemsMode;
        bool _open;

        public bool IsOpen => _open;

        public void Open(Transform parent, TMPro.TMP_FontAsset font, Action onFinished)
        {
            if (_open) return;
            _font = font; _onFinished = onFinished;
            _dim = new GameObject("NovelBattle", typeof(RectTransform));
            _dim.transform.SetParent(parent, false);
            _layer = (RectTransform)_dim.transform;
            _layer.anchorMin = Vector2.zero; _layer.anchorMax = Vector2.one;
            _layer.offsetMin = Vector2.zero; _layer.offsetMax = Vector2.zero;
            _dim.AddComponent<Image>().color = new Color(0.03f, 0.04f, 0.055f, 0.97f);
            _open = true;
            Rebuild();
        }

        public void Close()
        {
            if (_dim != null) UnityEngine.Object.Destroy(_dim);
            _dim = null; _layer = null; _open = false; _itemsMode = false;
        }

        BattleState B => CombatSession.Battle;
        ExpeditionRuntime Rt => CombatSession.Host;

        /// <summary>Re-render the whole screen (the VN already does immediate-mode style rebuilds).</summary>
        public void Rebuild()
        {
            if (!_open) return;
            for (int i = _layer.childCount - 1; i >= 1; i--) UnityEngine.Object.Destroy(_layer.GetChild(i).gameObject);
            var b = B; var rt = Rt;
            if (b == null || rt == null) { Finish(); return; }
            CombatSession.SaveBattleSidecar();   // every visible action is durable (same rule as expedition autosave)
            var sc = b.Sc;

            var title = Text("title", 26, TextAlignmentOptions.Center, Danger);
            title.fontStyle = FontStyles.Bold;
            Place(title.rectTransform, V(0.08f, 0.9f), V(0.92f, 0.96f));
            title.text = Exp.Loc(sc.NameRu, sc.NameEn) + "  ·  " + Exp.Loc("раунд", "round") + " " + b.Round + "/" + sc.RoundLimit
                       + (string.IsNullOrEmpty(sc.ObjectiveZone) ? "" : Exp.Loc("  ·  удержано ", "  ·  held ") + b.RoundsHeld + "/" + sc.HoldRounds);

            // ---- grid ----
            float gx0 = 0.03f, gx1 = 0.60f, gy0 = 0.30f, gy1 = 0.885f;
            float cw = (gx1 - gx0) / sc.Width, chh = (gy1 - gy0) / sc.Height;
            for (int y = 0; y < sc.Height; y++)
                for (int x = 0; x < sc.Width; x++)
                {
                    string ter = b.Terrain(x, y) ?? "open";
                    Color col = TerrainColor(ter);
                    string glyph = ter == "block" ? "■" : ter == "full" ? "▩" : ter == "half" ? "▤"
                                 : ter == "hazard" ? "▲" : ter == "exit" ? "⇱" : ter == "zone" ? "◎" : "";
                    var u = UnitAt(b, x, y);
                    if (u != null)
                    {
                        glyph = u.Name.Substring(0, 1) + (b.ActiveUnitId == u.Id ? "★" : "") + " " + (int)Math.Round(u.Hp);
                        col = u.Side == "party"
                            ? (b.ActiveUnitId == u.Id ? new Color(0.35f, 0.75f, 0.45f) : new Color(0.22f, 0.45f, 0.30f))
                            : (u.Alive ? new Color(0.62f, 0.25f, 0.25f) : new Color(0.25f, 0.15f, 0.15f));
                    }
                    int cx = x, cy = y;
                    var btn = Tile(glyph, V(gx0 + cx * cw + 1f, gy0 + (sc.Height - 1 - cy) * chh + 1f), V(gx0 + (cx + 1) * cw - 1f, gy0 + (sc.Height - cy) * chh - 1f), col);
                    btn.onClick.AddListener(() => CellClick(cx, cy));
                }

            // ---- side panel: units, order, log ----
            var side = Panel("side", V(0.615f, 0.28f), V(0.97f, 0.885f));
            var st = TextIn(side, "units", 16, TextAlignmentOptions.TopLeft, TextColor);
            st.richText = true;
            var sb = new StringBuilder();
            sb.Append("<color=#8FD694>" + Exp.Loc("ГРУППА", "PARTY") + "</color>\n");
            foreach (var u in b.Party) sb.Append(UnitLine(b, u));
            sb.Append("\n<color=#E0736B>" + Exp.Loc("ПРОТИВ", "ENEMIES") + "</color>\n");
            foreach (var u in b.Enemies) sb.Append(UnitLine(b, u));
            sb.Append("\n" + Exp.Loc("ПОРЯДОК", "ORDER") + ": ");
            for (int q = 0; q < b.Queue.Count; q++)
            {
                var qu = UnitById(b, b.Queue[q]);
                sb.Append(qu == null ? "?" : (qu.Side == "party" ? "·" : "") + qu.Name.Substring(0, 1) + (q == b.QueuePos ? "◀" : " "));
            }
            for (int i = Math.Max(0, b.Log.Count - 6); i < b.Log.Count; i++) sb.Append('\n').Append(b.Log[i]);
            st.text = sb.ToString();

            // ---- actions ----
            var au = UnitById(b, b.ActiveUnitId);
            var hint = Text("hint", 15, TextAlignmentOptions.Center, Muted);
            Place(hint.rectTransform, V(0.03f, 0.24f), V(0.60f, 0.29f));
            hint.text = au == null ? "…" : au.Name + " · " + Exp.Loc("ход", "act") + " — "
                      + Exp.Loc("клетка: идти / враг: огонь", "tile: move · enemy: fire");

            float ax = 0.03f;
            ActBtn(ref ax, Exp.Loc("ПРИЦЕЛ", "AIM"), au != null, () => b.ActAim(b.ActiveUnitId));
            ActBtn(ref ax, Exp.Loc("ОБОРОНА", "GUARD"), au != null, () => b.ActGuard(b.ActiveUnitId));
            ActBtn(ref ax, Exp.Loc("ВЕЩИ", "ITEMS"), au != null && au.Side == "party", () => { _itemsMode = !_itemsMode; Rebuild(); });
            ActBtn(ref ax, Exp.Loc("ОТХОД", "RETREAT"), au != null && sc.AllowRetreat, () => b.AttemptRetreat());
            if (_itemsMode) BuildItems(b, rt);

            if (b.Status != "active")
            {
                var done = Btn("finish", Exp.Loc("ЗАВЕРШИТЬ БОЙ", "FINISH COMBAT"), V(0.62f, 0.02f), V(0.94f, 0.10f));
                done.GetComponent<Image>().color = new Color(Accent.r, Accent.g, Accent.b, 0.22f);
                done.onClick.AddListener(Finish);
            }
        }

        void Finish()
        {
            CombatSession.FinishAndReturn();
            if (CombatSession.Battle != null) { Rebuild(); return; }   // EnsureFinished found it still active
            var cb = _onFinished;
            Close();
            cb?.Invoke();
        }

        void CellClick(int x, int y)
        {
            var b = B;
            if (b == null || b.ActiveUnitId == null || b.Status != "active") return;
            var au = UnitById(b, b.ActiveUnitId);
            if (au == null || !au.Alive) return;
            var t = UnitAt(b, x, y);
            if (t != null && t.Side == "enemy" && t.Alive) b.ActAttack(au.Id, t.Id);
            else if (t == null) b.ActMove(au.Id, x, y);
            Rebuild();
        }

        void BuildItems(BattleState b, ExpeditionRuntime rt)
        {
            var page = Panel("items", V(0.25f, 0.12f), V(0.75f, 0.24f));
            float y = 0.95f;
            foreach (var s in rt.Inventory)
            {
                if (s.Def == null || !s.Def.UsableInCombat || y < 0.05f) continue;
                var btn = BtnIn(page, Exp.Loc(s.Def.NameRu, s.Def.NameEn) + " ×" + s.Count, V(0.03f, y - 0.28f), V(0.97f, y));
                y -= 0.33f;
                string iid = s.ItemId;
                btn.onClick.AddListener(() => { b.ActUseItem(b.ActiveUnitId, iid, b.ActiveUnitId); Rebuild(); });
            }
        }

        string UnitLine(BattleState b, BattleUnit u)
        {
            string mark = b.ActiveUnitId == u.Id ? "<b>▶</b>" : u.Alive ? " " : "✕";
            string ap = u.Side == "party" && u.Alive ? " AP " + u.Ap + "/" + b.Sc.ApPerActivation : "";
            return mark + " " + u.Name + " " + (int)Math.Round(u.Hp) + "/" + (int)Math.Round(u.HpMax)
                 + (u.Down ? Exp.Loc(" выбыл", " down") : "") + (u.Guarding ? Exp.Loc(" щит", " guard") : "") + ap + "\n";
        }

        static Color TerrainColor(string ter)
        {
            switch (ter)
            {
                case "block": return new Color(0.05f, 0.06f, 0.09f);
                case "full": return new Color(0.34f, 0.39f, 0.48f);
                case "half": return new Color(0.17f, 0.23f, 0.30f);
                case "hazard": return new Color(0.42f, 0.18f, 0.11f);
                case "exit": return new Color(0.16f, 0.40f, 0.28f);
                case "zone": return new Color(0.28f, 0.24f, 0.42f);
                default: return new Color(0.10f, 0.13f, 0.18f);
            }
        }

        static BattleUnit UnitAt(BattleState b, int x, int y)
        {
            foreach (var u in b.Units) if (u.Alive && u.X == x && u.Y == y) return u;
            return null;
        }

        static BattleUnit UnitById(BattleState b, string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            foreach (var u in b.Units) if (u.Id == id) return u;
            return null;
        }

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
            go.AddComponent<Image>().color = new Color32(16, 20, 27, 235);
            return go;
        }

        Button Tile(string glyph, Vector2 a, Vector2 b, Color col)
        {
            var btn = BtnRaw("tile", a, b, col);
            var t = TextIn(null, "g", 15, TextAlignmentOptions.Center, TextColor);
            t.transform.SetParent(btn.transform, false);
            var rt = t.rectTransform; rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            t.text = glyph;
            return btn;
        }

        Button Btn(string name, string label, Vector2 a, Vector2 b)
        {
            var btn = BtnRaw(name, a, b, new Color32(40, 48, 62, 255));
            var t = TextIn(null, "l", 18, TextAlignmentOptions.Center, TextColor);
            t.transform.SetParent(btn.transform, false);
            var rt = t.rectTransform; rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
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
            var t = TextIn(go, "l", 16, TextAlignmentOptions.Center, TextColor);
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
            float w = 0.13f;
            var btn = Btn("act", label, V(x, 0.15f), V(x + w, 0.235f));
            btn.interactable = enabled;
            x += w + 0.012f;
            btn.onClick.AddListener(() => { onClick?.Invoke(); Rebuild(); });
        }
    }
}
