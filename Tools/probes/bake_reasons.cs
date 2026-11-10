// Почему живые ноты отвергаются: прогон конвейера по всем мандолинам окна укулеле и печать чисел,
// на которые смотрит Reason (пик, RMS, саподобие своей ноты, лучшее соподобие чужой).
var t = System.Type.GetType("Rezonance.VN.Tools.VNVoiceLab, Assembly-CSharp-Editor");
if (t == null) return "type not loaded";
var B = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
var pack = "C:/Users/Alex/Desktop/РЕЗОНАНС/Sounds";
var dir = (string) t.GetMethod("FamilyDir", B).Invoke(null, new object[] { pack, "mandolin" });
var takes = t.GetMethod("ReadTakes", B).Invoke(null, new object[] { dir, "mandolin" }) as System.Collections.IList;
if (takes == null || takes.Count == 0) return "no takes";
var mDecode = t.GetMethod("Decode", B);
var mPick = t.GetMethod("Pick", B);
var mTune = t.GetMethod("Tune", B);
var mCut = t.GetMethod("CutTo", B);
var mReason = t.GetMethod("Reason", B);
var mPeriod = t.GetMethod("PeriodicityAt", B);
var mBlip = t.GetMethod("BlipSeconds", B);
var mPeak = t.GetMethod("Peak", B);
var mRms = t.GetMethod("Rms", B);
var pcm = new System.Collections.Generic.Dictionary<UnityEngine.AudioClip, float[]>();
var staged = new System.Collections.Generic.List<string>();
var problems = new System.Collections.Generic.List<string>();
var seconds = (float) mBlip.Invoke(null, new object[] { "plain" });
var s = "plain, seconds=" + seconds.ToString("0.000");
for (var midi = 52; midi <= 95; midi++)
{
    var take = mPick.Invoke(null, new object[] { takes, midi, "plain" });
    if (take == null) { s += "\n" + midi + ": нет take"; continue; }
    var ty = take.GetType();
    var file = ty.GetField("file").GetValue(take).ToString();
    var tmidi = (int) ty.GetField("midi").GetValue(take);
    var x = (float[]) mDecode.Invoke(null, new object[]
    {
        file, pcm, staged, problems
    });
    if (x == null) { s += "\n" + midi + ": decode null"; continue; }
    var cut = (float[]) mCut.Invoke(null, new object[] { mTune.Invoke(null, new object[] { x, midi - tmidi }), seconds });
    if (cut == null) { s += "\n" + midi + ": cut null, " + System.IO.Path.GetFileName(file); continue; }
    var hz = 440.0 * System.Math.Pow(2.0, (midi - 69) / 12.0);
    var self = (float) mPeriod.Invoke(null, new object[] { cut, hz });
    var rival = 0f;
    var rd = 0;
    for (var d = -4; d <= 4; d++)
    {
        if (d == 0 || System.Math.Abs(d) < 3) continue;
        var v = (float) mPeriod.Invoke(null, new object[] { cut, hz * System.Math.Pow(2.0, d / 12.0) });
        if (v > rival) { rival = v; rd = d; }
    }
    s += "\n" + midi + " <-" + tmidi + " self=" + self.ToString("0.00") + " rival=" + rival.ToString("0.00") +
        "(" + rd + ") peak=" + ((float) mPeak.Invoke(null, new object[] { cut })).ToString("0.000") +
        " rms=" + ((float) mRms.Invoke(null, new object[] { cut })).ToString("0.0000") +
        " ms=" + (cut.Length * 1000 / 44100).ToString() +
        " reject=" + (string) mReason.Invoke(null, new object[] { cut, midi });
}
return s;
