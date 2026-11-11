// read-only зонд: реальная полоса списка выборов; результат — файл Tmp/probe_band.txt
var sb = new System.Text.StringBuilder();
sb.AppendLine("playing=" + Application.isPlaying + " paused=" + UnityEditor.EditorApplication.isPaused + " frame=" + Time.frameCount);
var canvases = UnityEngine.Object.FindObjectsOfType<UnityEngine.Canvas>(true);
sb.AppendLine("canvases=" + canvases.Length);
var crt = null as UnityEngine.RectTransform;
for (int i = 0; i < canvases.Length; i++)
{
    var c = canvases[i];
    sb.AppendLine("canvas[" + i + "] " + c.name + " active=" + c.gameObject.activeInHierarchy + " mode=" + c.renderMode + " scale=" + c.scaleFactor + " sort=" + c.sortingOrder);
    if (crt == null && c.gameObject.activeInHierarchy) crt = c.GetComponent<UnityEngine.RectTransform>();
}
if (crt == null) { System.IO.File.WriteAllText("E:/Study/Unity/Rezonance/Tmp/probe_band.txt", sb.ToString()); return "no canvas"; }

var corners = new UnityEngine.Vector3[4];
var all = UnityEngine.Object.FindObjectsOfType<Transform>(true);
for (int i = 0; i < all.Length; i++)
{
    var tr = all[i] as UnityEngine.RectTransform;
    if (tr == null) continue;
    var n = tr.name;
    if (n != "Options" && n != "DialogueHud" && n != "KeyHints" && n != "MenuPrompt" && n != "Viewport" && n != "Plate" && n != "Content") continue;
    tr.GetWorldCorners(corners);
    var lo = crt.InverseTransformPoint(corners[0]);
    var hi = crt.InverseTransformPoint(corners[2]);
    sb.AppendLine(n + " active=" + tr.gameObject.activeInHierarchy + " y=" + lo.y.ToString("F1") + ".." + hi.y.ToString("F1") + " x=" + lo.x.ToString("F1") + ".." + hi.x.ToString("F1") + " h=" + tr.rect.height.ToString("F1") + " w=" + tr.rect.width.ToString("F1") + " anchored=" + tr.anchoredPosition + " sizeDelta=" + tr.sizeDelta + " parent=" + (tr.parent != null ? tr.parent.name : "-"));
}

var screens = UnityEngine.Object.FindObjectsOfType<Rezonance.VN.UI.ChoiceScreen>(true);
sb.AppendLine("choicescreens=" + screens.Length);
for (int s = 0; s < screens.Length; s++)
{
    var cs = screens[s];
    sb.AppendLine("choice[" + s + "] open=" + cs.IsOpen + " count=" + cs.Count + " focus=" + cs.FocusIndex + " active=" + cs.gameObject.activeInHierarchy);
    var root = cs.transform as UnityEngine.RectTransform;
    for (int i = 0; i < root.childCount; i++)
    {
        if (root.GetChild(i).name != "Options") continue;
        var list = root.GetChild(i) as UnityEngine.RectTransform;
        list.GetWorldCorners(corners);
        sb.AppendLine("  list y=" + crt.InverseTransformPoint(corners[0]).y.ToString("F1") + ".." + crt.InverseTransformPoint(corners[2]).y.ToString("F1") + " h=" + list.rect.height.ToString("F1") + " children=" + list.childCount);
        for (int r = 0; r < list.childCount; r++)
        {
            var row = list.GetChild(r) as UnityEngine.RectTransform;
            if (row == null) continue;
            row.GetWorldCorners(corners);
            var lbl = row.GetComponentInChildren<TMPro.TMP_Text>(true);
            sb.AppendLine("    " + row.name + " active=" + row.gameObject.activeSelf + " y=" + crt.InverseTransformPoint(corners[0]).y.ToString("F1") + ".." + crt.InverseTransformPoint(corners[2]).y.ToString("F1") + " h=" + row.rect.height.ToString("F1") + " text=" + (lbl != null ? lbl.text : ""));
        }
    }
}
System.IO.File.WriteAllText("E:/Study/Unity/Rezonance/Tmp/probe_band.txt", sb.ToString());
return "written";
