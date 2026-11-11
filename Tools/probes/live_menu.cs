// read-only зонд живого меню: довести движок до первого ChoicePending и измерить полосу списка
// в единицах канваса; результат — файл Tmp/live_menu.txt (значение return наружу не отдаётся).
var sb = new System.Text.StringBuilder();
var b = Rezonance.VN.Bootstrap.GameBootstrap.Instance;
sb.AppendLine("playing=" + Application.isPlaying + " paused=" + UnityEditor.EditorApplication.isPaused +
              " frame=" + Time.frameCount + " bootstrap=" + (b == null ? "none" : "ok"));
if (b == null || b.Runtime == null || b.Choices == null || b.Dialogue == null)
{
    System.IO.File.WriteAllText("E:/Study/Unity/Rezonance/Tmp/live_menu.txt", sb.ToString());
    return "no bootstrap";
}

if (b.Runtime.CurrentNode == null) b.Runtime.StartAct(null);
int guard = 0;
while (!b.Runtime.ChoicePending && !b.Runtime.AtEndOfAct && guard++ < 400) b.Runtime.Advance();
var menu = b.Runtime.CurrentNode;
sb.AppendLine("advances=" + guard + " pending=" + b.Runtime.ChoicePending +
              " node=" + (menu == null ? "none" : menu.id) +
              " options=" + (menu == null || menu.options == null ? 0 : menu.options.Count));

var cs = b.Choices;
var root = cs.transform as UnityEngine.RectTransform;
sb.AppendLine("canvas units=" + Rezonance.VN.UI.UIBuilder.CanvasWidthInUnits(root).ToString("F1") + "x" +
              Rezonance.VN.UI.UIBuilder.CanvasHeightInUnits(root).ToString("F1") +
              " screen=" + Screen.width + "x" + Screen.height + " rootRectH=" + root.rect.height.ToString("F1"));
sb.AppendLine("open=" + cs.IsOpen + " count=" + cs.Count + " focus=" + cs.FocusIndex +
              " band=" + cs.BandBottom.ToString("F1") + ".." + cs.BandTop.ToString("F1") +
              " rowH=" + cs.RowHeight.ToString("F1") + " listBottomConst=" + Rezonance.VN.UI.ChoiceScreen.ListBottom);
var panel = b.Dialogue.transform.Find("DialoguePanel");
sb.AppendLine("panelH=" + (panel == null ? "?" : (panel as UnityEngine.RectTransform).rect.height.ToString("F1")) +
              " choiceListBottom=" + b.Dialogue.ChoiceListBottom.ToString("F1"));

var corners = new UnityEngine.Vector3[4];
var content = cs.Content;
if (content != null)
{
    sb.AppendLine("contentH=" + content.rect.height.ToString("F1") + " children=" + content.childCount +
                  " anchoredY=" + content.anchoredPosition.y.ToString("F1") +
                  " viewportH=" + (cs.Scroll == null || cs.Scroll.viewport == null ? -1 : cs.Scroll.viewport.rect.height).ToString("F1"));
    for (int i = 0; i < content.childCount; i++)
    {
        var row = content.GetChild(i) as UnityEngine.RectTransform;
        if (row == null) continue;
        row.GetWorldCorners(corners);
        var lo = root.InverseTransformPoint(corners[0]).y + root.rect.height * 0.5f;
        var hi = root.InverseTransformPoint(corners[2]).y + root.rect.height * 0.5f;
        var lbl = row.GetComponentInChildren<TMPro.TMP_Text>(true);
        var txt = lbl == null ? "" : lbl.text;
        sb.AppendLine("  " + row.name + " active=" + row.gameObject.activeSelf + " y=" + lo.ToString("F1") +
                      ".." + hi.ToString("F1") + " h=" + row.rect.height.ToString("F1") +
                      " inside=" + (lo >= cs.BandBottom - 1f && hi <= cs.BandTop + 1f) +
                      " txt=" + txt.Substring(0, System.Math.Min(30, txt.Length)));
    }
}

var all = UnityEngine.Object.FindObjectsOfType<UnityEngine.Transform>(true);
for (int i = 0; i < all.Length; i++)
{
    var tr = all[i] as UnityEngine.RectTransform;
    if (tr == null) continue;
    var n = tr.name;
    if (n != "DialogueHud" && n != "KeyHints" && n != "OptionsBand" && n != "Viewport" && n != "ChoicesHint") continue;
    tr.GetWorldCorners(corners);
    sb.AppendLine("  strip " + n + " active=" + tr.gameObject.activeInHierarchy + " y=" +
                  (root.InverseTransformPoint(corners[0]).y + root.rect.height * 0.5f).ToString("F1") + ".." +
                  (root.InverseTransformPoint(corners[2]).y + root.rect.height * 0.5f).ToString("F1"));
}
System.IO.File.WriteAllText("E:/Study/Unity/Rezonance/Tmp/live_menu.txt", sb.ToString());
return "written";
