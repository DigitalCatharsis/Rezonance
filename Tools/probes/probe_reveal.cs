var settings = Rezonance.VN.Import.VNImportSettings.LoadOrCreate();
var path = Rezonance.VN.Import.VNImportSettings.ToAbsolute(settings.reportsFolder + "/vn_self_tests.md");
UnityEditor.EditorUtility.RevealInFinder(path);
return "revealed " + path;
