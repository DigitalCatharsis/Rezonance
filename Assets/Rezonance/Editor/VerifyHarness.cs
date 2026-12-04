using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace Resonance.Verify
{
    /// <summary>
    /// Step-based play-mode test harness for the input/UI fixes (items 2-7 of the demo review).
    /// Menus: Rezonance/Verify/Run starts the sequence (enters play mode), Stop aborts.
    /// Results appear in the console as "VERIFY ..." lines; screenshots land in the project root.
    /// Works with a throttled player loop: invokes handlers directly instead of simulating devices.
    /// </summary>
    [InitializeOnLoad]
    public static class VerifyHarness
    {
        const string ScenePath = "Assets/Rezonance/Scenes/VN_Demo.unity";
        const string StepKey = "rezonance.verify.step";
        const int LastStep = 14;
        const string ChoicesKey = "rezonance.verify.choices";
        const int ChoicesLastStep = 6;
        const string SubmenuKey = "rezonance.verify.submenu";
        const int SubmenuLastStep = 7;
        const string RewindKey = "rezonance.verify.rewind";
        const int RewindLastStep = 5;
        const string CastKey2 = "rezonance.verify.cast";
        const int CastLastStep = 7;
        const string GpKey = "rezonance.verify.gplay";
        const int GpLastStep = 5;
        const string TestFlag = "A1_IRENA_ASKED_ABOUT_RUSH";

        static int passes, fails;
        static readonly System.Collections.Generic.List<string> failLog = new System.Collections.Generic.List<string>();

        static VerifyHarness()
        {
            EditorApplication.update += OnEditorUpdate;
        }

        [MenuItem("Rezonance/Verify/Run")]
        public static void Run()
        {
            passes = fails = 0;
            failLog.Clear();
            SessionState.SetInt(StepKey, 1);
            if (!EditorApplication.isPlaying)
            {
                if (System.IO.Path.GetFileName(EditorSceneManager.GetActiveScene().path) != "VN_Demo")
                {
                    EditorSceneManager.SaveOpenScenes();
                    EditorSceneManager.OpenScene(ScenePath);
                }
                EditorApplication.isPlaying = true;
            }
            Debug.Log("VERIFY START");
        }

        [MenuItem("Rezonance/Verify/Check Strikethrough")]
        public static void RunChoices()
        {
            passes = fails = 0;
            failLog.Clear();
            restarted = false;
            SessionState.SetInt(ChoicesKey, 1);
            if (!EditorApplication.isPlaying)
            {
                if (System.IO.Path.GetFileName(EditorSceneManager.GetActiveScene().path) != "VN_Demo")
                {
                    EditorSceneManager.SaveOpenScenes();
                    EditorSceneManager.OpenScene(ScenePath);
                }
                EditorApplication.isPlaying = true;
            }
            Debug.Log("VERIFY START (strikethrough)");
        }

        [MenuItem("Rezonance/Verify/Check Submenu Return")]
        public static void RunSubmenu()
        {
            passes = fails = 0;
            failLog.Clear();
            restarted = false;
            SessionState.SetInt(SubmenuKey, 1);
            if (!EditorApplication.isPlaying)
            {
                if (System.IO.Path.GetFileName(EditorSceneManager.GetActiveScene().path) != "VN_Demo")
                {
                    EditorSceneManager.SaveOpenScenes();
                    EditorSceneManager.OpenScene(ScenePath);
                }
                EditorApplication.isPlaying = true;
            }
            Debug.Log("VERIFY START (submenu return)");
        }

        [MenuItem("Rezonance/Verify/Check Rewind")]
        public static void RunRewind()
        {
            passes = fails = 0;
            failLog.Clear();
            SessionState.SetInt(RewindKey, 1);
            if (!EditorApplication.isPlaying)
            {
                if (System.IO.Path.GetFileName(EditorSceneManager.GetActiveScene().path) != "VN_Demo")
                {
                    EditorSceneManager.SaveOpenScenes();
                    EditorSceneManager.OpenScene(ScenePath);
                }
                EditorApplication.isPlaying = true;
            }
            Debug.Log("VERIFY START (rewind)");
        }

        [MenuItem("Rezonance/Verify/Check Cast")]
        public static void RunCast()
        {
            passes = fails = 0;
            failLog.Clear();
            SessionState.SetInt(CastKey2, 1);
            if (!EditorApplication.isPlaying)
            {
                if (System.IO.Path.GetFileName(EditorSceneManager.GetActiveScene().path) != "VN_Demo")
                {
                    EditorSceneManager.SaveOpenScenes();
                    EditorSceneManager.OpenScene(ScenePath);
                }
                EditorApplication.isPlaying = true;
            }
            Debug.Log("VERIFY START (cast)");
        }

        [MenuItem("Rezonance/Verify/Check Gameplay Rewind")]
        public static void RunGameplay()
        {
            passes = fails = 0;
            failLog.Clear();
            SessionState.SetInt(GpKey, 1);
            if (!EditorApplication.isPlaying)
            {
                if (System.IO.Path.GetFileName(EditorSceneManager.GetActiveScene().path) != "VN_Demo")
                {
                    EditorSceneManager.SaveOpenScenes();
                    EditorSceneManager.OpenScene(ScenePath);
                }
                EditorApplication.isPlaying = true;
            }
            Debug.Log("VERIFY START (gameplay rewind)");
        }

        [MenuItem("Rezonance/Verify/Stop")]
        public static void Abort()
        {
            SessionState.SetInt(StepKey, 0);
            SessionState.SetInt(CastKey2, 0);
            SessionState.SetInt(GpKey, 0);
            Debug.Log("VERIFY ABORTED");
        }

        [MenuItem("Rezonance/Verify/Status")]
        public static void Status()
        {
            Debug.Log("VERIFY STATUS step=" + SessionState.GetInt(StepKey, 0) + " playing=" + EditorApplication.isPlaying);
        }

        static void OnEditorUpdate()
        {
            int step = SessionState.GetInt(StepKey, 0);
            if (step > 0 && EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isCompiling && !EditorApplication.isUpdating)
            {
                try
                {
                    if (Advance(step))
                    {
                        step++;
                        if (step > LastStep)
                        {
                            SessionState.SetInt(StepKey, 0);
                            Debug.Log("VERIFY DONE PASS=" + passes + " FAIL=" + fails +
                                      (failLog.Count > 0 ? " | " + string.Join(" ;; ", failLog) : ""));
                            EditorApplication.isPlaying = false;
                        }
                        else SessionState.SetInt(StepKey, step);
                    }
                }
                catch (Exception e)
                {
                    Fail("step " + step + " exception: " + e.Message);
                }
                return;
            }

            int cstep = SessionState.GetInt(ChoicesKey, 0);
            if (cstep > 0 && EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isCompiling && !EditorApplication.isUpdating)
            {
                try
                {
                    if (AdvanceChoices(cstep))
                    {
                        cstep++;
                        if (cstep > ChoicesLastStep)
                        {
                            SessionState.SetInt(ChoicesKey, 0);
                            Debug.Log("VERIFY DONE (strikethrough) PASS=" + passes + " FAIL=" + fails +
                                      (failLog.Count > 0 ? " | " + string.Join(" ;; ", failLog) : ""));
                            EditorApplication.isPlaying = false;
                        }
                        else SessionState.SetInt(ChoicesKey, cstep);
                    }
                }
                catch (Exception e)
                {
                    Fail("choices step " + cstep + " exception: " + e.Message);
                }
                return;
            }

            int sstep = SessionState.GetInt(SubmenuKey, 0);
            if (sstep > 0 && EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isCompiling && !EditorApplication.isUpdating)
            {
                try
                {
                    if (AdvanceSubmenu(sstep))
                    {
                        sstep++;
                        if (sstep > SubmenuLastStep)
                        {
                            SessionState.SetInt(SubmenuKey, 0);
                            Debug.Log("VERIFY DONE (submenu) PASS=" + passes + " FAIL=" + fails +
                                      (failLog.Count > 0 ? " | " + string.Join(" ;; ", failLog) : ""));
                            EditorApplication.isPlaying = false;
                        }
                        else SessionState.SetInt(SubmenuKey, sstep);
                    }
                }
                catch (Exception e)
                {
                    Fail("submenu step " + sstep + " exception: " + e.Message);
                }
                return;
            }

            int kstep = SessionState.GetInt(CastKey2, 0);
            if (kstep > 0 && EditorApplication.isPlayingOrWillChangePlaymode
                && !EditorApplication.isCompiling && !EditorApplication.isUpdating)
            {
                try
                {
                    if (AdvanceCast(kstep))
                    {
                        kstep++;
                        if (kstep > CastLastStep)
                        {
                            SessionState.SetInt(CastKey2, 0);
                            Debug.Log("VERIFY DONE (cast) PASS=" + passes + " FAIL=" + fails +
                                      (failLog.Count > 0 ? " | " + string.Join(" ;; ", failLog) : ""));
                            EditorApplication.isPlaying = false;
                        }
                        else SessionState.SetInt(CastKey2, kstep);
                    }
                }
                catch (Exception e)
                {
                    Fail("cast step " + kstep + " exception: " + e.Message);
                }
                return;
            }

            int gstep = SessionState.GetInt(GpKey, 0);
            if (gstep > 0 && EditorApplication.isPlayingOrWillChangePlaymode
                && !EditorApplication.isCompiling && !EditorApplication.isUpdating)
            {
                try
                {
                    if (AdvanceGameplay(gstep))
                    {
                        gstep++;
                        if (gstep > GpLastStep)
                        {
                            SessionState.SetInt(GpKey, 0);
                            Debug.Log("VERIFY DONE (gameplay rewind) PASS=" + passes + " FAIL=" + fails +
                                      (failLog.Count > 0 ? " | " + string.Join(" ;; ", failLog) : ""));
                            EditorApplication.isPlaying = false;
                        }
                        else SessionState.SetInt(GpKey, gstep);
                    }
                }
                catch (Exception e)
                {
                    Fail("gameplay step " + gstep + " exception: " + e.Message);
                }
                return;
            }

            int rstep = SessionState.GetInt(RewindKey, 0);
            if (rstep <= 0 || !EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            try
            {
                if (!AdvanceRewind(rstep)) return;
            }
            catch (Exception e)
            {
                Fail("rewind step " + rstep + " exception: " + e.Message);
            }
            rstep++;
            if (rstep > RewindLastStep)
            {
                SessionState.SetInt(RewindKey, 0);
                Debug.Log("VERIFY DONE (rewind) PASS=" + passes + " FAIL=" + fails +
                          (failLog.Count > 0 ? " | " + string.Join(" ;; ", failLog) : ""));
                EditorApplication.isPlaying = false;
            }
            else SessionState.SetInt(RewindKey, rstep);
        }

        // Returns true when the step is complete (may be called several times while waiting).
        static bool Advance(int step)
        {
            var boot = Obj("Resonance.Scenario.ScenarioBootstrap", "Instance");
            if (boot == null) return false;
            var runtime = Prop(boot, "Runtime");
            var view = Obj("Resonance.Scenario.VnView", "Instance");
            var ui = Obj("Resonance.Scenario.VnUi", "Instance");
            if (runtime == null || view == null || ui == null) return false;
            var uiTf = ((Component)ui).transform;
            var viewTf = ((Component)view).transform;

            switch (step)
            {
                case 1:
                    Check(true, "bootstrap + view + ui live");
                    return true;

                case 2:
                    Check(uiTf.Find("MainMenu") != null, "main menu page present");
                    Shot(view, "verify_01_mainmenu");
                    return true;

                case 3:
                {
                    var page = uiTf.Find("MainMenu");
                    if (page == null) return true;
                    var btns = page.GetComponentsInChildren<Button>(true);
                    Button newGame = null;
                    foreach (var b in btns)
                        if (b.name.Contains("NEW") || b.name.Contains("\u041D\u041E\u0412\u0410")) newGame = b;
                    if (newGame == null && btns.Length > 1) newGame = btns[1];
                    Check(newGame != null, "NEW GAME button found");
                    if (newGame != null) newGame.onClick.Invoke();
                    return true;
                }

                case 4:
                {
                    var stage = Prop(runtime, "Stage").ToString();
                    Check(stage != "Idle", "runtime started, stage=" + stage);
                    Check(!HasPage(ui, "MainMenu"), "main menu closed after NEW GAME click");
                    return true;
                }

                case 5:
                {
                    // Demo headings are level >= 2: the run must never park on an invisible card.
                    var stage = Prop(runtime, "Stage").ToString();
                    var cur = Prop(runtime, "Current");
                    bool onHeading = cur != null && Prop(cur, "Kind").ToString() == "Heading";
                    Check(stage != "AwaitingCard" || !onHeading, "no invisible card stop at start (stage=" + stage + ")");
                    FinishTyping(view); // a click while the typewriter runs only completes it
                    int pc0 = (int)Prop(runtime, "Pc");
                    ClickUi(view, "Background");
                    int pc1 = (int)Prop(runtime, "Pc");
                    Check(pc1 > pc0, "background click advanced pc " + pc0 + "->" + pc1);
                    return true;
                }

                case 6:
                {
                    for (int i = 0; i < 10; i++)
                    {
                        var st = Prop(runtime, "Stage").ToString();
                        if (st == "AwaitingChoice" || st == "Finished") break;
                        var cur = Prop(runtime, "Current");
                        if (cur != null && Prop(cur, "Kind").ToString() == "Heading")
                            Fail("stopped on structural heading level " + (int)Prop(cur, "Level") + " (item 4)");
                        ClickUi(view, "Background");
                    }
                    Pass("first statements pass structural headings without stopping");
                    return true;
                }

                case 7:
                {
                    int guard = 0;
                    while (Prop(runtime, "Stage").ToString() != "AwaitingChoice" && guard++ < 80)
                        ClickUi(view, "Background");
                    Check(guard < 80, "reached AwaitingChoice after " + guard + " clicks");
                    var menu = Prop(runtime, "Current");
                    var choices = Prop(menu, "Choices") as System.Collections.IEnumerable;
                    var first = FirstChoice(choices, runtime);
                    Check(first.ok, "selectable choice found");
                    Call(runtime, "SelectChoice", first.def);
                    var cur = Prop(runtime, "Current");
                    bool blocked = cur != null && Prop(cur, "Kind").ToString() == "Heading" && (int)Prop(cur, "Level") > 1;
                    Check(!blocked, "item 4: after choice result is immediate (stage=" + Prop(runtime, "Stage") + ")");
                    return true;
                }

                case 8:
                {
                    int guard = 0;
                    while (Prop(runtime, "Stage").ToString() != "AwaitingAdvance" && guard++ < 60)
                        ClickUi(view, "Background");
                    FinishTyping(view); // a click while the typewriter runs only completes it
                    int pc0 = (int)Prop(runtime, "Pc");
                    ClickUi(view, "Background");
                    int pc1 = (int)Prop(runtime, "Pc");
                    Check(pc1 > pc0, "item 2: left click advances dialogue (pc " + pc0 + "->" + pc1 + ")");
                    Shot(view, "verify_02_ingame");
                    return true;
                }

                case 9:
                {
                    var bgImg = viewTf.Find("Background").GetComponent<Image>();
                    var bdImg = viewTf.Find("Backdrop").GetComponent<Image>();
                    Check(bgImg != null && bgImg.raycastTarget, "background raycastTarget=true");
                    Check(bdImg != null && !bdImg.raycastTarget, "backdrop raycastTarget=false");
                    var dlg = viewTf.Find("DialoguePanel");
                    Check(dlg != null && dlg.GetComponent<Button>() != null, "dialogue panel has advance button");
                    return true;
                }

                case 10:
                {
                    Call(ui, "OpenBacklog", null);
                    var page = uiTf.Find("Backlog");
                    Check(page != null, "backlog page opened");
                    if (page == null) return true;
                    var scrollTf = page.Find("Panel/Scroll");
                    var scroll = scrollTf != null ? scrollTf.GetComponent<ScrollRect>() : null;
                    Check(scroll != null, "backlog scroll rect found");
                    if (scroll != null)
                        Check(Mathf.Abs(scroll.verticalNormalizedPosition) < 0.01f,
                              "item 5: backlog scrolled to bottom (pos=" + scroll.verticalNormalizedPosition + ")");
                    int speakers = 0;
                    foreach (var tmp in page.GetComponentsInChildren<TMPro.TMP_Text>(true))
                        if (tmp.name == "Name" && !string.IsNullOrEmpty(tmp.text)) speakers++;
                    Check(speakers > 0, "item 6: backlog shows " + speakers + " speaker names");
                    Shot(view, "verify_03_backlog");
                    return true;
                }

                case 11:
                {
                    var page = uiTf.Find("Backlog");
                    Check(page != null, "backlog open before close test");
                    if (page != null)
                    {
                        Button x = null;
                        foreach (var b in page.GetComponentsInChildren<Button>(true))
                            if (b.name.StartsWith("SmallBtn_")) { x = b; break; }
                        Check(x != null, "backlog has X close button");
                        if (x != null) x.onClick.Invoke();
                        Check(!HasPage(ui, "Backlog"), "item 7: backlog closed by mouse X");
                    }
                    Call(ui, "OpenSettings", null);
                    var sp = uiTf.Find("Settings");
                    Check(sp != null && sp.GetComponent<Button>() != null, "settings dim-click close wired");
                    Shot(view, "verify_04_settings");
                    var skipBtn = FindSkipToggle(sp);
                    Check(skipBtn != null, "settings has Ctrl-skip row");
                    var settingsObj = Obj("Resonance.Scenario.ScenarioSettings", "Current");
                    bool before = settingsObj != null && (bool)Prop(settingsObj, "SkipEverything");
                    if (skipBtn != null) skipBtn.onClick.Invoke();
                    Check(settingsObj != null && (bool)Prop(settingsObj, "SkipEverything") != before, "Ctrl-skip setting toggled");
                    if (sp != null && sp.GetComponent<Button>() != null) sp.GetComponent<Button>().onClick.Invoke();
                    Check(!HasPage(ui, "Settings"), "settings closed by dim click");
                    return true;
                }

                case 12:
                {
                    var hud = viewTf.Find("HudButtons/Skip");
                    Check(hud != null && hud.GetComponent<Button>() != null, "HUD skip button exists");
                    var lbl = hud != null ? hud.GetComponentInChildren<TMPro.TMP_Text>() : null;
                    Debug.Log("VERIFY info: HUD skip label = " + (lbl != null ? lbl.text : "null"));
                    Call(view, "ToggleSkipMode", null);
                    var settings = Obj("Resonance.Scenario.ScenarioSettings", "Current");
                    bool nowAll = (bool)Prop(settings, "SkipEverything");
                    string file = Path.Combine(Application.persistentDataPath, "Rezonance", "settings.json");
                    string txt = File.Exists(file) ? File.ReadAllText(file) : "";
                    Check(txt.Contains("\"skipAll\":" + (nowAll ? "true" : "false")), "item 3: skipAll=" + nowAll + " persisted to settings.json");
                    Call(view, "ToggleSkipMode", null);
                    Check(Prop(runtime, "CurrentWasSeen") != null, "runtime exposes CurrentWasSeen");
                    return true;
                }

                case 13:
                {
                    Call(ui, "OpenMainMenu", null);
                    var mm = uiTf.Find("MainMenu");
                    Check(mm != null && mm.GetComponent<Button>() == null, "item 7 guard: main menu not dim-click closable");
                    return true;
                }

                case 14:
                    Shot(view, "verify_05_final");
                    return true;
            }
            return true;
        }

        // Pages are removed from VnUi._stack synchronously but destroyed at end of frame,
        // so hierarchy Find would see ghosts within the same editor tick.
        static bool HasPage(object ui, string name)
        {
            var f = ui.GetType().GetField("_stack", BindingFlags.NonPublic | BindingFlags.Instance);
            var stack = f != null ? f.GetValue(ui) as System.Collections.IEnumerable : null;
            if (stack == null) return false;
            foreach (var e in stack)
                if (e is RectTransform rt && rt.name == name) return true;
            return false;
        }

        static bool restarted;
        static bool AdvanceChoices(int step)
        {
            var boot = Obj("Resonance.Scenario.ScenarioBootstrap", "Instance");
            var runtime = boot != null ? Prop(boot, "Runtime") : null;
            var view = Obj("Resonance.Scenario.VnView", "Instance");
            if (boot == null || runtime == null || view == null) return false;

            switch (step)
            {
                case 1:
                    Check(true, "strikethrough: bootstrap + runtime + view live");
                    return true;

                case 2:
                {
                    if (!restarted)
                    {
                        var program = Prop(boot, "Program");
                        var menuById = Prop(program, "MenuById") as System.Collections.IDictionary;
                        Check(menuById != null && menuById.Contains("M006"), "M006 registered");
                        int idx = (int)menuById["M006"];
                        var restart = runtime.GetType().GetMethod("RestartTo");
                        restart.Invoke(runtime, new object[] { idx, null, new string[] { "C019" }, null, null, null });
                        restarted = true;
                    }
                    var stage = Prop(runtime, "Stage").ToString();
                    var cur = Prop(runtime, "Current");
                    bool onMenu = stage == "AwaitingChoice" && cur != null && (Prop(cur, "Kind").ToString() == "Menu");
                    if (!onMenu) { Fail("strikethrough: RestartTo(M006) did not park on the menu (stage=" + stage + ")"); return true; }
                    Pass("strikethrough: menu M006 open with C019 pre-used");
                    return true;
                }

                case 3:
                {
                    Check(ChoiceStruck(view, "C019"), "C019 (один_раз, used) struck through");
                    Check(!ChoiceInteractable(view, "C019"), "C019 not clickable");
                    Check(!ChoiceStruck(view, "C020"), "C020 (unused) not struck");
                    Check(ChoiceInteractable(view, "C020"), "C020 clickable");
                    return true;
                }

                case 4:
                {
                    var cur = Prop(runtime, "Current");
                    var choices = Prop(cur, "Choices") as System.Collections.IEnumerable;
                    object def = null;
                    foreach (var ch in choices)
                        if ((Prop(ch, "Id") as string) == "C020") { def = ch; break; }
                    Check(def != null, "C020 def found");
                    if (def != null) Call(runtime, "SelectChoice", def);
                    return true;
                }

                case 5:
                {
                    int guard = 0;
                    while (guard++ < 500)
                    {
                        var stage = Prop(runtime, "Stage").ToString();
                        if (stage == "Finished") { Fail("strikethrough: scenario ended before returning to M006"); return true; }
                        var cur = Prop(runtime, "Current");
                        if (stage == "AwaitingChoice" && cur != null && Prop(cur, "Kind").ToString() == "Menu"
                            && (Prop(cur, "MenuId") as string) == "M006")
                        {
                            Pass("strikethrough: returned to M006 after " + guard + " advances");
                            return true;
                        }
                        if (stage == "AwaitingAdvance" || stage == "AwaitingCard")
                            runtime.GetType().GetMethod("Advance").Invoke(runtime, null);
                        else if (stage == "AwaitingChoice") break; // stuck on another menu
                    }
                    return true;
                }

                case 6:
                {
                    var runtime2 = Prop(Obj("Resonance.Scenario.ScenarioBootstrap", "Instance"), "Runtime");
                    var usedFlag = runtime2.GetType().GetMethod("IsChoiceUsed").Invoke(runtime2, new object[] { "C020" });
                    Check((bool)usedFlag, "runtime marks C020 used");
                    Check(ChoiceStruck(view, "C020"), "item: C020 (многоразовый, used) struck through");
                    Check(ChoiceInteractable(view, "C020"), "C020 stays clickable after use");
                    Check(!ChoiceStruck(view, "C021"), "C021 (unused) not struck");
                    Shot(view, "verify_06_strikethrough");
                    return true;
                }
            }
            return true;
        }

        // Dev-mode wheel rewind: flags must roll back with the position and come back on re-advance.
        static bool AdvanceRewind(int step)
        {
            var boot = Obj("Resonance.Scenario.ScenarioBootstrap", "Instance");
            var runtime = boot != null ? Prop(boot, "Runtime") : null;
            var view = Obj("Resonance.Scenario.VnView", "Instance");
            if (boot == null || runtime == null || view == null) return false;
            var rt = runtime.GetType();

            switch (step)
            {
                case 1:
                    Call(boot, "StartNewGame", null);
                    Check(true, "rewind: game started");
                    return true;

                case 2:
                {
                    var program = Prop(boot, "Program");
                    var menuById = Prop(program, "MenuById") as System.Collections.IDictionary;
                    Check(menuById != null && menuById.Contains("M011"), "rewind: M011 registered");
                    if (menuById == null || !menuById.Contains("M011")) return true;
                    int idx = (int)menuById["M011"];
                    rt.GetMethod("RestartTo").Invoke(runtime, new object[] { idx, null, null, null, null, null });
                    var st0 = Prop(runtime, "Stage").ToString();
                    var cur0 = Prop(runtime, "Current");
                    Check(st0 == "AwaitingChoice" && cur0 != null && (Prop(cur0, "MenuId") as string) == "M011",
                          "rewind: M011 open after RestartTo (stage=" + st0 + ")");
                    PickChoice(runtime, "C037", "rewind");
                    int guard = 0;
                    while (guard++ < 50)
                    {
                        var f = Prop(runtime, "Flags") as System.Collections.IDictionary;
                        if (f != null && f.Contains(TestFlag)) break;
                        var stage = Prop(runtime, "Stage").ToString();
                        if (stage != "AwaitingAdvance" && stage != "AwaitingCard") break;
                        rt.GetMethod("Advance").Invoke(runtime, null);
                    }
                    var f2 = Prop(runtime, "Flags") as System.Collections.IDictionary;
                    Check(f2 != null && f2.Contains(TestFlag), "rewind: flag " + TestFlag + " set after C037 branch");
                    int snaps = (int)Prop(runtime, "SnapshotCount");
                    Check(snaps >= 2, "rewind: snapshots recorded (" + snaps + ")");
                    return true;
                }

                case 3:
                {
                    int histBefore = ((System.Collections.ICollection)Prop(runtime, "History")).Count;
                    int done = (int)rt.GetMethod("Rewind").Invoke(runtime, new object[] { 1 });
                    Check(done == 1, "rewind: one step performed");
                    var f = Prop(runtime, "Flags") as System.Collections.IDictionary;
                    Check(f != null && !f.Contains(TestFlag), "rewind: flag " + TestFlag + " rolled back");
                    int histAfter = ((System.Collections.ICollection)Prop(runtime, "History")).Count;
                    Check(histAfter < histBefore, "rewind: history shortened " + histBefore + "->" + histAfter);
                    var stage = Prop(runtime, "Stage").ToString();
                    var cur = Prop(runtime, "Current");
                    Check(stage == "AwaitingChoice" && cur != null && (Prop(cur, "MenuId") as string) == "M011",
                          "rewind: back on M011 with C037 selectable (stage=" + stage + ")");
                    Check(!(bool)rt.GetMethod("IsChoiceUsed").Invoke(runtime, new object[] { "C037" }),
                          "rewind: C037 no longer marked used");
                    return true;
                }

                case 4:
                {
                    // Re-choose C037: the flag must be applied again; then deepen the journal.
                    PickChoice(runtime, "C037", "rewind");
                    int guard = 0;
                    while (guard++ < 40 && SnapshotCount(rt, runtime) < 5)
                    {
                        var stage = Prop(runtime, "Stage").ToString();
                        if (stage != "AwaitingAdvance" && stage != "AwaitingCard") break;
                        rt.GetMethod("Advance").Invoke(runtime, null);
                    }
                    var f2 = Prop(runtime, "Flags") as System.Collections.IDictionary;
                    Check(f2 != null && f2.Contains(TestFlag), "rewind: flag restored after re-advance");
                    Check(SnapshotCount(rt, runtime) >= 4, "rewind: journal deep enough for multi-step (" + SnapshotCount(rt, runtime) + ")");
                    return true;
                }

                case 5:
                {
                    int done = (int)rt.GetMethod("Rewind").Invoke(runtime, new object[] { 9999 });
                    Check(done >= 3, "rewind: multi-step rewind performed (" + done + ")");
                    var f = Prop(runtime, "Flags") as System.Collections.IDictionary;
                    Check(f != null && !f.Contains(TestFlag), "rewind: flag absent after full rewind");
                    Check(SnapshotCount(rt, runtime) == 1, "rewind: journal left with current point only (" + SnapshotCount(rt, runtime) + ")");
                    var stage = Prop(runtime, "Stage").ToString();
                    Check(stage != "Finished" && stage != "Idle", "rewind: still in scene after rewind (stage=" + stage + ")");
                    Shot(view, "verify_08_rewind");
                    return true;
                }
            }
            return true;
        }

        // V3 cast/cast_update: the composition lives in the runtime; the view mirrors it
        // with one portrait slot per visible member and highlights the active speaker.
        static int castSetIdx = -1, updateIdx = -1;

        static bool AdvanceCast(int step)
        {
            var boot = Obj("Resonance.Scenario.ScenarioBootstrap", "Instance");
            var runtime = boot != null ? Prop(boot, "Runtime") : null;
            var view = Obj("Resonance.Scenario.VnView", "Instance");
            if (boot == null || runtime == null || view == null) return false;
            var rt = runtime.GetType();

            switch (step)
            {
                case 1:
                {
                    // Close the start-up main menu so the portrait band is visible for the shot.
                    var ui = Obj("Resonance.Scenario.VnUi", "Instance");
                    var page = ui != null ? ((Component)ui).transform.Find("MainMenu") : null;
                    if (page != null)
                    {
                        var btns = page.GetComponentsInChildren<Button>(true);
                        Button newGame = null;
                        foreach (var b in btns)
                            if (b.name.Contains("NEW") || b.name.Contains("НОВА")) { newGame = b; break; }
                        if (newGame == null && btns.Length > 1) newGame = btns[1];
                        if (newGame != null) newGame.onClick.Invoke();
                    }
                    var code = Prop(Prop(boot, "Program"), "Code") as System.Collections.IList;
                    castSetIdx = FindCastSet(code, 2);
                    updateIdx = FindCastUpdateWithPosition(code);
                    Check(castSetIdx >= 0, "cast: compiler emitted a multi-member cast set (code idx " + castSetIdx + ")");
                    Check(updateIdx >= 0, "cast: compiler emitted a positioned cast_update (code idx " + updateIdx + ")");
                    return true;
                }

                case 2:
                {
                    if (castSetIdx < 0) { Fail("cast: no cast set to test"); return true; }
                    rt.GetMethod("RestartTo").Invoke(runtime, new object[] { castSetIdx, null, null, null, null, null });
                    var cast = CastList(runtime);
                    var vis = VisibleKeys(cast);
                    Check(vis.Count >= 2, "cast: set applied, " + vis.Count + " visible members");
                    Check(DistinctPositions(cast), "cast: visible members occupy distinct positions");
                    Check(SlotCount(view) == vis.Count, "cast: view built one slot per visible member (" + SlotCount(view) + "/" + vis.Count + ")");
                    Check(Prop(runtime, "LastError") == null, "cast: no engine error after set");
                    Check(SlotsWithSprite(view) > 0, "cast: " + SlotsWithSprite(view) + " portrait(s) resolved from registry");
                    return true;
                }

                case 3:
                {
                    var keys = VisibleKeys(CastList(runtime));
                    if (keys.Count == 0) { Fail("cast: composition empty before highlight test"); return true; }
                    string speaker = null;
                    int guard = 0;
                    while (guard++ < 40)
                    {
                        var cur = Prop(runtime, "Current");
                        if (cur != null && Prop(cur, "Kind").ToString() == "Line")
                        {
                            string sp = SpeakerKey(cur);
                            if (!string.IsNullOrEmpty(sp) && keys.Contains(sp)) { speaker = sp; break; }
                        }
                        if (!CastStepForward(runtime, rt)) break;
                    }
                    Check(speaker != null, "cast: parked on a line spoken by a composition member (" + speaker + ")");
                    Check(ActiveKey(view) == speaker, "cast: view marks the active speaker (activeKey=" + ActiveKey(view) + ")");
                    return true;
                }

                case 4:
                {
                    int before = CastList(runtime).Count;
                    int beforeSlots = SlotCount(view);
                    var allKeys = MemberKeys(CastList(runtime));
                    bool found = false;
                    int guard = 0;
                    while (guard++ < 60)
                    {
                        var cur = Prop(runtime, "Current");
                        if (cur != null && Prop(cur, "Kind").ToString() == "Line")
                        {
                            string sp = SpeakerKey(cur);
                            if (!string.IsNullOrEmpty(sp) && !allKeys.Contains(sp)) { found = true; break; }
                        }
                        if (!CastStepForward(runtime, rt)) break;
                    }
                    Check(found, "cast: reached a line by a speaker outside the composition");
                    Check(CastList(runtime).Count == before, "cast: off-composition speaker left the composition unchanged");
                    Check(SlotCount(view) == beforeSlots, "cast: off-composition speaker created no portrait slot");
                    return true;
                }

                case 5:
                {
                    if (updateIdx < 0) { Fail("cast: no positioned cast_update to test"); return true; }
                    rt.GetMethod("RestartTo").Invoke(runtime, new object[] { updateIdx, null, null, null, null, null });
                    var cast = CastList(runtime);
                    Check(cast.Count >= 1, "cast: update on empty composition introduces members (" + cast.Count + ")");
                    Check(AllPositioned(cast), "cast: introduced members carry positions");
                    Check(Prop(runtime, "LastError") == null, "cast: no engine error after positioned update");
                    return true;
                }

                case 6:
                {
                    if (castSetIdx < 0) { Fail("cast: no cast set for rewind"); return true; }
                    rt.GetMethod("RestartTo").Invoke(runtime, new object[] { castSetIdx, null, null, null, null, null });
                    int guard = 0;
                    while (guard++ < 5 && SnapshotCount(rt, runtime) < 2 && CastStepForward(runtime, rt)) { }
                    Check(SnapshotCount(rt, runtime) >= 2, "cast: snapshots recorded after set (" + SnapshotCount(rt, runtime) + ")");
                    int done = (int)rt.GetMethod("Rewind").Invoke(runtime, new object[] { 1 });
                    Check(done >= 1, "cast: rewind across the cast boundary performed");
                    var vis = VisibleKeys(CastList(runtime));
                    Check(vis.Count >= 2, "cast: composition restored after rewind (" + vis.Count + ")");
                    Check(SlotCount(view) == vis.Count, "cast: view re-synced slots after rewind");
                    return true;
                }

                case 7:
                    Shot(view, "verify_09_cast");
                    return true;
            }
            return true;
        }

        // advance one park; auto-pick the first selectable choice; false when the run cannot move on.
        static bool CastStepForward(object runtime, System.Type rt)
        {
            var stage = Prop(runtime, "Stage").ToString();
            if (stage == "AwaitingAdvance" || stage == "AwaitingCard")
            {
                rt.GetMethod("Advance").Invoke(runtime, null);
                return true;
            }
            if (stage == "AwaitingChoice")
            {
                var cur = Prop(runtime, "Current");
                var choices = cur != null ? Prop(cur, "Choices") as System.Collections.IEnumerable : null;
                var first = FirstChoice(choices, runtime);
                if (!first.ok) return false;
                Call(runtime, "SelectChoice", first.def);
                return true;
            }
            return false;
        }

        // Rewind across the gameplay placeholder must never leave the modal stranded:
        // every non-gameplay presentation handler hides it, so restoring any pre-gameplay
        // park point closes it, and re-advancing re-opens it.
        static int gpIdx = -1;

        static bool AdvanceGameplay(int step)
        {
            var boot = Obj("Resonance.Scenario.ScenarioBootstrap", "Instance");
            var runtime = boot != null ? Prop(boot, "Runtime") : null;
            var view = Obj("Resonance.Scenario.VnView", "Instance");
            if (boot == null || runtime == null || view == null) return false;
            var rt = runtime.GetType();

            switch (step)
            {
                case 1:
                {
                    var ui = Obj("Resonance.Scenario.VnUi", "Instance");
                    var page = ui != null ? ((Component)ui).transform.Find("MainMenu") : null;
                    if (page != null)
                    {
                        var btns = page.GetComponentsInChildren<Button>(true);
                        Button newGame = null;
                        foreach (var b in btns)
                            if (b.name.Contains("NEW") || b.name.Contains("НОВА")) { newGame = b; break; }
                        if (newGame == null && btns.Length > 1) newGame = btns[1];
                        if (newGame != null) newGame.onClick.Invoke();
                    }
                    var code = Prop(Prop(boot, "Program"), "Code") as System.Collections.IList;
                    gpIdx = FindGameplayStart(code);
                    Check(gpIdx >= 0, "gameplay: found a restartable GameplayEnter segment (code idx " + gpIdx + ")");
                    return true;
                }

                case 2:
                {
                    if (gpIdx < 0) { Fail("gameplay: no usable gameplay segment"); return true; }
                    rt.GetMethod("RestartTo").Invoke(runtime, new object[] { gpIdx, null, null, null, null, null });
                    int guard = 0;
                    while (guard++ < 10 && Prop(runtime, "Stage").ToString() != "AwaitingGameplay" && CastStepForward(runtime, rt)) { }
                    Check(Prop(runtime, "Stage").ToString() == "AwaitingGameplay", "gameplay: parked in AwaitingGameplay");
                    Check(SnapshotCount(rt, runtime) >= 2, "gameplay: journal holds pre-gameplay + gameplay snapshots (" + SnapshotCount(rt, runtime) + ")");
                    Check(ModalActive(view), "gameplay: placeholder modal is open");
                    return true;
                }

                case 3:
                {
                    int done = (int)rt.GetMethod("Rewind").Invoke(runtime, new object[] { 1 });
                    Check(done >= 1, "gameplay: rewind across gameplay performed (" + done + ")");
                    var st = Prop(runtime, "Stage").ToString();
                    Check(st != "AwaitingGameplay", "gameplay: stage no longer gameplay after rewind (" + st + ")");
                    Check(!ModalActive(view), "gameplay: modal hidden after rewinding across gameplay");
                    return true;
                }

                case 4:
                {
                    int guard = 0;
                    while (guard++ < 10 && Prop(runtime, "Stage").ToString() != "AwaitingGameplay" && CastStepForward(runtime, rt)) { }
                    var st = Prop(runtime, "Stage").ToString();
                    Check(st == "AwaitingGameplay", "gameplay: re-entered gameplay after advancing (" + st + ")");
                    Check(ModalActive(view), "gameplay: modal shown again on re-entry");
                    Call(runtime, "CompleteGameplay", null);
                    Check(Prop(runtime, "Stage").ToString() != "AwaitingGameplay", "gameplay: completed via modal handler");
                    Check(!ModalActive(view), "gameplay: modal closed after completion");
                    return true;
                }

                case 5:
                    Shot(view, "verify_10_gameplay_rewind");
                    return true;
            }
            return true;
        }

        // Index of the Line/Narration park whose path to GameplayEnter only passes silent
        // statements (no menus/branches), so the segment can be replayed deterministically.
        static int FindGameplayStart(System.Collections.IList code)
        {
            if (code == null) return -1;
            for (int i = 0; i < code.Count; i++)
            {
                if (KindOf(code[i]) != "GameplayEnter") continue;
                for (int j = i - 1; j >= 0; j--)
                {
                    string k = KindOf(code[j]);
                    if (k == "Line" || k == "Narration" || k == "FrameCue" || k == "SoundCue") return j;
                    if (k != "Cast" && k != "SetFlag" && k != "AudioCommand") return -1;
                }
            }
            return -1;
        }

        static string KindOf(object stmt)
        {
            var k = Prop(stmt, "Kind");
            return k != null ? k.ToString() : "";
        }

        static bool ModalActive(object view)
        {
            var f = view.GetType().GetField("_gameplayModal", BindingFlags.NonPublic | BindingFlags.Instance);
            var rect = f != null ? f.GetValue(view) as RectTransform : null;
            return rect != null && rect.gameObject.activeSelf;
        }

        static string SpeakerKey(object stmt)
        {
            string id = Prop(stmt, "SpeakerId") as string;
            return string.IsNullOrEmpty(id) ? Prop(stmt, "Speaker") as string : id;
        }

        static System.Collections.Generic.List<object> CastList(object runtime)
        {
            var list = new System.Collections.Generic.List<object>();
            if (Prop(runtime, "Cast") is System.Collections.IEnumerable cast)
                foreach (var m in cast) list.Add(m);
            return list;
        }

        static System.Collections.Generic.List<string> VisibleKeys(System.Collections.Generic.List<object> cast)
        {
            var r = new System.Collections.Generic.List<string>();
            foreach (var m in cast)
                if (Prop(m, "Visible") is bool b && b) r.Add(Prop(m, "SpeakerId") as string);
            return r;
        }

        static System.Collections.Generic.List<string> MemberKeys(System.Collections.Generic.List<object> cast)
        {
            var r = new System.Collections.Generic.List<string>();
            foreach (var m in cast) r.Add(Prop(m, "SpeakerId") as string);
            return r;
        }

        static bool DistinctPositions(System.Collections.Generic.List<object> cast)
        {
            var seen = new System.Collections.Generic.HashSet<string>();
            foreach (var m in cast)
                if (Prop(m, "Visible") is bool b && b && !seen.Add(Prop(m, "Position") as string)) return false;
            return true;
        }

        static bool AllPositioned(System.Collections.Generic.List<object> cast)
        {
            foreach (var m in cast)
                if (string.IsNullOrEmpty(Prop(m, "Position") as string)) return false;
            return true;
        }

        static int FindCastSet(System.Collections.IList code, int minMembers)
        {
            if (code == null) return -1;
            for (int i = 0; i < code.Count; i++)
            {
                var s = code[i];
                if (Prop(s, "Kind").ToString() != "Cast") continue;
                if (Prop(s, "CastIsUpdate") is bool u && u) continue;
                if (Prop(s, "Cast") is System.Collections.IEnumerable mem)
                {
                    int c = 0;
                    foreach (var _ in mem) c++;
                    if (c >= minMembers) return i;
                }
            }
            return -1;
        }

        static int FindCastUpdateWithPosition(System.Collections.IList code)
        {
            if (code == null) return -1;
            for (int i = 0; i < code.Count; i++)
            {
                var s = code[i];
                if (Prop(s, "Kind").ToString() != "Cast") continue;
                if (!(Prop(s, "CastIsUpdate") is bool u && u)) continue;
                if (Prop(s, "Cast") is System.Collections.IEnumerable mem)
                    foreach (var m in mem)
                        if (!string.IsNullOrEmpty(Prop(m, "Position") as string)) return i;
            }
            return -1;
        }

        static System.Collections.IDictionary SlotsDict(object view)
        {
            var f = view.GetType().GetField("_slots", BindingFlags.NonPublic | BindingFlags.Instance);
            return f != null ? f.GetValue(view) as System.Collections.IDictionary : null;
        }

        static int SlotCount(object view)
        {
            var d = SlotsDict(view);
            return d != null ? d.Count : -1;
        }

        static string ActiveKey(object view)
        {
            var f = view.GetType().GetField("_activeKey", BindingFlags.NonPublic | BindingFlags.Instance);
            return f != null ? f.GetValue(view) as string : null;
        }

        static int SlotsWithSprite(object view)
        {
            var d = SlotsDict(view);
            if (d == null) return 0;
            int n = 0;
            foreach (System.Collections.DictionaryEntry e in d)
                if (Prop(e.Value, "Img") is Image img && img.sprite != null) n++;
            return n;
        }

        static Transform MenuPanel(object view)
        {
            var f = view.GetType().GetField("_menuPanel", BindingFlags.NonPublic | BindingFlags.Instance);
            return f != null ? f.GetValue(view) as Transform : null;
        }

        static GameObject ChoiceGo(object view, string id)
        {
            var panel = MenuPanel(view);
            return panel != null ? panel.Find("Choice_" + id)?.gameObject : null;
        }

        static bool ChoiceStruck(object view, string id)
        {
            var go = ChoiceGo(view, id);
            if (go == null) return false;
            var t = go.GetComponentInChildren<TMPro.TMP_Text>();
            return t != null && t.text.Contains("<s>");
        }

        static bool ChoiceInteractable(object view, string id)
        {
            var go = ChoiceGo(view, id);
            var b = go != null ? go.GetComponent<Button>() : null;
            return b != null && b.interactable;
        }

        // M013 (submenu of M011): both choices are один_раз; each branch must return to M013,
        // and after both are consumed the engine must not leave the player without a way forward.
        static bool AdvanceSubmenu(int step)
        {
            var boot = Obj("Resonance.Scenario.ScenarioBootstrap", "Instance");
            var runtime = boot != null ? Prop(boot, "Runtime") : null;
            var view = Obj("Resonance.Scenario.VnView", "Instance");
            if (boot == null || runtime == null || view == null) return false;

            switch (step)
            {
                case 1:
                    Check(true, "submenu: bootstrap + runtime + view live");
                    return true;

                case 2:
                {
                    var program = Prop(boot, "Program");
                    var menuById = Prop(program, "MenuById") as System.Collections.IDictionary;
                    Check(menuById != null && menuById.Contains("M013"), "M013 registered");
                    int idx = (int)menuById["M013"];
                    var restart = runtime.GetType().GetMethod("RestartTo");
                    // Real player path: M011 choice -> branch -> transition -> M013, so the stack holds M011.
                    restart.Invoke(runtime, new object[] { idx, null, null, new string[] { "M011" }, null, null });
                    var stage = Prop(runtime, "Stage").ToString();
                    var cur = Prop(runtime, "Current");
                    Check(stage == "AwaitingChoice" && cur != null && (Prop(cur, "MenuId") as string) == "M013",
                          "M013 open at start (stage=" + stage + ")");
                    return true;
                }

                case 3:
                    return PickChoice(runtime, "C044");

                case 4:
                    return WaitForMenu("M013", "after C044");

                case 5:
                    return PickChoice(runtime, "C045");

                case 6:
                    return WaitForMenu("M011", "after C045 (M013 exhausted -> parent menu)");

                case 7:
                {
                    // Both consumed: the engine must move the player somewhere with a clickable choice.
                    var cur = Prop(runtime, "Current");
                    bool clickable = AnyClickableChoice(view);
                    var stage = Prop(runtime, "Stage").ToString();
                    Debug.Log("VERIFY info: after both used stage=" + stage +
                              " menuId=" + (cur != null ? Prop(cur, "MenuId") : "null") +
                              " clickableChoices=" + clickable);
                    Check(clickable || stage != "AwaitingChoice",
                          "player is not stuck after both один_раз choices");
                    Shot(view, "verify_07_submenu");
                    return true;
                }
            }
            return true;
        }

        static int SnapshotCount(System.Type rt, object runtime) => (int)Prop(runtime, "SnapshotCount");

        static bool PickChoice(object runtime, string id, string label = "submenu")
        {
            var cur = Prop(runtime, "Current");
            var choices = cur != null ? Prop(cur, "Choices") as System.Collections.IEnumerable : null;
            object def = null;
            if (choices != null)
                foreach (var ch in choices)
                    if ((Prop(ch, "Id") as string) == id) { def = ch; break; }
            Check(def != null, label + ": choice " + id + " found");
            if (def != null) Call(runtime, "SelectChoice", def);
            return true;
        }

        static bool WaitForMenu(string menuId, string label)
        {
            var boot = Obj("Resonance.Scenario.ScenarioBootstrap", "Instance");
            var runtime = Prop(boot, "Runtime");
            var stage = Prop(runtime, "Stage").ToString();
            if (stage == "Finished") { Fail("submenu: scenario ended " + label + " without returning to " + menuId); return true; }
            var cur = Prop(runtime, "Current");
            if (stage == "AwaitingChoice" && cur != null && (Prop(cur, "MenuId") as string) == menuId)
            {
                Pass("submenu: returned to " + menuId + " " + label);
                return true;
            }
            if (stage == "AwaitingAdvance" || stage == "AwaitingCard")
            {
                runtime.GetType().GetMethod("Advance").Invoke(runtime, null);
                return false; // keep waiting
            }
            Fail("submenu: unexpected state " + label + " stage=" + stage +
                 " current=" + (cur != null ? Prop(cur, "Kind") + "/" + (Prop(cur, "MenuId") as string ?? Prop(cur, "Text") as string) : "null"));
            return true;
        }

        static bool AnyClickableChoice(object view)
        {
            var panel = MenuPanel(view);
            if (panel == null) return false;
            for (int i = 0; i < panel.childCount; i++)
            {
                var b = panel.GetChild(i).GetComponent<Button>();
                if (b != null && b.interactable) return true;
            }
            return false;
        }

        struct ChoiceInfo { public bool ok; public object def; }

        static ChoiceInfo FirstChoice(System.Collections.IEnumerable choices, object runtime)
        {
            if (choices == null) return default(ChoiceInfo);
            var isUsed = runtime.GetType().GetMethod("IsChoiceUsed");
            foreach (var ch in choices)
            {
                string id = Prop(ch, "Id") as string;
                string repeat = Prop(ch, "Repeat") as string;
                bool used = repeat == "\u043E\u0434\u0438\u043D_\u0440\u0430\u0437" && (bool)isUsed.Invoke(runtime, new object[] { id });
                if (!used) return new ChoiceInfo { ok = true, def = ch };
            }
            return default(ChoiceInfo);
        }

        static Button FindSkipToggle(Transform settingsPage)
        {
            if (settingsPage == null) return null;
            foreach (var b in settingsPage.GetComponentsInChildren<Button>(true))
            {
                var t = b.GetComponentInChildren<TMPro.TMP_Text>();
                if (t != null && (t.text.Contains("\u043F\u0440\u043E\u0447\u0438\u0442") || t.text.ToLowerInvariant().Contains("seen")
                                  || t.text.Contains("\u0412\u0421\u0415\u041C") || t.text.ToLowerInvariant().Contains("all")))
                    return b;
            }
            return null;
        }

        static void FinishTyping(object view)
        {
            var m = view.GetType().GetMethod("CompleteTyping", BindingFlags.NonPublic | BindingFlags.Instance);
            if (m != null) m.Invoke(view, null);
        }

        static void ClickUi(object view, string childPath)
        {
            var t = ((Component)view).transform.Find(childPath);
            var b = t != null ? t.GetComponent<Button>() : null;
            if (b != null) { b.onClick.Invoke(); return; }
            var m = view.GetType().GetMethod("OnAdvanceClick", BindingFlags.NonPublic | BindingFlags.Instance);
            if (m != null) m.Invoke(view, null);
        }

        static void Check(bool cond, string what)
        {
            if (cond) Pass(what);
            else Fail(what);
        }

        static void Pass(string what) { passes++; Debug.Log("VERIFY PASS: " + what); }
        static void Fail(string what) { fails++; failLog.Add(what); Debug.LogWarning("VERIFY FAIL: " + what); }

        static object Obj(string typeName, string prop)
        {
            var type = Type.GetType(typeName + ", Assembly-CSharp");
            if (type == null) return null;
            return type.GetProperty(prop, BindingFlags.Public | BindingFlags.Static).GetValue(null);
        }

        static object Prop(object o, string name)
        {
            if (o == null) return null;
            var p = o.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
            if (p != null) return p.GetValue(o);
            var f = o.GetType().GetField(name, BindingFlags.Public | BindingFlags.Instance);
            return f != null ? f.GetValue(o) : null;
        }

        static object Call(object o, string method, object arg)
        {
            var m = o.GetType().GetMethod(method, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (m == null) { Fail("method not found: " + method); return null; }
            return m.GetParameters().Length == 0 ? m.Invoke(o, null) : m.Invoke(o, new[] { arg });
        }

        // Offscreen capture: the Game view may be frozen/throttled, so render the canvas manually.
        static void Shot(object view, string name)
        {
            var canvas = ((Component)view).GetComponentInParent<Canvas>();
            if (canvas == null) { Fail("no canvas for screenshot"); return; }
            var prevMode = canvas.renderMode;
            var camGO = new GameObject("__verify_cam");
            var cam = camGO.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 540f;
            cam.aspect = 16f / 9f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            cam.transform.position = new Vector3(0, 0, -1000f);
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = cam;
            canvas.planeDistance = 1f;
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)canvas.transform);
            var rt = new RenderTexture(1920, 1080, 24);
            cam.targetTexture = rt;
            cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
            tex.Apply();
            File.WriteAllBytes(name + ".png", tex.EncodeToPNG());
            RenderTexture.active = prev;
            cam.targetTexture = null;
            UnityEngine.Object.DestroyImmediate(tex);
            UnityEngine.Object.DestroyImmediate(rt);
            UnityEngine.Object.DestroyImmediate(camGO);
            canvas.renderMode = prevMode;
            canvas.worldCamera = null;
            Debug.Log("VERIFY SHOT: " + name + ".png");
        }
    }
}
