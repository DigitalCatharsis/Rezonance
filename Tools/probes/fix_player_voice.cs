// Убивает один дубль: «player» получил струну Оператора (bass 40). Возвращает ему нейлон 57 —
// то, что даёт таблица партитуры, — и больше ничего не трогает: эксперименты Редактора над
// Глорией и Иреной остаются на диске.
var path = "Assets/Rezonance/Data/VNCharacterRoster.asset";
var roster = UnityEditor.AssetDatabase.LoadAssetAtPath<Rezonance.VN.Core.VNCharacterRoster>(path);
if (roster == null) return "no roster at " + path;
var sb = new System.Text.StringBuilder();
var row = roster.Find("player");
if (row == null) return "no player row";
var profile = Rezonance.VN.Presentation.VNVoiceScore.ProfileFor("player");
if (profile == null) return "the score does not answer for player";
var before = row.InstrumentKey() + "/" + row.rootMidi;
Rezonance.VN.Core.VNInstrument parsed;
if (!Rezonance.VN.Core.VNInstruments.TryParse(profile.Instrument, out parsed))
    return "no enum row for " + profile.Instrument;
if (row.voiceInstrument == parsed && row.rootMidi == profile.RootMidi)
{
    sb.AppendLine("player: уже " + before + ", трогать нечего");
}
else
{
    row.voiceInstrument = parsed;
    row.rootMidi = profile.RootMidi;
    UnityEditor.EditorUtility.SetDirty(roster);
    UnityEditor.AssetDatabase.SaveAssets();
    sb.AppendLine("player: " + before + " -> " + row.InstrumentKey() + "/" + row.rootMidi);
}
roster.Reindex();
Rezonance.VN.Presentation.VNVoiceScore.InvalidateRosterCache();
// Полный снимок: чем теперь говорит каждая строка и что движок попросит на нейтральной реплике.
var seen = new System.Collections.Generic.Dictionary<string, string>(System.StringComparer.Ordinal);
for (var i = 0; i < roster.Count; i++)
{
    var c = roster.Characters[i];
    var voice = (c.InstrumentKey() ?? "-") + "/" + c.rootMidi;
    string other;
    if (seen.TryGetValue(voice, out other)) sb.AppendLine("ДУБЛЬ: " + c.id + " и " + other + " = " + voice);
    else seen[voice] = c.id;
    sb.AppendLine(c.id + " " + voice + " -> " +
                  Rezonance.VN.Presentation.VNVoiceScore.CueFor(c.id, "neutral", 0));
}
return sb.ToString();
