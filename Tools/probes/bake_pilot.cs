// Пилот запекки живого банка: один инструмент (укулеле = мандолина), чтобы увидеть конвейер целиком
// до того, как 396 файлов начнут переписывать Resources. Отчёт при частичной запекке не пишется —
// смотрим на счётчики и на сами wav потом скриптом Tools/vn_voice_check.cjs.
var pack = "C:/Users/Alex/Desktop/РЕЗОНАНС/Sounds";
if (!System.IO.Directory.Exists(pack)) return "pack not found: " + pack;
var settings = Rezonance.VN.Import.VNImportSettings.LoadOrCreate();
settings.samplePackFolder = pack;
UnityEditor.EditorUtility.SetDirty(settings);
UnityEditor.AssetDatabase.SaveAssets();
var sw = System.Diagnostics.Stopwatch.StartNew();
var verdict = Rezonance.VN.Tools.VNVoiceLab.BakeRealBank(pack, string.Empty, null, "ukulele");
var bank = System.IO.Path.Combine(Rezonance.VN.Import.VNImportSettings.ToAbsolute(
    "Assets/Rezonance/Resources/Rezonance/audio/voice"), "vr_ukulele_64_plain.wav");
var exists = System.IO.File.Exists(bank);
return "seconds: " + sw.Elapsed.TotalSeconds.ToString("0.0") +
    "\nverdict: " + verdict +
    "\nvr_ukulele_64_plain.wav: " + (exists ? new System.IO.FileInfo(bank).Length + " bytes" : "MISSING") +
    "\nstaging left: " + (System.IO.Directory.Exists("Assets/Rezonance/VoiceLab")
        ? System.IO.Directory.GetFiles("Assets/Rezonance/VoiceLab", "*.*").Length + " files"
        : "no folder");
