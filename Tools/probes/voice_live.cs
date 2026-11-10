// Живой допрос голосового пути: кто разрешается в голос, какую ноту просит партитура и что реально
// играет AudioDirector. Требует Play-режима (GameBootstrap.Instance), иначе честно говорит «не в Play».
var sb = new System.Text.StringBuilder();
sb.AppendLine("isPlaying=" + UnityEngine.Application.isPlaying);
var boot = Rezonance.VN.Bootstrap.GameBootstrap.Instance;
if (boot == null) return "GameBootstrap.Instance == null";
var pres = boot.Presentation;
if (pres == null) return "Presentation == null";
if (pres.Voices == null) return "Presentation.Voices == null";

var roster = Rezonance.VN.Core.VNCharacterRoster.Current;
sb.AppendLine("Current rows=" + (roster == null ? "NULL" : roster.Count.ToString()));
sb.AppendLine("Current == asset on disk=" +
    (roster != null && ReferenceEquals(roster,
        UnityEditor.AssetDatabase.LoadAssetAtPath<Rezonance.VN.Core.VNCharacterRoster>(
            "Assets/Rezonance/Data/VNCharacterRoster.asset"))));

var registry = boot.Content != null ? boot.Content.Registry : null;
if (registry == null) return sb.ToString() + "no registry";
var map = boot.Content.SpeakerMap;
sb.AppendLine("distinct speaker labels=" + registry.SpeakerLabels.Count);
foreach (var label in registry.SpeakerLabels)
{
    string id = null;
    Rezonance.VN.Core.VNSpeakerRow row;
    if (map != null && map.TryGet(label, out row) && row != null) id = row.characterId;
    string slug = Rezonance.VN.Core.VNSlug.Of(label);
    string probe = string.IsNullOrEmpty(id) ? slug : id;
    if (!string.IsNullOrEmpty(probe)) probe = probe.Trim().ToLowerInvariant().Replace('-', '_').Replace(' ', '_');
    string alias = Rezonance.VN.Presentation.VoiceBlipPlayer.AliasedVoice(probe);
    if (!string.IsNullOrEmpty(alias)) probe = alias;
    string inst;
    int root;
    bool hasRow = Rezonance.VN.Core.VNCharacterRoster.TryVoice(probe, out inst, out root);
    var prof = Rezonance.VN.Presentation.VNVoiceScore.ProfileFor(probe);
    sb.AppendLine("'" + label + "' map=" + (id == null ? "-" : id) + " slug=" + slug + " key=" + probe +
                  " roster=" + (hasRow ? inst + "/" + root : "нет") +
                  " score=" + (prof == null ? "МОЛЧИТ" : prof.Instrument + "/" + prof.RootMidi) +
                  " cue=" + Rezonance.VN.Presentation.VNVoiceScore.CueFor(probe, "neutral", 0));
}

// Реальная цепочка: тот же VoiceBlipPlayer, тот же AudioDirector, тот же банк.
string[] labels = { "ГЛОРИЯ", "ИРЕНА", "АГАТА", "ОПЕРАТОР", "ВЫ", "САЛЬВАТОР" };
for (int k = 0; k < labels.Length; k++)
{
    var voices = pres.Voices;
    int before = voices.PlayedCount;
    voices.Begin(labels[k], Rezonance.VN.Core.VNSpeakerRole.Character,
                 "Это проверка того, какая нота звучит.", "angry");
    for (int i = 1; i <= 30; i++) voices.OnCharacter(i);
    sb.AppendLine("live '" + labels[k] + "' notes+=" + (voices.PlayedCount - before) +
                  " last=" + voices.LastCue);
    voices.End();
}
return sb.ToString();
