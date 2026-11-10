// Слышно ли что-нибудь вообще: слушатель, источники шины Voice, их громкость и клип после живого запуска строки.
var sb = new System.Text.StringBuilder();
var boot = Rezonance.VN.Bootstrap.GameBootstrap.Instance;
if (boot == null) return "no bootstrap";
if (boot.Presentation == null) return "no presentation";
var voices = boot.Presentation.Voices;
if (voices == null) return "no voices player";

var listeners = UnityEngine.Object.FindObjectsOfType<AudioListener>();
sb.AppendLine("AudioListener=" + listeners.Length + " enabled=" +
              (listeners.Length > 0 && listeners[0].enabled));
sb.AppendLine("audioSettings rate=" + UnityEngine.AudioSettings.outputSampleRate);

voices.Begin("ГЛОРИЯ", Rezonance.VN.Core.VNSpeakerRole.Character,
             "Это проверка того, какая нота звучит.", "angry");
for (int i = 1; i <= 30; i++) voices.OnCharacter(i);

var sources = UnityEngine.Object.FindObjectsOfType<AudioSource>();
int onVoice = 0;
int playing = 0;
for (int i = 0; i < sources.Length; i++)
{
    var s = sources[i];
    if (s.clip == null) continue;
    if (!s.clip.name.StartsWith("vo_", StringComparison.Ordinal) &&
        !s.clip.name.StartsWith("vr_", StringComparison.Ordinal)) continue;
    onVoice++;
    if (s.isPlaying) playing++;
    if (onVoice <= 8)
        sb.AppendLine("slot " + s.clip.name + " playing=" + s.isPlaying + " vol=" + s.volume +
                      " bus=" + s.outputAudioMixerGroup);
}
sb.AppendLine("voice sources=" + onVoice + " playingNow=" + playing + " allAudioSources=" + sources.Length);
sb.AppendLine("voicesPlayed=" + voices.PlayedCount + " last=" + voices.LastCue);
voices.End();
return sb.ToString();
