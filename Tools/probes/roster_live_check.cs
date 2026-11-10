// Живая проверка: видит ли запущенная игра ростер с диска и что она попросит на реплике каждого.
// Сравнивает строку из VNCharacterRoster.Current (её берёт движок) со строкой того же ассета,
// прочитанного редактором, и печатает ноту, которую партитура отдаёт аудио-директору.
var sb = new System.Text.StringBuilder();
var boot = Rezonance.VN.Bootstrap.GameBootstrap.Instance;
if (boot == null) return "not in Play";
var live = Rezonance.VN.Core.VNCharacterRoster.Current;
sb.AppendLine("isPlaying=" + UnityEngine.Application.isPlaying + "  RealTimbre=" +
              Rezonance.VN.Presentation.VNVoiceScore.RealTimbre);
sb.AppendLine("Current=" + (live == null ? "NULL — движок отвечает таблицей в коде" :
                            live.name + " rows=" + live.Count));
var asset = UnityEditor.AssetDatabase.LoadAssetAtPath<Rezonance.VN.Core.VNCharacterRoster>(
    "Assets/Rezonance/Data/VNCharacterRoster.asset");
sb.AppendLine("same instance as the asset: " + (object)ReferenceEquals(live, asset));
string[] ids = { "gloria", "irena", "player", "operator", "teren", "agata" };
for (var i = 0; i < ids.Length; i++)
{
    var id = ids[i];
    var l = live == null ? null : live.Find(id);
    var a = asset == null ? null : asset.Find(id);
    var p = Rezonance.VN.Presentation.VNVoiceScore.ProfileFor(id);
    sb.AppendLine(id + ": live=" + (l == null ? "-" : l.InstrumentKey() + "/" + l.rootMidi) +
                  " disk=" + (a == null ? "-" : a.InstrumentKey() + "/" + a.rootMidi) +
                  " profile=" + (p == null ? "-" : p.Instrument + "/" + p.RootMidi +
                                 " окно " + p.MinMidi + ".." + p.MaxMidi) +
                  " cue=" + Rezonance.VN.Presentation.VNVoiceScore.CueFor(id, "neutral", 0));
}
if (boot.Presentation != null && boot.Presentation.Voices != null)
    sb.AppendLine("voices: played=" + boot.Presentation.Voices.PlayedCount +
                  " last=" + boot.Presentation.Voices.LastCue);
return sb.ToString();
