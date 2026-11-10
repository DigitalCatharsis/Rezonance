// Что в mp3 на самом деле: уровень и спектр. Расшифровка Unity — эталон, потому что движок читает те же
// байты, что и банк. DFT по 4096 сэмплам даёт разрешение 10,8 Гц, чего хватает, чтобы отличить ля 220 Гц
// от его же квинты; пики печатаются частотами, а не лагами, так что гармоническая путаница автокорреляции
// здесь невозможна. Берутся только локальные максимумы, чтобы шесть строк не оказались шестью соседними
// герцами одного и того же пика.
var files = new string[]
{
    "C:/Users/Alex/Desktop/РЕЗОНАНС/Sounds/mandolin/mandolin_E4_very-long_piano_normal.mp3",
    "C:/Users/Alex/Desktop/РЕЗОНАНС/Sounds/mandolin/mandolin_A3_very-long_piano_normal.mp3",
    "C:/Users/Alex/Desktop/РЕЗОНАНС/Sounds/guitar/guitar_E4_very-long_forte_normal.mp3",
};
var stage = "Assets/Rezonance/VoiceLab";
if (!System.IO.Directory.Exists(stage)) System.IO.Directory.CreateDirectory(stage);
var outp = "";
for (var f = 0; f < files.Length; f++)
{
    var src = files[f];
    if (!System.IO.File.Exists(src)) { outp += "\nНЕТ ФАЙЛА " + src; continue; }
    var path = stage + "/pt_" + System.IO.Path.GetFileName(src);
    System.IO.File.Copy(src, path, true);
    UnityEditor.AssetDatabase.ImportAsset(path, UnityEditor.ImportAssetOptions.ForceSynchronousImport);
    var imp = UnityEditor.AssetImporter.GetAtPath(path) as UnityEditor.AudioImporter;
    var st = imp.defaultSampleSettings;
    st.loadType = UnityEngine.AudioClipLoadType.DecompressOnLoad;
    st.sampleRateSetting = 0;
    imp.defaultSampleSettings = st;
    imp.forceToMono = true;
    imp.SaveAndReimport();
    var clip = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.AudioClip>(path);
    if (clip == null) { outp += "\nне импортировался: " + src; continue; }
    var n = clip.samples;
    var ch = System.Math.Max(1, clip.channels);
    var raw = new float[n * ch];
    clip.GetData(raw, 0);
    var mono = new float[n];
    var peakRaw = 0f;
    for (var i = 0; i < n; i++)
    {
        var s = 0f;
        for (var k = 0; k < ch; k++) s += raw[i * ch + k];
        s /= ch;
        mono[i] = s;
        var a = System.Math.Abs(s);
        if (a > peakRaw) peakRaw = a;
    }
    var e = 0f;
    for (var i = 0; i < n; i++) e += mono[i] * mono[i];
    var rms = System.Math.Sqrt(e / n);
    var w = 4096;
    if (n < w + 8) { outp += "\n" + System.IO.Path.GetFileName(src) + ": слишком короткий (" + n + ")"; continue; }
    var start = n / 4;
    var lo = 55;
    var hi = 2000;
    var bins = hi - lo + 1;
    var mag = new float[bins];
    for (var b = 0; b < bins; b++)
    {
        var hz = (double)(lo + b);
        var re = 0.0;
        var im = 0.0;
        var w0 = 2.0 * System.Math.PI * hz / 44100.0;
        for (var i = 0; i < w; i++)
        {
            var v = mono[start + i];
            var ang = w0 * i;
            re += v * System.Math.Cos(ang);
            im -= v * System.Math.Sin(ang);
        }
        mag[b] = (float) (System.Math.Sqrt(re * re + im * im) / w);
    }
    var best = new float[6];
    var bestF = new float[6];
    var total = 0f;
    for (var b = 1; b < bins - 1; b++)
    {
        total += mag[b];
        if (mag[b] <= mag[b - 1] || mag[b] < mag[b + 1]) continue;
        if (mag[b] <= best[5]) continue;
        var pos = 5;
        while (pos > 0 && mag[b] > best[pos - 1])
        {
            best[pos] = best[pos - 1];
            bestF[pos] = bestF[pos - 1];
            pos--;
        }
        best[pos] = mag[b];
        bestF[pos] = (float) (lo + b);
    }
    outp += "\n\n" + System.IO.Path.GetFileName(src) +
        "\n  samples=" + n + " len=" + (n / 44100.0).ToString("0.00") + "s ch=" + clip.channels +
        " freq=" + clip.frequency + "\n  peak=" + peakRaw.ToString("0.0000") +
        " rms=" + rms.ToString("0.0000") + " окно DFT с " + start +
        "\n  пики: " + bestF[0].ToString("0") + " Гц " + best[0].ToString("0.0000") +
        " | " + bestF[1].ToString("0") + " " + best[1].ToString("0.0000") +
        " | " + bestF[2].ToString("0") + " " + best[2].ToString("0.0000") +
        " | " + bestF[3].ToString("0") + " " + best[3].ToString("0.0000") +
        " | " + bestF[4].ToString("0") + " " + best[4].ToString("0.0000") +
        " | " + bestF[5].ToString("0") + " " + best[5].ToString("0.0000");
}
return outp;
