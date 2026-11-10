// Состояние живого assemblies: видит ли Unity новый API пака и что сейчас записано в настройках.
// Нужен перед тем, как что-либо перепекать: если метода нет, редактор ещё не перекомпилировал скрипты.
var t = typeof(Rezonance.VN.Import.VNImportSettings);
var method = t.GetMethod("SamplePackAbsolute");
var field = t.GetField("DefaultSamplePackPath");
var settings = Rezonance.VN.Import.VNImportSettings.LoadOrCreate();
var pack = method == null ? "(no SamplePackAbsolute in the live assembly)" :
    (string)method.Invoke(settings, null);
var holds = method == null ? "(unknown)" :
    ((bool)t.GetMethod("HoldsEveryFamily").Invoke(null, new object[] { pack })).ToString();
var inside = method == null ? "(unknown)" :
    Rezonance.VN.Import.VNImportSettings.IsInsideProject(pack).ToString();
return "unity " + UnityEngine.Application.unityVersion +
    "\nDefaultSamplePackPath: " + (field == null ? "(no constant)" : field.GetValue(null)) +
    "\nsamplePackFolder (stored): " + settings.samplePackFolder +
    "\nresolved pack: " + pack +
    "\npack holds every family: " + holds +
    "\npack inside project: " + inside +
    "\nRealTimbre now: " + Rezonance.VN.Presentation.VNVoiceScore.RealTimbre +
    "\nprefix now: " + Rezonance.VN.Presentation.VNVoiceScore.Prefix;
