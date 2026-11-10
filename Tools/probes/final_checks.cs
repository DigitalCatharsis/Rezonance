var settings = Rezonance.VN.Import.VNImportSettings.LoadOrCreate();
Rezonance.VN.Tools.VNSelfTests.RunFromMenu();
Rezonance.VN.Import.VNSourceSync.MenuCheck();
var reports = Rezonance.VN.Import.VNImportSettings.ToAbsolute(settings.reportsFolder);
var sb = new System.Text.StringBuilder();
var st = System.IO.Path.Combine(reports, "vn_self_tests.md");
if (System.IO.File.Exists(st))
{
    var lines = System.IO.File.ReadAllText(st).Split('\n');
    for (var i = 0; i < lines.Length; i++)
    {
        var l = lines[i].TrimEnd('\r');
        if (l.StartsWith("## ") || l.StartsWith("- FAIL ") || l.StartsWith("- passed:") || l.StartsWith("- failed:")) sb.Append(l).Append('\n');
    }
}
else sb.Append("no self test report at " + st + "\n");
var ind = System.IO.Path.Combine(reports, "vn_independence.md");
sb.Append("\n--- independence ---\n");
if (System.IO.File.Exists(ind)) sb.Append(System.IO.File.ReadAllText(ind));
else sb.Append("missing " + ind);
return sb.ToString();
