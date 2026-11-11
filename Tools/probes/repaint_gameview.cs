// Кадр Game view устаревает, пока редактор не активен. Тип UnityEditor.GameView закрыт, поэтому окно
// ищем по имени; форсируем перерисовку каждого игрового view и один шаг player loop.
var sb = new System.Text.StringBuilder();
var wins = UnityEngine.Resources.FindObjectsOfTypeAll(typeof(UnityEditor.EditorWindow));
sb.AppendLine("windows=" + wins.Length);
for (int i = 0; i < wins.Length; i++)
{
    var w = (UnityEditor.EditorWindow)wins[i];
    if (w == null) continue;
    if (w.GetType().Name != "GameView") continue;
    w.Repaint();
    sb.AppendLine("repainted " + w.titleContent.text + " " + w.position.width + "x" + w.position.height);
}
UnityEditor.EditorApplication.QueuePlayerLoopUpdate();
sb.AppendLine("player loop stepped");
System.IO.File.WriteAllText("E:/Study/Unity/Rezonance/Tmp/repaint.txt", sb.ToString());
return "ok";
