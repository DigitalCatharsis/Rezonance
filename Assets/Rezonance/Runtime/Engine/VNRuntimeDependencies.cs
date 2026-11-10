// REZONANCE VN ENGINE - the single injection point for the runtime.
// The composition root (GameBootstrap) fills these fields and passes the object to VNRuntime, so the
// engine never resolves services itself and every collaborator stays optional (null = feature off).
using Rezonance.VN.Core;

namespace Rezonance.VN.Engine
{
    /// <summary>Collaborators of <see cref="VNRuntime"/>. Assign the fields you have; the rest degrade with a warning.</summary>
    public sealed class VNRuntimeDependencies
    {
        /// <summary>Dialogue screen the runtime paints into. Null = no view, the runtime still advances state.</summary>
        public IVNRuntimeView View;

        /// <summary>Text tables; keys equal node ids for script text.</summary>
        public ILocalizer Localizer;

        /// <summary>Hand-authored staging cues keyed by node/branch/scene id.</summary>
        public IStageOverlay Overlay;

        /// <summary>Background layer.</summary>
        public IBackdropDirector Backdrop;

        /// <summary>Portrait layer.</summary>
        public IPortraitDirector Portraits;

        /// <summary>Delivery brief to portrait variant; null = every line shows the staged default pose.</summary>
        public IVNEmotionResolver Emotions;

        /// <summary>Audio buses.</summary>
        public IAudioDirector Audio;

        /// <summary>Beep speech for the typewriter; null = lines reveal in silence.</summary>
        public IVoiceBlips Voices;

        /// <summary>Diegetic on-screen text layer.</summary>
        public IScreenTextPresenter ScreenText;

        /// <summary>
        /// Line sound effects of an act file (format 2). Optional: without it a node's sfx[] list is read,
        /// counted and never played, which is the documented behaviour of an unwired feature, not an error.
        /// </summary>
        public IVNLineSfx LineSfx;

        /// <summary>Scene effects named by the act's effects table. Optional, same rule as LineSfx.</summary>
        public IVNFxDirector Fx;

        /// <summary>Host for "[Mini-igra]" markers; unknown ids are skipped with a warning.</summary>
        public IVNMiniGameHost MiniGames;

        /// <summary>Player settings source (speeds, backlog size, volumes).</summary>
        public ISettingsStore Settings;

        /// <summary>Save access used for autosave, quicksave and quickload.</summary>
        public ISaveService Save;

        /// <summary>Input source; the runtime keeps ChoiceCount and CaptureUiOnly in sync and handles commands itself.</summary>
        public IVNInput Input;

        /// <summary>Indexed script data; required for anything to happen.</summary>
        public VNDataRegistry Registry;

        /// <summary>Playtime accumulator; the runtime creates and owns one when null.</summary>
        public VNRuntimeClock Clock;

        /// <summary>Log area tag; "Engine" by default.</summary>
        public string LogArea;

        /// <summary>Dependency set with every field unset.</summary>
        public static VNRuntimeDependencies CreateEmpty() => new VNRuntimeDependencies();

        /// <summary>Lists the fields that are null. Optional services only warn; Registry is required.</summary>
        public string Missing()
        {
            return Missing(true);
        }

        /// <summary>
        /// Same list without the view: a composition root that constructs the screens after the machine (which is
        /// what GameBootstrap does, because the dialogue screen needs the runtime) would otherwise be warned about
        /// a dependency it is about to supply.
        /// </summary>
        public string Missing(bool viewIncluded)
        {
            var s = new System.Text.StringBuilder(96);
            if (viewIncluded) Append(s, "View", View);
            Append(s, "Localizer", Localizer);
            Append(s, "Overlay", Overlay);
            Append(s, "Backdrop", Backdrop);
            Append(s, "Portraits", Portraits);
            Append(s, "Audio", Audio);
            Append(s, "ScreenText", ScreenText);
            Append(s, "MiniGames", MiniGames);
            Append(s, "Settings", Settings);
            Append(s, "Save", Save);
            Append(s, "Input", Input);
            if (Registry == null) s.Append("Registry, ");
            return s.ToString();
        }

        private static void Append(System.Text.StringBuilder s, string name, object value)
        {
            if (value != null) return;
            s.Append(name).Append(", ");
        }
    }
}
