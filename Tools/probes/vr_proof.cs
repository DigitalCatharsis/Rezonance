// Доказательство живого банка: берёт клипы через тот же AssetLibrary, что и игра, и говорит,
// реаль ли ассет (не заглушка) и совпадает ли он с волной на диске.
var boot = Rezonance.VN.Bootstrap.GameBootstrap.Instance;
if (boot == null) return "not in Play";
var pres = boot.Presentation;
if (pres == null || pres.Assets == null) return "no presentation library";
var lib = pres.Assets;
var sb = new System.Text.StringBuilder();
sb.AppendLine("RealTimbre=" + Rezonance.VN.Presentation.VNVoiceScore.RealTimbre);
sb.AppendLine("library: real=" + lib.RealAssetCount + " placeholder=" + lib.PlaceholderCount);
if (pres.Voices != null)
    sb.AppendLine("voices: played=" + pres.Voices.PlayedCount + " last=" + pres.Voices.LastCue);

string[] cues =
{
    "vr_bass_40_plain", "vr_nylon_57_plain", "vr_ukulele_64_plain", "vr_bass_64_sharp",
    "vr_ukulele_76_mellow", "vo_bass_40_plain", "vo_ukulele_64_plain",
};
var dir = Rezonance.VN.Import.VNImportSettings.ToAbsolute(
    "Assets/Rezonance/Resources/Rezonance/audio/voice");
for (var i = 0; i < cues.Length; i++)
{
    var cue = cues[i];
    var clip = lib.GetAudioClip(Rezonance.VN.Core.VNAudioBus.Voice, cue);
    var file = System.IO.Path.Combine(dir, cue + ".wav");
    var bytes = System.IO.File.Exists(file) ? new System.IO.FileInfo(file).Length : -1;
    sb.AppendLine(cue + " -> " +
        (clip == null ? "NULL" : "len=" + clip.length.ToString("0.000") + "s samples=" + clip.samples +
         " ch=" + clip.channels + " silent=" + lib.IsPlaceholderAudio(Rezonance.VN.Core.VNAudioBus.Voice, cue)) +
        " | file=" + bytes + "B");
}
return sb.ToString();
