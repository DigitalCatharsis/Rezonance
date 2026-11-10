var before = System.DateTime.UtcNow;
Rezonance.VN.Import.VNMarkdownImporter.ImportAct1();
var settings = Rezonance.VN.Import.VNImportSettings.LoadOrCreate();
var report = Rezonance.VN.Import.VNImportSettings.ToAbsolute(settings.ReportPath);
var tail = string.Empty;
if (System.IO.File.Exists(report))
{
    var lines = System.IO.File.ReadAllLines(report);
    var from = lines.Length > 26 ? lines.Length - 26 : 0;
    for (var i = from; i < lines.Length; i++) tail += lines[i] + "\n";
}
return "import took " + (System.DateTime.UtcNow - before).TotalSeconds.ToString("0.0") + " s\n--- tail of " + report + " ---\n" + tail;
