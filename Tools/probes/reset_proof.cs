// Прямое доказательство, что хук чистит статистику, а не совпадение: пачкаем её руками и зовём Reset().
Rezonance.VN.Presentation.VNVoiceScore.RealTimbre = true;
Rezonance.VN.Core.VNCharacterRoster.Current =
    UnityEditor.AssetDatabase.LoadAssetAtPath<Rezonance.VN.Core.VNCharacterRoster>(
        "Assets/Rezonance/Data/VNCharacterRoster.asset");
var dirty = "prefix=" + Rezonance.VN.Presentation.VNVoiceScore.Prefix + " rows=" +
            (Rezonance.VN.Core.VNCharacterRoster.Current == null ? 0 :
             Rezonance.VN.Core.VNCharacterRoster.Current.Count);
var said = Rezonance.VN.EditorTools.VNPlayModeReset.Reset();
var clean = "prefix=" + Rezonance.VN.Presentation.VNVoiceScore.Prefix + " current=" +
            (Rezonance.VN.Core.VNCharacterRoster.Current == null ? "null" : "не null");
return "было: " + dirty + " | Reset() сказал: " + said + " | стало: " + clean;
