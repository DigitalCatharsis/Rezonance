// Проверка, что собранная сборка Editor действительно содержит новую Level(float[], float) — иначе
// запекка пройдёт по старому пиковому правилу и замеры ничего не докажут.
var t = System.Type.GetType("Rezonance.VN.Tools.VNVoiceLab, Assembly-CSharp-Editor");
if (t == null) return "type not loaded";
var ms = t.GetMethods(System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
var s = "Level/RmsOf/Reason signatures:";
for (var i = 0; i < ms.Length; i++)
{
    var n = ms[i].Name;
    if (n != "Level" && n != "RmsOf" && n != "Reason" && n != "Pick" && n != "PeriodicityAt" && n != "NoteStart") continue;
    var ps = ms[i].GetParameters();
    s += "\n  " + n + "(" + ps.Length;
    for (var k = 0; k < ps.Length; k++) s += "," + ps[k].ParameterType.Name;
    s += ")";
}
return s;
