// Полная запекка живого банка: три инструмента, 396 клипов, отчёт Docs/REAL_BANK_V1.md.
// Пак берётся там, где его видит сам проект (SamplePack/), а не с стола автора.
var settings = Rezonance.VN.Import.VNImportSettings.LoadOrCreate();
var t = typeof(Rezonance.VN.Import.VNImportSettings);
var pack = (string)t.GetMethod("SamplePackAbsolute").Invoke(settings, null);
if (string.IsNullOrEmpty(pack) || !System.IO.Directory.Exists(pack)) return "pack not found: " + pack;
var report = Rezonance.VN.Import.VNImportSettings.ToAbsolute("Docs/REAL_BANK_V1.md");
var sw = System.Diagnostics.Stopwatch.StartNew();
var verdict = Rezonance.VN.Tools.VNVoiceLab.BakeRealBank(pack, report, null, null);
var bankDir = Rezonance.VN.Import.VNImportSettings.ToAbsolute(
    "Assets/Rezonance/Resources/Rezonance/audio/voice");
var vr = System.IO.Directory.GetFiles(bankDir, "vr_*.wav").Length;
var vo = System.IO.Directory.GetFiles(bankDir, "vo_*.wav").Length;
return "seconds: " + sw.Elapsed.TotalSeconds.ToString("0.0") +
    "\nverdict: " + verdict +
    "\nreport: " + (System.IO.File.Exists(report) ? new System.IO.FileInfo(report).Length + " bytes" : "MISSING") +
    "\nбанк: vr_=" + vr + " vo_=" + vo +
    "\nstaging left: " + (System.IO.Directory.Exists("Assets/Rezonance/VoiceLab")
        ? System.IO.Directory.GetFiles("Assets/Rezonance/VoiceLab", "*.*").Length + " files"
        : "no folder");
