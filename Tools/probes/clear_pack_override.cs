// Убираем из настроек путь к столу: пак теперь лежит в проекте, и поле-переопределение должно быть пустым.
var settings = Rezonance.VN.Import.VNImportSettings.LoadOrCreate();
var was = settings.samplePackFolder;
settings.samplePackFolder = string.Empty;
UnityEditor.EditorUtility.SetDirty(settings);
UnityEditor.AssetDatabase.SaveAssets();
var t = typeof(Rezonance.VN.Import.VNImportSettings);
var pack = (string)t.GetMethod("SamplePackAbsolute").Invoke(settings, null);
return "was: " + was + "\nnow stored: [" + settings.samplePackFolder + "]\nresolves to: " + pack +
    "\ninside project: " + Rezonance.VN.Import.VNImportSettings.IsInsideProject(pack);
