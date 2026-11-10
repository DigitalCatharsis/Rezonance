// Видит ли живой assembly новую сюиту и новый API: без этого автотест «пройдёт» по старому коду.
var t = typeof(Rezonance.VN.Tools.VNSelfTests);
var m = t.GetMethod("VoiceTimbre", System.Reflection.BindingFlags.NonPublic |
                                     System.Reflection.BindingFlags.Static);
var holds = typeof(Rezonance.VN.Import.VNImportSettings).GetMethod("HoldsEveryFamily");
var same = typeof(Rezonance.VN.Tools.VNSelfTests).GetMethod("SameBytes", System.Reflection.BindingFlags.NonPublic |
                                     System.Reflection.BindingFlags.Static);
return "compiling=" + UnityEditor.EditorApplication.isCompiling +
    "\nisPlaying=" + UnityEditor.EditorApplication.isPlaying +
    "\nVoiceTimbre suite in the live assembly: " + (m != null) +
    "\nSameBytes helper: " + (same != null) +
    "\nHoldsEveryFamily in the live assembly: " + (holds != null);
