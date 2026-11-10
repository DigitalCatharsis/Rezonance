var settings = Rezonance.VN.Import.VNImportSettings.LoadOrCreate();
var sync = Rezonance.VN.Import.VNSourceSync.Sync(settings, false);
var sb = new System.Text.StringBuilder();
sb.Append("SYNC: ").Append(sync.Summary).Append('\n');
for (var i = 0; i < sync.Notes.Count; i++) sb.Append("  ").Append(sync.Notes[i]).Append('\n');
int passed, failed;
var md = Rezonance.VN.Tools.VNSelfTests.Run(out passed, out failed);
sb.Append("\nSELF TESTS: ").Append(passed).Append(" passed, ").Append(failed).Append(" failed\n");
var lines = md.Split('\n');
for (var i = 0; i < lines.Length; i++)
{
    var l = lines[i];
    if (l.StartsWith("## ")) sb.Append(l).Append('\n');
    if (l.IndexOf("FAIL (", System.StringComparison.Ordinal) >= 0) sb.Append("  >>> ").Append(l).Append('\n');
}
return sb.ToString();
