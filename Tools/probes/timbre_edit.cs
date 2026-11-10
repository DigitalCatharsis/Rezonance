// Что видит редактор в Edit-режиме: не протёк ли Play-режим в статику партитуры.
var sb = new System.Text.StringBuilder();
sb.AppendLine("isPlaying=" + UnityEngine.Application.isPlaying);
sb.AppendLine("RealTimbre=" + Rezonance.VN.Presentation.VNVoiceScore.RealTimbre);
sb.AppendLine("Prefix=" + Rezonance.VN.Presentation.VNVoiceScore.Prefix);
sb.AppendLine("Current=" + (Rezonance.VN.Core.VNCharacterRoster.Current == null ? "null" : "roster"));
var s = new Rezonance.VN.Core.VNSettings();
sb.AppendLine("new VNSettings().voiceTimbre=" + s.voiceTimbre);
return sb.ToString();
