// Возвращает ростеру голоса из таблицы партитуры там, где строка получила чужой инструмент,
// и печатает, что теперь просит движок. Правит только то, что скажет сам себе ниже.
var path = "Assets/Rezonance/Data/VNCharacterRoster.asset";
var roster = UnityEditor.AssetDatabase.LoadAssetAtPath<Rezonance.VN.Core.VNCharacterRoster>(path);
if (roster == null) return "no roster at " + path;
var sb = new System.Text.StringBuilder();
// id -> инструмент, который должен быть (совпадает с таблицей в VNVoiceScore и с обоими отчётами).
var want = new System.Collections.Generic.Dictionary<string, string>(System.StringComparer.Ordinal)
{
    { "gloria", "ukulele" },
    { "irena", "nylon" },
};
var changed = 0;
foreach (var pair in want)
{
    var row = roster.Find(pair.Key);
    if (row == null) { sb.AppendLine(pair.Key + ": НЕТ СТРОКИ"); continue; }
    var before = row.InstrumentKey() + "/" + row.rootMidi;
    var profile = Rezonance.VN.Presentation.VNVoiceScore.ProfileFor(pair.Key);
    if (profile == null) { sb.AppendLine(pair.Key + ": партитура молчит"); continue; }
    Rezonance.VN.Core.VNInstrument parsed;
    if (!Rezonance.VN.Core.VNInstruments.TryParse(pair.Value, out parsed)) { sb.AppendLine(pair.Key + ": нет такого"); continue; }
    if (row.voiceInstrument == parsed && row.rootMidi == profile.RootMidi)
    {
        sb.AppendLine(pair.Key + ": уже " + before + " (совпадает с партитурой)");
        continue;
    }
    row.voiceInstrument = parsed;
    row.rootMidi = profile.RootMidi;
    UnityEditor.EditorUtility.SetDirty(roster);
    changed++;
    sb.AppendLine(pair.Key + ": " + before + " -> " + row.InstrumentKey() + "/" + row.rootMidi);
}
if (changed > 0) UnityEditor.AssetDatabase.SaveAssets();
sb.AppendLine("changed=" + changed);
// Что теперь видит движок по всем строкам: подписи не должны повторяться.
var seen = new System.Collections.Generic.Dictionary<string, string>(System.StringComparer.Ordinal);
for (var i = 0; i < roster.Count; i++)
{
    var c = roster.Characters[i];
    var voice = (c.InstrumentKey() ?? "-") + "/" + c.rootMidi;
    string other;
    if (seen.TryGetValue(voice, out other)) sb.AppendLine("ДУБЛЬ: " + c.id + " и " + other + " = " + voice);
    else seen[voice] = c.id;
}
sb.AppendLine("cue gloria=" + Rezonance.VN.Presentation.VNVoiceScore.CueFor("gloria", "neutral", 0) +
              " cue irena=" + Rezonance.VN.Presentation.VNVoiceScore.CueFor("irena", "neutral", 0));
return sb.ToString();
