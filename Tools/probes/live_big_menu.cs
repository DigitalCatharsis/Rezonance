// read-only зонд: показать самое широкое меню Акта I (или меню с числом строк из Tmp/menu_target.txt)
// живым вызовом того же пути, который использует движок, и измерить полосу. Результат — Tmp/live_menu.txt.
var sb = new System.Text.StringBuilder();
var b = Rezonance.VN.Bootstrap.GameBootstrap.Instance;
if (b == null || b.Runtime == null || b.Choices == null || b.Dialogue == null || b.Registry == null)
{
    sb.AppendLine("no bootstrap/registry");
    System.IO.File.WriteAllText("E:/Study/Unity/Rezonance/Tmp/live_menu.txt", sb.ToString());
    return "no bootstrap";
}
sb.AppendLine("playing=" + Application.isPlaying + " frame=" + Time.frameCount);

int want = 0;
var wantFile = "E:/Study/Unity/Rezonance/Tmp/menu_target.txt";
if (System.IO.File.Exists(wantFile)) int.TryParse(System.IO.File.ReadAllText(wantFile).Trim(), out want);

Rezonance.VN.Core.VNNode target = null;
int best = 0;
var reg = b.Registry;
for (int s = 0; s < reg.Scenes.Count; s++)
{
    var scene = reg.Scenes[s];
    if (scene == null || scene.branches == null) continue;
    for (int i = 0; i < scene.branches.Count; i++)
    {
        var br = scene.branches[i];
        if (br == null || br.nodes == null) continue;
        for (int n = 0; n < br.nodes.Count; n++)
        {
            var node = br.nodes[n];
            if (node == null || node.options == null) continue;
            var c = node.options.Count;
            if (c > best) best = c;
            var matches = want > 0 ? (c == want && target == null) : (c > best - 1 && c == best);
            if (matches && (want > 0 || target == null || c > (target.options == null ? 0 : target.options.Count)))
                target = node;
        }
    }
}
sb.AppendLine("want=" + want + " widest in the act=" + best + " chosen=" + (target == null ? "none" : target.id + " (" + target.options.Count + ")"));
if (target == null)
{
    System.IO.File.WriteAllText("E:/Study/Unity/Rezonance/Tmp/live_menu.txt", sb.ToString());
    return "no menu";
}

b.Dialogue.SetVisible(true);
// Only the presentation is put on screen: the main menu tile is hidden so the frame is readable, and the menu is
// handed to the view the same way the engine hands it. Nothing advances, so no autosave slot is rewritten.
if (b.MainMenu != null) b.MainMenu.Hide();
b.Dialogue.Render(new Rezonance.VN.Core.VNRenderContext
{
    node = target,
    text = target.text,
    speakerName = target.speaker,
    role = target.role,
    choicePending = true,
    mode = b.Runtime.Mode
});
b.Dialogue.ShowChoices(target, null, null);

var cs = b.Choices;
var root = cs.transform as UnityEngine.RectTransform;
var corners = new UnityEngine.Vector3[4];
sb.AppendLine("canvas units=" + Rezonance.VN.UI.UIBuilder.CanvasWidthInUnits(root).ToString("F1") + "x" +
              Rezonance.VN.UI.UIBuilder.CanvasHeightInUnits(root).ToString("F1") + " screen=" + Screen.width + "x" + Screen.height);
sb.AppendLine("open=" + cs.IsOpen + " count=" + cs.Count + " focus=" + cs.FocusIndex +
              " band=" + cs.BandBottom.ToString("F1") + ".." + cs.BandTop.ToString("F1") + " rowH=" + cs.RowHeight.ToString("F1"));
var panel = b.Dialogue.transform.Find("DialoguePanel");
sb.AppendLine("panelH=" + (panel == null ? "?" : (panel as UnityEngine.RectTransform).rect.height.ToString("F1")) +
              " promptVisible=" + (b.Dialogue.LastContext == null ? "?" : b.Dialogue.LastContext.text.Length.ToString()));
var content = cs.Content;
if (content != null)
{
    sb.AppendLine("contentH=" + content.rect.height.ToString("F1") + " children=" + content.childCount +
                  " anchoredY=" + content.anchoredPosition.y.ToString("F1") +
                  " viewportH=" + (cs.Scroll == null || cs.Scroll.viewport == null ? -1 : cs.Scroll.viewport.rect.height).ToString("F1"));
    var outside = 0;
    for (int i = 0; i < content.childCount; i++)
    {
        var row = content.GetChild(i) as UnityEngine.RectTransform;
        if (row == null || !row.gameObject.activeSelf) continue;
        row.GetWorldCorners(corners);
        var lo = root.InverseTransformPoint(corners[0]).y + root.rect.height * 0.5f;
        var hi = root.InverseTransformPoint(corners[2]).y + root.rect.height * 0.5f;
        if (lo < cs.BandBottom - 1f || hi > cs.BandTop + 1f) outside++;
        var lbl = row.GetComponentInChildren<TMPro.TMP_Text>(true);
        var txt = lbl == null ? "" : lbl.text;
        sb.AppendLine("  " + row.name + " y=" + lo.ToString("F1") + ".." + hi.ToString("F1") + " h=" +
                      row.rect.height.ToString("F1") + " inside=" + (lo >= cs.BandBottom - 1f && hi <= cs.BandTop + 1f) +
                      " txt=" + txt.Substring(0, System.Math.Min(24, txt.Length)));
    }
    sb.AppendLine("rows outside the band=" + outside);
}
sb.AppendLine("HUD chips y=992..1056, key hints y=932..980 (constants; the band ceiling is " + cs.BandTop.ToString("F1") + ")");
System.IO.File.WriteAllText("E:/Study/Unity/Rezonance/Tmp/live_menu.txt", sb.ToString());
return "written";
