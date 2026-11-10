// Дознание: что движок реально слышит, когда говорит персонаж.
// 1) Ростер на диске против VNCharacterRoster.Current. 2) Клипы из Resources против файлов на диске
// (чексумма PCM ловит устаревший импорт Library). 3) Все ли достижимые ноты банка вообще существуют.
var sb = new System.Text.StringBuilder();
sb.AppendLine("isPlaying=" + UnityEngine.Application.isPlaying);

string bank = "Assets/Rezonance/Resources/Rezonance/audio/voice/";

var asset = UnityEditor.AssetDatabase.LoadAssetAtPath<Rezonance.VN.Core.VNCharacterRoster>(
    "Assets/Rezonance/Data/VNCharacterRoster.asset");
sb.AppendLine("roster asset=" + (asset == null ? "NULL" : "rows " + asset.Count));
sb.AppendLine("roster Current=" + (Rezonance.VN.Core.VNCharacterRoster.Current == null
    ? "NULL" : "rows " + Rezonance.VN.Core.VNCharacterRoster.Current.Count));
sb.AppendLine("same instance=" +
    (asset != null && ReferenceEquals(asset, Rezonance.VN.Core.VNCharacterRoster.Current)));

if (asset != null)
{
    var rows = asset.Characters;
    for (int i = 0; i < rows.Count; i++)
    {
        var r = rows[i];
        string inst;
        int root;
        bool has = Rezonance.VN.Core.VNCharacterRoster.TryVoice(r.id, out inst, out root);
        string cue = Rezonance.VN.Presentation.VNVoiceScore.CueFor(r.id, "neutral", 0);
        sb.AppendLine("row " + i + " id=" + r.id + " popup=" + r.voiceInstrument + " root=" + r.rootMidi +
                      " | TryVoice=" + has + " " + inst + "/" + root + " | cue=" + cue);
    }
}

// 4 ноты, которые различаются инструментом и струной: если библиотека устарела, чексумма не совпадёт.
string[] probes = { "vo_bass_40_plain", "vo_nylon_57_mellow", "vo_ukulele_64_sharp", "vo_ukulele_71_plain" };
for (int i = 0; i < probes.Length; i++)
{
    string cue = probes[i];
    var clip = UnityEngine.Resources.Load<AudioClip>("Rezonance/audio/voice/" + cue);
    string disk = bank + cue + ".wav";
    sb.Append(cue + " clip=" + (clip == null ? "NULL" : clip.samples + "/" + clip.channels + "/" + clip.frequency));
    if (System.IO.File.Exists(disk))
    {
        byte[] b = System.IO.File.ReadAllBytes(disk);
        int fmtCh = System.BitConverter.ToInt16(b, 22);
        int fmtRate = System.BitConverter.ToInt32(b, 24);
        int bits = System.BitConverter.ToInt16(b, 34);
        int p = 12;
        int dataLen = -1;
        int dataStart = -1;
        while (p + 8 <= b.Length)
        {
            string id = System.Text.Encoding.ASCII.GetString(b, p, 4);
            int size = System.BitConverter.ToInt32(b, p + 4);
            if (id == "data") { dataLen = size; dataStart = p + 8; break; }
            p += 8 + size + (size % 2);
        }
        long fileSamples = dataLen < 0 ? -1 : dataLen / (bits / 8);
        sb.Append(" | file ch=" + fmtCh + " rate=" + fmtRate + " bits=" + bits + " samples=" + fileSamples);
        if (clip != null && dataStart > 0 && bits == 16 && fileSamples == (long)clip.samples)
        {
            double fs = 0.0;
            for (int s = 0; s < clip.samples; s++)
                fs += System.Math.Abs(System.BitConverter.ToInt16(b, dataStart + s * 2) / 32768.0);
            float[] buf = new float[clip.samples * clip.channels];
            clip.GetData(buf, 0);
            double cs = 0.0;
            for (int s = 0; s < buf.Length; s++) cs += System.Math.Abs(buf[s]);
            double rel = fs <= 0.0 ? 9.9 : System.Math.Abs(cs - fs) / fs;
            sb.Append(" | sumFile=" + ((long)fs) + " sumClip=" + ((long)cs) + " diff=" + (rel * 1000.0).ToString("F1") + "‰");
        }
        else if (clip != null)
        {
            sb.Append(" | НЕ СРАВНИМО (формат)");
        }
    }
    else sb.Append(" | ФАЙЛА НЕТ");
    sb.AppendLine();
}

var reachable = Rezonance.VN.Presentation.VNVoiceScore.ReachableCues();
int missing = 0;
string firstMissing = "";
for (int i = 0; i < reachable.Count; i++)
{
    if (UnityEngine.Resources.Load<AudioClip>("Rezonance/audio/voice/" + reachable[i]) == null)
    {
        missing++;
        if (firstMissing.Length == 0) firstMissing = reachable[i];
    }
}
sb.AppendLine("reachable cues=" + reachable.Count + " missing=" + missing +
              (firstMissing.Length == 0 ? "" : " first=" + firstMissing));
return sb.ToString();
