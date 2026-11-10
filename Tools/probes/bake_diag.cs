// Диагностика запекки: сколько take реально читается из папки мандолины и почему ноты отвергаются.
// Первый шаг — парсинг имён: если ReadTakes видит мало файлов, дальше нет смысла смотреть.
var t = System.Type.GetType("Rezonance.VN.Tools.VNVoiceLab, Assembly-CSharp-Editor");
if (t == null) return "type not loaded";
var B = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
var pack = "C:/Users/Alex/Desktop/РЕЗОНАНС/Sounds";
var outp = "";
foreach (var fam in new string[] { "double-bass", "guitar", "mandolin" })
{
    var dir = (string) t.GetMethod("FamilyDir", B).Invoke(null, new object[] { pack, fam });
    if (string.IsNullOrEmpty(dir)) { outp += "\n" + fam + ": нет папки"; continue; }
    var takes = t.GetMethod("ReadTakes", B).Invoke(null, new object[] { dir, fam }) as System.Collections.IList;
    var n = takes == null ? -1 : takes.Count;
    outp += "\n" + fam + ": " + n + " take, файлов в папке " +
        (System.IO.Directory.Exists(dir) ? System.IO.Directory.GetFiles(dir, "*.mp3", System.IO.SearchOption.AllDirectories).Length : 0);
    var ft = t.GetMethod("Pick", B);
    var show = "";
    for (var k = 0; k < n && k < 3; k++)
    {
        var o = takes[k];
        var ty = o.GetType();
        show += "\n    " + ty.GetField("file").GetValue(o) + " midi=" + ty.GetField("midi").GetValue(o) +
              " len=" + ty.GetField("length").GetValue(o) + " dyn=" + ty.GetField("dyn").GetValue(o) +
              " tech=" + ty.GetField("tech").GetValue(o);
    }
    outp += show;
    var pick = ft.Invoke(null, new object[] { takes, 64, "plain" });
    outp += "\n    pick(64,plain)=" + (pick == null ? "null" : pick.GetType().GetField("file").GetValue(pick).ToString());
    pick = ft.Invoke(null, new object[] { takes, 94, "plain" });
    outp += "\n    pick(94,plain)=" + (pick == null ? "null" : pick.GetType().GetField("file").GetValue(pick).ToString());
}
return outp;
