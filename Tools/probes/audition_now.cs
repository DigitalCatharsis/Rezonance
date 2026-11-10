var pack = "C:/Users/Alex/Desktop/РЕЗОНАНС/Sounds";
var outFolder = System.IO.Path.Combine(Rezonance.VN.Import.VNImportSettings.ProjectRoot, "Audition");
if (!System.IO.Directory.Exists(pack)) return "sample pack not found: " + pack;
var verdict = Rezonance.VN.Tools.VNVoiceLab.Audition(pack, outFolder);
var files = System.IO.Directory.GetFiles(outFolder, "*.wav");
var bytes = 0L;
for (var i = 0; i < files.Length; i++) bytes += new System.IO.FileInfo(files[i]).Length;
return "out: " + outFolder + "\nwavs: " + files.Length + "  KiB: " + (bytes / 1024) + "\nverdict: " + verdict;
