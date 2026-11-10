Rezonance.VN.Tools.VNSelfTests.RunFromMenu();
var settings = Rezonance.VN.Import.VNImportSettings.LoadOrCreate();
var path = Rezonance.VN.Import.VNImportSettings.ToAbsolute(settings.reportsFolder + "/vn_self_tests.md");
var text = System.IO.File.Exists(path) ? System.IO.File.ReadAllText(path) : string.Empty;
var keep = new System.Text.StringBuilder();
var lines = text.Split('\n');
for (var i = 0; i < lines.Length; i++)
{
    var l = lines[i].TrimEnd('\r');
    if (l.StartsWith("## Project independence")) keep.Append(l).Append('\n');
    if (l.StartsWith("- FAIL ") || l.StartsWith("- ok   the ") || l.StartsWith("- ok   no source") || l.StartsWith("- ok   the contour")) keep.Append(l).Append('\n');
}
return keep.Length == 0 ? "nothing matched, report " + path.Length + " chars" : keep.ToString();
