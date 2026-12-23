using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Resonance.Scenario;
using Resonance.Combat;
using Resonance.Art;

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
        // §6: все цвета из единой палитры Signalis (UiPalette), никаких хардкоженых оттенков.
        static readonly Color Bg       = UiPalette.Bg;
        static readonly Color Panel    = UiPalette.Panel;
        static readonly Color Panel2   = new Color(UiPalette.Panel.r, UiPalette.Panel.g, UiPalette.Panel.b, 0.95f);
        static readonly Color Accent   = UiPalette.Accent;        // приглушённый бордовый (был старый голубой)
        static readonly Color TextColor = UiPalette.Text;
        static readonly Color Muted    = UiPalette.TextDim;
        static readonly Color Danger   = UiPalette.Danger;
        static readonly Color Good     = UiPalette.Ok;
        static readonly Color Steel    = UiPalette.Steel;
        static readonly Color AllyPick = UiPalette.AllyPick;

        Canvas _canvas;
        RectTransform _root;
        TMP_FontAsset _font;
        ExpeditionRuntime _rt;
        VnRuntime _novel;
        string _screen = "map";             // §3.1: map is the main screen; room is a window state
        string _selectedObject;
        string _pendingActor;               // for item use / attack
        string _equipPick;                  // item id whose "НАДЕТЬ" actor picker is open (§2.3)
        string _usePick;                    // item id whose "ИСПОЛЬЗ." target picker is open (user 07.12)
        string _popupMode;                  // null | "equip" | "use" — separate modal popup (§3.3)
        string _selectedChar;               // выбранный персонаж на экране ГРУППА (§3.4)
        string _attackMode;                 // itemId/unit targeted
        bool _arrivePrompt;                 // §3.4: on arrival offer to inspect the room
        UnityEngine.CanvasGroup _fade;      // §3.3: fade between nodes
        bool _inTransition;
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
            _screen = "map";
            _arrivePrompt = true;   // §3.4: arrival offers to inspect the room
            _selectedObject = null;
            _result = null;
            _log.Clear();
            gameObject.SetActive(true);
            Rebuild();
            Resonance.Scenario.VnPerf.MarkOnce("exp_first_rebuild");
        }

        // ================= main loop =================

        void Update()
        {
            if (_rt == null || !gameObject.activeSelf) return;
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb == null) return;
            if (kb.escapeKey.wasPressedThisFrame)
            {
                // §3.7: during an event/encounter Esc neither navigates nor skips the popup;
                // a plain result panel closes with Esc, otherwise Esc returns to the map.
                if (_inTransition) { }
                else if (_resultShown) { _resultShown = false; _result = null; Rebuild(); }
                else if (_rt.Stage == ExpStage.Event || _rt.Stage == ExpStage.Encounter) { }
                else if (_screen == "room" || _screen == "journal" || _screen == "inventory" || _screen == "party")
                { _screen = "map"; Rebuild(); }
            }
            if (kb.mKey.wasPressedThisFrame && !NavLocked() && _rt.Stage == ExpStage.Active)
            { _screen = _screen == "map" ? "room" : "map"; Rebuild(); }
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

        // §3.7: while an event/encounter popup or a result panel is on screen, or a node
        // transition is running, every navigation control must be inert.
        bool NavLocked()
        {
            return _rt == null || _inTransition || _resultShown ||
                _rt.Stage == ExpStage.Event || _rt.Stage == ExpStage.Encounter ||
                _rt.Stage == ExpStage.Completed || _rt.Stage == ExpStage.Failed;
        }

        // §3.3: fade the whole layer out, swap the screen, fade back in.
        void TransitionThen(Action after)
        {
            var grp = gameObject.GetComponent<CanvasGroup>();
            if (grp == null) grp = gameObject.AddComponent<CanvasGroup>();
            _fade = grp;
            _inTransition = true;
            StopAllCoroutines();
            StartCoroutine(FadeInOut(after));
        }

        System.Collections.IEnumerator FadeInOut(Action after)
        {
            _fade.interactable = false;
            float t = 0f;
            while (t < 0.18f) { t += Time.unscaledDeltaTime; _fade.alpha = Mathf.Clamp01(1f - t / 0.18f); yield return null; }
            _fade.alpha = 0f;
            after?.Invoke();
            Rebuild();
            t = 0f;
            while (t < 0.22f) { t += Time.unscaledDeltaTime; _fade.alpha = Mathf.Clamp01(t / 0.22f); yield return null; }
            _fade.alpha = 1f;
            _fade.interactable = true;
            _inTransition = false;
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
            else if (_screen == "combat" && _rt.Stage != ExpStage.Combat) _screen = "map";
            switch (_screen)
            {
                case "room": BuildRoom(); break;
                case "map": BuildMap(); break;
                case "journal": BuildJournal(); break;
                case "inventory": BuildInventory(); break;
                case "party": BuildParty(); break;
                case "combat": BuildCombat(); break;
                case "end": BuildEnd(); break;
                default: BuildMap(); break;
            }
            BuildTopBar();
            // §3.1/§3.7: event/encounter overlays are built after the top bar (and after
            // whatever screen was underneath) so their dim covers the entire UI.
            if (_rt.Stage == ExpStage.Event) BuildEventOverlay();
            else if (_rt.Stage == ExpStage.Encounter) BuildEncounterOverlay();
            if (_resultShown && _result != null) BuildResultPanel();
            else if (_popupMode != null) BuildPopup();
            BuildMainMenuButton();
        }

        // ================= top bar / status =================

        void BuildTopBar()
        {
            var bar = PanelArea(0.0f, 0.925f, 1.0f, 1.0f, "TopBar");
            var barImage = bar.GetComponent<Image>();
            barImage.sprite = UiArt.Get("PANEL_CONTENT_HORIZONTAL_SPLIT_FRAME");
            barImage.type = Image.Type.Sliced;
            var t = Txt(bar, 26, TextAnchor.MiddleLeft, TextColor);
            Place(t.rectTransform, V(0.01f, 0.1f), V(0.45f, 0.9f));
            t.fontStyle = FontStyles.Bold;
            t.text = T(_rt.Cfg.NameRu, _rt.Cfg.NameEn);
            var st = Txt(bar, 16, TextAnchor.MiddleRight, Muted);
            Place(st.rectTransform, V(0.42f, 0.1f), V(0.625f, 0.9f));
            st.text = T("ВРЕМЯ " + _rt.TimeUnits, "TIME " + _rt.TimeUnits) + "   " +
                      T("ШУМ " + _rt.Noise, "NOISE " + _rt.Noise) + "   " +
                      T("ТРЕВОГА " + _rt.Alert, "ALERT " + _rt.Alert);
            // user 07.12: no hard time limit — the "/ budget" tail is gone

            float x = 0.63f;
            // §3.1: no КОМНАТА/КАРТА tabs — the map is the main screen and the room is opened
            // from the map (arrival prompt or click on the current node).
            // user 07.12: «КАРТА» is an explicit back button — journal/вещи/группа no longer
            // need Esc to leave.
            NavBtn(ref x, T("◂ КАРТА", "◂ MAP"), "map");
            NavBtn(ref x, T("ЖУРНАЛ", "JOURNAL"), "journal");
            NavBtn(ref x, T("ВЕЩИ", "ITEMS"), "inventory");
            NavBtn(ref x, T("ГРУППА", "PARTY"), "party");
            if (_rt.Stage == ExpStage.Active)
                ActionBtn(bar, ref x, T("СОХРАНИТЬ", "SAVE"), !NavLocked(), () =>
                {
                    ExpeditionSession.Autosave();
                    LogLine(T("Экспедиция сохранена (автослот).", "Expedition saved (autoslot)."));
                    Rebuild();
                });
            // §3.8: «УЙТИ» removed — the run completes only at the final node
            // (RequestEvacuate stays on the runtime for tests/dev, not as a player button).
        }

        void NavBtn(ref float x, string label, string screen)
        {
            bool locked = NavLocked() || _rt.Stage == ExpStage.Combat;
            var b = ButtonIn(_root, label, 16, V(x, 0.935f), V(x + 0.05f, 0.985f), _screen == screen, locked ? new Color(1, 1, 1, 0.35f) : null);
            b.interactable = !locked;
            string target = screen;
            b.onClick.AddListener(() => { _screen = target; Rebuild(); });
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
            else raw.color = new Color(0.07f, 0.09f, 0.13f, 1f);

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
                    // §3.6: a one-shot object whose interactions are all spent no longer looks interactive
                    bool spent = SpentObject(o);
                    float x0 = 0.01f + o.X * 0.65f, y0 = 0.30f + o.Y * 0.615f;
                    float x1 = x0 + Math.Max(0.05f, o.W) * 0.65f, y1 = Math.Min(0.915f, y0 + Math.Max(0.06f, o.H) * 0.615f);
                    var marker = Img(_root, "Mark_" + o.InstanceId, Color.white);
                    var markerImage = marker.GetComponent<Image>();
                    markerImage.sprite = spent ? null : UiArt.Get("ROOM_INTERACTION_MARKER");
                    markerImage.type = Image.Type.Simple;
                    markerImage.preserveAspect = true;
                    markerImage.color = spent ? new Color(1f, 1f, 1f, 0f) : Color.white;
                    Place((RectTransform)marker.transform, V(x0, y0), V(x1, y1));
                    var hit = marker.gameObject.AddComponent<Button>();
                    string iid = o.InstanceId;
                    hit.onClick.AddListener(() => { _selectedObject = iid; Rebuild(); });
                    if (_selectedObject == o.InstanceId)
                    {
                        var selection = Img(marker.gameObject, "SelectionFrame", Color.white);
                        selection.sprite = UiArt.Get("ROOM_OBJECT_SELECTION_FRAME");
                        selection.preserveAspect = true;
                        selection.raycastTarget = false;
                        FullRect(selection.rectTransform);
                    }
                    var lbl = Txt(marker.gameObject, 11, TextAnchor.MiddleCenter,
                        spent ? new Color(0.55f, 0.58f, 0.62f, 0.85f) : _selectedObject == iid ? Accent : TextColor);
                    Place(lbl.rectTransform, V(0.04f, 0.02f), V(0.96f, 0.30f));
                    lbl.fontStyle = FontStyles.Bold;
                    lbl.text = o.Def != null ? (o.Def.IconLetter ?? o.Def.NameRu) : iid;
                }

            // right column: shown only for the object the player actually selected (§3.5)
            var side = PanelArea(0.675f, 0.30f, 0.99f, 0.915f, "Side");
            var sideTitle = Txt(side, 22, TextAnchor.UpperLeft, TextColor);
            Place(sideTitle.rectTransform, V(0.03f, 0.88f), V(0.97f, 0.98f));
            sideTitle.fontStyle = FontStyles.Bold;

            var obj = node.Room?.Find(_selectedObject);
            if (obj != null && !_rt.ObjectVisible(obj)) obj = null;
            if (obj?.Def != null)
            {
                sideTitle.text = obj.Def.Name;
                var od = Txt(side, 17, TextAnchor.UpperLeft, Muted);
                Place(od.rectTransform, V(0.03f, 0.66f), V(0.97f, 0.775f));
                od.text = Exp.Loc(obj.Def.DescRu, obj.Def.DescEn);
                od.textWrappingMode = TMPro.TextWrappingModes.Normal;
                float y = 0.645f;
                foreach (var info in _rt.Interactions(obj.InstanceId, _pendingActor))
                {
                    if (y < 0.415f) break;
                    string label = info.Def.Name + (info.Preview != null ? "  [" + info.Preview + "]" : "");
                    var b = ListBtn(side, label, info.Enabled, V(0.03f, y - 0.055f), V(0.97f, y));
                    string oid = obj.InstanceId, iid = info.Def.Id;
                    if (!info.Enabled)
                    {
                        // §3.5: the real reason, not just a lock icon
                        var r = Txt(b.gameObject, 12, TextAnchor.MiddleRight, Muted);
                        r.text = info.DisabledReason ?? "";
                        // ScenarioArial SDF does not contain U+2026; Ellipsis makes TMP emit a
                        // warning every rebuild and silently falls back to Truncate anyway.
                        r.overflowMode = TMPro.TextOverflowModes.Truncate;
                        Place(r.rectTransform, V(0.45f, 0f), V(0.98f, 1f));
                    }
                    b.onClick.AddListener(() => { ShowResult(_rt.DoInteraction(oid, iid, _pendingActor)); Rebuild(); });
                    y -= 0.062f;
                }
            }
            else
            {
                sideTitle.text = T("Объект не выбран", "No object selected");
                var hint = Txt(side, 17, TextAnchor.UpperLeft, Muted);
                Place(hint.rectTransform, V(0.03f, 0.40f), V(0.97f, 0.775f));
                hint.text = T("Кликните подсвеченный объект на изображении — его действия появятся здесь.\n\n" +
                              "Героя, который действует, можно выбрать до или после выбора действия — в любой последовательности.",
                              "Click a highlighted object in the picture — its actions appear here.\n\n" +
                              "The acting character can be picked before or after the action — in any order.");
                hint.textWrappingMode = TMPro.TextWrappingModes.Normal;
            }

            // room-wide action + actor selector: available without selecting an object (§3.5)
            {
                // v2 §11: the button only mirrors what the Runtime already enforces
                bool searchedNow = _rt.Current != null && _rt.Current.Room != null && _rt.Current.Room.Searched;
                var b = ListBtn(side, searchedNow ? T("Помещение осмотрено", "Room searched") : T("Осмотреть помещение", "Search the room"),
                    _rt.Stage == ExpStage.Active && !searchedNow, V(0.03f, 0.285f), V(0.97f, 0.34f));
                var searchLabel = b.GetComponentInChildren<TMP_Text>();
                if (searchLabel != null) Place(searchLabel.rectTransform, V(0.16f, 0f), V(0.98f, 1f));
                var searchGlyph = Img(b.gameObject, "SearchGlyph", Color.white);
                searchGlyph.sprite = UiArt.Get("ROOM_SEARCH_RETICLE");
                searchGlyph.preserveAspect = true;
                searchGlyph.raycastTarget = false;
                Place(searchGlyph.rectTransform, V(0.03f, 0.08f), V(0.14f, 0.92f));
                b.onClick.AddListener(() => { ShowResult(_rt.SearchRoom(_pendingActor)); Rebuild(); });
            }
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

            // §3.1: the old bottom «МАРШРУТ» exits panel is gone — the map is the only move UI.
            // §3.4: the room is a separate window state; this closes it back to the map.
            var leave = ListBtn(_root, T("Выйти из комнаты", "Leave the room"), true, V(0.01f, 0.05f), V(0.24f, 0.20f));
            var leaveLabel = leave.GetComponentInChildren<TMP_Text>();
            if (leaveLabel != null) Place(leaveLabel.rectTransform, V(0.20f, 0f), V(0.98f, 1f));
            var exitGlyph = Img(leave.gameObject, "ExitGlyph", Color.white);
            exitGlyph.sprite = UiArt.Get("ROOM_EXIT_MARKER");
            exitGlyph.preserveAspect = true;
            exitGlyph.raycastTarget = false;
            Place(exitGlyph.rectTransform, V(0.04f, 0.12f), V(0.18f, 0.88f));
            leave.onClick.AddListener(() => { _screen = "map"; _arrivePrompt = false; Rebuild(); });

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

        // §3.6: object is visually spent when every interaction on it is one-shot and already done,
        // or its use budget is exhausted — the marker then stops glowing.
        bool SpentObject(ExpObjectInstance o)
        {
            var def = o?.Def;
            if (def == null || def.Interactions == null || def.Interactions.Count == 0) return false;
            foreach (var i in def.Interactions)
            {
                bool done = !i.Repeatable && o.InteractionsDone != null && o.InteractionsDone.Contains(i.Id);
                int u = 0;
                bool usedUp = i.MaxUses > 0 && o.Counter != null && o.Counter.TryGetValue(i.Id, out u) && u >= i.MaxUses;
                if (!(done || usedUp)) return false;
            }
            return true;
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
            var dim = Img(_root, "EventDim", new Color(0.02f, 0.03f, 0.05f, 0.82f));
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
            // §3.7 handled by Rebuild: the overlay stays until the choice resolves the event.
            ShowResult(_rt.ChooseEventOption(cid, _pendingActor));
            Rebuild();
        }

        void BuildEncounterOverlay()
        {
            var enc = _rt.ActiveEncounter();
            if (enc == null) return;
            var dim = Img(_root, "EncDim", new Color(0.02f, 0.03f, 0.05f, 0.82f));
            FullRect((RectTransform)dim.transform);
            // §3.7: the dim swallows background clicks — the map under the popup is inert
            dim.gameObject.AddComponent<Button>().onClick.AddListener(() => { });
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
            if (oc.StartedCombat) { _screen = "combat"; }
            Rebuild();
        }

        // ================= combat =================

        void BuildCombat()
        {
            if (_rt.FullBattle != null) { BuildFullBattle(); return; }
            var c = _rt.GetOrCreateCombat();
            var dim = Img(_root, "CombatDim", new Color(0.03f, 0.04f, 0.05f, 0.92f));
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

        // ---------- full tactical COMBAT v2 — shared screen (BattleViewController) ----------

        Resonance.Combat.BattleViewController _battleVC;

        void BuildFullBattle()
        {
            if (_battleVC == null) _battleVC = new Resonance.Combat.BattleViewController();
            if (!_battleVC.IsOpen)
            {
                _battleVC.OnAction = ExpeditionSession.Autosave;   // mid-battle durability, same as before v2
                _battleVC.Open(_root.transform, _font, OnBattleFinished, _rt);
            }
            else
                _battleVC.Rebuild();
        }

        void OnBattleFinished()
        {
            // the controller closed itself; route the outcome back through the bridge
            _battleVC = null;
            _attackMode = null;
            _screen = "room";
            var oc = FullCombatBridge.EnsureFinished(_rt);
            if (oc != null) ShowResult(oc);
            ExpeditionSession.Autosave();
            Rebuild();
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
            var barBg = Img(b.gameObject, "HpBg", UiPalette.Line);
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
            var page = PanelArea(0.02f, 0.10f, 0.48f, 0.90f, "MapPage");
            // Low-contrast industrial terrain texture under the live, data-driven route graph.
            // Nodes, directed edges, labels and all click handlers remain generated by the runtime.
            var terrain = Img(page, "MapTerrain", Color.white);
            Place(terrain.rectTransform, V(0.015f, 0.025f), V(0.985f, 0.89f));
            terrain.sprite = UiArt.Get("UI_MAP_BACKGROUND");
            terrain.type = Image.Type.Simple;
            terrain.preserveAspect = false;
            terrain.raycastTarget = false;
            terrain.transform.SetAsFirstSibling();

            var t = Txt(page, 26, TextAnchor.UpperCenter, TextColor);
            Place(t.rectTransform, V(0.02f, 0.9f), V(0.98f, 0.99f));
            t.fontStyle = FontStyles.Bold;
            t.text = T("КАРТА МАРШРУТА", "ROUTE MAP");

            // edges — §3.3: the route is directed, so every edge gets a chevron pointing at its target
            foreach (var n in _rt.Nodes)
                foreach (var e in n.Edges)
                {
                    var to = _rt.Find(e.To);
                    if (to == null) continue;
                    // only draw edges between two visible nodes, otherwise the line dangles into empty space
                    if (n.State == NodeState.Locked || to.State == NodeState.Locked) continue;
                    var pa = NodePos(n); var pb = NodePos(to);
                    Color ec = e.Blocked ? new Color(UiPalette.Danger.r, UiPalette.Danger.g, UiPalette.Danger.b, 0.63f) :
                        n.State == NodeState.Completed || n.State == NodeState.Visited ? new Color(UiPalette.AllyPick.r, UiPalette.AllyPick.g, UiPalette.AllyPick.b, 0.78f) : new Color(UiPalette.AllyPick.r, UiPalette.AllyPick.g, UiPalette.AllyPick.b, 0.27f);
                    Line(page, "edge_" + n.Id + "_" + to.Id, pa, pb, ec);
                    Chevron(page, pa, pb, ec);
                }

                foreach (var n in _rt.Nodes)
            {
                if (n.State == NodeState.Locked) continue;
                var pos = NodePos(n);
                string nm = n.Room?.Def?.NameRu ?? n.Id;
                Color32 col = n.Id == _rt.CurrentNodeId ? Accent :
                    n.State == NodeState.Completed ? Good :
                    n.Id == _rt.EndNodeId ? new Color(0.91f, 0.66f, 0.49f, 1f) : Muted;
                var dot = Img(page, "node_" + n.Id, Color.white);
                var dotImage = dot.GetComponent<Image>();
                string markerKey = n.Id == _rt.CurrentNodeId ? "MAP_CURRENT_LOCATION" :
                    n.Type == NodeType.Encounter || n.Type == NodeType.Hazard || n.State == NodeState.Blocked ? "MAP_NODE_DANGER" :
                    n.Edges.Count > 1 ? "MAP_ROUTE_BRANCH_NODE" :
                    n.State == NodeState.Completed || n.State == NodeState.Visited ? "MAP_NODE_VISITED" :
                    n.State == NodeState.Available ? "MAP_NODE_ACTIVE" : "MAP_NODE_UNVISITED";
                dotImage.sprite = UiArt.Get(markerKey);
                dotImage.type = Image.Type.Simple;
                dotImage.preserveAspect = true;
                dotImage.color = Color.white;
                Place((RectTransform)dot.transform, pos - V(0.027f, 0.045f), pos + V(0.027f, 0.045f));
                var btn = dot.gameObject.AddComponent<Button>();
                var nameTxt = Txt(page, 14, TextAnchor.UpperCenter, col);
                Place(nameTxt.rectTransform, pos + V(-0.08f, -0.075f), pos + V(0.08f, -0.03f));
                nameTxt.text = T(nm, n.Id);
                string nid = n.Id;
                btn.onClick.AddListener(() =>
                {
                    if (NavLocked()) return;
                    if (nid == _rt.CurrentNodeId) { _screen = "room"; _arrivePrompt = false; Rebuild(); return; }
                    var cur = _rt.Current;
                    var edge = cur != null ? cur.EdgeTo(nid) : null;
                    if (edge == null)
                    {
                        // §3.2/§3.3: no direct edge — say so instead of silently ignoring the click
                        var oc0 = new Outcome();
                        oc0.Toasts.Add(T("Прямого перехода нет: идите по стрелкам маршрута. Обратно можно только по разрешённым автором дорогам.",
                                         "No direct edge: follow the route arrows. Backtracking exists only where the author allowed it."));
                        ShowResult(oc0); Rebuild(); return;
                    }
                    Outcome oc;
                    if (!_rt.TryMove(nid, out oc)) { ShowResult(oc); Rebuild(); return; }
                    LogLine(T("Переход", "Move") + ": " + nm);
                    ExpeditionSession.Autosave();
                    _selectedObject = null;
                    _arrivePrompt = true;   // §3.4: offer inspection after the transition
                    Outcome moved = oc;
                    TransitionThen(() => { _screen = "map"; ShowResult(moved); });   // §3.3: animation, then the new node content
                });
            }

            BuildMapLocationPreview();

            // §3.4: arrival offers to inspect the room; declining keeps the player on the map
            if (_arrivePrompt && _rt.Stage == ExpStage.Active && !_resultShown)
            {
                var cur2 = _rt.Current;
                if (cur2?.Room?.Def != null)
                {
                    var dim = Img(_root, "ArriveDim", new Color(0.02f, 0.03f, 0.05f, 0.59f));
                    FullRect((RectTransform)dim.transform);
                    dim.gameObject.AddComponent<Button>().onClick.AddListener(() => { });
                    var pg = PanelArea(0.30f, 0.34f, 0.70f, 0.62f, "Arrive");
                    var tt = Txt(pg, 24, TextAnchor.UpperCenter, Accent);
                    Place(tt.rectTransform, V(0.04f, 0.78f), V(0.96f, 0.96f));
                    tt.fontStyle = FontStyles.Bold;
                    tt.text = T("Прибытие: ", "Arrived: ") + cur2.Room.Def.Name;
                    var bd = Txt(pg, 17, TextAnchor.UpperLeft, TextColor);
                    Place(bd.rectTransform, V(0.05f, 0.30f), V(0.95f, 0.76f));
                    bd.text = RoomDescription(cur2);
                    bd.textWrappingMode = TMPro.TextWrappingModes.Normal;
                    var inBtn = ListBtn(pg, T("Осмотреть", "Inspect"), true, V(0.06f, 0.05f), V(0.50f, 0.24f));
                    inBtn.onClick.AddListener(() => { _arrivePrompt = false; _screen = "room"; Rebuild(); });
                    var skip = ListBtn(pg, T("Остаться на карте", "Stay on the map"), true, V(0.54f, 0.05f), V(0.94f, 0.24f));
                    skip.onClick.AddListener(() => { _arrivePrompt = false; Rebuild(); });
                }
                else _arrivePrompt = false;
            }
        }

        void BuildMapLocationPreview()
        {
            var node = _rt.Current;
            if (node == null) return;
            var card = PanelArea(0.50f, 0.10f, 0.98f, 0.90f, "CurrentLocation");

            var heading = Txt(card, 15, TextAnchor.UpperLeft, Accent);
            Place(heading.rectTransform, V(0.035f, 0.91f), V(0.965f, 0.985f));
            heading.fontStyle = FontStyles.Bold;
            heading.text = T("ТЕКУЩАЯ ЛОКАЦИЯ", "CURRENT LOCATION");

            var scene = Img(card, "LocationPreview", new Color(1f, 1f, 1f, 0.92f));
            Place(scene.rectTransform, V(0.035f, 0.50f), V(0.965f, 0.89f));
            scene.sprite = LoadRoomSprite(node);
            scene.type = Image.Type.Simple;
            scene.preserveAspect = false;
            scene.raycastTarget = false;
            if (scene.sprite == null) scene.color = new Color(UiPalette.BgDeep.r, UiPalette.BgDeep.g, UiPalette.BgDeep.b, 1f);

            var name = Txt(card, 24, TextAnchor.MiddleLeft, TextColor);
            Place(name.rectTransform, V(0.04f, 0.405f), V(0.96f, 0.49f));
            name.fontStyle = FontStyles.Bold;
            name.text = node.Room?.Def?.Name ?? node.Id;

            var visible = 0;
            if (node.Room != null)
                foreach (var obj in node.Room.Objects)
                    if (_rt.ObjectVisible(obj) && !SpentObject(obj)) visible++;

            var meta = Txt(card, 15, TextAnchor.MiddleLeft, Muted);
            Place(meta.rectTransform, V(0.04f, 0.34f), V(0.96f, 0.405f));
            meta.text = T(NodeTypes.LabelRu(node.Type), NodeTypes.Name(node.Type)) + "  ·  " +
                T("доступных объектов: " + visible, "available objects: " + visible);

            var desc = Txt(card, 17, TextAnchor.UpperLeft, TextColor, 4);
            Place(desc.rectTransform, V(0.04f, 0.17f), V(0.96f, 0.33f));
            desc.text = RoomDescription(node);
            desc.textWrappingMode = TMPro.TextWrappingModes.Normal;

            var inspect = ListBtn(card, T("ОСМОТРЕТЬ ЛОКАЦИЮ", "INSPECT LOCATION"), true,
                V(0.04f, 0.055f), V(0.96f, 0.15f));
            inspect.onClick.AddListener(() => { _screen = "room"; _arrivePrompt = false; Rebuild(); });
        }

        // small two-stroke arrowhead at 62 % along the edge — no font glyph needed
        void Chevron(GameObject page, Vector2 a, Vector2 b, Color32 col)
        {
            Vector2 size = ((RectTransform)page.transform).rect.size;
            Vector2 pa = new Vector2(a.x * size.x, a.y * size.y);
            Vector2 pb = new Vector2(b.x * size.x, b.y * size.y);
            Vector2 dir = pb - pa;
            float len = dir.magnitude;
            if (len < 6f) return;
            dir /= len;
            Vector2 tip = pa + dir * (len * 0.62f);
            Vector2 back = tip - dir * (len * 0.05f);
            Vector2 perp = new Vector2(-dir.y, dir.x) * (len * 0.05f);
            Line(page, "chev_a", ToAnchored(back + perp, size), ToAnchored(tip, size), col);
            Line(page, "chev_b", ToAnchored(back - perp, size), ToAnchored(tip, size), col);
        }

        static Vector2 ToAnchored(Vector2 px, Vector2 size)
        {
            return new Vector2(px.x / size.x, px.y / size.y);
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
                var rtr = (RectTransform)row.transform;
                Place(rtr, V(0.01f, y - 0.105f), V(0.99f, y));
                var rowFrame = row.AddComponent<Image>();
                rowFrame.sprite = UiArt.Get("PANEL_CONTENT_HORIZONTAL_SPLIT_FRAME");
                rowFrame.type = Image.Type.Sliced;
                rowFrame.color = Color.white;
                rowFrame.raycastTarget = false;
                var slot = Img(row, "slot", Color.white);
                slot.sprite = UiArt.Get("INV_SLOT_GRID_6COL_R01_C01");
                slot.preserveAspect = true;
                slot.raycastTarget = false;
                Place(slot.rectTransform, V(0.008f, 0.04f), V(0.09f, 0.96f));
                var spr = UiArt.ItemIcon(s.ItemId, s.Def.Category);
                var ic = Img(row, "ic", Color.white);
                ic.sprite = spr;
                ic.type = Image.Type.Simple;
                ic.preserveAspect = true;
                ic.raycastTarget = false;
                Place((RectTransform)ic.transform, V(0.02f, 0.12f), V(0.08f, 0.88f));
                var nm = Txt(row, 18, TextAnchor.UpperLeft, TextColor);
                Place(nm.rectTransform, V(0.105f, 0.72f), V(0.82f, 0.99f));
                nm.text = s.Def.Name + " ×" + s.Count + (s.UsesLeft > 0 ? " (" + s.UsesLeft + ")" : "");
                // §2.1: the row shows the item's REAL numbers from the definitions —
                // effect magnitudes, targets, limits — instead of flavor prose.
                var info = ItemInfo.Lines(s.Def, sid =>
                {
                    StatusDef sd; _rt.Lib.Statuses.TryGetValue(sid, out sd);
                    return sd != null ? Exp.Loc(sd.NameRu, sd.NameEn ?? sid) : sid;
                });
                var ds = Txt(row, 13, TextAnchor.UpperLeft, info.Count > 0 ? Good : Muted);
                Place(ds.rectTransform, V(0.105f, 0.40f), V(0.82f, 0.72f));
                ds.text = info.Count > 0 ? string.Join(" · ", info.ToArray())
                                         : T("применяется через навык, не вручную", "used through a skill, not by hand");
                string wornBy = WornBy(s.ItemId);
                var lim = Txt(row, 12, TextAnchor.UpperLeft, Muted);
                Place(lim.rectTransform, V(0.105f, 0.04f), V(0.99f, 0.40f));
                lim.text = ItemInfo.Limits(s.Def, s.Def.UseTime)
                         + (wornBy != null ? "  ·  " + T("надето: ", "worn: ") + wornBy : "");
                string iid = s.ItemId;
                bool wearable = s.Def.Category == "weapon" || s.Def.Category == "armor";
                if (wearable)
                {
                    // §2.3: ЭКИПИРОВАТЬ открывает отдельный поп-ап выбора персонажа (не инлайн под списком).
                    bool picking = _popupMode == "equip" && _equipPick == iid;
                    var eq = ListBtn(row, picking ? T("ЗАКРЫТЬ", "CLOSE") : T("ЭКИПИРОВАТЬ", "EQUIP"), true, V(0.83f, 0.5f), V(0.99f, 0.95f));
                    eq.onClick.AddListener(() =>
                    {
                        if (picking) { _equipPick = null; _popupMode = null; }
                        else { _equipPick = iid; _popupMode = "equip"; }
                        Rebuild();
                    });
                }
                else if (s.Def.UseEffects.Count > 0)
                {
                    // §2.2: кнопка реальна; если не может сработать — строка говорит почему.
                    bool live = _rt.BestActor() != null;
                    bool here = s.Def.UsableInExpedition && _rt.Stage == ExpStage.Active && live;
                    // user 07.12: прицельные предметы (бинты и пр.) спрашивают «на кого» через поп-ап —
                    // предмет тратится только после подтверждения цели.
                    bool needsPick = here && s.Def.TargetType == "character";
                    bool picking = _popupMode == "use" && _usePick == iid;
                    var us = ListBtn(row, picking ? T("ЗАКРЫТЬ", "CLOSE") : (needsPick ? T("ИСПОЛЬЗ. ▸", "USE ▸") : T("ИСПОЛЬЗ.", "USE")), here, V(0.83f, 0.1f), V(0.99f, 0.9f));
                    if (needsPick)
                    {
                        us.onClick.AddListener(() =>
                        {
                            if (picking) { _usePick = null; _popupMode = null; }
                            else { _usePick = iid; _popupMode = "use"; }
                            Rebuild();
                        });
                    }
                    else
                    {
                        us.onClick.AddListener(() => { ShowResult(_rt.UseItem(iid, _pendingActor, _selectedObject)); Rebuild(); });
                    }
                    if (!here)
                    {
                        var why = Txt(row, 11, TextAnchor.UpperCenter, Danger);
                        Place(why.rectTransform, V(0.80f, 0.0f), V(0.99f, 0.12f));
                        why.text = !live ? T("нет живых", "none standing")
                               : !s.Def.UsableInExpedition ? T("здесь бесполезно", "useless here")
                               : T("идёт событие", "event in progress");
                    }
                }
                y -= 0.115f;
            }
            FitContent(content, y);
        }

        string WornBy(string itemId)
        {
            if (string.IsNullOrEmpty(itemId)) return null;
            foreach (var ch in _rt.Party)
                if (ch.WeaponId == itemId || ch.ArmorId == itemId)
                    return ch.Def != null ? Exp.Loc(ch.Def.NameRu, ch.Def.NameEn) : ch.Id;
            return null;
        }

        string GearText(ItemDef d)
        {
            if (d == null) return T("пусто", "empty");
            if (d.Category == "weapon" && d.Weapon != null)
                return d.Name + " (+" + d.Weapon.Attack + " " + T("атк", "atk") + ", +" + d.Weapon.Accuracy + " " + T("точ", "hit")
                     + (d.Weapon.Range > 1 ? ", " + T("дист", "rng") + " " + d.Weapon.Range : "") + ")";
            if (d.Category == "armor" && d.Armor != null)
                return d.Name + " (+" + d.Armor.Defense + " " + T("защ", "def") + ")";
            return d.Name;
        }

        static string FirstGlyph(string s)
        {
            if (string.IsNullOrEmpty(s)) return "?";
            return char.IsLetter(s[0]) ? s.Substring(0, 1).ToUpper(CultureInfo.InvariantCulture) : "?";
        }

        static Color Hex(string hex)
        {
            if (!string.IsNullOrEmpty(hex) && ColorUtility.TryParseHtmlString("#" + hex, out var c)) return c;
            return new Color(UiPalette.AllyPick.r, UiPalette.AllyPick.g, UiPalette.AllyPick.b, 1f);
        }

        // ================= party =================

        void BuildParty()
        {
            var page = ScrollPage(T("ГРУППА", "PARTY"), out var content);
            float y = 0.99f;
            foreach (var ch in _rt.Party)
            {
                var card = PanelArea2(content, V(0.01f, y - 0.22f), V(0.99f, y), "pc_" + ch.Id);
                bool selected = _selectedChar == ch.Id;

                // портрет персонажа слева
                var portSpr = UiArt.PortraitFor(ch.Id);
                var portFrame = Img(card, "portFrame", selected ? Accent : Steel);
                portFrame.sprite = UiArt.Get("UI_SLOT_FRAME");
                portFrame.type = Image.Type.Sliced;
                portFrame.raycastTarget = false;
                Place((RectTransform)portFrame.transform, V(0.015f, 0.06f), V(0.11f, 0.94f));
                portFrame.transform.SetAsFirstSibling();
                var port = Img(card, "portrait", Color.white);
                port.sprite = portSpr;
                port.type = Image.Type.Simple;
                port.preserveAspect = true;
                Place((RectTransform)port.transform, V(0.02f, 0.08f), V(0.105f, 0.92f));

                // имя
                var nm = Txt(card, 20, TextAnchor.UpperLeft, selected ? Accent : (ch.IsAlive ? TextColor : Danger));
                Place(nm.rectTransform, V(0.22f, 0.82f), V(0.75f, 0.96f));
                nm.fontStyle = FontStyles.Bold;
                nm.text = T(ch.Def != null ? ch.Def.NameRu : ch.Id, ch.Def != null ? ch.Def.NameEn : ch.Id);

                // HP + полоска
                var hpCol = ch.Hp / ch.HpMax > 0.35f ? Good : Danger;
                var hp = Txt(card, 17, TextAnchor.UpperRight, hpCol);
                Place(hp.rectTransform, V(0.76f, 0.82f), V(0.97f, 0.96f));
                hp.text = (int)ch.Hp + "/" + (int)ch.HpMax;
                var barBg = Img(card, "hpbg", UiPalette.Line);
                Place((RectTransform)barBg.transform, V(0.22f, 0.72f), V(0.74f, 0.78f));
                var barFill = Img(barBg.gameObject, "hp", ch.IsAlive ? Good : Danger);
                FullRect((RectTransform)barFill.transform);
                barFill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01((float)(ch.Hp / Math.Max(1, ch.HpMax))), 1);

                // Наполнение / состояние
                var state = Txt(card, 14, TextAnchor.UpperLeft, ch.Down ? Danger : Muted);
                Place(state.rectTransform, V(0.22f, 0.72f), V(0.74f, 0.78f));
                state.text = ch.Down ? T("БЕЗ СОЗНАНИЯ", "DOWN")
                    : ch.WoundLevel == "severe" ? T("ТЯЖЁЛОЕ РАНЕНИЕ", "SEVERE WOUND")
                    : ch.WoundLevel == "light" ? T("ЛЁГКОЕ РАНЕНИЕ", "LIGHT WOUND")
                    : T("ГОТОВ", "READY");

                // характеристики
                var st = Txt(card, 14, TextAnchor.UpperLeft, Muted);
                Place(st.rectTransform, V(0.22f, 0.58f), V(0.72f, 0.70f));
                var sb2 = new StringBuilder();
                foreach (var kv in ch.BaseStats)
                    sb2.Append(StatName(kv.Key)).Append(' ').Append((int)ch.Stat(kv.Key, _rt)).Append("  ");
                st.text = sb2.ToString();

                // статусы и ранения
                var statuses = Txt(card, 13, TextAnchor.UpperLeft, Danger);
                Place(statuses.rectTransform, V(0.22f, 0.40f), V(0.72f, 0.56f));
                var sb3 = new StringBuilder();
                foreach (var s in ch.Statuses)
                    sb3.Append(T(s.Def?.NameRu, s.Def?.NameEn ?? s.StatusId)).Append(s.RemainingUnits > 0 ? "(" + s.RemainingUnits + ")" : "").Append(", ");
                if (ch.WoundLevel != "none") sb3.Append(T("ранение: ", "wound: ")).Append(ch.WoundLevel);
                statuses.text = sb3.ToString();

                // экипировка справа (слоты оружия и брони; аксессуары — в данных пока нет, §3.3)
                var eq = Txt(card, 14, TextAnchor.UpperRight, Accent);
                Place(eq.rectTransform, V(0.76f, 0.58f), V(0.97f, 0.76f));
                eq.alignment = TMPro.TextAlignmentOptions.MidlineRight;
                _rt.Lib.Items.TryGetValue(ch.WeaponId ?? "", out var wi);
                _rt.Lib.Items.TryGetValue(ch.ArmorId ?? "", out var ai);
                eq.text = T("ОРУЖИЕ: ", "WEAPON: ") + GearText(wi != null && wi.Category == "weapon" ? wi : null)
                    + "\n" + T("БРОНЯ: ", "ARMOR: ") + GearText(ai != null && ai.Category == "armor" ? ai : null);

                // кнопки снятия
                bool canTake = ch.IsAlive && _rt.Stage == ExpStage.Active;
                var uw = MiniBtn(card, T("снять оружие", "unequip w"), V(0.76f, 0.34f), V(0.865f, 0.40f), false);
                uw.interactable = canTake && wi != null;
                string uidw = ch.Id;
                uw.onClick.AddListener(() => { string e = _rt.Unequip(uidw, "weapon"); if (e != null) { var o2 = new Outcome(); o2.Toasts.Add(e); ShowResult(o2); } Rebuild(); });
                var ua = MiniBtn(card, T("снять броню", "unequip a"), V(0.875f, 0.34f), V(0.98f, 0.40f), false);
                ua.interactable = canTake && ai != null;
                string uida = ch.Id;
                ua.onClick.AddListener(() => { string e = _rt.Unequip(uida, "armor"); if (e != null) { var o3 = new Outcome(); o3.Toasts.Add(e); ShowResult(o3); } Rebuild(); });

                // выбор персонажа — клик по карточке
                var cardBtn = card.AddComponent<Button>();
                cardBtn.onClick.AddListener(() => { _selectedChar = ch.Id; Rebuild(); });

                y -= 0.23f;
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
            Place(body.rectTransform, V(0.05f, win ? 0.30f : 0.41f), V(0.95f, 0.82f));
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

            // §70: a failed run gets the rollback options BEFORE any scenario consequences.
            // Neither button calls FinishToNovel, so defeat flags stay unapplied and the
            // pre-failure autosave (-1) is what the novel loads back.
            if (!win)
            {
                var retry = ListBtn(page, T("ПРОДОЛЖИТЬ С ПОСЛЕДНЕЙ ТОЧКИ (АВТОСЕЙВ)", "CONTINUE FROM LAST AUTOSAVE"), true, V(0.20f, 0.285f), V(0.80f, 0.375f));
                retry.onClick.AddListener(() =>
                {
                    ExpeditionSession.AbandonFailed();
                    Close();
                    var b0 = ScenarioBootstrap.Instance;
                    if (b0 != null && b0.View != null && !b0.View.LoadSaved())
                        b0.View.ShowToast("Автосейв не найден — выберите сохранение вручную");
                });
                var pick = ListBtn(page, T("ЗАГРУЗИТЬ СОХРАНЕНИЕ", "LOAD A SAVE"), false, V(0.25f, 0.185f), V(0.75f, 0.265f));
                pick.onClick.AddListener(() =>
                {
                    ExpeditionSession.AbandonFailed();
                    Close();
                    var b1 = ScenarioBootstrap.Instance;
                    if (b1 != null && b1.View != null) b1.View.ShowLoadScreen();
                });
            }
            var back = ListBtn(page, win ? T("ВЕРНУТЬСЯ К НОВЕЛЛЕ", "RETURN TO THE STORY")
                                         : T("ВЕРНУТЬСЯ ПО СЦЕНАРИЮ (ПРОИГРЫШ ЗАСЧИТАН)", "RETURN AS WRITTEN (DEFEAT STANDS)"), win,
                               V(0.25f, 0.06f), V(0.75f, 0.16f));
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

        public static void AbandonForNewGame()
        {
            if (_inst != null)
            {
                _inst.Close();
                _inst._rt = null;
                _inst._novel = null;
                _inst._selectedObject = null;
                _inst._pendingActor = null;
                _inst._equipPick = null;
                _inst._usePick = null;
                _inst._popupMode = null;
                _inst._selectedChar = null;
                _inst._attackMode = null;
                _inst._result = null;
                _inst._resultShown = false;
                _inst._eventResultShown = null;
                _inst._arrivePrompt = false;
                _inst._inTransition = false;
                _inst._log.Clear();
            }
            ExpeditionSession.AbandonForNewGame();
        }

        public static void PrepareForSaveLoad(int slot)
        {
            if (_inst != null)
            {
                _inst.Close();
                _inst._rt = null;
                _inst._novel = null;
                _inst._selectedObject = null;
                _inst._pendingActor = null;
                _inst._equipPick = null;
                _inst._usePick = null;
                _inst._popupMode = null;
                _inst._selectedChar = null;
                _inst._attackMode = null;
                _inst._result = null;
                _inst._resultShown = false;
                _inst._eventResultShown = null;
                _inst._arrivePrompt = false;
                _inst._inTransition = false;
                _inst._log.Clear();
            }
            ExpeditionSession.PrepareForSaveLoad(slot);
        }

        void ReturnToMainMenu()
        {
            if (_rt == null) return;
            ExpeditionSession.Autosave();
            var ui = Resonance.Scenario.VnUi.Instance;
            if (ui != null)
            {
                Resonance.Scenario.VnUi.MainMenuContinueOverride = ResumeFromMainMenu;
                Resonance.Scenario.VnUi.MainMenuCancelOverride = AbandonForNewGame;
            }
            Close();
            if (ui != null) ui.OpenMainMenu();
            else Debug.LogError("[RESONANCE] Main menu UI is unavailable; expedition autosave was written.");
        }

        void ResumeFromMainMenu()
        {
            if (_rt == null) return;
            _screen = _rt.Stage == ExpStage.Combat ? "combat" : _screen;
            gameObject.SetActive(true);
            var b = ScenarioBootstrap.Instance;
            if (b != null && b.View != null) b.View.enabled = false;
            Rebuild();
        }

        void BuildMainMenuButton()
        {
            var mainMenu = ButtonIn(_root, T("ГЛАВНОЕ МЕНЮ", "MAIN MENU"), 13,
                V(0.90f, 0.935f), V(0.99f, 0.985f), false,
                new Color(UiPalette.Danger.r, UiPalette.Danger.g, UiPalette.Danger.b, 0.25f));
            mainMenu.transform.SetAsLastSibling();
            mainMenu.onClick.AddListener(ReturnToMainMenu);
        }

        /// <summary>Called by the shared battle overlay when its host is an expedition.</summary>
        public static void ReturnToMainMenuFromBattle()
        {
            if (_inst == null || !_inst.gameObject.activeSelf) return;
            ExpeditionSession.Autosave();
            Resonance.Scenario.VnUi.MainMenuContinueOverride = _inst.ResumeFromMainMenu;
            Resonance.Scenario.VnUi.MainMenuCancelOverride = AbandonForNewGame;
            _inst.Close();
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
            var dim = Img(_root, "ResDim", new Color(0.02f, 0.03f, 0.05f, 0.63f));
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

        // ================= popups: separate modal windows (§3.3) =================

        void BuildPopup()
        {
            var dim = Img(_root, "PopupDim", new Color(0.02f, 0.03f, 0.05f, 0.80f));
            FullRect((RectTransform)dim.transform);
            dim.gameObject.AddComponent<Button>().onClick.AddListener(() => { _popupMode = null; Rebuild(); });

            var page = PanelArea(0.18f, 0.14f, 0.82f, 0.84f, "Popup");
            var title = Txt(page, 26, TextAnchor.UpperCenter, Accent);
            Place(title.rectTransform, V(0.03f, 0.88f), V(0.97f, 0.98f));
            title.fontStyle = FontStyles.Bold;

            if (_popupMode == "equip") BuildEquipPopup(page, title);
            else if (_popupMode == "use") BuildUsePopup(page, title);
        }

        void BuildEquipPopup(GameObject page, TMP_Text title)
        {
            string iid = _equipPick;
            if (string.IsNullOrEmpty(iid)) { _popupMode = null; return; }
            if (!_rt.Lib.Items.TryGetValue(iid, out var def)) { _popupMode = null; return; }

            title.text = T("ЭКИПИРОВКА", "EQUIP");
            var nm = Txt(page, 22, TextAnchor.UpperLeft, TextColor);
            Place(nm.rectTransform, V(0.04f, 0.80f), V(0.96f, 0.90f));
            nm.text = def.Name;

            var cat = Txt(page, 16, TextAnchor.UpperLeft, Muted);
            Place(cat.rectTransform, V(0.04f, 0.72f), V(0.96f, 0.80f));
            cat.text = ItemInfo.CategoryLabel(def.Category);

            var spr = UiArt.ItemIcon(iid, def.Category);
            var ic = Img(page, "ic", Color.white);
            ic.sprite = spr;
            ic.type = Image.Type.Simple;
            Place((RectTransform)ic.transform, V(0.05f, 0.55f), V(0.22f, 0.70f));

            var desc = Txt(page, 16, TextAnchor.UpperLeft, TextColor);
            Place(desc.rectTransform, V(0.30f, 0.60f), V(0.96f, 0.70f));
            desc.text = Exp.Loc(def.DescRu, def.DescEn);
            desc.textWrappingMode = TMPro.TextWrappingModes.Normal;

            var info = ItemInfo.Lines(def, sid => { StatusDef sd; _rt.Lib.Statuses.TryGetValue(sid, out sd); return sd != null ? Exp.Loc(sd.NameRu, sd.NameEn ?? sid) : sid; });
            var inf = Txt(page, 14, TextAnchor.UpperLeft, info.Count > 0 ? Good : Muted);
            Place(inf.rectTransform, V(0.30f, 0.44f), V(0.96f, 0.60f));
            inf.text = info.Count > 0 ? string.Join(" · ", info.ToArray()) : T("без прямого эффекта", "no direct effect");

            var sel = Txt(page, 18, TextAnchor.UpperLeft, Accent);
            Place(sel.rectTransform, V(0.04f, 0.38f), V(0.60f, 0.46f));
            sel.text = T("Кто надевает:", "Who equips:");
            sel.fontStyle = FontStyles.Bold;

            float y = 0.34f;
            foreach (var ch in _rt.Party)
            {
                if (!ch.IsAlive || !ch.InParty) continue;
                string cid = ch.Id;
                string curId = def.Category == "weapon" ? ch.WeaponId : ch.ArmorId;
                ItemDef curDef; _rt.Lib.Items.TryGetValue(curId ?? "", out curDef);
                string label = (ch.Def != null ? Exp.Loc(ch.Def.NameRu, ch.Def.NameEn) : ch.Id)
                    + "  ·  " + T("здоровье", "HP") + " " + (int)Math.Round(ch.Hp) + "/" + (int)Math.Round(ch.HpMax)
                    + (curDef != null ? "  ·  " + T("сейчас: ", "now: ") + GearText(curDef) : "  ·  " + T("слот пуст", "slot empty"));
                var b = ListBtn(page, label, ch.IsAlive && _rt.Stage == ExpStage.Active, V(0.04f, y - 0.065f), V(0.96f, y));
                b.onClick.AddListener(() =>
                {
                    _equipPick = null;
                    _popupMode = null;
                    string err = _rt.Equip(cid, iid);
                    if (err != null) { var oc = new Outcome(); oc.Toasts.Add(err); ShowResult(oc); }
                    Rebuild();
                });
                y -= 0.075f;
                if (y < 0.14f) break;
            }

            var cancel = ListBtn(page, T("ОТМЕНА", "CANCEL"), true, V(0.30f, 0.05f), V(0.70f, 0.12f));
            cancel.onClick.AddListener(() => { _equipPick = null; _popupMode = null; Rebuild(); });
        }

        void BuildUsePopup(GameObject page, TMP_Text title)
        {
            string iid = _usePick;
            if (string.IsNullOrEmpty(iid)) { _popupMode = null; return; }
            if (!_rt.Lib.Items.TryGetValue(iid, out var def)) { _popupMode = null; return; }

            title.text = T("ИСПОЛЬЗОВАНИЕ", "USE");
            var nm = Txt(page, 22, TextAnchor.UpperLeft, TextColor);
            Place(nm.rectTransform, V(0.04f, 0.80f), V(0.96f, 0.90f));
            nm.text = def.Name;

            var cat = Txt(page, 16, TextAnchor.UpperLeft, Muted);
            Place(cat.rectTransform, V(0.04f, 0.72f), V(0.96f, 0.80f));
            cat.text = ItemInfo.CategoryLabel(def.Category);

            var spr = UiArt.ItemIcon(iid, def.Category);
            var ic = Img(page, "ic", Color.white);
            ic.sprite = spr;
            ic.type = Image.Type.Simple;
            Place((RectTransform)ic.transform, V(0.05f, 0.55f), V(0.22f, 0.70f));

            var desc = Txt(page, 16, TextAnchor.UpperLeft, TextColor);
            Place(desc.rectTransform, V(0.30f, 0.60f), V(0.96f, 0.70f));
            desc.text = Exp.Loc(def.DescRu, def.DescEn);
            desc.textWrappingMode = TMPro.TextWrappingModes.Normal;

            var info = ItemInfo.Lines(def, sid => { StatusDef sd; _rt.Lib.Statuses.TryGetValue(sid, out sd); return sd != null ? Exp.Loc(sd.NameRu, sd.NameEn ?? sid) : sid; });
            var inf = Txt(page, 14, TextAnchor.UpperLeft, info.Count > 0 ? Good : Muted);
            Place(inf.rectTransform, V(0.30f, 0.44f), V(0.96f, 0.60f));
            inf.text = info.Count > 0 ? string.Join(" · ", info.ToArray()) : T("без прямого эффекта", "no direct effect");

            var lim = Txt(page, 13, TextAnchor.UpperLeft, Muted);
            Place(lim.rectTransform, V(0.30f, 0.37f), V(0.96f, 0.43f));
            lim.text = ItemInfo.Limits(def, def.UseTime);

            var sel = Txt(page, 18, TextAnchor.UpperLeft, Accent);
            Place(sel.rectTransform, V(0.04f, 0.31f), V(0.60f, 0.39f));
            sel.text = T("На кого:", "Target:");
            sel.fontStyle = FontStyles.Bold;

            float y = 0.27f;
            foreach (var ch in _rt.Party)
            {
                if (!ch.IsAlive || !ch.InParty) continue;
                string cid = ch.Id;
                string label = (ch.Def != null ? Exp.Loc(ch.Def.NameRu, ch.Def.NameEn) : ch.Id)
                    + "  ·  " + T("здоровье", "HP") + " " + (int)Math.Round(ch.Hp) + "/" + (int)Math.Round(ch.HpMax);
                var b = ListBtn(page, label, true, V(0.04f, y - 0.065f), V(0.96f, y));
                b.onClick.AddListener(() =>
                {
                    _usePick = null;
                    _popupMode = null;
                    ShowResult(_rt.UseItem(iid, cid, null));
                    Rebuild();
                });
                y -= 0.075f;
                if (y < 0.12f) break;
            }

            var cancel = ListBtn(page, T("ОТМЕНА", "CANCEL"), true, V(0.30f, 0.04f), V(0.70f, 0.10f));
            cancel.onClick.AddListener(() => { _usePick = null; _popupMode = null; Rebuild(); });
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

        Image Img(RectTransform parent, string name, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var im = go.AddComponent<Image>();
            im.color = color;
            im.sprite = null;
            return im;
        }

        Image Img(GameObject parent, string name, Color color)
            => Img((RectTransform)parent.transform, name, color);

        TMP_Text Txt(RectTransform parent, int size, TextAnchor anchor, Color color, int maxLines = 0)
        {
            var go = new GameObject("txt", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<TextMeshProUGUI>();
            t.fontSize = size;
            t.alignment = Align(anchor);
            t.color = color;
            // Text sits over clickable map nodes, hotspots and cards; it must not steal their raycasts.
            t.raycastTarget = false;
            if (_font != null) t.font = _font;
            t.textWrappingMode = TMPro.TextWrappingModes.Normal;
            t.overflowMode = TextOverflowModes.Truncate;
            t.margin = new Vector4(10, 6, 10, 6);
            if (maxLines > 0) t.enableAutoSizing = false;
            return t;
        }

        TMP_Text Txt(GameObject parent, int size, TextAnchor anchor, Color32 color, int maxLines = 0)
            => Txt((RectTransform)parent.transform, size, anchor, color, maxLines);

        GameObject PanelArea(float x0, float y0, float x1, float y1, string name)
        {
            var p = Img(_root, name, Panel);
            p.sprite = UiArt.Get("PANEL_CONTENT_LARGE_FRAME_A");
            p.type = Image.Type.Sliced;
            p.color = Color.white;
            Place((RectTransform)p.transform, V(x0, y0), V(x1, y1));
            return p.gameObject;
        }

        GameObject PanelArea2(RectTransform parent, Vector2 a, Vector2 b, string name)
        {
            var p = Img(parent, name, Panel2);
            p.sprite = UiArt.Get("PANEL_SECTION_COMPACT_FRAME_A");
            p.type = Image.Type.Sliced;
            p.color = Color.white;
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
            im.sprite = active ? UiArt.Get("BUTTON_FRAME_SELECTED_RED") : UiArt.Get("BUTTON_FRAME_NEUTRAL_ROUNDED");
            im.type = Image.Type.Sliced;
            im.color = Color.white;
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
            // §69: button labels must never be ellipsized into unreadability
            // («ПРОДОЛЖИТЬ С ПОСЛЕДНЕЙ ТОЧКИ…» on the defeat screen). One line, shrink to fit.
            t.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
            t.overflowMode = TextOverflowModes.Overflow;
            t.enableAutoSizing = true;
            t.fontSizeMin = 10f;
            t.fontSizeMax = size;
            t.text = label;
            return btn;
        }

        Button ListBtn(RectTransform parent, string label, bool enabled, Vector2 a, Vector2 b, bool selected = false)
        {
            var btn = ButtonIn(parent, label, 17, a, b, selected, null);
            btn.interactable = enabled;
            var im = btn.targetGraphic as Image;
            if (im != null && selected) im.color = new Color(UiPalette.Steel.r, UiPalette.Steel.g, UiPalette.Steel.b, 1f);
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
