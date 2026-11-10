// One row, one reason. Палитра 12.11 пересадила Руту с укулеле на виолончель (карточке 51-летней
// владелицы цеха не место в классе «реплики, которые прилетают раньше мысли»), но ростер на диске
// остался со старым значением, а движок голос берёт именно из ростера — значит слышно было всё ещё
// укулеле. Правим только эту строку.
//
// Глория (ukulele/200) и Ирена (bass/55) НЕ трогаем: это клетки, которые набрал Редактор, и политика
// сборщика ростера прямо говорит, что ручная клетка важнее кодовой таблицы.
var path = "Assets/Rezonance/Data/VNCharacterRoster.asset";
var roster = UnityEditor.AssetDatabase.LoadAssetAtPath<Rezonance.VN.Core.VNCharacterRoster>(path);
if (roster == null) return "no roster at " + path;

var sb = new System.Text.StringBuilder();
var profile = Rezonance.VN.Presentation.VNVoiceScore.ProfileFor("ruta");
if (profile == null) return "партитура молчит про ruta";

var row = roster.Find("ruta");
if (row == null) return "ruta: строки в ростере нет - сначала Rezonance/Build Character Roster";

var before = row.InstrumentKey() + "/" + row.rootMidi;
Rezonance.VN.Core.VNInstrument parsed;
if (!Rezonance.VN.Core.VNInstruments.TryParse(profile.Instrument, out parsed))
    return "нет такого инструмента: " + profile.Instrument;

if (row.voiceInstrument == parsed && row.rootMidi == profile.RootMidi)
{
    sb.AppendLine("ruta: уже " + before + " (совпадает с партитурой) — ничего не меняли");
}
else
{
    row.voiceInstrument = parsed;
    row.rootMidi = profile.RootMidi;
    UnityEditor.EditorUtility.SetDirty(roster);
    UnityEditor.AssetDatabase.SaveAssets();
    sb.AppendLine("ruta: " + before + " -> " + profile.Instrument + "/" + profile.RootMidi);
}

roster.Reindex();
foreach (var c in roster.VoiceRows())
    sb.AppendLine("  " + c.id.PadRight(12) +
        Rezonance.VN.Presentation.VNVoiceScore.FirstCueOf(c.InstrumentKey(), c.rootMidi, "neutral"));
return sb.ToString();
