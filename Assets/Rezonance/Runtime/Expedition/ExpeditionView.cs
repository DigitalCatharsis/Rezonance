using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Resonance.Scenario;
using Resonance.Combat;

namespace Resonance.Expedition
{
    /// <summary>
    /// Expedition mode UI — procedural, same conventions as VnView/VnUi
    /// (overlay canvas, 1920x1080 scaler, shared palette, TMP font from Resources).
    /// </summary>
    public sealed class ExpeditionView : MonoBehaviour
    {
        static ExpeditionView _inst;

        const string FontPath = "Rezonance/fonts/ScenarioArial SDF";
        static readonly Color32 Bg = new Color32(10, 13, 18, 255);
        static readonly Color32 Panel = new Color32(16, 20, 27, 242);
        static readonly Color32 Panel2 = new Color32(24, 30, 40, 250);
        static readonly Color32 Accent = new Color32(127, 209, 255, 255);
        static readonly Color32 TextColor = new Color32(226, 232, 240, 255);
        static readonly Color32 Muted = new Color32(168, 178, 194, 255);
        static readonly Color32 Danger = new Color32(232, 120, 110, 255);
        static readonly Color32 Good = new Color32(143, 214, 148, 255);

        Canvas _canvas;
        RectTransform _root;
        TMP_FontAsset _font;
        ExpeditionRuntime _rt;
        VnRuntime _novel;
        string _screen = "room";            // room | map | journal | inventory | party | combat | end
        string _selectedObject;
        string _pendingActor;               // for item use / attack
        string _attackMode;                 // itemId/unit targeted
        readonly List<string> _log = new List<string>();
        Outcome _result;                    // last check outcome panel
        bool _resultShown;
        EventChoice _eventResultShown;

        public static ExpeditionView Open(VnRuntime novel, string cfgId, bool fromMenu)
        {
            var rt = ExpeditionSession.Active;
            if (rt == null || rt.Cfg.Id != cfgId)
                rt = ExpeditionSession.StartFromMenu(cfgId, novel, 0);
            if (rt == null)
            {
                Debug.LogWarning("[Expedition] cannot start: " + ExpeditionSession.LastError);
                return null;
            }
            var view = Ensure();
            if (view == null) return null;
            view._novel = novel;
            view.Attach(rt);
            var b = ScenarioBootstrap.Instance;
            if (b != null && b.View != null) b.View.enabled = false;   // novel input off while expedition owns the screen
            return view;
        }

        public static ExpeditionView OpenResume(int slot, VnRuntime novel)
        {
            var rt = ExpeditionSession.Resume(slot);
            if (rt == null) return null;
            var view = Ensure();
            view._novel = novel;
            view.Attach(rt);
            var b = ScenarioBootstrap.Instance;
            if (b != null && b.View != null) b.View.enabled = false;
            return view;
        }

        static ExpeditionView Ensure()
        {
            if (_inst != null && !_inst.Equals(null)) return _inst;
            var go = new GameObject("ExpeditionCanvas");
            _inst = go.AddComponent<ExpeditionView>();
            return _inst;
        }

        void Awake()
        {
            _font = Resources.Load<TMP_FontAsset>(FontPath);
            _canvas = gameObject.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.overrideSorting = true;
            _canvas.sortingOrder = 60;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            gameObject.AddComponent<GraphicRaycaster>();
            var rootGo = new GameObject("Root", typeof(RectTransform));
            rootGo.transform.SetParent(transform, false);
            _root = (RectTransform)rootGo.transform;
            FullRect(_root);
            var bg = Img(_root, "Bg", Bg);
            FullRect((RectTransform)bg.transform);
            gameObject.SetActive(false);
        }

        void Attach(ExpeditionRuntime rt)
        {
            _rt = rt;
            _screen = "room";
            _selectedObject = null;
            _result = null;
            _log.Clear();
            gameObject.SetActive(true);
            Rebuild();
        }

        // ================= main loop =================

        void Update()
        {
            if (_rt == null || !gameObject.activeSelf) return;
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb == null) return;
            if (kb.escapeKey.wasPressedThisFrame)
            {
                if (_screen != "room" && _rt.Stage != ExpStage.Completed && _rt.Stage != ExpStage.Failed) { _screen = "room"; Rebuild(); }
            }
            if (kb.mKey.wasPressedThisFrame && !_resultShown && IsBoard()) { _screen = _screen == "map" ? "room" : "map"; Rebuild(); }
            if (!_resultShown && _rt.Stage == ExpStage.Event)
                for (int d = 1; d <= 9; d++)
                    if (DigitPressed(kb, d))
                    {
                        var choices = _rt.EventChoices();
                        if (d <= choices.Count && choices[d - 1].Enabled) PickEventChoice(choices[d - 1].Def.Id);
                    }
            if (!_resultShown && _rt.Stage == ExpStage.Encounter)
                for (int d = 1; d <= 9; d++)
                    if (DigitPressed(kb, d))
                    {
                        var opts = _rt.EncounterOptions();
                        if (d <= opts.Count && opts[d - 1].Enabled) PickEncounterOption(opts[d - 1].Def.Id);
                    }
        }

        bool DigitPressed(UnityEngine.InputSystem.Keyboard kb, int d)
        {
            switch (d)
            {
                case 1: return kb.digit1Key.wasPressedThisFrame;
                case 2: return kb.digit2Key.wasPressedThisFrame;
                case 3: return kb.digit3Key.wasPressedThisFrame;
                case 4: return kb.digit4Key.wasPressedThisFrame;
                case 5: return kb.digit5Key.wasPressedThisFrame;
                case 6: return kb.digit6Key.wasPressedThisFrame;
                case 7: return kb.digit7Key.wasPressedThisFrame;
                case 8: return kb.digit8Key.wasPressedThisFrame;
                case 9: return kb.digit9Key.wasPressedThisFrame;
            }
            return false;
        }

        bool IsBoard()
        {
            return _rt.Stage == ExpStage.Active || _rt.Stage == ExpStage.Event || _rt.Stage == ExpStage.Encounter;
        }

        void Rebuild()
        {
            for (int i = _root.childCount - 1; i >= 0; i--)
            {
                var ch = _root.GetChild(i).gameObject;
                if (ch.name != "Bg") Destroy(ch);
            }
            if (_rt == null) return;
            if (_rt.Stage == ExpStage.Completed || _rt.Stage == ExpStage.Failed) { _screen = "end"; }
            else if (_rt.Stage == ExpStage.Combat && _screen != "combat" && _screen != "inventory") _screen = "combat";
            else if (_screen == "combat" && _rt.Stage != ExpStage.Combat) _screen = "room";
            // Encounter/Event overlays are built inside BuildRoom; a move can happen while
            // the user is on the map screen, so force the room screen when they are active.
            else if ((_rt.Stage == ExpStage.Encounter || _rt.Stage == ExpStage.Event) && _screen != "combat" && _screen != "inventory") _screen = "room";
            switch (_screen)
            {
                case "map": BuildMap(); break;
                case "journal": BuildJournal(); break;
                case "inventory": BuildInventory(); break;
                case "party": BuildParty(); break;
                case "combat": BuildCombat(); break;
                case "end": BuildEnd(); break;
                default: BuildRoom(); break;
            }
            BuildTopBar();
            if (_resultShown && _result != null) BuildResultPanel();
        }

        // ================= top bar / status =================

        void BuildTopBar()
        {
            var bar = PanelArea(0.0f, 0.925f, 1.0f, 1.0f, "TopBar");
            var t = Txt(bar, 26, TextAnchor.MiddleLeft, TextColor);
            Place(t.rectTransform, V(0.01f, 0.1f), V(0.45f, 0.9f));
            t.fontStyle = FontStyles.Bold;
            t.text = T(_rt.Cfg.NameRu, _rt.Cfg.NameEn);
            var st = Txt(bar, 16, TextAnchor.MiddleRight, Muted);
            Place(st.rectTransform, V(0.42f, 0.1f), V(0.625f, 0.9f));
            st.text = T("ВРЕМЯ " + _rt.TimeUnits, "TIME " + _rt.TimeUnits) + "   " +
                      T("ШУМ " + _rt.Noise, "NOISE " + _rt.Noise) + "   " +
                      T("ТРЕВОГА " + _rt.Alert, "ALERT " + _rt.Alert);
            if (_rt.Cfg.TimeProfile == "limited" && _rt.Cfg.TimeBudgetUnits > 0)
                st.text += " / " + _rt.Cfg.TimeBudgetUnits;

            float x = 0.63f;
            NavBtn(ref x, T("КОМНАТА", "ROOM"), "room");
            NavBtn(ref x, T("КАРТА", "MAP"), "map");
            NavBtn(ref x, T("ЖУРНАЛ", "JOURNAL"), "journal");
            NavBtn(ref x, T("ВЕЩИ", "ITEMS"), "inventory");
            NavBtn(ref x, T("ГРУППА", "PARTY"), "party");
            if (_rt.Stage == ExpStage.Active)
                ActionBtn(bar, ref x, T("СОХРАНИТЬ", "SAVE"), true, () =>
                {
                    ExpeditionSession.Autosave();
                    LogLine(T("Экспедиция сохранена (автослот).", "Expedition saved (autoslot)."));
                    Rebuild();
                });
            if (_rt.Stage != ExpStage.Completed && _rt.Stage != ExpStage.Failed && _rt.Stage != ExpStage.Combat)
                ActionBtn(bar, ref x, T("УЙТИ", "LEAVE"), true, () => { _rt.RequestEvacuate(); Rebuild(); });
        }

        void NavBtn(ref float x, string label, string screen)
        {
            var b = ButtonIn(_root, label, 16, V(x, 0.935f), V(x + 0.05f, 0.985f), _screen == screen, null);
            b.onClick.AddListener(() => { if (IsBoard() || screen == "room") { _screen = screen; Rebuild(); } });
            x += 0.0525f;
        }

        void ActionBtn(GameObject parent, ref float x, string label, bool enabled, Action onClick)
        {
            var b = ButtonIn(_root, label, 16, V(x, 0.935f), V(x + 0.05f, 0.985f), false, enabled ? null : Color.gray);
            b.interactable = enabled;
            b.onClick.AddListener(() => onClick());
            x += 0.0525f;
        }

        // ================= room screen =================

        void BuildRoom()
        {
            var node = _rt.Current;
            if (node == null) return;

            // background
            var bg = new GameObject("RoomBg", typeof(RectTransform));
            bg.transform.SetParent(_root, false);
            var brt = (RectTransform)bg.transform;
            Place(brt, V(0.01f, 0.30f), V(0.66f, 0.915f));
            var raw = bg.AddComponent<Image>();
            raw.preserveAspect = false;
            var spr = LoadRoomSprite(node);
            if (spr != null) { raw.sprite = spr; raw.type = Image.Type.Simple; raw.color = Color.white; }
            else raw.color = new Color32(18, 24, 32, 255);

            // room caption
            var cap = Txt(_root, 30, TextAnchor.UpperLeft, TextColor);
            Place(cap.rectTransform, V(0.025f, 0.865f), V(0.4f, 0.905f));
            cap.fontStyle = FontStyles.Bold;
            var typeTag = Txt(_root, 18, TextAnchor.UpperRight, Accent);
            Place(typeTag.rectTransform, V(0.4f, 0.872f), V(0.64f, 0.905f));
            typeTag.alignment = TMPro.TextAlignmentOptions.MidlineRight;
            string rn = node.Room?.Def?.Name ?? node.Id;
            cap.text = rn + (node.Type == NodeType.Encounter ? " ⚔" : "");
            typeTag.text = "<color=#A8B2C2>" + NodeTypes.LabelRu(node.Type) + "</color>";

            var desc = Txt(_root, 19, TextAnchor.UpperLeft, Muted, 3);
            Place(desc.rectTransform, V(0.025f, 0.828f), V(0.64f, 0.868f));
            desc.text = RoomDescription(node);

            // object hotspots
            if (node.Room != null)
                foreach (var o in node.Room.Objects)
                {
                    if (!_rt.ObjectVisible(o)) continue;
                    float x0 = 0.01f + o.X * 0.65f, y0 = 0.30f + o.Y * 0.615f;
                    float x1 = x0 + Math.Max(0.05f, o.W) * 0.65f, y1 = Math.Min(0.915f, y0 + Math.Max(0.06f, o.H) * 0.615f);
                    var marker = Img(_root, "Mark_" + o.InstanceId, new Color32(127, 209, 255, 60));
                    Place((RectTransform)marker.transform, V(x0, y0), V(x1, y1));
                    var hit = marker.gameObject.AddComponent<Button>();
                    string iid = o.InstanceId;
                    hit.onClick.AddListener(() => { _selectedObject = iid; Rebuild(); });
                    var lbl = Txt(marker.gameObject, 15, TextAnchor.MiddleCenter,
                        _selectedObject == iid ? Accent : new Color(1, 1, 1, 0.75f));
                    FullRect(lbl.rectTransform);
                    lbl.text = o.Def != null ? (o.Def.IconLetter ?? o.Def.NameRu) : iid;
                }

            // right column: interactions of selected object / exits
            var side = PanelArea(0.675f, 0.30f, 0.99f, 0.915f, "Side");
            var sideTitle = Txt(side, 22, TextAnchor.UpperLeft, TextColor);
            Place(sideTitle.rectTransform, V(0.03f, 0.88f), V(0.97f, 0.98f));
            sideTitle.fontStyle = FontStyles.Bold;

            var obj = node.Room?.Find(_selectedObject);
            if (obj == null && node.Room != null && node.Room.Objects.Count > 0)
            {
                foreach (var o in node.Room.Objects) if (_rt.ObjectVisible(o)) { obj = o; break; }
            }
            if (obj?.Def != null)
            {
                sideTitle.text = obj.Def.Name;
                float y = 0.645f;
                var od = Txt(side, 17, TextAnchor.UpperLeft, Muted);
                Place(od.rectTransform, V(0.03f, 0.66f), V(0.97f, 0.775f));
                od.text = Exp.Loc(obj.Def.DescRu, obj.Def.DescEn);
                od.textWrappingMode = TMPro.TextWrappingModes.Normal;
                foreach (var info in _rt.Interactions(obj.InstanceId, _pendingActor))
                {
                    if (y < 0.34f) break;
                    string label = info.Def.Name + (info.Preview != null ? "  [" + info.Preview + "]" : "");
                    var b = ListBtn(side, label, info.Enabled, V(0.03f, y - 0.055f), V(0.97f, y));
                    string oid = obj.InstanceId, iid = info.Def.Id;
                    if (!info.Enabled)
                    {
                        var r = Txt(b.gameObject, 14, TextAnchor.MiddleRight, Muted);
                        r.text = "🔒";
                        Place(r.rectTransform, V(0.85f, 0f), V(0.99f, 1f));
                    }
                    b.onClick.AddListener(() => ShowResult(_rt.DoInteraction(oid, iid, _pendingActor)));
                    y -= 0.062f;
                }
                if (y >= 0.30f)
                {
                    var b = ListBtn(side, T("Осмотреть помещение", "Search the room"), true, V(0.03f, y - 0.055f), V(0.97f, y));
                    b.onClick.AddListener(() => ShowResult(_rt.SearchRoom(_pendingActor)));
                    y -= 0.062f;
                }
                // actor selector
                var actorLbl = Txt(side, 16, TextAnchor.UpperLeft, Muted);
                Place(actorLbl.rectTransform, V(0.03f, 0.02f), V(0.3f, 0.08f));
                actorLbl.text = T("Действует:", "Actor:");
                float ax = 0.30f;
                foreach (var ch in _rt.Party)
                {
                    if (!ch.IsAlive || !ch.InParty) continue;
                    string cid = ch.Id;
                    var b = MiniBtn(side, ch.Def != null ? T(ch.Def.NameRu, ch.Def.NameEn) : cid, V(ax, 0.02f), V(ax + 0.16f, 0.08f),
                        _pendingActor == cid || (_pendingActor == null && _rt.BestActor() == ch));
                    b.onClick.AddListener(() => { _pendingActor = cid; Rebuild(); });
                    ax += 0.175f;
                    if (ax > 0.9f) break;
                }
            }
            else
            {
                sideTitle.text = T("Здесь пусто", "Nothing here");
            }

            // exits along the bottom
            var exits = PanelArea(0.01f, 0.02f, 0.99f, 0.285f, "Exits");
            var exTitle = Txt(exits, 20, TextAnchor.UpperLeft, TextColor);
            Place(exTitle.rectTransform, V(0.015f, 0.72f), V(0.4f, 0.98f));
            exTitle.fontStyle = FontStyles.Bold;
            exTitle.text = T("МАРШРУТ", "ROUTES");
            float x = 0.015f;
            foreach (var e in _rt.MovableEdges())
            {
                var to = _rt.Find(e.Def.Id.Substring(5));
                string mark = to != null ? NodeTypes.LabelRu(to.Type) : "";
                string label = e.Def.Name + "\n<size=70%>" + mark + " · " + (e.Preview ?? "") + "</size>";
                var b = ListBtn(exits, label, e.Enabled, V(x, 0.06f), V(x + 0.235f, 0.66f), false);
                string nid = e.Def.Id;
                b.onClick.AddListener(() =>
                {
                    var n2 = _rt.Find(nid.Substring(5));
                    if (n2 != null && _rt.TryMove(n2.Id, out Outcome oc))
                    {
                        LogLine(T("Переход: ", "Moved to: ") + (n2.Room?.Def?.Name ?? n2.Id));
                        ExpeditionSession.Autosave();
                        ShowResult(oc);
                        _selectedObject = null;
                    }
                });
                x += 0.245f;
                if (x > 0.74f) break;
            }

            if (_rt.Stage == ExpStage.Event) BuildEventOverlay();
            else if (_rt.Stage == ExpStage.Encounter) BuildEncounterOverlay();

            if (_log.Count > 0)
            {
                var lg = Txt(_root, 15, TextAnchor.UpperLeft, Muted);
                Place(lg.rectTransform, V(0.675f, 0.30f), V(0.99f, 0.28f));
                int n = Math.Min(4, _log.Count);
                var sb = new StringBuilder();
                for (int i = _log.Count - n; i < _log.Count; i++) sb.Append(_log[i]).Append('\n');
                lg.text = sb.ToString();
            }
        }

        string RoomDescription(ExpNode node)
        {
            var rd = node.Room?.Def;
            if (rd == null) return "";
            bool altered = node.State == NodeState.Completed;
            if (altered && !string.IsNullOrEmpty(rd.DescVariantRu)) return Exp.Loc(rd.DescVariantRu, rd.DescVariantEn);
            return rd.Desc;
        }

        Sprite LoadRoomSprite(ExpNode node)
        {
            string key = node.Room?.Def?.Background;
            if (string.IsNullOrEmpty(key)) key = node.Room?.RoomId;
            if (string.IsNullOrEmpty(key)) return null;
            var spr = Resources.Load<Sprite>("Rezonance/expedition/art/" + key);
            if (spr == null)
            {
                var tex = Resources.Load<Texture2D>("Rezonance/expedition/art/" + key);
                if (tex != null) spr = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
            }
            if (spr == null) spr = ScenarioBootstrap.Instance?.Resources2?.GetFrame(key);
            return spr;
        }

        // ================= event / encounter overlays =================

        void BuildEventOverlay()
        {
            var ev = _rt.ActiveEvent();
            if (ev?.Def == null) return;
            var dim = Img(_root, "EventDim", new Color32(6, 8, 12, 210));
            FullRect((RectTransform)dim.transform);
            dim.gameObject.AddComponent<Button>().onClick.AddListener(() => { });
            var page = PanelArea(0.16f, 0.10f, 0.84f, 0.88f, "Event");
            var title = Txt(page, 30, TextAnchor.UpperCenter, Accent);
            Place(title.rectTransform, V(0.03f, 0.88f), V(0.97f, 0.98f));
            title.fontStyle = FontStyles.Bold;
            title.text = ev.Def.Name;
            var body = Txt(page, 20, TextAnchor.UpperLeft, TextColor);
            Place(body.rectTransform, V(0.05f, 0.42f), V(0.95f, 0.865f));
            body.text = FormatEventText(ev);
            var choices = _rt.EventChoices();
            float y = 0.38f;
            int idx = 1;
            foreach (var c in choices)
            {
                string label = "<color=#7FD1FF><size=70%>" + idx + "</size></color>  " + c.Def.Name +
                               (c.Preview != null ? "  [" + c.Preview + "]" : "") +
                               (c.Def.TimeCost > 0 ? "  [+" + c.Def.TimeCost + " " + T("вр.", "t") + "]" : "");
                var b = ListBtn(page, label, c.Enabled, V(0.05f, y - 0.075f), V(0.95f, y));
                string cid = c.Def.Id;
                b.onClick.AddListener(() => PickEventChoice(cid));
                y -= 0.082f;
                idx++;
            }
        }

        string FormatEventText(ExpEventInstance ev)
        {
            string body = ev.Def.Text;
            return body ?? "";
        }

        void PickEventChoice(string cid)
        {
            ShowResult(_rt.ChooseEventOption(cid, _pendingActor));
        }

        void BuildEncounterOverlay()
        {
            var enc = _rt.ActiveEncounter();
            if (enc == null) return;
            var dim = Img(_root, "EncDim", new Color32(6, 8, 12, 210));
            FullRect((RectTransform)dim.transform);
            var page = PanelArea(0.16f, 0.12f, 0.84f, 0.86f, "Encounter");
            var title = Txt(page, 30, TextAnchor.UpperCenter, Danger);
            Place(title.rectTransform, V(0.03f, 0.87f), V(0.97f, 0.98f));
            title.fontStyle = FontStyles.Bold;
            title.text = T(enc.NameRu, enc.NameEn);
            var body = Txt(page, 20, TextAnchor.UpperLeft, TextColor);
            Place(body.rectTransform, V(0.05f, 0.45f), V(0.95f, 0.86f));
            body.text = Exp.Loc(enc.TextRu, enc.TextEn);
            var opts = _rt.EncounterOptions();
            float y = 0.40f;
            int idx = 1;
            foreach (var o in opts)
            {
                string label = "<color=#7FD1FF><size=70%>" + idx + "</size></color>  " + o.Def.Name +
                               (o.Preview != null ? "  [" + o.Preview + "]" : "");
                var b = ListBtn(page, label, o.Enabled, V(0.05f, y - 0.07f), V(0.95f, y));
                string kind = o.Def.Id;
                b.onClick.AddListener(() => PickEncounterOption(kind));
                y -= 0.078f;
                idx++;
            }
        }

        void PickEncounterOption(string kind)
        {
            var oc = _rt.ChooseEncounterOption(kind, _pendingActor);
            ShowResult(oc);
            if (oc.StartedCombat) { _screen = "combat"; Rebuild(); }
        }

        // ================= combat =================

        void BuildCombat()
        {
            if (_rt.FullBattle != null) { BuildFullBattle(); return; }
            var c = _rt.GetOrCreateCombat();
            var dim = Img(_root, "CombatDim", new Color32(8, 10, 14, 235));
            FullRect((RectTransform)dim.transform);
            var title = Txt(_root, 30, TextAnchor.MiddleCenter, Danger);
            Place(title.rectTransform, V(0.1f, 0.868f), V(0.9f, 0.923f));
            title.fontStyle = FontStyles.Bold;
            title.text = T("СТОЛКНОВЕНИЕ", "CONFRONTATION") + "  ·  " + T("раунд", "round") + " " + (c.Round + 1) + "/" + c.RoundLimit;
            if (!string.IsNullOrEmpty(c.ObjectiveRu) && c.ObjectiveMet)
                title.text += "\n<size=60%><color=#8FD694>" + Exp.Loc(c.ObjectiveRu, c.ObjectiveEn) + "</color></size>";

            // party column
            var pc = PanelArea(0.03f, 0.30f, 0.40f, 0.865f, "PartySide");
            var pt = Txt(pc, 20, TextAnchor.UpperLeft, Good);
            Place(pt.rectTransform, V(0.03f, 0.9f), V(0.97f, 0.99f));
            pt.text = T("ГРУППА", "PARTY");
            float py = 0.88f;
            foreach (var u in c.Party)
            {
                var row = UnitRow(pc, ref py, u, null, _pendingActor == u.Id,
                    onClick: () => { _pendingActor = u.Id; Rebuild(); });
            }

            // enemies column
            var ec = PanelArea(0.60f, 0.30f, 0.97f, 0.865f, "EnemySide");
            var et = Txt(ec, 20, TextAnchor.UpperLeft, Danger);
            Place(et.rectTransform, V(0.03f, 0.9f), V(0.97f, 0.99f));
            et.text = T("ПРОТИВ", "ENEMIES");
            float ey = 0.88f;
            foreach (var u in c.Enemies)
            {
                UnitRow(ec, ref ey, u,
                    onTarget: c.Status == "active" ? (Action)(() =>
                    {
                        if (string.IsNullOrEmpty(_pendingActor)) _pendingActor = "auto";
                        c.PlayerAttack(_pendingActor == "auto" ? FirstAliveParty(c) : _pendingActor, u.Id);
                        ShowCombatResult(c);
                        ExpeditionSession.Autosave();
                    }) : null, _pendingActor == u.Id, null);
            }

            // actions
            var ac = PanelArea(0.415f, 0.30f, 0.59f, 0.865f, "Actions");
            var at = Txt(ac, 20, TextAnchor.UpperCenter, TextColor);
            Place(at.rectTransform, V(0.03f, 0.9f), V(0.97f, 0.99f));
            at.text = T("ДЕЙСТВИЯ", "ACTIONS");
            float ay = 0.875f;
            CombatBtn(ac, ref ay, T("УДАР", "STRIKE"), c.Status == "active", () =>
            {
                var first = FirstAliveEnemy(c);
                if (first != null)
                {
                    if (string.IsNullOrEmpty(_pendingActor)) _pendingActor = "auto";
                    c.PlayerAttack(_pendingActor == "auto" ? FirstAliveParty(c) : _pendingActor, first.Id);
                    ShowCombatResult(c);
                    ExpeditionSession.Autosave();
                }
            });
            CombatBtn(ac, ref ay, T("ОБОРОНА", "GUARD"), c.Status == "active", () =>
            {
                c.PlayerGuard(string.IsNullOrEmpty(_pendingActor) || _pendingActor == "auto" ? FirstAliveParty(c) : _pendingActor);
                ShowCombatResult(c);
            });
            CombatBtn(ac, ref ay, T("ПЕРЕГОВОРЫ", "TALK"), c.Status == "active", () =>
            {
                c.PlayerTalk(); ShowCombatResult(c);
            });
            CombatBtn(ac, ref ay, T("ОТСТУПЛЕНИЕ", "RETREAT"), c.Status == "active", () =>
            {
                c.PlayerRetreat(); ShowCombatResult(c);
            });
            CombatBtn(ac, ref ay, T("ВЕЩИ", "ITEMS"), c.Status == "active", () =>
            {
                _attackMode = "items"; Rebuild();
            });

            // log
            var lg = PanelArea(0.03f, 0.10f, 0.97f, 0.285f, "CombatLog");
            var lt = Txt(lg, 17, TextAnchor.UpperLeft, Muted);
            FullRect(lt.rectTransform);
            lt.margin = new Vector4(12, 6, 12, 6);
            var sb = new StringBuilder();
            int from = Math.Max(0, c.Log.Count - 8);
            for (int i = from; i < c.Log.Count; i++) sb.Append(c.Log[i]).Append('\n');
            lt.text = sb.ToString();

            if (_attackMode == "items") BuildCombatItems(c);

            if (c.IsFinished)
            {
                var done = ListBtn(_root, T("ЗАВЕРШИТЬ БОЙ", "FINISH COMBAT"), true, V(0.38f, 0.02f), V(0.62f, 0.09f));
                done.onClick.AddListener(() =>
                {
                    var oc = _rt.CombatFinished(c.Status == "victory" ? "victory" : c.Status, new Dictionary<string, object>
                    {
                        { "victor", c.Status == "victory" ? "party" : c.Status == "defeat" ? "enemy" : "none" },
                        { "objective_met", c.ObjectiveMet }
                    });
                    _attackMode = null;
                    _screen = "room";
                    ShowResult(oc);
                    _result.Ru = ResultBlurb(c);
                    ExpeditionSession.Autosave();
                    Rebuild();
                });
            }
        }

        // ---------- full grid COMBAT (Этап 5) ----------
        // Placeholder visuals per the art rule: flat colored tiles + letters, named as originals.

        void BuildFullBattle()
        {
            var b = _rt.FullBattle;
            var sc = b.Sc;
            var dim = Img(_root, "BattleDim", new Color32(8, 10, 14, 235));
            FullRect((RectTransform)dim.transform);

            var title = Txt(_root, 28, TextAnchor.MiddleCenter, Danger);
            Place(title.rectTransform, V(0.08f, 0.875f), V(0.92f, 0.925f));
            title.fontStyle = FontStyles.Bold;
            title.text = Exp.Loc(sc.NameRu, sc.NameEn) + "  ·  " + T("раунд", "round") + " "
                       + b.Round + "/" + sc.RoundLimit
                       + (string.IsNullOrEmpty(sc.ObjectiveZone) ? "" : "  ·  " + T("удержано", "held") + " " + b.RoundsHeld + "/" + sc.HoldRounds);

            // ---- grid ----
            float gx0 = 0.03f, gx1 = 0.60f, gy0 = 0.30f, gy1 = 0.865f;
            float cw = (gx1 - gx0) / sc.Width, ch = (gy1 - gy0) / sc.Height;
            for (int y = 0; y < sc.Height; y++)
                for (int x = 0; x < sc.Width; x++)
                {
                    string ter = b.Terrain(x, y) ?? "open";
                    Color col = TerrainTileColor(ter);
                    string glyph = ter == "block" ? "■" : ter == "full" ? "▩" : ter == "half" ? "▤"
                                 : ter == "hazard" ? "▲" : ter == "exit" ? "⇱" : ter == "zone" ? "◎" : "";
                    var u = UnitAt(b, x, y);
                    if (u != null)
                    {
                        glyph = (u.Side == "party" ? u.Name.Substring(0, 1) : u.Name.Substring(0, 1))
                              + (b.ActiveUnitId == u.Id ? "★" : "") + " " + (int)Math.Round(u.Hp);
                        col = u.Side == "party" ? (b.ActiveUnitId == u.Id ? new Color(0.35f, 0.75f, 0.45f) : new Color(0.22f, 0.45f, 0.30f))
                                                : (u.Alive ? new Color(0.62f, 0.25f, 0.25f) : new Color(0.25f, 0.15f, 0.15f));
                    }
                    int cx = x, cy = y;
                    var btn = ListBtn(_root, glyph, u == null || u.Side == "enemy", V(gx0 + cx * cw + 1f, gy0 + (sc.Height - 1 - cy) * ch + 1f), V(gx0 + (cx + 1) * cw - 1f, gy0 + (sc.Height - cy) * ch - 1f));
                    SetBtnColor(btn, col);
                    btn.onClick.AddListener(() => BattleCellClick(b, cx, cy));
                }

            // ---- units & order ----
            var side = PanelArea(0.615f, 0.30f, 0.97f, 0.865f, "BattleSide");
            var st = Txt(side, 17, TextAnchor.UpperLeft, TextColor);
            st.richText = true;
            FullRect(st.rectTransform);
            st.margin = new Vector4(10, 6, 10, 6);
            var sb = new StringBuilder();
            sb.Append("<color=#8FD694>" + T("ГРУППА", "PARTY") + "</color>\n");
            foreach (var u in b.Party) sb.Append(UnitLine(b, u));
            sb.Append("\n<color=#E0736B>" + T("ПРОТИВ", "ENEMIES") + "</color>\n");
            foreach (var u in b.Enemies) sb.Append(UnitLine(b, u));
            sb.Append("\n" + T("ПОРЯДОК", "ORDER") + ": ");
            for (int q = 0; q < b.Queue.Count; q++)
            {
                var qu = UnitById(b, b.Queue[q]);
                sb.Append(qu == null ? "?" : (qu.Side == "party" ? "·" : "") + (qu.Name.Substring(0, 1)) + (q == b.QueuePos ? "◀" : " "));
            }
            int lfrom = Math.Max(0, b.Log.Count - 6);
            sb.Append("\n");
            for (int i = lfrom; i < b.Log.Count; i++) sb.Append(b.Log[i]).Append('\n');
            st.text = sb.ToString();

            // ---- actions ----
            var ac = PanelArea(0.03f, 0.10f, 0.60f, 0.285f, "BattleActions");
            var at = Txt(ac, 16, TextAnchor.UpperCenter, Muted);
            Place(at.rectTransform, V(0.02f, 0.88f), V(0.98f, 0.99f));
            var au = UnitById(b, b.ActiveUnitId);
            at.text = au == null ? T("…", "…")
                : au.Name + " · " + T("ход", "act") + " — " + T("клетка: идти / враг: огонь", "tile: move · enemy: fire");
            float ax = 0.02f;
            BattleActBtn(ac, ref ax, T("ПРИЦЕЛ", "AIM"), au != null, () => b.ActAim(b.ActiveUnitId));
            BattleActBtn(ac, ref ax, T("ОБОРОНА", "GUARD"), au != null, () => b.ActGuard(b.ActiveUnitId));
            BattleActBtn(ac, ref ax, T("ВЕЩИ", "ITEMS"), au != null && au.Side == "party", () => { _attackMode = _attackMode == "fitems" ? null : "fitems"; Rebuild(); });
            BattleActBtn(ac, ref ax, T("ОТХОД", "RETREAT"), au != null && sc.AllowRetreat, () => b.AttemptRetreat());
            if (_attackMode == "fitems") BuildBattleItems(b);
            if (b.Status != "active")
            {
                var done = ListBtn(_root, T("ЗАВЕРШИТЬ БОЙ", "FINISH COMBAT"), true, V(0.62f, 0.02f), V(0.90f, 0.09f));
                done.onClick.AddListener(() =>
                {
                    var oc = FullCombatBridge.EnsureFinished(_rt);
                    _attackMode = null; _screen = "room";
                    if (oc != null) ShowResult(oc);
                    ExpeditionSession.Autosave();
                    Rebuild();
                });
            }
        }

        void BattleActBtn(GameObject panel, ref float x, string label, bool enabled, Action onClick)
        {
            float w = 0.185f;
            var btn = ListBtn(panel, label, enabled, V(x, 0.60f), V(x + w, 0.85f));
            x += w + 0.015f;
            btn.onClick.AddListener(() => { onClick?.Invoke(); AfterBattleAction(); });
        }

        void BuildBattleItems(Resonance.Combat.BattleState b)
        {
            var page = PanelArea(0.25f, 0.12f, 0.75f, 0.60f, "BattleItems");
            float y = 0.88f;
            foreach (var s in _rt.Inventory)
            {
                if (s.Def == null || !s.Def.UsableInCombat || y < 0.15f) continue;
                var btn = ListBtn(page, Exp.Loc(s.Def.NameRu, s.Def.NameEn) + " ×" + s.Count, true, V(0.05f, y - 0.12f), V(0.95f, y));
                y -= 0.14f;
                string iid = s.ItemId;
                btn.onClick.AddListener(() => { b.ActUseItem(b.ActiveUnitId, iid, b.ActiveUnitId); AfterBattleAction(); });
            }
        }

        void BattleCellClick(Resonance.Combat.BattleState b, int x, int y)
        {
            if (b.ActiveUnitId == null || b.Status != "active") return;
            var au = UnitById(b, b.ActiveUnitId);
            if (au == null || !au.Alive) return;
            var t = UnitAt(b, x, y);
            if (t != null && t.Side == "enemy" && t.Alive) b.ActAttack(au.Id, t.Id);
            else if (t == null) b.ActMove(au.Id, x, y);
            AfterBattleAction();
        }

        void AfterBattleAction()
        {
            var oc = FullCombatBridge.EnsureFinished(_rt);
            ExpeditionSession.Autosave();
            if (oc != null) { _attackMode = null; _screen = "room"; ShowResult(oc); }
            Rebuild();
        }

        string UnitLine(Resonance.Combat.BattleState b, Resonance.Combat.BattleUnit u)
        {
            string mark = b.ActiveUnitId == u.Id ? "<b>▶</b>" : u.Alive ? " " : "✕";
            string ap = u.Side == "party" && u.Alive ? " AP " + u.Ap + "/" + b.Sc.ApPerActivation : "";
            return mark + " " + u.Name + " " + (int)Math.Round(u.Hp) + "/" + (int)Math.Round(u.HpMax)
                 + (u.Down ? T(" выбыл", " down") : "") + (u.Guarding ? T(" щит", " guard") : "") + ap + "\n";
        }

        static Color TerrainTileColor(string ter)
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

        Resonance.Combat.BattleUnit UnitAt(Resonance.Combat.BattleState b, int x, int y)
        {
            foreach (var u in b.Units) if (u.Alive && u.X == x && u.Y == y) return u;
            return null;
        }

        Resonance.Combat.BattleUnit UnitById(Resonance.Combat.BattleState b, string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            foreach (var u in b.Units) if (u.Id == id) return u;
            return null;
        }

        void SetBtnColor(UnityEngine.UI.Button btn, Color c)
        {
            var ig = btn.image;
            if (ig != null) ig.color = c;
        }

        string ResultBlurb(CombatInstance c)
        {
            switch (c.Status)
            {
                case "victory": return T("Вы стояли над полем боя.", "You held the field.");
                case "negotiated": return T("Словами оказалось больше, чем кровью.", "Words outweighed blood.");
                case "retreat": return T("Вы ушли. Не все вопросы решаются ударами.", "You left. Not everything is settled by force.");
                case "stalemate": return T("Ничья: обе стороны устали.", "Stalemate: both sides are exhausted.");
                case "defeat": return T("Вас скрутили.", "You were overpowered.");
            }
            return "";
        }

        void BuildCombatItems(CombatInstance c)
        {
            var page = PanelArea(0.25f, 0.12f, 0.75f, 0.86f, "CombatItems");
            var t = Txt(page, 22, TextAnchor.UpperCenter, TextColor);
            Place(t.rectTransform, V(0.03f, 0.9f), V(0.97f, 0.99f));
            t.text = T("Что использовать?", "Use what?");
            float y = 0.87f;
            foreach (var s in _rt.Inventory)
            {
                if (s.Def == null || !s.Def.UsableInCombat || y < 0.15f) continue;
                var b = ListBtn(page, s.Def.Name + " x" + s.Count, true, V(0.03f, y - 0.06f), V(0.97f, y));
                string iid = s.ItemId;
                b.onClick.AddListener(() =>
                {
                    c.PlayerUseItem(string.IsNullOrEmpty(_pendingActor) || _pendingActor == "auto" ? FirstAliveParty(c) : _pendingActor, iid, null);
                    _attackMode = null;
                    ShowCombatResult(c);
                    Rebuild();
                });
                y -= 0.068f;
            }
            var back = ListBtn(page, T("Назад", "Back"), true, V(0.03f, 0.04f), V(0.97f, 0.11f));
            back.onClick.AddListener(() => { _attackMode = null; Rebuild(); });
        }

        void ShowCombatResult(CombatInstance c)
        {
            // fold latest combat log lines into the result panel
            var oc = new Outcome();
            int from = Math.Max(0, c.Log.Count - 4);
            for (int i = from; i < c.Log.Count; i++) oc.Toasts.Add(c.Log[i]);
            _result = oc;
            _resultShown = true;
            Rebuild();
        }

        string FirstAliveParty(CombatInstance c)
        {
            foreach (var u in c.Party) if (!u.Down) return u.Id;
            return null;
        }

        CombatUnit FirstAliveEnemy(CombatInstance c)
        {
            foreach (var u in c.Enemies) if (!u.Down) return u;
            return null;
        }

        GameObject UnitRow(GameObject parent, ref float y, CombatUnit u, Action onTarget, bool selected, Action onClick)
        {
            string nm = u.Ch != null ? T(u.Ch.Def != null ? u.Ch.Def.NameRu : u.Ch.Id, u.Ch.Def != null ? u.Ch.Def.NameEn : u.Ch.Id)
                                     : T(u.Ed != null ? u.Ed.NameRu : u.Id, u.Ed != null ? u.Ed.NameEn : u.Id);
            string label = (u.Down ? "<color=#666>" + nm + " (" + T("без сознания", "down") + ")</color>" : nm) +
                           "  " + (int)u.Hp + "/" + (int)u.HpMax;
            var b = ListBtn(parent, label, !u.Down || onTarget == null, V(0.03f, y - 0.085f), V(0.97f, y), selected);
            // hp bar
            var barBg = Img(b.gameObject, "HpBg", new Color32(40, 46, 58, 255));
            Place((RectTransform)barBg.transform, V(0.02f, 0.08f), V(0.98f, 0.2f));
            var bar = Img(barBg.gameObject, "Hp", u.Ch != null ? Good : Danger);
            FullRect((RectTransform)bar.transform);
            bar.rectTransform.anchorMax = new Vector2(Mathf.Clamp01((float)(u.Hp / Math.Max(1, u.HpMax))), 1);
            if (onTarget != null) b.onClick.AddListener(() => onTarget());
            else if (onClick != null) b.onClick.AddListener(() => onClick());
            y -= 0.095f;
            return b.gameObject;
        }

        void CombatBtn(GameObject parent, ref float y, string label, bool enabled, Action onClick)
        {
            var b = ListBtn(parent, label, enabled, V(0.05f, y - 0.07f), V(0.95f, y));
            b.onClick.AddListener(() => onClick());
            y -= 0.078f;
        }

        // ================= map =================

        void BuildMap()
        {
            var page = PanelArea(0.08f, 0.10f, 0.92f, 0.90f, "MapPage");
            var t = Txt(page, 26, TextAnchor.UpperCenter, TextColor);
            Place(t.rectTransform, V(0.02f, 0.9f), V(0.98f, 0.99f));
            t.fontStyle = FontStyles.Bold;
            t.text = T("КАРТА МАРШРУТА", "ROUTE MAP");

            // edges
            foreach (var n in _rt.Nodes)
                foreach (var e in n.Edges)
                {
                    var to = _rt.Find(e.To);
                    if (to == null) continue;
                    // only draw edges between two visible nodes, otherwise the line dangles into empty space
                    if (n.State == NodeState.Locked || to.State == NodeState.Locked) continue;
                    Line(page, "edge_" + n.Id + "_" + to.Id,
                        NodePos(n), NodePos(to), e.Blocked ? new Color32(232, 120, 110, 160) :
                        n.State == NodeState.Completed || n.State == NodeState.Visited ? new Color32(127, 209, 255, 200) : new Color32(127, 209, 255, 70));
                }

            foreach (var n in _rt.Nodes)
            {
                if (n.State == NodeState.Locked) continue;
                var pos = NodePos(n);
                string nm = n.Room?.Def?.NameRu ?? n.Id;
                Color32 col = n.Id == _rt.CurrentNodeId ? Accent :
                    n.State == NodeState.Completed ? Good :
                    n.Id == _rt.EndNodeId ? new Color32(232, 168, 124, 255) : Muted;
                var dot = Img(page, "node_" + n.Id, col);
                Place((RectTransform)dot.transform, pos - V(0.016f, 0.03f), pos + V(0.016f, 0.03f));
                var lbl = Txt(dot.gameObject, 15, TextAnchor.MiddleCenter, Bg);
                FullRect(lbl.rectTransform);
                lbl.text = n.Id == _rt.CurrentNodeId ? "★" : (n.State == NodeState.Completed ? "✓" : "•");
                var btn = dot.gameObject.AddComponent<Button>();
                var nameTxt = Txt(page, 14, TextAnchor.UpperCenter, col);
                Place(nameTxt.rectTransform, pos + V(-0.08f, -0.075f), pos + V(0.08f, -0.03f));
                nameTxt.text = T(nm, n.Id);
                string nid = n.Id;
                btn.onClick.AddListener(() =>
                {
                    if (nid == _rt.CurrentNodeId) { _screen = "room"; Rebuild(); return; }
                    var cur = _rt.Current;
                    var edge = cur != null ? cur.EdgeTo(nid) : null;
                    if (edge != null)
                    {
                        if (_rt.TryMove(nid, out Outcome oc)) { LogLine(T("Переход", "Move") + ": " + nm); ExpeditionSession.Autosave(); ShowResult(oc); _screen = "room"; Rebuild(); }
                    }
                });
            }
        }

        Vector2 NodePos(ExpNode n)
        {
            return V(0.06f + n.MapX * 0.88f, 0.35f + n.MapY * 0.5f);
        }

        void Line(RectTransform parent, string name, Vector2 a, Vector2 b, Color32 color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            Vector2 size = parent.rect.size;
            float dx = (b.x - a.x) * size.x, dy = (b.y - a.y) * size.y;
            float len = Mathf.Sqrt(dx * dx + dy * dy);
            rt.anchorMin = rt.anchorMax = new Vector2(a.x, a.y);
            rt.pivot = new Vector2(0, 0.5f);
            rt.sizeDelta = new Vector2(len, 3);
            rt.anchoredPosition = Vector2.zero;
            rt.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(dy, dx) * Mathf.Rad2Deg);
            go.AddComponent<Image>().color = color;
        }

        void Line(GameObject parent, string name, Vector2 a, Vector2 b, Color32 color)
            => Line((RectTransform)parent.transform, name, a, b, color);

        // ================= journal =================

        void BuildJournal()
        {
            var page = ScrollPage(T("ЖУРНАЛ ЭКСПЕДИЦИИ", "EXPEDITION JOURNAL"), out var content);
            float y = 0.99f;
            var cl = Txt(content, 20, TextAnchor.UpperLeft, Accent);
            Place(cl.rectTransform, V(0.01f, y - 0.04f), V(0.99f, y));
            cl.text = T("УЛИКИ", "CLUES");
            y -= 0.05f;
            if (_rt.Clues.Count == 0) { y = LineTxt(content, y, Muted, T("— пока нет —", "— none yet —")); }
            foreach (var c in _rt.Clues) y = LineTxt(content, y, TextColor, "• " + c);
            y -= 0.02f;
            var q = Txt(content, 20, TextAnchor.UpperLeft, Accent);
            Place(q.rectTransform, V(0.01f, y - 0.04f), V(0.99f, y));
            q.text = T("ЗАДАЧИ", "OBJECTIVES");
            y -= 0.05f;
            foreach (var kv in _rt.Quests)
            {
                string mark = kv.Value.State == "complete" ? "✔ " : kv.Value.State == "failed" ? "✘ " : "◦ ";
                Color32 col = kv.Value.State == "complete" ? Good : kv.Value.State == "failed" ? Danger : TextColor;
                y = LineTxt(content, y, col, mark + T(kv.Value.Def?.NameRu, kv.Value.Def?.NameEn ?? kv.Key) +
                    (kv.Value.Def != null ? " — " + T(kv.Value.Def.DescRu, kv.Value.Def.DescEn) : ""));
            }
            y -= 0.02f;
            var jl = Txt(content, 20, TextAnchor.UpperLeft, Accent);
            Place(jl.rectTransform, V(0.01f, y - 0.04f), V(0.99f, y));
            jl.text = T("ХРОНИКА", "CHRONICLE");
            y -= 0.05f;
            int from = Math.Max(0, _rt.Journal.Count - 40);
            for (int i = _rt.Journal.Count - 1; i >= from; i--)
            {
                var j = _rt.Journal[i];
                y = LineTxt(content, y, Muted, "[" + j.Turn + "] " + j.Title + (string.IsNullOrEmpty(j.Text) ? "" : ": " + j.Text));
            }
            FitContent(content, y);
        }

        float LineTxt(RectTransform parent, float y, Color32 col, string text)
        {
            var t = Txt(parent, 17, TextAnchor.UpperLeft, col);
            Place(t.rectTransform, V(0.01f, y - 0.055f), V(0.99f, y));
            t.text = text;
            return y - 0.06f;
        }

        // ================= inventory =================

        void BuildInventory()
        {
            var page = ScrollPage(T("ИНВЕНТАРЬ", "INVENTORY"), out var content);
            float y = 0.99f;
            if (_rt.Inventory.Count == 0) y = LineTxt(content, y, Muted, T("Пусто.", "Empty."));
            foreach (var s in _rt.Inventory)
            {
                if (s.Def == null) continue;
                var row = new GameObject("inv_" + s.ItemId, typeof(RectTransform));
                row.transform.SetParent(content, false);
                var rt = (RectTransform)row.transform;
                Place(rt, V(0.01f, y - 0.075f), V(0.99f, y));
                var ic = Img(row, "ic", Hex(s.Def.IconColor));
                Place((RectTransform)ic.transform, V(0.01f, 0.15f), V(0.06f, 0.85f));
                var icl = Txt(ic.gameObject, 20, TextAnchor.MiddleCenter, Bg);
                FullRect(icl.rectTransform);
                icl.text = s.Def.NameRu != null && s.Def.NameRu.Length > 0 ? FirstGlyph(s.Def.NameRu) : "?";
                var nm = Txt(row, 18, TextAnchor.MiddleLeft, TextColor);
                Place(nm.rectTransform, V(0.075f, 0.05f), V(0.55f, 0.95f));
                nm.text = s.Def.Name + " x" + s.Count + (s.UsesLeft > 0 ? " (" + s.UsesLeft + ")" : "");
                var ds = Txt(row, 14, TextAnchor.UpperLeft, Muted);
                Place(ds.rectTransform, V(0.56f, 0.05f), V(0.82f, 0.95f));
                ds.text = Exp.Loc(s.Def.DescRu, s.Def.DescEn);
                string iid = s.ItemId;
                if (s.Def.Category == "weapon" || s.Def.Category == "armor")
                {
                    var eq = ListBtn(row, T("НАДЕТЬ", "EQUIP"), true, V(0.83f, 0.1f), V(0.99f, 0.9f));
                    eq.onClick.AddListener(() => { _rt.Equip(_pendingActor ?? (_rt.BestActor()?.Id), iid); Rebuild(); });
                }
                else if (s.Def.UsableInExpedition && s.Def.UseEffects.Count > 0)
                {
                    var us = ListBtn(row, T("ИСПОЛЬЗ.", "USE"), _rt.Stage == ExpStage.Active, V(0.83f, 0.1f), V(0.99f, 0.9f));
                    us.onClick.AddListener(() => { ShowResult(_rt.UseItem(iid, _pendingActor, _selectedObject)); Rebuild(); });
                }
                y -= 0.082f;
            }
            FitContent(content, y);
        }

        static string FirstGlyph(string s)
        {
            if (string.IsNullOrEmpty(s)) return "?";
            return char.IsLetter(s[0]) ? s.Substring(0, 1).ToUpper(CultureInfo.InvariantCulture) : "?";
        }

        static Color32 Hex(string hex)
        {
            if (!string.IsNullOrEmpty(hex) && ColorUtility.TryParseHtmlString("#" + hex, out var c)) return c;
            return new Color32(127, 209, 255, 255);
        }

        // ================= party =================

        void BuildParty()
        {
            var page = ScrollPage(T("ГРУППА", "PARTY"), out var content);
            float y = 0.99f;
            foreach (var ch in _rt.Party)
            {
                var card = PanelArea2(content, V(0.01f, y - 0.19f), V(0.99f, y), "pc_" + ch.Id);
                var nm = Txt(card, 20, TextAnchor.UpperLeft, ch.IsAlive ? TextColor : Danger);
                Place(nm.rectTransform, V(0.02f, 0.78f), V(0.6f, 0.98f));
                nm.fontStyle = FontStyles.Bold;
                nm.text = T(ch.Def != null ? ch.Def.NameRu : ch.Id, ch.Def != null ? ch.Def.NameEn : ch.Id);
                var hp = Txt(card, 17, TextAnchor.UpperRight, ch.Hp / ch.HpMax > 0.35f ? Good : Danger);
                Place(hp.rectTransform, V(0.6f, 0.78f), V(0.98f, 0.98f));
                hp.text = (int)ch.Hp + "/" + (int)ch.HpMax;
                var barBg = Img(card, "hpbg", new Color32(40, 46, 58, 255));
                Place((RectTransform)barBg.transform, V(0.02f, 0.66f), V(0.98f, 0.75f));
                var barFill = Img(barBg.gameObject, "hp", ch.IsAlive ? Good : Danger);
                FullRect((RectTransform)barFill.transform);
                barFill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01((float)(ch.Hp / Math.Max(1, ch.HpMax))), 1);
                var st = Txt(card, 15, TextAnchor.UpperLeft, Muted);
                Place(st.rectTransform, V(0.02f, 0.30f), V(0.62f, 0.64f));
                var sb2 = new StringBuilder();
                foreach (var kv in ch.BaseStats)
                    sb2.Append(StatName(kv.Key)).Append(' ').Append((int)ch.Stat(kv.Key, _rt)).Append("  ");
                st.text = sb2.ToString();
                var statuses = Txt(card, 15, TextAnchor.UpperLeft, Danger);
                Place(statuses.rectTransform, V(0.02f, 0.12f), V(0.7f, 0.3f));
                var sb3 = new StringBuilder();
                foreach (var s in ch.Statuses)
                    sb3.Append(T(s.Def?.NameRu, s.Def?.NameEn ?? s.StatusId)).Append(s.RemainingUnits > 0 ? "(" + s.RemainingUnits + ")" : "").Append(", ");
                if (ch.WoundLevel != "none") sb3.Append(T("ранение: ", "wound: ")).Append(ch.WoundLevel);
                statuses.text = sb3.ToString();
                var w = Txt(card, 15, TextAnchor.UpperRight, Accent);
                Place(w.rectTransform, V(0.62f, 0.30f), V(0.98f, 0.64f));
                string wep = ch.WeaponId != null && _rt.Lib.Items.TryGetValue(ch.WeaponId, out var wi) ? wi.Name : T("без оружия", "unarmed");
                string ar = ch.ArmorId != null && _rt.Lib.Items.TryGetValue(ch.ArmorId, out var ai) ? ai.Name : "—";
                w.text = wep + "\n" + ar;
                w.alignment = TMPro.TextAlignmentOptions.MidlineRight;
                y -= 0.2f;
            }
            FitContent(content, y);
        }

        static string StatName(string s)
        {
            switch (s)
            {
                case "наблюдательность": return T("набл", "per");
                case "сила": return T("сила", "str");
                case "ловкость": return T("ловк", "agi");
                case "техника": return T("тех", "tec");
                case "воля": return T("воля", "wil");
                case "контакт": return T("контакт", "soc");
            }
            return s;
        }

        // ================= end screen =================

        void BuildEnd()
        {
            var page = PanelArea(0.18f, 0.12f, 0.82f, 0.86f, "End");
            bool win = _rt.Stage == ExpStage.Completed;
            var t = Txt(page, 34, TextAnchor.UpperCenter, win ? Good : Danger);
            Place(t.rectTransform, V(0.03f, 0.84f), V(0.97f, 0.97f));
            t.fontStyle = FontStyles.Bold;
            t.text = win ? T("ЭКСПЕДИЦИЯ ЗАВЕРШЕНА", "EXPEDITION COMPLETE") : T("ЭКСПЕДИЦИЯ ПРОВАЛЕНА", "EXPEDITION FAILED");
            var body = Txt(page, 19, TextAnchor.UpperLeft, TextColor);
            Place(body.rectTransform, V(0.05f, 0.30f), V(0.95f, 0.82f));
            var sb = new StringBuilder();
            sb.Append(Exp.Loc(_rt.ResultSummaryRu, _rt.ResultSummaryEn)).Append("\n\n");
            sb.Append(T("Время в пути: ", "Time on route: ")).Append(_rt.TimeUnits).Append('\n');
            sb.Append(T("Улик собрано: ", "Clues gathered: ")).Append(_rt.Clues.Count).Append('\n');
            foreach (var q in _rt.Quests.Values)
                sb.Append("• ").Append(T(q.Def?.NameRu, q.Def?.NameEn ?? q.QuestId)).Append(": ")
                  .Append(q.State == "complete" ? T("выполнено", "done") : q.State == "failed" ? T("сорвано", "failed") : T("не завершено", "open")).Append('\n');
            if (_rt.NovelReturnFlags.Count > 0)
            {
                sb.Append('\n').Append(T("Передаётся в новеллу:", "Returned to the novel:")).Append('\n');
                foreach (var kv in _rt.NovelReturnFlags) sb.Append("  ").Append(kv.Key).Append(" = ").Append(kv.Value).Append('\n');
            }
            body.text = sb.ToString();

            var back = ListBtn(page, T("ВЕРНУТЬСЯ К НОВЕЛЛЕ", "RETURN TO THE STORY"), true, V(0.25f, 0.06f), V(0.75f, 0.16f));
            back.onClick.AddListener(() =>
            {
                ExpeditionSession.FinishToNovel(_novel, win);
                Close();
                if (_novel != null) _novel.CompleteGameplay();
                var b = ScenarioBootstrap.Instance;
                if (b != null && b.View != null) b.View.enabled = true;
            });
        }

        public void Close()
        {
            gameObject.SetActive(false);
            var b = ScenarioBootstrap.Instance;
            if (b != null && b.View != null) b.View.enabled = true;
        }

        // ================= result panel =================

        void ShowResult(Outcome oc)
        {
            if (oc == null) return;
            _result = oc;
            _resultShown = oc.Any;
            foreach (var s in oc.Toasts) LogLine(s);
        }

        void BuildResultPanel()
        {
            var dim = Img(_root, "ResDim", new Color32(6, 8, 12, 160));
            FullRect((RectTransform)dim.transform);
            var page = PanelArea(0.22f, 0.22f, 0.78f, 0.72f, "Result");
            var t = Txt(page, 22, TextAnchor.UpperLeft, TextColor);
            Place(t.rectTransform, V(0.04f, 0.45f), V(0.96f, 0.95f));
            var sb = new StringBuilder();
            if (_result.Check != null && _result.Check.Performed)
            {
                var r = _result.Check;
                string verdict = r.Critical ? T("ПРОВАЛ", "CRITICAL FAILURE") : r.Success ? T("УСПЕХ", "SUCCESS") : r.Partial ? T("ЧАСТИЧНО", "PARTIAL") : T("НЕ ВЫШЛО", "FAILURE");
                Color32 col = r.Success ? Good : r.Partial ? Accent : Danger;
                t.color = col;
                t.text = verdict + "\n";
                t.fontSize = 30;
                t.fontStyle = FontStyles.Bold;
                sb.Append(T("Бросок: ", "Roll: ")).Append(r.Die).Append(" + ").Append(T("характеристика", "stat")).Append(' ').Append(r.StatBonus);
                foreach (var m in r.ModLines) sb.Append(" + ").Append(m);
                sb.Append(" = ").Append(r.Total).Append(" / ").Append(r.Target).Append('\n');
            }
            else
            {
                t.text = T("ИТОГ", "RESULT") + "\n";
                t.fontSize = 26;
                t.fontStyle = FontStyles.Bold;
                t.color = Accent;
            }
            if (!string.IsNullOrEmpty(_result.Ru) || !string.IsNullOrEmpty(_result.En))
                sb.Append(Exp.Loc(_result.Ru, _result.En)).Append('\n');
            foreach (var s in _result.Toasts) sb.Append(s).Append('\n');
            foreach (var s in _result.Clues) sb.Append(T("Улика: ", "Clue: ")).Append(s).Append('\n');
            var body = Txt(page, 19, TextAnchor.UpperLeft, TextColor);
            Place(body.rectTransform, V(0.04f, 0.16f), V(0.96f, 0.44f));
            body.text = sb.ToString();
            var ok = ListBtn(page, T("ДАЛЬШЕ", "CONTINUE"), true, V(0.3f, 0.03f), V(0.7f, 0.12f));
            ok.onClick.AddListener(() => { _resultShown = false; _result = null; Rebuild(); });
        }

        void LogLine(string s)
        {
            if (string.IsNullOrEmpty(s)) return;
            _log.Add("[" + _rt?.TimeUnits + "] " + s);
            if (_log.Count > 60) _log.RemoveAt(0);
        }

        // ================= ui primitives =================

        static Vector2 V(float x, float y) => new Vector2(x, y);

        static void FullRect(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
        }

        static void Place(RectTransform rt, Vector2 a, Vector2 b)
        {
            rt.anchorMin = a; rt.anchorMax = b;
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
        }

        static string T(string ru, string en) => ScenarioSettings.T(ru, en);

        static TMPro.TextAlignmentOptions Align(TextAnchor a)
        {
            switch (a)
            {
                case TextAnchor.UpperLeft: return TMPro.TextAlignmentOptions.TopLeft;
                case TextAnchor.UpperCenter: return TMPro.TextAlignmentOptions.Top;
                case TextAnchor.UpperRight: return TMPro.TextAlignmentOptions.TopRight;
                case TextAnchor.MiddleLeft: return TMPro.TextAlignmentOptions.MidlineLeft;
                case TextAnchor.MiddleCenter: return TMPro.TextAlignmentOptions.Midline;
                case TextAnchor.MiddleRight: return TMPro.TextAlignmentOptions.MidlineRight;
                case TextAnchor.LowerLeft: return TMPro.TextAlignmentOptions.BottomLeft;
                case TextAnchor.LowerCenter: return TMPro.TextAlignmentOptions.Bottom;
                case TextAnchor.LowerRight: return TMPro.TextAlignmentOptions.BottomRight;
            }
            return TMPro.TextAlignmentOptions.TopLeft;
        }

        Image Img(RectTransform parent, string name, Color32 color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var im = go.AddComponent<Image>();
            im.color = color;
            im.sprite = null;
            return im;
        }

        Image Img(GameObject parent, string name, Color32 color)
            => Img((RectTransform)parent.transform, name, color);

        TMP_Text Txt(RectTransform parent, int size, TextAnchor anchor, Color32 color, int maxLines = 0)
        {
            var go = new GameObject("txt", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<TextMeshProUGUI>();
            t.fontSize = size;
            t.alignment = Align(anchor);
            t.color = color;
            if (_font != null) t.font = _font;
            t.textWrappingMode = TMPro.TextWrappingModes.Normal;
            t.overflowMode = TextOverflowModes.Ellipsis;
            t.margin = new Vector4(10, 6, 10, 6);
            if (maxLines > 0) t.enableAutoSizing = false;
            return t;
        }

        TMP_Text Txt(GameObject parent, int size, TextAnchor anchor, Color32 color, int maxLines = 0)
            => Txt((RectTransform)parent.transform, size, anchor, color, maxLines);

        GameObject PanelArea(float x0, float y0, float x1, float y1, string name)
        {
            var p = Img(_root, name, Panel);
            Place((RectTransform)p.transform, V(x0, y0), V(x1, y1));
            return p.gameObject;
        }

        GameObject PanelArea2(RectTransform parent, Vector2 a, Vector2 b, string name)
        {
            var p = Img(parent, name, Panel2);
            Place((RectTransform)p.transform, a, b);
            return p.gameObject;
        }

        ScrollRect ScrollPage(string title, out RectTransform content)
        {
            var page = PanelArea(0.1f, 0.1f, 0.9f, 0.9f, "Page");
            var cap = Txt(page, 26, TextAnchor.MiddleCenter, TextColor);
            Place(cap.rectTransform, V(0.02f, 0.91f), V(0.98f, 0.99f));
            cap.fontStyle = FontStyles.Bold;
            cap.text = title;
            var area = new GameObject("area", typeof(RectTransform));
            area.transform.SetParent(page.transform as RectTransform, false);
            Place((RectTransform)area.transform, V(0.02f, 0.04f), V(0.98f, 0.9f));
            var sv = area.AddComponent<ScrollRect>();
            var maskGo = new GameObject("viewport", typeof(RectTransform));
            maskGo.transform.SetParent(area.transform, false);
            FullRect((RectTransform)maskGo.transform);
            maskGo.AddComponent<RectMask2D>();
            var cg = new GameObject("content", typeof(RectTransform));
            cg.transform.SetParent(maskGo.transform, false);
            content = (RectTransform)cg.transform;
            content.anchorMin = new Vector2(0, 1); content.anchorMax = new Vector2(1, 1);
            content.pivot = new Vector2(0.5f, 1);
            content.sizeDelta = new Vector2(0, 1200);
            sv.viewport = (RectTransform)maskGo.transform;
            sv.content = content;
            sv.horizontal = false;
            sv.movementType = ScrollRect.MovementType.Clamped;
            return sv;
        }

        static void FitContent(RectTransform content, float usedTop)
        {
            // content height = distance scrolled from the top
            float h = (1f - usedTop) * 1600f;
            content.sizeDelta = new Vector2(0, Math.Max(600, h));
        }

        Button ButtonIn(RectTransform parent, string label, int size, Vector2 a, Vector2 b, bool active, Color32? overrideColor)
        {
            if (label == null) label = "?";
            // Project convention (as in VnUi): one Graphic per GameObject — text is a CHILD object.
            var go = new GameObject("btn_" + label, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            Place((RectTransform)go.transform, a, b);
            var im = go.AddComponent<Image>();
            im.color = active ? Panel2 : new Color32(20, 25, 33, 220);
            var btn = go.AddComponent<Button>();
            btn.targetGraphic = im;
            var colors = btn.colors;
            colors.highlightedColor = new Color(1.25f, 1.25f, 1.25f, 1);
            colors.pressedColor = new Color(0.7f, 0.7f, 0.7f, 1);
            colors.disabledColor = new Color(0.45f, 0.45f, 0.45f, 0.6f);
            btn.colors = colors;
            var t = Txt((RectTransform)go.transform, size, TextAnchor.MiddleCenter,
                        overrideColor ?? (active ? Accent : TextColor));
            t.raycastTarget = false;
            t.margin = new Vector4(6, 2, 6, 2);
            t.text = label;
            return btn;
        }

        Button ListBtn(RectTransform parent, string label, bool enabled, Vector2 a, Vector2 b, bool selected = false)
        {
            var btn = ButtonIn(parent, label, 17, a, b, selected, null);
            btn.interactable = enabled;
            var im = btn.targetGraphic as Image;
            if (im != null && selected) im.color = new Color32(30, 42, 56, 255);
            return btn;
        }

        Button ListBtn(GameObject parent, string label, bool enabled, Vector2 a, Vector2 b, bool selected = false)
            => ListBtn((RectTransform)parent.transform, label, enabled, a, b, selected);

        Button MiniBtn(GameObject parent, string label, Vector2 a, Vector2 b, bool selected)
        {
            var btn = ButtonIn((RectTransform)parent.transform, label, 15, a, b, selected, null);
            return btn;
        }
    }
}
