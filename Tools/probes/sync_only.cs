var settings = Rezonance.VN.Import.VNImportSettings.LoadOrCreate();
var desk = Rezonance.VN.Import.VNSourceSync.DeskSourcePath(settings);
var reports = Rezonance.VN.Import.VNImportSettings.ToAbsolute(settings.reportsFolder);
var sb = new System.Text.StringBuilder();
sb.Append("desk source: " + (desk.Length > 0 ? desk : "(none)")).Append('\n');
if (desk.Length == 0) { sb.Append("no desk - sync report skipped\n"); return sb.ToString(); }
Rezonance.VN.Import.VNSourceSync.MenuSync();
var path = System.IO.Path.Combine(reports, "vn_source_sync.md");
sb.Append("report exists: " + System.IO.File.Exists(path)).Append('\n');
if (System.IO.File.Exists(path)) sb.Append(System.IO.File.ReadAllText(path));
return sb.ToString();
