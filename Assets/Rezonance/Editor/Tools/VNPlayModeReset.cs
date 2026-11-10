using UnityEditor;
using Rezonance.VN.Core;
using Rezonance.VN.Presentation;

namespace Rezonance.VN.EditorTools
{
    /// <summary>
    /// Puts the runtime statics back the way Edit mode left them.
    /// <para>
    /// This project runs with Enter Play Mode Options switched on, so entering Play does not reload the domain and
    /// every static the boot touched survives the session. Two of them matter for the voice work. The boot writes
    /// <see cref="VNVoiceScore.RealTimbre"/> from the player's settings, so after one Play session Edit mode keeps
    /// answering with <c>vr_</c> cues - and the self tests, the Inspector readout and the cast report then describe
    /// a game that is not the one being edited. The boot also writes <see cref="VNCharacterRoster.Current"/>, which
    /// is why a menu run outside Play silently reads the cast table where it was written against the code table.
    /// </para>
    /// <para>
    /// Nothing here decides what the game plays: it restores the defaults documented on the fields themselves, so
    /// leaving Play cannot change what leaving Play did not touch.
    /// </para>
    /// </summary>
    [InitializeOnLoad]
    public static class VNPlayModeReset
    {
        static VNPlayModeReset()
        {
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        }

        static void OnPlayModeStateChanged(PlayModeStateChange change)
        {
            // ExitedPlayMode still has the play session alive; EnteredEditMode is the first callback after it is
            // gone, and the only one where resetting a runtime static is safe.
            if (change != PlayModeStateChange.EnteredEditMode) return;
            Reset();
        }

        /// <summary>The reset, callable from a probe so the behaviour can be proven rather than promised.</summary>
        public static string Reset()
        {
            var timbre = VNVoiceScore.RealTimbre;
            var rows = VNCharacterRoster.Current == null ? 0 : VNCharacterRoster.Current.Count;
            if (!timbre && rows == 0) return "nothing was left over from Play";
            VNVoiceScore.RealTimbre = false;
            VNCharacterRoster.Current = null;
            VNVoiceScore.InvalidateRosterCache();
            VNLog.Info("editor", "left Play, so the score is on its own default again: prefix was " +
                                 (timbre ? VNVoiceScore.RealCuePrefix : VNVoiceScore.CuePrefix) + ", cast table " +
                                 rows.ToString(System.Globalization.CultureInfo.InvariantCulture) + " rows");
            return "reset";
        }
    }
}
