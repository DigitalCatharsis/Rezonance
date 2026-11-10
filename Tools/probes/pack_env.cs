// Где пропадает уровень: тот же Decode, что и у запекки, и три числа до/после обрезки.
var t = System.Type.GetType("Rezonance.VN.Tools.VNVoiceLab, Assembly-CSharp-Editor");
var B = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
var pack = "C:/Users/Alex/Desktop/РЕЗОНАНС/Sounds";
var src = pack + "/mandolin/mandolin_E4_very-long_piano_normal.mp3";
var mDecode = t.GetMethod("Decode", B);
var mMetrics = t.GetMethod("Metrics", B);
var mCut = t.GetMethod("CutTo", B);
var mPeak = t.GetMethod("Peak", B);
var mRms = t.GetMethod("Rms", B);
var pcm = new System.Collections.Generic.Dictionary<UnityEngine.AudioClip, float[]>();
var staged = new System.Collections.Generic.List<string>();
var problems = new System.Collections.Generic.List<string>();
var x = (float[]) mDecode.Invoke(null, new object[]
{
    src, pcm, staged, problems
});
if (x == null) return "decode null";
var m = mMetrics.Invoke(null, new object[] { x, 44100, 0 }) as System.Collections.Generic.Dictionary<string, float>;
var keys = "metrics:";
foreach (var k in m.Keys) keys += " " + k + "=" + m[k].ToString("0.###");
var cut = (float[]) mCut.Invoke(null, new object[] { x, 0.18f });
var s = "whole: samples=" + x.Length + " peak=" + ((float) mPeak.Invoke(null, new object[] { x })).ToString("0.0000") +
    " rms=" + ((float) mRms.Invoke(null, new object[] { x })).ToString("0.0000") +
    "\n" + keys +
    "\ncut: len=" + (cut == null ? -1 : cut.Length) + " ms=" + (cut == null ? -1 : cut.Length * 1000 / 44100) +
    " peak=" + (cut == null ? 0 : (float) mPeak.Invoke(null, new object[] { cut })).ToString("0.0000") +
    " rms=" + (cut == null ? 0 : (float) mRms.Invoke(null, new object[] { cut })).ToString("0.0000");
// огибающая по 50 мс, первые 12 блоков - видно, где атака и где тишина
var block = 2205;
var env = "\nогибающая 50мс:";
for (var bi = 0; bi < 12 && bi * block + block < x.Length; bi++)
{
    var e = 0f;
    var p = 0f;
    for (var i = bi * block; i < bi * block + block; i++)
    {
        e += x[i] * x[i];
        var a = System.Math.Abs(x[i]);
        if (a > p) p = a;
    }
    env += " " + (bi * 50) + "мс п" + p.ToString("0.000") + "/р" + System.Math.Sqrt(e / block).ToString("0.000");
}
return s + env;
