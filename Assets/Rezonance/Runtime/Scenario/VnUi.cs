using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Resonance.Art;

namespace Resonance.Scenario
{
    /// <summary>
    /// Modal screen stack for the scenario runtime: main menu, pause, save/load, settings,
    /// backlog, glossary, help. Lives on top of VnView inside the same canvas; while any
    /// screen is open the dialogue input is locked and Esc closes the top screen.
    /// </summary>
    public sealed class VnUi : MonoBehaviour
    {
        static readonly Color PanelColor = new Color32(16, 20, 27, 245);
        static readonly Color AccentColor = new Color32(127, 209, 255, 255);
        static readonly Color TextColor = new Color32(226, 232, 240, 255);
        static readonly Color DimColor = new Color(0f, 0f, 0f, 0.72f);
        static readonly Color NarrationColor = new Color32(168, 178, 194, 255);

        RectTransform _root;
        TMP_FontAsset _font;
        readonly List<RectTransform> _stack = new List<RectTransform>();

        public static VnUi Instance { get; private set; }
        public static Action MainMenuContinueOverride;
        public static Action MainMenuCancelOverride;

        public bool IsOpen => _stack.Count > 0;
        public bool IsMainMenuOpen => _stack.Count > 0 && _stack[_stack.Count - 1].name == "MainMenu";

        /// <summary>Fires after the stack changes so the view can hide the game layer behind the main menu.</summary>
        public event Action OnStackChanged;

        public void Build(RectTransform canvasRoot, TMP_FontAsset font)
        {
            Instance = this;
            _root = canvasRoot;
            _font = font;
            var rt = transform as RectTransform;
            if (rt == null)
            {
                Debug.LogError("[VnUi] host GameObject must carry a RectTransform");
                return;
            }
            rt.SetParent(canvasRoot, false);
            FullRect(rt);
        }

        void Awake() { Instance = this; }

        // ------------------------- public screens -------------------------

        public void OpenMainMenu()
        {
            CloseAll();
            var page = NewPage("MainMenu");

            var title = Text(page, "Title", 84, TextAnchor.MiddleCenter, TextColor);
            Place(title.rectTransform, new Vector2(0.05f, 0.72f), new Vector2(0.95f, 0.88f));
            title.fontStyle = FontStyles.Bold;
            title.text = ScenarioBootstrap.Instance != null ? ScenarioBootstrap.Instance.GameTitle : "REZONANCE";

            var sub = Text(page, "Sub", 30, TextAnchor.UpperCenter, NarrationColor);
            Place(sub.rectTransform, new Vector2(0.05f, 0.66f), new Vector2(0.95f, 0.72f));
            sub.text = ScenarioBootstrap.Instance != null && ScenarioBootstrap.Instance.Program != null
                ? ScenarioBootstrap.Instance.ScenarioLabel
                : string.Empty;

            var box = new GameObject("Buttons", typeof(RectTransform));
            box.transform.SetParent(page, false);
            var brt = (RectTransform)box.transform;
            Place(brt, new Vector2(0.34f, 0.24f), new Vector2(0.66f, 0.62f));
            var layout = box.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 14;
            layout.childForceExpandWidth = true;
            layout.childControlWidth = true;
            layout.childForceExpandHeight = false;
            layout.childControlHeight = true;

            int latest = ScenarioSaves.LatestSlot();
            var liveRuntime = ScenarioBootstrap.Instance != null ? ScenarioBootstrap.Instance.Runtime : null;
            bool live = liveRuntime != null && liveRuntime.Stage != VnStage.Idle && liveRuntime.Stage != VnStage.Finished;
            MenuButton(box.transform, ScenarioT("ПРОДОЛЖИТЬ", "CONTINUE"), live || latest > -2 || MainMenuContinueOverride != null, () =>
            {
                if (MainMenuContinueOverride != null)
                {
                    var resume = MainMenuContinueOverride;
                    MainMenuContinueOverride = null;
                    MainMenuCancelOverride = null;
                    CloseAll();
                    resume();
                    return;
                }
                var b = ScenarioBootstrap.Instance;
                if (b == null || b.Runtime == null) return;
                if (live) { CloseTop(); return; }
                if (latest > -2 && ScenarioSaves.TryLoad(latest, b.Runtime)) CloseTop();
                else { b.StartNewGame(); CloseTop(); }
            });
            MenuButton(box.transform, ScenarioT("НОВАЯ ИГРА", "NEW GAME"), true, () =>
            {
                CancelSuspendedMode();
                var b = ScenarioBootstrap.Instance;
                if (b == null) return;
                b.StartNewGame();
                CloseTop();
            });
            MenuButton(box.transform, ScenarioT("ЗАГРУЗИТЬ", "LOAD"), true, () =>
            {
                CancelSuspendedMode();
                OpenLoadFromMenu();
            });
            MenuButton(box.transform, ScenarioT("ЭКСПЕДИЦИИ", "EXPEDITIONS"),
                Resonance.Expedition.ExpeditionSession.IsUnlocked(liveRuntime) || Resonance.Expedition.ExpeditionSaves.ListActive().Count > 0,
                () => { CancelSuspendedMode(); OpenExpeditions(); });
            MenuButton(box.transform, ScenarioT("НАСТРОЙКИ", "SETTINGS"), true, OpenSettings);
            MenuButton(box.transform, ScenarioT("ПОМОЩЬ", "HELP"), true, OpenHelp);
            MenuButton(box.transform, ScenarioT("ВЫХОД", "QUIT"), true, () =>
            {
#if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
#else
                Application.Quit();
#endif
            });

            var footer = Text(page, "Footer", 22, TextAnchor.LowerCenter, new Color(1, 1, 1, 0.35f));
            Place(footer.rectTransform, new Vector2(0.05f, 0.02f), new Vector2(0.95f, 0.06f));
            footer.text = ScenarioT("движок · сценарий из JSON", "engine · scenario from JSON");

            Show(page);
        }

        static void CancelSuspendedMode()
        {
            var cancel = MainMenuCancelOverride;
            MainMenuContinueOverride = null;
            MainMenuCancelOverride = null;
            cancel?.Invoke();
        }

        public void OpenPause()
        {
            var page = CenteredPage("Pause", ScenarioT("ПАУЗА", "PAUSE"));
            var list = ListArea(page, 0.62f);
            MenuButton(list, ScenarioT("ПРОДОЛЖИТЬ", "RESUME"), true, () => CloseTop());
            MenuButton(list, ScenarioT("СОХРАНИТЬ", "SAVE GAME"), true, () => OpenSaveLoad(true));
            MenuButton(list, ScenarioT("ЗАГРУЗИТЬ", "LOAD GAME"), true, () => OpenSaveLoad(false));
            MenuButton(list, ScenarioT("БЭКЛОГ", "BACKLOG"), true, OpenBacklog);
            MenuButton(list, ScenarioT("ГЛОССАРИЙ", "GLOSSARY"), true, OpenGlossary);
            MenuButton(list, ScenarioT("НАСТРОЙКИ", "SETTINGS"), true, OpenSettings);
            MenuButton(list, ScenarioT("ПОМОЩЬ", "HELP"), true, OpenHelp);
            MenuButton(list, ScenarioT("ГЛАВНОЕ МЕНЮ", "MAIN MENU"), true, () =>
            {
                CloseAll();
                OpenMainMenu();
            });
            Show(page);
        }

        public void OpenSaveLoad(bool saveMode)
        {
            var page = CenteredPage("SaveLoad", saveMode ? ScenarioT("СОХРАНЕНИЕ", "SAVE GAME") : ScenarioT("ЗАГРУЗКА", "LOAD GAME"));

            var scroll = ScrollArea(page, new Vector2(0.08f, 0.14f), new Vector2(0.92f, 0.80f), out var content);
            var layout = content.GetComponent<VerticalLayoutGroup>();
            layout.spacing = 8;
            var fitter = content.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            for (int slot = -1; slot < ScenarioSaves.ManualSlots; slot++)
            {
                int captured = slot;
                var info = ScenarioSaves.ReadInfo(slot);
                string label = SlotLabel(slot, info, saveMode);
                MenuButton(content, label, info != null || saveMode, () =>
                {
                    var b = ScenarioBootstrap.Instance;
                    if (b == null || b.Runtime == null) return;
                    if (saveMode)
                    {
                        ScenarioSaves.Save(captured, b.Runtime, b.GameTitle);
                        var expActive = Resonance.Expedition.ExpeditionSession.Active;
                        if (expActive != null) Resonance.Expedition.ExpeditionSaves.Save(captured, expActive);
                        CloseAll();
                        if (VnView.Instance != null) VnView.Instance.ShowToast(ScenarioT("Сохранено", "Saved"));
                    }
                    else if (ScenarioSaves.TryLoad(captured, b.Runtime))
                    {
                        CloseAll();
                        if (VnView.Instance != null) VnView.Instance.ShowToast(ScenarioT("Загружено", "Loaded"));
                        var expInfo = Resonance.Expedition.ExpeditionSaves.ReadInfo(captured);
                        if (expInfo != null && expInfo.Status != "Completed" && expInfo.Status != "Failed")
                        {
                            var v = Resonance.Expedition.ExpeditionView.OpenResume(captured, b.Runtime);
                            if (v != null) return;
                        }
                    }
                });
            }

            MenuButtonAt(page, new Vector2(0.38f, 0.03f), new Vector2(0.62f, 0.09f), ScenarioT("НАЗАД", "BACK"), true, () => CloseTop());
            Show(page);
        }

        public void OpenExpeditions()
        {
            var page = CenteredPage("Expeditions", ScenarioT("ЭКСПЕДИЦИИ", "EXPEDITIONS"));
            ScrollArea(page, new Vector2(0.1f, 0.16f), new Vector2(0.9f, 0.80f), out var content);
            var layout = content.GetComponent<VerticalLayoutGroup>();
            layout.spacing = 10;
            var fitter = content.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var b = ScenarioBootstrap.Instance;
            var runtime = b != null ? b.Runtime : null;

            var actives = Resonance.Expedition.ExpeditionSaves.ListActive();
            foreach (var info in actives)
            {
                int slot = info.Slot;
                MenuButton(content, ScenarioT("ПРОДОЛЖИТЬ: ", "RESUME: ") + info.ExpeditionName + "   [" + info.SavedAtText + "]", true, () =>
                {
                    var v = Resonance.Expedition.ExpeditionView.OpenResume(slot, runtime);
                    if (v != null) CloseAll();
                });
            }

            if (Resonance.Expedition.ExpeditionSession.IsUnlocked(runtime))
            {
                foreach (var cfg in Resonance.Expedition.ExpeditionSession.ContractList(runtime))
                {
                    var c = cfg;
                    if (c.ContractOf != null && c.ContractOf.Length == 0 && actives.Exists(a => a.ExpeditionId == c.Id)) continue;
                    MenuButton(content, c.Name + "\n<size=70%><color=#A8B2C2>" + c.Brief + "</color></size>", true, () =>
                    {
                        var v = Resonance.Expedition.ExpeditionView.Open(runtime, c.Id, true);
                        if (v != null) CloseAll();
                    });
                }
            }
            else if (actives.Count == 0)
            {
                var note = Text(content, "LockedNote", 22, TextAnchor.MiddleCenter, NarrationColor);
                note.text = ScenarioT("Контракты откроются после первой сюжетной вылазки.",
                                      "Contracts unlock after the first story expedition.");
            }

            MenuButtonAt(page, new Vector2(0.38f, 0.03f), new Vector2(0.62f, 0.09f), ScenarioT("НАЗАД", "BACK"), true, () => CloseTop());
            Show(page);
        }

        public void OpenSettings()
        {
            var st = ScenarioSettings.Current ?? new ScenarioSettings();
            var page = CenteredPage("Settings", ScenarioT("НАСТРОЙКИ", "SETTINGS"));
            var list = ListArea(page, 0.66f);

            SliderRow(list, ScenarioT("Скорость текста", "Text speed"), st.TextSpeedCps, 0f, 80f, v =>
            {
                st.TextSpeedCps = v;
                if (VnView.Instance != null) VnView.Instance.ApplyTextSpeed(v);
            });
            SliderRow(list, ScenarioT("Общая громкость", "Master volume"), st.MasterVolume, 0f, 1f, v =>
            {
                st.MasterVolume = v;
                if (VnView.Instance != null) VnView.Instance.ApplyVolumes();
            });
            SliderRow(list, ScenarioT("Музыка", "Music"), st.MusicVolume, 0f, 1f, v =>
            {
                st.MusicVolume = v;
                if (VnView.Instance != null) VnView.Instance.ApplyVolumes();
            });
            SliderRow(list, ScenarioT("Атмосфера", "Ambience"), st.AmbienceVolume, 0f, 1f, v =>
            {
                st.AmbienceVolume = v;
                if (VnView.Instance != null) VnView.Instance.ApplyVolumes();
            });
            SliderRow(list, ScenarioT("Эффекты", "SFX"), st.SfxVolume, 0f, 1f, v =>
            {
                st.SfxVolume = v;
                if (VnView.Instance != null) VnView.Instance.ApplyVolumes();
            });

            var langRow = new GameObject("Language", typeof(RectTransform));
            langRow.transform.SetParent(list, false);
            var lr = (RectTransform)langRow.transform;
            var lle = langRow.AddComponent<LayoutElement>();
            lle.preferredHeight = 60;
            var ll = Text(lr, "Label", 26, TextAnchor.MiddleLeft, TextColor);
            Place(ll.rectTransform, new Vector2(0.02f, 0f), new Vector2(0.45f, 1f));
            ll.text = ScenarioT("Язык интерфейса", "UI language");
            Button ruBtn = null, enBtn = null;
            ruBtn = SmallButton(lr, new Vector2(0.55f, 0.15f), new Vector2(0.72f, 0.85f), "RU", () => SetLanguage("ru"));
            enBtn = SmallButton(lr, new Vector2(0.76f, 0.15f), new Vector2(0.93f, 0.85f), "EN", () => SetLanguage("en"));
            Highlight(ruBtn, st.Language == "ru");
            Highlight(enBtn, st.Language == "en");

            var fsRow = new GameObject("Fullscreen", typeof(RectTransform));
            fsRow.transform.SetParent(list, false);
            var frt = (RectTransform)fsRow.transform;
            var fle = fsRow.AddComponent<LayoutElement>();
            fle.preferredHeight = 60;
            var fsLabel = Text(frt, "Label", 26, TextAnchor.MiddleLeft, TextColor);
            Place(fsLabel.rectTransform, new Vector2(0.02f, 0f), new Vector2(0.55f, 1f));
            Button fsBtn = null;
            fsBtn = SmallButton(frt, new Vector2(0.60f, 0.15f), new Vector2(0.95f, 0.85f),
                st.Fullscreen ? ScenarioT("Полный экран: ВКЛ", "Fullscreen: ON") : ScenarioT("Полный экран: ВЫКЛ", "Fullscreen: OFF"), () =>
                {
                    st.Fullscreen = !st.Fullscreen;
                    Screen.fullScreen = st.Fullscreen;
                    fsBtn.GetComponentInChildren<TMP_Text>().text = st.Fullscreen
                        ? ScenarioT("Полный экран: ВКЛ", "Fullscreen: ON")
                        : ScenarioT("Полный экран: ВЫКЛ", "Fullscreen: OFF");
                    st.Persist();
                });

            var skRow = new GameObject("SkipMode", typeof(RectTransform));
            skRow.transform.SetParent(list, false);
            var krt = (RectTransform)skRow.transform;
            var kle = skRow.AddComponent<LayoutElement>();
            kle.preferredHeight = 60;
            var skLabel = Text(krt, "Label", 26, TextAnchor.MiddleLeft, TextColor);
            Place(skLabel.rectTransform, new Vector2(0.02f, 0f), new Vector2(0.42f, 1f));
            skLabel.text = ScenarioT("Ctrl пропускать", "Ctrl skips");
            Button skBtn = null;
            skBtn = SmallButton(krt, new Vector2(0.46f, 0.15f), new Vector2(0.95f, 0.85f), SkipModeCaption(st), () =>
            {
                st.SkipEverything = !st.SkipEverything;
                st.Persist();
                skBtn.GetComponentInChildren<TMP_Text>().text = SkipModeCaption(st);
                if (VnView.Instance != null) VnView.Instance.ApplyLanguage();
            });

            Show(page);
        }

        static string SkipModeCaption(ScenarioSettings st) =>
            st.SkipEverything ? ScenarioT("ВСЕМ текстом", "ALL text") : ScenarioT("только прочитанное", "seen text only");

        public void OpenBacklog()
        {
            var page = CenteredPage("Backlog", ScenarioT("БЭКЛОГ", "BACKLOG"));
            var scroll = ScrollArea(page, new Vector2(0.06f, 0.08f), new Vector2(0.94f, 0.82f), out var content);
            var layout = content.GetComponent<VerticalLayoutGroup>();
            layout.spacing = 10;
            var fitter = content.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var rt = ScenarioBootstrap.Instance != null ? ScenarioBootstrap.Instance.Runtime : null;
            if (rt == null || rt.History.Count == 0)
            {
                var empty = Text(content, "Empty", 28, TextAnchor.MiddleCenter, NarrationColor);
                var le = empty.gameObject.AddComponent<LayoutElement>();
                le.preferredHeight = 80;
                empty.text = ScenarioT("Здесь пока ничего нет.", "Nothing here yet.");
                empty.fontStyle = FontStyles.Italic;
            }
            else
            {
                foreach (var h in rt.History)
                {
                    if (h.Kind == StmtKind.Heading)
                    {
                        var head = Text(content, "Heading", 30, TextAnchor.MiddleLeft, AccentColor);
                        head.fontStyle = FontStyles.Bold;
                        var le = head.gameObject.AddComponent<LayoutElement>();
                        le.preferredHeight = 54;
                        head.text = (h.SourceLine > 0 ? "§ " : "") + h.Text;
                        continue;
                    }
                    bool hasSpeaker = !string.IsNullOrEmpty(h.Speaker);
                    int lines = Mathf.Max(1, Mathf.CeilToInt((h.Text == null ? 1 : h.Text.Length) / 70f));
                    float nameH = hasSpeaker ? 36f : 0f;
                    float est = 16f + nameH + lines * 32f;
                    var row = new GameObject("Row", typeof(RectTransform));
                    row.transform.SetParent(content, false);
                    var rrt = (RectTransform)row.transform;
                    var rle = row.AddComponent<LayoutElement>();
                    rle.preferredHeight = est;
                    if (hasSpeaker)
                    {
                        var name = Text(rrt, "Name", 26, TextAnchor.UpperLeft, VnView.GetSpeakerColorStatic(h.Speaker));
                        name.rectTransform.anchorMin = new Vector2(0, 1);
                        name.rectTransform.anchorMax = new Vector2(1, 1);
                        name.rectTransform.pivot = new Vector2(0.5f, 1);
                        name.rectTransform.anchoredPosition = new Vector2(0, -4);
                        name.rectTransform.sizeDelta = new Vector2(0, nameH);
                        name.overflowMode = TextOverflowModes.Overflow;
                        name.text = h.Speaker;
                    }
                    var body = Text(rrt, "Body", 24, TextAnchor.UpperLeft,
                        hasSpeaker ? TextColor : NarrationColor);
                    body.rectTransform.anchorMin = new Vector2(0, 0);
                    body.rectTransform.anchorMax = new Vector2(1, 1);
                    body.rectTransform.offsetMin = new Vector2(4, 4);
                    body.rectTransform.offsetMax = new Vector2(-4, -(nameH + 10));
                    if (!hasSpeaker) body.fontStyle = FontStyles.Italic;
                    body.text = h.Text;
                }
            }
            Show(page);
            // Auto-scroll to the newest entries so the player sees the tail without dragging.
            LayoutRebuilder.ForceRebuildLayoutImmediate(content);
            var sr = scroll.GetComponent<ScrollRect>();
            if (sr != null) sr.verticalNormalizedPosition = 0f;
        }

        public void OpenGlossary()
        {
            var page = CenteredPage("Glossary", ScenarioT("ГЛОССАРИЙ", "GLOSSARY"));
            var note = Text(page, "Note", 28, TextAnchor.MiddleCenter, NarrationColor);
            Place(note.rectTransform, new Vector2(0.1f, 0.4f), new Vector2(0.9f, 0.6f));
            note.fontStyle = FontStyles.Italic;
            note.text = ScenarioT(
                "Термины появятся здесь, когда сценарий их содержит.\nScenarioConverter пока не передаёт глоссарий в JSON.",
                "Terms will appear here when the scenario provides them.\nScenarioConverter does not export glossary entries yet.");
            Show(page);
        }

        public void OpenHelp()
        {
            var page = CenteredPage("Help", ScenarioT("УПРАВЛЕНИЕ", "CONTROLS"));
            var scroll = ScrollArea(page, new Vector2(0.10f, 0.08f), new Vector2(0.90f, 0.82f), out var content);
            var layout = content.GetComponent<VerticalLayoutGroup>();
            layout.spacing = 8;
            var fitter = content.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            void Row(string key, string what)
            {
                var row = new GameObject("Row", typeof(RectTransform));
                row.transform.SetParent(content, false);
                var rrt = (RectTransform)row.transform;
                var le = row.AddComponent<LayoutElement>();
                le.preferredHeight = 44;
                var k = Text(rrt, "Key", 26, TextAnchor.MiddleLeft, AccentColor);
                Place(k.rectTransform, new Vector2(0.02f, 0f), new Vector2(0.30f, 1f));
                k.text = key;
                var w = Text(rrt, "What", 26, TextAnchor.MiddleLeft, TextColor);
                Place(w.rectTransform, new Vector2(0.34f, 0f), new Vector2(0.98f, 1f));
                w.text = what;
            }

            Row(ScenarioT("Клик / Пробел / Enter", "Click / Space / Enter"), ScenarioT("Продвинуть реплику; пропустить печать", "Advance; skip typing"));
            Row("Ctrl", ScenarioT("Быстро пропускать текст (режим — в Настройках)", "Hold to skip text (mode in Settings)"));
            Row("1…9", ScenarioT("Выбрать вариант ответа", "Pick a choice"));
            Row("Esc", ScenarioT("Пауза; закрыть меню", "Pause; close a menu"));
            Row("F5 / F9", ScenarioT("Быстрое сохранение / загрузка", "Quick save / quick load"));
            Row("F1", ScenarioT("Режим разработчика", "Developer mode"));
            Show(page);
        }

        // ------------------------- stack control -------------------------

        public bool CloseTop()
        {
            if (_stack.Count == 0) return false;
            var top = _stack[_stack.Count - 1];
            _stack.RemoveAt(_stack.Count - 1);
            Destroy(top.gameObject);
            if (_stack.Count > 0)
            {
                var revealed = _stack[_stack.Count - 1];
                revealed.gameObject.SetActive(true);
                revealed.SetAsLastSibling();
            }
            OnStackChanged?.Invoke();
            return true;
        }

        public void CloseAll()
        {
            for (int i = _stack.Count - 1; i >= 0; i--)
                Destroy(_stack[i].gameObject);
            _stack.Clear();
            OnStackChanged?.Invoke();
        }

        void SetLanguage(string lang)
        {
            var st = ScenarioSettings.Current;
            if (st == null) return;
            st.Language = lang;
            st.Persist();
            if (VnView.Instance != null) VnView.Instance.ApplyLanguage();
            CloseAll();
            OpenSettings();
        }

        void OpenLoadFromMenu()
        {
            OpenSaveLoad(false);
        }

        static string SlotLabel(int slot, SaveInfo info, bool saveMode)
        {
            string name = slot < 0 ? ScenarioT("Автосохранение", "Autosave") : ScenarioT("Слот ", "Slot ") + (slot + 1);
            if (info == null)
                return name + "   ·   " + ScenarioT("— пусто —", "— empty —");
            string act = string.IsNullOrEmpty(info.Act) ? "" : info.Act + " · ";
            string prev = string.IsNullOrEmpty(info.Preview) ? "" : "\n" + info.Preview;
            return name + "   ·   " + info.SavedAtText + "   ·   " + act + prev;
        }

        // ------------------------- building blocks -------------------------

        RectTransform NewPage(string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(transform, false);
            var rt = (RectTransform)go.transform;
            FullRect(rt);
            var dim = go.AddComponent<Image>();
            dim.color = DimColor;
            go.AddComponent<CanvasGroup>();
            go.AddComponent<GraphicRaycaster>();
            return rt;
        }

        RectTransform CenteredPage(string name, string title)
        {
            var page = NewPage(name);
            // Click on the dim area outside the panel closes the screen (mouse back).
            var dimButton = page.gameObject.AddComponent<Button>();
            dimButton.transition = Selectable.Transition.None;
            dimButton.targetGraphic = page.GetComponent<Image>();
            dimButton.onClick.AddListener(() => CloseTop());

            var panel = new GameObject("Panel", typeof(RectTransform));
            panel.transform.SetParent(page, false);
            var prt = (RectTransform)panel.transform;
            Place(prt, new Vector2(0.18f, 0.08f), new Vector2(0.82f, 0.92f));
            var img = panel.AddComponent<Image>();
            img.sprite = UiArt.Get("PANEL_CONTENT_LARGE_FRAME_A");
            img.type = Image.Type.Sliced;
            img.color = Color.white;
            var titleText = Text(prt, "Title", 44, TextAnchor.MiddleCenter, TextColor);
            Place(titleText.rectTransform, new Vector2(0.04f, 0.88f), new Vector2(0.96f, 0.98f));
            titleText.fontStyle = FontStyles.Bold;
            titleText.text = title;
            var line = CreateImage("Line", prt, AccentColor);
            line.rectTransform.anchorMin = new Vector2(0.10f, 0.865f);
            line.rectTransform.anchorMax = new Vector2(0.90f, 0.87f);
            line.rectTransform.offsetMin = Vector2.zero;
            line.rectTransform.offsetMax = Vector2.zero;

            var close = SmallButton(page, new Vector2(0.835f, 0.885f), new Vector2(0.875f, 0.955f), "X", () => CloseTop());
            var cimg = close.GetComponent<Image>();
            if (cimg != null) cimg.color = new Color(1f, 1f, 1f, 0.12f);
            return page;
        }

        RectTransform ListArea(RectTransform page, float top)
        {
            var panel = page.Find("Panel") != null ? (RectTransform)page.Find("Panel") : page;
            var box = new GameObject("List", typeof(RectTransform));
            box.transform.SetParent(panel, false);
            var brt = (RectTransform)box.transform;
            Place(brt, new Vector2(0.10f, 0.10f), new Vector2(0.90f, top));
            var layout = box.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 12;
            layout.childForceExpandWidth = true;
            layout.childControlWidth = true;
            layout.childForceExpandHeight = false;
            layout.childControlHeight = true;
            return brt;
        }

        RectTransform ScrollArea(RectTransform page, Vector2 anchorMin, Vector2 anchorMax, out RectTransform content)
        {
            var panel = page.Find("Panel") != null ? (RectTransform)page.Find("Panel") : page;
            var scrollGo = new GameObject("Scroll", typeof(RectTransform));
            scrollGo.transform.SetParent(panel, false);
            var srt = (RectTransform)scrollGo.transform;
            Place(srt, anchorMin, anchorMax);
            var image = scrollGo.AddComponent<Image>();
            image.color = new Color(0f, 0f, 0f, 0.25f);
            var scroll = scrollGo.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 40f;

            var viewGo = new GameObject("Viewport", typeof(RectTransform));
            viewGo.transform.SetParent(srt, false);
            var vrt = (RectTransform)viewGo.transform;
            FullRect(vrt);
            viewGo.AddComponent<Image>().color = Color.clear;
            viewGo.AddComponent<RectMask2D>();
            scroll.viewport = vrt;

            var contentGo = new GameObject("Content", typeof(RectTransform));
            contentGo.transform.SetParent(vrt, false);
            content = (RectTransform)contentGo.transform;
            content.anchorMin = new Vector2(0, 1);
            content.anchorMax = new Vector2(1, 1);
            content.pivot = new Vector2(0.5f, 1);
            content.offsetMin = Vector2.zero;
            content.offsetMax = Vector2.zero;
            var pad = contentGo.gameObject.AddComponent<VerticalLayoutGroup>();
            pad.padding = new RectOffset(12, 12, 8, 8);
            scroll.content = content;
            return srt;
        }

        Button MenuButton(Transform parent, string label, bool interactable, Action onClick)
        {
            var go = new GameObject("Btn_" + label, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var b = go.AddComponent<Button>();
            var img = go.AddComponent<Image>();
            img.sprite = UiArt.Get("BUTTON_FRAME_NEUTRAL_ROUNDED");
            img.type = Image.Type.Sliced;
            img.color = interactable ? Color.white : new Color(1, 1, 1, 0.12f);
            var t = Text((RectTransform)go.transform, "Label", 30, TextAnchor.MiddleCenter,
                interactable ? TextColor : new Color(1, 1, 1, 0.30f));
            FullRect(t.rectTransform);
            // §69: menu labels shrink to fit instead of being cut with an ellipsis.
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.overflowMode = TextOverflowModes.Overflow;
            t.enableAutoSizing = true;
            t.fontSizeMin = 18f;
            t.fontSizeMax = 30f;
            t.text = label;
            var le = go.AddComponent<LayoutElement>();
            le.preferredHeight = 64;
            b.interactable = interactable;
            if (interactable) b.onClick.AddListener(() => onClick());
            return b;
        }

        Button MenuButtonAt(RectTransform page, Vector2 aMin, Vector2 aMax, string label, bool interactable, Action onClick)
        {
            var panel = page.Find("Panel") != null ? (RectTransform)page.Find("Panel") : page;
            var go = new GameObject("Btn_" + label, typeof(RectTransform));
            go.transform.SetParent(panel, false);
            var rt = (RectTransform)go.transform;
            Place(rt, aMin, aMax);
            var b = go.AddComponent<Button>();
            var img = go.AddComponent<Image>();
            img.sprite = UiArt.Get("BUTTON_FRAME_NEUTRAL_ROUNDED");
            img.type = Image.Type.Sliced;
            img.color = Color.white;
            var t = Text(rt, "Label", 28, TextAnchor.MiddleCenter, TextColor);
            FullRect(t.rectTransform);
            t.text = label;
            b.onClick.AddListener(() => onClick());
            return b;
        }

        Button SmallButton(RectTransform parent, Vector2 aMin, Vector2 aMax, string label, Action onClick)
        {
            var go = new GameObject("SmallBtn_" + label, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            Place(rt, aMin, aMax);
            var b = go.AddComponent<Button>();
            var img = go.AddComponent<Image>();
            img.sprite = UiArt.Get("BUTTON_FRAME_NEUTRAL_ROUNDED");
            img.type = Image.Type.Sliced;
            img.color = Color.white;
            var t = Text(rt, "Label", 24, TextAnchor.MiddleCenter, TextColor);
            FullRect(t.rectTransform);
            t.text = label;
            b.onClick.AddListener(() => onClick());
            return b;
        }

        static void Highlight(Button b, bool on)
        {
            var img = b.GetComponent<Image>();
            if (img != null)
            {
                img.sprite = UiArt.Get(on ? "BUTTON_FRAME_SELECTED_RED" : "BUTTON_FRAME_NEUTRAL_ROUNDED");
                img.type = Image.Type.Sliced;
                img.color = Color.white;
            }
        }

        Slider SliderRow(Transform parent, string label, float value, float min, float max, Action<float> onChange)
        {
            var go = new GameObject("Slider_" + label, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            var le = go.AddComponent<LayoutElement>();
            le.preferredHeight = 64;

            var l = Text(rt, "Label", 26, TextAnchor.MiddleLeft, TextColor);
            Place(l.rectTransform, new Vector2(0.02f, 0f), new Vector2(0.34f, 1f));
            l.text = label;

            var bar = new GameObject("Bar", typeof(RectTransform));
            bar.transform.SetParent(rt, false);
            var brt = (RectTransform)bar.transform;
            Place(brt, new Vector2(0.38f, 0.35f), new Vector2(0.82f, 0.65f));
            var bg = bar.AddComponent<Image>();
            bg.color = new Color(1, 1, 1, 0.10f);

            var fillArea = new GameObject("FillArea", typeof(RectTransform));
            fillArea.transform.SetParent(brt, false);
            var fart = (RectTransform)fillArea.transform;
            FullRect(fart);
            var fill = new GameObject("Fill", typeof(RectTransform));
            fill.transform.SetParent(fart, false);
            var frt = (RectTransform)fill.transform;
            frt.anchorMin = Vector2.zero; frt.anchorMax = Vector2.one;
            frt.offsetMin = Vector2.zero; frt.offsetMax = Vector2.zero;
            var fillImg = fill.AddComponent<Image>();
            fillImg.color = AccentColor;

            var handleArea = new GameObject("HandleArea", typeof(RectTransform));
            handleArea.transform.SetParent(brt, false);
            var hart = (RectTransform)handleArea.transform;
            FullRect(hart);
            var handle = new GameObject("Handle", typeof(RectTransform));
            handle.transform.SetParent(hart, false);
            var hrt2 = (RectTransform)handle.transform;
            hrt2.anchorMin = Vector2.zero; hrt2.anchorMax = Vector2.one;
            hrt2.offsetMin = new Vector2(-10, -6); hrt2.offsetMax = new Vector2(10, 6);
            var handleImg = handle.AddComponent<Image>();
            handleImg.color = Color.white;

            var slider = bar.AddComponent<Slider>();
            slider.fillRect = frt;
            slider.handleRect = hrt2;
            slider.targetGraphic = handleImg;
            slider.direction = Slider.Direction.LeftToRight;
            slider.minValue = min;
            slider.maxValue = max;
            slider.wholeNumbers = false;
            slider.value = value;
            slider.onValueChanged.AddListener(v => onChange(v));

            var val = Text(rt, "Value", 24, TextAnchor.MiddleRight, AccentColor);
            Place(val.rectTransform, new Vector2(0.84f, 0f), new Vector2(0.98f, 1f));
            val.text = FormatValue(label, value);
            slider.onValueChanged.AddListener(v => val.text = FormatValue(label, v));
            return slider;
        }

        static string FormatValue(string label, float v)
        {
            var lowered = label.ToLowerInvariant();
            if (lowered.Contains("speed") || lowered.Contains("скорость")) return ((int)v).ToString();
            return Mathf.RoundToInt(v * 100f) + "%";
        }

        void Show(RectTransform page)
        {
            if (_stack.Count > 0) _stack[_stack.Count - 1].gameObject.SetActive(false);
            _stack.Add(page);
            page.SetAsLastSibling();
            EnsureEventSystem();
            var first = page.GetComponentInChildren<Button>(true);
            if (first != null && EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(first.gameObject);
            LayoutRebuilder.ForceRebuildLayoutImmediate(page);
            OnStackChanged?.Invoke();
        }

        static void EnsureEventSystem()
        {
            if (UnityEngine.Object.FindAnyObjectByType<EventSystem>() != null) return;
            var es = new GameObject("EventSystem");
            es.AddComponent<EventSystem>();
            es.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
        }

        // ------------------------- small helpers -------------------------

        static string ScenarioT(string ru, string en) => ScenarioSettings.T(ru, en);

        static void FullRect(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        static void Place(RectTransform rt, Vector2 aMin, Vector2 aMax)
        {
            rt.anchorMin = aMin;
            rt.anchorMax = aMax;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        static Image CreateImage(string name, Transform parent, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        TextMeshProUGUI Text(RectTransform parent, string name, int size, TextAnchor anchor, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<TextMeshProUGUI>();
            if (_font != null) t.font = _font;
            t.fontSize = size;
            t.alignment = anchor switch
            {
                TextAnchor.MiddleCenter => TextAlignmentOptions.Midline,
                TextAnchor.MiddleLeft => TextAlignmentOptions.MidlineLeft,
                TextAnchor.UpperLeft => TextAlignmentOptions.TopLeft,
                TextAnchor.UpperCenter => TextAlignmentOptions.Top,
                TextAnchor.LowerCenter => TextAlignmentOptions.Bottom,
                TextAnchor.MiddleRight => TextAlignmentOptions.MidlineRight,
                _ => TextAlignmentOptions.MidlineLeft,
            };
            t.color = color;
            t.textWrappingMode = TextWrappingModes.Normal;
            t.overflowMode = TextOverflowModes.Truncate;
            t.raycastTarget = false;
            return t;
        }
    }
}
